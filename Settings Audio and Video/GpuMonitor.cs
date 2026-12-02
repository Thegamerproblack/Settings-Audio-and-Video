using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Lector liviano de uso de GPU (%) y temperatura total/edge (°C, NO hotspot).
    /// Soporta GPUs AMD (atiadlxx.dll ADL2: sensor 8 = Edge Temp, sensor 19 = GFX Usage)
    /// y GPUs NVIDIA (nvml.dll en System32 o Program Files\NVIDIA Corporation\NVSMI: RTX 20/30/40/50+).
    /// Detecta primero el fabricante de la GPU activa en Unity (SystemInfo.graphicsDeviceVendor/Name)
    /// para evitar que una iGPU Ryzen tape a una NVIDIA dedicada (ej. RTX 5080).
    /// Consulta 1 vez por segundo en hilo de fondo para no afectar los FPS ni generar GC.
    /// </summary>
    internal static class GpuMonitor
    {
        private enum Backend { None, AmdAdl, NvidiaNvml }

        private static Backend _backend = Backend.None;
        private static bool _initialized;
        private static Timer? _timer;

        // Estado leido por HudOverlay (volatil, 0 locks)
        public static volatile bool Available;
        public static volatile int UsagePercent;
        public static volatile int TempCelsius;

        // Estado AMD ADL2
        private delegate IntPtr AdlAllocDelegate(int size);
        private static readonly AdlAllocDelegate AdlAllocCallback = size => Marshal.AllocHGlobal(size);
        private static IntPtr _adlContext;
        private static int _adlAdapterIndex = -1;

        // Estado NVIDIA NVML
        private static IntPtr _nvmlDevice;
        private static bool _nvmlUseTempV;

        public static void EnsureStarted()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                // Lee el vendor/nombre real de la GPU en el hilo principal de Unity antes de elegir backend
                string vendor = SystemInfo.graphicsDeviceVendor ?? string.Empty;
                string gpuName = SystemInfo.graphicsDeviceName ?? string.Empty;
                bool preferNvidia =
                    vendor.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    gpuName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    gpuName.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    gpuName.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    gpuName.IndexOf("GTX", StringComparison.OrdinalIgnoreCase) >= 0;

                if (preferNvidia)
                {
                    if (TryInitNvidia(gpuName))
                        _backend = Backend.NvidiaNvml;
                    else if (TryInitAmd())
                        _backend = Backend.AmdAdl;
                }
                else
                {
                    if (TryInitAmd())
                        _backend = Backend.AmdAdl;
                    else if (TryInitNvidia(gpuName))
                        _backend = Backend.NvidiaNvml;
                }

                if (_backend != Backend.None)
                {
                    PollOnce(null);
                    _timer = new Timer(PollOnce, null, 1000, 1000);
                    NativeOptionsAudioVideoPlugin.Log.LogInfo($"GpuMonitor activo ({_backend} | '{gpuName}').");
                }
                else
                {
                    NativeOptionsAudioVideoPlugin.Log.LogInfo($"GpuMonitor: sin sensores disponibles para '{gpuName}' ({vendor}). Mostrando FPS + ms.");
                }
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"GpuMonitor init: {ex.Message}");
                _backend = Backend.None;
            }
        }

        public static void Shutdown()
        {
            try { _timer?.Dispose(); } catch { }
            _timer = null;

            try
            {
                if (_backend == Backend.AmdAdl && _adlContext != IntPtr.Zero)
                {
                    ADL2_Main_Control_Destroy(_adlContext);
                    _adlContext = IntPtr.Zero;
                }
                else if (_backend == Backend.NvidiaNvml)
                {
                    nvmlShutdown();
                }
            }
            catch { }

            _backend = Backend.None;
            Available = false;
            _initialized = false;
        }

        private static bool TryInitAmd()
        {
            try
            {
                if (ADL2_Main_Control_Create(AdlAllocCallback, 1, out IntPtr ctx) != 0 || ctx == IntPtr.Zero)
                    return false;

                if (ADL2_Adapter_NumberOfAdapters_Get(ctx, out int num) != 0 || num <= 0)
                {
                    ADL2_Main_Control_Destroy(ctx);
                    return false;
                }

                int sz = Marshal.SizeOf<AdapterInfo>();
                IntPtr buf = Marshal.AllocHGlobal(sz * num);
                int bestAdapter = -1;
                int bestPriority = -1;

                try
                {
                    if (ADL2_Adapter_AdapterInfo_Get(ctx, buf, sz * num) == 0)
                    {
                        for (int i = 0; i < num; i++)
                        {
                            AdapterInfo ai = Marshal.PtrToStructure<AdapterInfo>(IntPtr.Add(buf, i * sz));
                            if (ai.iVendorID != 1002 && ai.iVendorID != 0x1002)
                                continue;

                            if (ADL2_New_QueryPMLogData_Get(ctx, ai.iAdapterIndex, out ADLPMLogDataOutput pm) != 0 || pm.sensors == null)
                                continue;

                            bool hasEdge = pm.sensors[8].supported != 0;
                            bool hasGfx = pm.sensors[19].supported != 0;
                            if (!hasEdge && !hasGfx)
                                continue;

                            // Priorizar GPU dedicada (ej. RX 9070 XT) sobre grafica integrada "Radeon(TM) Graphics"
                            int prio = (hasEdge ? 2 : 0) + (hasGfx ? 2 : 0);
                            string name = ai.strAdapterName ?? "";
                            if (name.IndexOf("RX ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("XT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("PRO", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                prio += 10;
                            }

                            if (prio > bestPriority)
                            {
                                bestPriority = prio;
                                bestAdapter = ai.iAdapterIndex;
                            }
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }

                if (bestAdapter < 0)
                {
                    ADL2_Main_Control_Destroy(ctx);
                    return false;
                }

                _adlContext = ctx;
                _adlAdapterIndex = bestAdapter;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool PreloadNvmlDll()
        {
            if (LoadLibrary("nvml.dll") != IntPtr.Zero)
                return true;

            string sysPath = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            if (File.Exists(sysPath) && LoadLibrary(sysPath) != IntPtr.Zero)
                return true;

            string nvsmiPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "NVIDIA Corporation", "NVSMI", "nvml.dll");
            if (File.Exists(nvsmiPath) && LoadLibrary(nvsmiPath) != IntPtr.Zero)
                return true;

            return false;
        }

        private static bool TryInitNvidia(string expectedGpuName)
        {
            try
            {
                if (!PreloadNvmlDll())
                    return false;

                int initRc = nvmlInit_v2();
                if (initRc != 0)
                    initRc = nvmlInit();
                if (initRc != 0)
                {
                    NativeOptionsAudioVideoPlugin.Log.LogWarning($"GpuMonitor NVML init fallo (rc={initRc}).");
                    return false;
                }

                uint count = 1;
                if (nvmlDeviceGetCount_v2(out uint c) == 0 && c > 0)
                    count = c;

                IntPtr chosen = IntPtr.Zero;
                var nameBuf = new StringBuilder(96);
                for (uint i = 0; i < count; i++)
                {
                    if (nvmlDeviceGetHandleByIndex_v2(i, out IntPtr dev) != 0 || dev == IntPtr.Zero)
                        continue;

                    if (chosen == IntPtr.Zero)
                        chosen = dev;

                    if (!string.IsNullOrEmpty(expectedGpuName))
                    {
                        nameBuf.Clear();
                        if (nvmlDeviceGetName(dev, nameBuf, (uint)nameBuf.Capacity) == 0)
                        {
                            string nvName = nameBuf.ToString();
                            if (expectedGpuName.IndexOf(nvName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                nvName.IndexOf(expectedGpuName, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                chosen = dev;
                                break;
                            }
                        }
                    }
                }

                if (chosen == IntPtr.Zero)
                {
                    nvmlShutdown();
                    return false;
                }

                _nvmlDevice = chosen;
                _nvmlUseTempV = false;
                return true;
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"GpuMonitor NVML: {ex.Message}");
                return false;
            }
        }

        private static void PollOnce(object? _)
        {
            try
            {
                if (_backend == Backend.AmdAdl && _adlContext != IntPtr.Zero && _adlAdapterIndex >= 0)
                {
                    if (ADL2_New_QueryPMLogData_Get(_adlContext, _adlAdapterIndex, out ADLPMLogDataOutput pm) == 0 && pm.sensors != null)
                    {
                        // Sensor 8 = ADL_PMLOG_TEMPERATURE_EDGE (temperatura total/edge, NO hotspot 27)
                        // Sensor 19 = ADL_PMLOG_INFO_ACTIVITY_GFX (uso de GPU %)
                        if (pm.sensors[8].supported != 0)
                            TempCelsius = pm.sensors[8].value;
                        if (pm.sensors[19].supported != 0)
                            UsagePercent = pm.sensors[19].value;
                        Available = pm.sensors[8].supported != 0 || pm.sensors[19].supported != 0;
                    }
                }
                else if (_backend == Backend.NvidiaNvml && _nvmlDevice != IntPtr.Zero)
                {
                    bool ok = false;
                    if (!_nvmlUseTempV && nvmlDeviceGetTemperature(_nvmlDevice, 0, out uint temp) == 0)
                    {
                        TempCelsius = (int)temp;
                        ok = true;
                    }
                    else
                    {
                        // Fallback NVML 12+ (RTX 50 series / drivers nuevos)
                        var tv = new NvmlTemperature { version = (1u << 24) | 12u, sensorType = 0, temperature = 0 };
                        try
                        {
                            if (nvmlDeviceGetTemperatureV(_nvmlDevice, ref tv) == 0)
                            {
                                _nvmlUseTempV = true;
                                TempCelsius = tv.temperature;
                                ok = true;
                            }
                        }
                        catch { /* driver sin nvmlDeviceGetTemperatureV */ }
                    }

                    if (nvmlDeviceGetUtilizationRates(_nvmlDevice, out NvmlUtilization util) == 0)
                    {
                        UsagePercent = (int)util.gpu;
                        ok = true;
                    }
                    Available = ok;
                }
            }
            catch
            {
                // Ignorar fallos puntuales del driver
            }
        }

        // ---- P/Invoke AMD ADL2 (atiadlxx.dll) ----
        [DllImport("atiadlxx.dll")]
        private static extern int ADL2_Main_Control_Create(AdlAllocDelegate cb, int enumConnectedAdapters, out IntPtr context);

        [DllImport("atiadlxx.dll")]
        private static extern int ADL2_Main_Control_Destroy(IntPtr context);

        [DllImport("atiadlxx.dll")]
        private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int numAdapters);

        [DllImport("atiadlxx.dll")]
        private static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr lpInfo, int iInputSize);

        [DllImport("atiadlxx.dll")]
        private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int iAdapterIndex, out ADLPMLogDataOutput lpPMLogDataOutput);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct AdapterInfo
        {
            public int iSize, iAdapterIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strUDID;
            public int iBusNumber, iDeviceNumber, iFunctionNumber, iVendorID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAdapterName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDisplayName;
            public int iPresent, iExist;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPath;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strDriverPathExt;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strPNPString;
            public int iOSDisplayIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLSingleSensorData { public int supported; public int value; }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)] public ADLSingleSensorData[] sensors;
        }

        // ---- Kernel32 para cargar nvml.dll desde System32 o NVSMI ----
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        // ---- P/Invoke NVIDIA NVML (nvml.dll) ----
        [DllImport("nvml.dll")]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll")]
        private static extern int nvmlInit();

        [DllImport("nvml.dll")]
        private static extern int nvmlShutdown();

        [DllImport("nvml.dll")]
        private static extern int nvmlDeviceGetCount_v2(out uint deviceCount);

        [DllImport("nvml.dll")]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CharSet = CharSet.Ansi)]
        private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport("nvml.dll")]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);

        [DllImport("nvml.dll")]
        private static extern int nvmlDeviceGetTemperatureV(IntPtr device, ref NvmlTemperature temp);

        [DllImport("nvml.dll")]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization { public uint gpu; public uint memory; }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlTemperature { public uint version; public uint sensorType; public int temperature; }
    }
}
