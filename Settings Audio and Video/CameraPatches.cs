using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using PlayEveryWare.VideoEncoding;
using UnityEngine;
using Zorro.Core;
using Zorro.Recorder;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Gestiona rutas seguras de clips temporales (fuera de %TEMP%) y de videos finales guardados
    /// (sin duplicar en Escritorio), mas la sincronizacion de FPS de grabacion.
    /// </summary>
    internal static class CameraManager
    {
        public static string DefaultVideosRoot
        {
            get
            {
                string myVideos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                if (string.IsNullOrEmpty(myVideos))
                    myVideos = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return Path.Combine(myVideos, "Content Warning");
            }
        }

        private static string FallbackPersistentRoot =>
            Path.Combine(Application.persistentDataPath, "CW_Videos");

        private static bool TryEnsureWritableDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                Directory.CreateDirectory(dir);
                return Directory.Exists(dir);
            }
            catch
            {
                return false;
            }
        }

        private static bool _mpHighQualityWarnShown;

        /// <summary>
        /// Muestra una advertencia modal nativa (con boton Aceptar) cuando el jugador sube
        /// Resolucion (720p/960p), Calidad (High/Ultra) o FPS (>35) desde el menu de Ajustes,
        /// aclarando que en Solitario anda perfecto pero en Multijugador puede superar el timeout de 60s.
        /// </summary>
        public static void CheckMultiplayerHighQualityWarning()
        {
            int res = ModConfig.CameraResolution != null ? ModConfig.CameraResolution.Value : 0;
            int qual = ModConfig.CameraQuality != null ? ModConfig.CameraQuality.Value : 0;
            int fps = ModConfig.CameraFps != null ? ModConfig.CameraFps.Value : 24;

            bool isHeavy = res >= 3 || qual >= 2 || fps > 35;
            if (!isHeavy)
            {
                _mpHighQualityWarnShown = false;
                return;
            }

            if (_mpHighQualityWarnShown)
                return;

            // Solo mostrar cuando el jugador esta cambiando ajustes activamente en el menu de Settings
            SettingsMenu? menu = SettingsMenu.Instance;
            if (menu == null || !menu.isActiveAndEnabled || !menu.gameObject.activeInHierarchy)
                return;

            _mpHighQualityWarnShown = true;

            try
            {
                string title = ModLocale.Pick(
                    "Multiplayer Recording Warning",
                    "Aviso de grabación en Multijugador",
                    "Предупреждение для мультиплеера");

                string body = ModLocale.Pick(
                    "High camera settings (720p/960p, High/Ultra bitrate, or >35 FPS) work great in SOLO!\n\n" +
                    "In MULTIPLAYER, clips become very large (15–40 MB) and can exceed Content Warning's fixed 60-second transfer timeout, causing 'Extraction Failed' or a blank CD.\n\n" +
                    "Recommended for Multiplayer: 512p–640p, 24–30 FPS, Balanced (800 kbps) — and avoid changing resolution mid-dive.",

                    "¡Los ajustes altos de cámara (720p/960p, calidad Alta/Ultra o >35 FPS) funcionan perfecto en SOLITARIO!\n\n" +
                    "En MULTIJUGADOR los clips pesan demasiado (15–40 MB) y pueden superar el límite fijo de 60 segundos del juego al enviarse, provocando 'Error al extraer' o un CD vacío en la TV.\n\n" +
                    "Recomendado para Multijugador: 512p–640p, 24–30 FPS, Equilibrada (800 kbps), y no cambiar la resolución a mitad de una inmersión.",

                    "Высокие настройки камеры (720p/960p, Высокое/Ультра или >35 FPS) отлично работают в СОЛО!\n\n" +
                    "В МУЛЬТИПЛЕЕРЕ клипы становятся слишком большими (15–40 МБ) и могут не успеть передаться за встроенный таймаут игры 60 секунд, вызывая ошибку извлечения или пустой диск.\n\n" +
                    "Для мультиплеера рекомендуется: 512p–640p, 24–30 FPS, Сбалансир. (800 кбит/с), и не менять разрешение посреди вылазки.");

                string okText = ModLocale.Pick("ACCEPT", "ACEPTAR", "ПРИНЯТЬ");
                Modal.Show(title, body, new[] { new ModalOption(okText) }, null);
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"CheckMultiplayerHighQualityWarning: {ex.Message}");
            }
        }

        /// <summary>Carpeta donde se guardan los videos finales compilados (.webm).</summary>
        public static string GetFinalVideoSaveDir()
        {
            string? configured = ModConfig.VideoSaveFolder?.Value?.Trim();
            if (!string.IsNullOrEmpty(configured) && TryEnsureWritableDir(configured!))
                return configured!;

            if (TryEnsureWritableDir(DefaultVideosRoot))
                return DefaultVideosRoot;

            string fallback = Path.Combine(FallbackPersistentRoot, "SavedVideos");
            TryEnsureWritableDir(fallback);
            NativeOptionsAudioVideoPlugin.Log.LogWarning($"No se pudo usar la carpeta de videos por defecto; usando respaldo seguro: '{fallback}'.");
            return fallback;
        }

        /// <summary>
        /// Carpeta de trabajo para clips crudos antes de compilar (nunca coincide con la carpeta de videos finales,
        /// porque RecordingsHandler limpia esta carpeta entre sesiones).
        /// </summary>
        public static string GetClipsStagingDir()
        {
            string? configured = ModConfig.ClipsFolder?.Value?.Trim();
            string dir = string.IsNullOrEmpty(configured)
                ? Path.Combine(DefaultVideosRoot, "TempClips")
                : configured!;

            // Proteccion critica: nunca permitir que TempClips sea igual a FinalVideoSaveDir
            // porque RecordingsHandler.OnCreated borra recursivamente su carpeta de trabajo.
            string finalNorm = NormalizePath(GetFinalVideoSaveDir());
            string clipsNorm = NormalizePath(dir);
            if (string.Equals(finalNorm, clipsNorm, StringComparison.OrdinalIgnoreCase) ||
                finalNorm.StartsWith(clipsNorm + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                dir = Path.Combine(dir, "TempClips");
            }

            if (TryEnsureWritableDir(dir))
                return dir;

            string fallback = Path.Combine(FallbackPersistentRoot, "TempClips");
            TryEnsureWritableDir(fallback);
            NativeOptionsAudioVideoPlugin.Log.LogWarning($"No se pudo crear carpeta de clips '{dir}'; usando respaldo seguro: '{fallback}'.");
            return fallback;
        }

        private static string? _lastSavedFolderName;
        private static string? _lastSavedFileName;
        private static float _lastSavedTime = -10f;

        public static void RecordSavedVideoBanner(string fullTargetDir, string fileName)
        {
            string trimmed = fullTargetDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            _lastSavedFolderName = Path.GetFileName(trimmed);
            if (string.IsNullOrEmpty(_lastSavedFolderName))
                _lastSavedFolderName = trimmed;
            _lastSavedFileName = fileName;
            _lastSavedTime = Time.unscaledTime;
        }

        public static bool ConsumeSavedVideoBanner(out string folderName, out string fileName)
        {
            if (_lastSavedFolderName != null && (Time.unscaledTime - _lastSavedTime) < 1.5f)
            {
                folderName = _lastSavedFolderName;
                fileName = _lastSavedFileName ?? string.Empty;
                _lastSavedFolderName = null;
                _lastSavedFileName = null;
                return true;
            }
            folderName = string.Empty;
            fileName = string.Empty;
            return false;
        }

        private static readonly int[] ResolutionPresets = { 420, 512, 640, 720, 960 };

        private static readonly FieldInfo? RcRenderW = AccessTools.Field(typeof(RecordingConstants), "VIDEO_RENDER_TEXTURE_WIDTH");
        private static readonly FieldInfo? RcRenderH = AccessTools.Field(typeof(RecordingConstants), "VIDEO_RENDER_TEXTURE_HEIGHT");
        private static readonly FieldInfo? RcOutW = AccessTools.Field(typeof(RecordingConstants), "VIDEO_OUTPUT_WIDTH");
        private static readonly FieldInfo? RcOutH = AccessTools.Field(typeof(RecordingConstants), "VIDEO_OUTPUT_HEIGHT");
        private static readonly FieldInfo? CamCameraField = AccessTools.Field(typeof(VideoCamera), "m_camera");
        private static readonly MethodInfo? CamCreateRtMethod = AccessTools.Method(typeof(VideoCamera), "CreateRenderTexture");

        public static byte GetConfiguredFps() =>
            (byte)Mathf.Clamp(ModConfig.CameraFps != null ? ModConfig.CameraFps.Value : 24, 15, 60);

        public static int GetConfiguredResolution()
        {
            int idx = ModConfig.CameraResolution != null ? ModConfig.CameraResolution.Value : 0;
            idx = Mathf.Clamp(idx, 0, ResolutionPresets.Length - 1);
            return ResolutionPresets[idx];
        }

        public static void ApplyCameraFps()
        {
            // Se lee dinamicamente al iniciar grabacion / inicializar LibVEEncoder (sin spamear el log al arrastrar el slider).
        }

        /// <summary>
        /// Sincroniza la resolucion de captura (RecordingConstants + pool YUV de VideoCaptureSRPFeature
        /// + RenderTexture de las VideoCamera inactivas) para que coincida 1:1 con ve_config.
        /// Nunca modifica una camara o slot que este grabando en este instante.
        /// </summary>
        public static void ApplyCameraResolution(VideoCamera? specificCam = null)
        {
            int res = GetConfiguredResolution();
            try
            {
                RcRenderW?.SetValue(null, res);
                RcRenderH?.SetValue(null, res);
                RcOutW?.SetValue(null, res);
                RcOutH?.SetValue(null, res);

                ResizeCapturePool(res);

                if (specificCam != null)
                {
                    ResizeVideoCameraRt(specificCam, res);
                }
                else
                {
                    VideoCamera[] cams = UnityEngine.Object.FindObjectsByType<VideoCamera>(FindObjectsSortMode.None);
                    for (int i = 0; i < cams.Length; i++)
                        ResizeVideoCameraRt(cams[i], res);
                }
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ApplyCameraResolution({res}): {ex.Message}");
            }
        }

        private static void ResizeCapturePool(int res)
        {
            var data = VideoCaptureSRPFeature.Data;
            if (data == null || data.RegistrationManager == null)
                return;

            FieldInfo? regArrField = AccessTools.Field(data.RegistrationManager.GetType(), "m_registeredCameras");
            if (regArrField?.GetValue(data.RegistrationManager) is not Array entries)
                return;

            FieldInfo? isValidField = null;
            FieldInfo? poolField = null;

            for (int i = 0; i < entries.Length; i++)
            {
                object? entry = entries.GetValue(i);
                if (entry == null) continue;

                isValidField ??= AccessTools.Field(entry.GetType(), "isValid");
                poolField ??= AccessTools.Field(entry.GetType(), "texturePool");

                // Nunca tocar un slot que esta activamente grabando
                if (isValidField?.GetValue(entry) is bool active && active)
                    continue;

                if (poolField?.GetValue(entry) is not YuvTextureTriplet[] pool)
                    continue;

                for (int j = 0; j < pool.Length; j++)
                {
                    YuvTextureTriplet? cur = pool[j];
                    int half = res / 2;
                    if (cur != null &&
                        cur.Y != null && cur.Y.width == res && cur.Y.height == res &&
                        cur.U != null && cur.U.width == half && cur.U.height == half &&
                        cur.V != null && cur.V.width == half && cur.V.height == half)
                        continue;

                    if (cur != null)
                    {
                        ReleaseRt(cur.Y);
                        ReleaseRt(cur.U);
                        ReleaseRt(cur.V);
                    }
                    pool[j] = CreateSizedTriplet(res);
                }
            }
        }

        /// <summary>
        /// Crea un YuvTextureTriplet asegurando que los planos U y V tengan exactamente (res/2 x res/2).
        /// El constructor vanilla de YuvTextureTriplet hardcodea U y V a 210x210 (420/2), lo que causaba
        /// lectura fuera de limites en libvpx (video medio verde + crash nativo) a resoluciones > 420p.
        /// </summary>
        internal static YuvTextureTriplet CreateSizedTriplet(int res)
        {
            var triplet = new YuvTextureTriplet(res, res);
            EnsureChromaSize(triplet, res, res);
            return triplet;
        }

        internal static void EnsureChromaSize(YuvTextureTriplet? triplet, int width, int height)
        {
            if (triplet == null || triplet.Y == null)
                return;

            int halfW = Math.Max(2, width / 2);
            int halfH = Math.Max(2, height / 2);

            if (triplet.U == null || triplet.U.width != halfW || triplet.U.height != halfH)
            {
                ReleaseRt(triplet.U);
                triplet.U = ClonePlaneRt(triplet.Y, halfW, halfH);
            }

            if (triplet.V == null || triplet.V.width != halfW || triplet.V.height != halfH)
            {
                ReleaseRt(triplet.V);
                triplet.V = ClonePlaneRt(triplet.Y, halfW, halfH);
            }
        }

        private static RenderTexture ClonePlaneRt(RenderTexture templateY, int w, int h)
        {
            var desc = templateY.descriptor;
            desc.width = w;
            desc.height = h;
            var rt = new RenderTexture(desc)
            {
                enableRandomWrite = true,
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            rt.Create();
            return rt;
        }

        private static void ResizeVideoCameraRt(VideoCamera? cam, int res)
        {
            if (cam == null || cam.recording)
                return;

            Camera? unityCam = CamCameraField?.GetValue(cam) as Camera;
            if (unityCam == null)
                return;

            RenderTexture? oldRt = unityCam.targetTexture;
            if (oldRt != null && oldRt.width == res && oldRt.height == res)
                return;

            CamCreateRtMethod?.Invoke(cam, null);
            if (oldRt != null && unityCam.targetTexture != oldRt)
                ReleaseRt(oldRt);
        }

        private static void ReleaseRt(RenderTexture? rt)
        {
            if (rt == null) return;
            try
            {
                if (rt.IsCreated()) rt.Release();
                UnityEngine.Object.Destroy(rt);
            }
            catch { }
        }

        public static void ApplyVeConfig(ref ve_config cfg)
        {
            byte fps = GetConfiguredFps();
            int res = GetConfiguredResolution();

            cfg.width = (uint)res;
            cfg.height = (uint)res;
            cfg.fps = fps;
            // Keyframe cada 2 segundos en resoluciones altas: reduce picos de CPU y tamano del clip para extraccion mas rapida
            cfg.kf_max_dist = res > 420 ? fps * 2 : fps;

            // Usar siempre REALTIME en VP8 (GOOD bloquea CPU y causa tirones al grabar) + cpu_used escalado por resolucion
            cfg.video_quality = ve_video_codec_quality.REALTIME;
            cfg.num_threads = (byte)Mathf.Clamp(Environment.ProcessorCount, 2, 8);
            if (res >= 960)
                cfg.cpu_used = 10;
            else if (res >= 640)
                cfg.cpu_used = 8;
            else if (res >= 512)
                cfg.cpu_used = 6;

            int q = ModConfig.CameraQuality != null ? ModConfig.CameraQuality.Value : 0;
            switch (q)
            {
                case 1: // Balanced
                    cfg.target_bitrate = 800;
                    cfg.min_quantizer = 14;
                    cfg.max_quantizer = 38;
                    break;
                case 2: // High
                    cfg.target_bitrate = 1800;
                    cfg.min_quantizer = 10;
                    cfg.max_quantizer = 30;
                    break;
                case 3: // Ultra
                    cfg.target_bitrate = 3600;
                    cfg.min_quantizer = 6;
                    cfg.max_quantizer = 22;
                    break;
            }
        }

        public static void PickVideoSaveFolder()
        {
            string current = GetFinalVideoSaveDir();
            string? chosen = FolderPicker.PickFolder("Select folder for saved Content Warning videos", current);
            if (!string.IsNullOrWhiteSpace(chosen))
            {
                Directory.CreateDirectory(chosen!);
                ModConfig.VideoSaveFolder.Value = chosen!;
                Deferred.MarkConfigDirty();
                NativeOptionsAudioVideoPlugin.Log.LogInfo($"Carpeta de videos guardados cambiada a: {chosen}");
            }
        }

        public static void PickClipsFolder()
        {
            string current = GetClipsStagingDir();
            string? chosen = FolderPicker.PickFolder("Select working folder for raw camera clips (not %TEMP%)", current);
            if (!string.IsNullOrWhiteSpace(chosen))
            {
                // Garantizar subcarpeta dedicada para no borrar archivos ajenos al limpiar clips
                string safe = Path.GetFileName(chosen!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                    .Equals("TempClips", StringComparison.OrdinalIgnoreCase)
                    ? chosen!
                    : Path.Combine(chosen!, "TempClips");
                Directory.CreateDirectory(safe);
                ModConfig.ClipsFolder.Value = safe;
                Deferred.MarkConfigDirty();
                NativeOptionsAudioVideoPlugin.Log.LogInfo($"Carpeta de clips cambiada a: {safe} (toma efecto en la proxima partida).");
            }
        }

        private const int MaxKeptClipFolders = 5;
        private const long MaxKeptClipsBytes = 500L * 1024L * 1024L; // 500 MB

        public static string GetKeptClipsDir()
        {
            string staging = GetClipsStagingDir();
            string parent = Path.GetDirectoryName(staging) ?? DefaultVideosRoot;
            return Path.Combine(parent, "TempClips_Kept");
        }

        public static string GetClipsDirToOpen()
        {
            string staging = GetClipsStagingDir();
            if (ModConfig.KeepClipsOnExit != null && ModConfig.KeepClipsOnExit.Value)
            {
                string kept = GetKeptClipsDir();
                try
                {
                    bool stagingEmpty = !Directory.Exists(staging) || Directory.GetDirectories(staging).Length == 0;
                    if (stagingEmpty && Directory.Exists(kept))
                        return kept;
                }
                catch { }
            }
            return staging;
        }

        /// <summary>
        /// Limpieza segura y asincrona de TempClips (no congela el hilo principal de Unity en discos lentos
        /// y nunca muestra "FAILED TO DELETE TEMP FOLDER" si Windows/NVIDIA/Explorer bloquea un output.webm).
        /// Solo toca las subcarpetas que ya existian en el momento de la llamada para evitar carreras con nuevas sesiones.
        /// </summary>
        public static void CleanupTempFolderAsync(string? sourceDir = null)
        {
            try
            {
                string staging = string.IsNullOrWhiteSpace(sourceDir) ? GetClipsStagingDir() : sourceDir!;
                if (!Directory.Exists(staging))
                    return;

                string[] snapshotDirs = Directory.GetDirectories(staging);
                string[] snapshotFiles = Directory.GetFiles(staging);
                if (snapshotDirs.Length == 0 && snapshotFiles.Length == 0)
                    return;

                bool keep = ModConfig.KeepClipsOnExit != null && ModConfig.KeepClipsOnExit.Value;
                string keptRoot = keep ? GetKeptClipsDir() : string.Empty;

                System.Threading.Tasks.Task.Run(() =>
                {
                    int lockedSkipped = 0;
                    try
                    {
                        if (keep)
                        {
                            for (int i = 0; i < snapshotDirs.Length; i++)
                            {
                                string sub = snapshotDirs[i];
                                if (!Directory.Exists(sub) || !HasNonEmptyWebm(sub))
                                    continue;

                                try
                                {
                                    Directory.CreateDirectory(keptRoot);
                                    string name = Path.GetFileName(sub);
                                    string shortId = name.Length > 8 ? name.Substring(0, 8) : name;
                                    string stamp = Directory.GetLastWriteTime(sub).ToString("yyyy-MM-dd_HH-mm-ss");
                                    string dest = Path.Combine(keptRoot, $"{stamp}_{shortId}");
                                    int suffix = 1;
                                    while (Directory.Exists(dest))
                                        dest = Path.Combine(keptRoot, $"{stamp}_{shortId}_{suffix++}");

                                    try
                                    {
                                        Directory.Move(sub, dest);
                                    }
                                    catch
                                    {
                                        CopyDirectorySafe(sub, dest);
                                    }
                                }
                                catch { }
                            }

                            PruneKeptClips(keptRoot);
                        }

                        // Borrar archivo por archivo (best-effort): si un output.webm esta bloqueado por otro proceso,
                        // se saltea sin abortar el resto ni congelar ni mostrar carteles de error.
                        for (int i = 0; i < snapshotFiles.Length; i++)
                        {
                            try
                            {
                                if (File.Exists(snapshotFiles[i]))
                                    File.Delete(snapshotFiles[i]);
                            }
                            catch { lockedSkipped++; }
                        }

                        for (int i = 0; i < snapshotDirs.Length; i++)
                        {
                            if (Directory.Exists(snapshotDirs[i]))
                                lockedSkipped += DeleteDirectoryBestEffort(snapshotDirs[i]);
                        }

                        if (lockedSkipped > 0)
                            NativeOptionsAudioVideoPlugin.Log.LogInfo(
                                $"TempClips cleanup: se omitieron {lockedSkipped} archivo(s) en uso por otro proceso (sin bloquear la carga).");
                    }
                    catch (Exception ex)
                    {
                        NativeOptionsAudioVideoPlugin.Log.LogWarning($"CleanupTempFolderAsync: {ex.Message}");
                    }
                });
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"CleanupTempFolderAsync init: {ex.Message}");
            }
        }

        private static int DeleteDirectoryBestEffort(string root)
        {
            int locked = 0;
            try
            {
                foreach (string file in Directory.GetFiles(root))
                {
                    try { File.Delete(file); }
                    catch { locked++; }
                }
                foreach (string sub in Directory.GetDirectories(root))
                {
                    locked += DeleteDirectoryBestEffort(sub);
                }
                try { Directory.Delete(root, false); }
                catch { /* aun contiene algun archivo bloqueado */ }
            }
            catch { }
            return locked;
        }

        /// <summary>
        /// Cuando KeepClipsOnExit esta ON, archiva las sesiones con clips validos en TempClips_Kept
        /// y rota automaticamente borrando las carpetas mas viejas al superar 5 videos o 500 MB.
        /// Asi TempClips queda limpia para el FileSystemWatcher de la siguiente partida y el disco nunca se llena.
        /// </summary>
        public static void ArchiveTempClipsAndPrune(string? sourceDir = null)
        {
            if (ModConfig.KeepClipsOnExit == null || !ModConfig.KeepClipsOnExit.Value)
                return;

            try
            {
                string staging = string.IsNullOrWhiteSpace(sourceDir) ? GetClipsStagingDir() : sourceDir!;
                string keptRoot = GetKeptClipsDir();

                if (Directory.Exists(staging))
                {
                    string[] subDirs = Directory.GetDirectories(staging);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        string sub = subDirs[i];
                        if (!HasNonEmptyWebm(sub))
                            continue;

                        Directory.CreateDirectory(keptRoot);
                        string name = Path.GetFileName(sub);
                        string shortId = name.Length > 8 ? name.Substring(0, 8) : name;
                        string stamp = Directory.GetLastWriteTime(sub).ToString("yyyy-MM-dd_HH-mm-ss");
                        string dest = Path.Combine(keptRoot, $"{stamp}_{shortId}");
                        int suffix = 1;
                        while (Directory.Exists(dest))
                            dest = Path.Combine(keptRoot, $"{stamp}_{shortId}_{suffix++}");

                        try
                        {
                            Directory.Move(sub, dest);
                        }
                        catch
                        {
                            // Si un archivo estaba en uso o cruza de volumen, copiar en lugar de fallar
                            CopyDirectorySafe(sub, dest);
                        }
                    }
                }

                PruneKeptClips(keptRoot);
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ArchiveTempClipsAndPrune: {ex.Message}");
            }
        }

        private static bool HasNonEmptyWebm(string dir)
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*.webm", SearchOption.AllDirectories))
                {
                    if (new FileInfo(file).Length > 64)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void CopyDirectorySafe(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string dirPath in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(dirPath.Replace(src, dst));
            foreach (string filePath in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                try { File.Copy(filePath, filePath.Replace(src, dst), true); }
                catch { }
            }
        }

        private static long ComputeDirectoryBytes(string dir)
        {
            long total = 0;
            try
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(file).Length; }
                    catch { }
                }
            }
            catch { }
            return total;
        }

        private static void PruneKeptClips(string keptRoot)
        {
            if (!Directory.Exists(keptRoot))
                return;

            string[] dirs = Directory.GetDirectories(keptRoot);
            if (dirs.Length == 0)
                return;

            Array.Sort(dirs, (a, b) =>
                Directory.GetLastWriteTimeUtc(b).CompareTo(Directory.GetLastWriteTimeUtc(a)));

            int kept = 0;
            long totalBytes = 0;
            int pruned = 0;

            for (int i = 0; i < dirs.Length; i++)
            {
                long size = ComputeDirectoryBytes(dirs[i]);
                bool withinCount = kept < MaxKeptClipFolders;
                bool withinSize = kept == 0 || (totalBytes + size) <= MaxKeptClipsBytes;

                if (withinCount && withinSize)
                {
                    kept++;
                    totalBytes += size;
                }
                else
                {
                    try
                    {
                        Directory.Delete(dirs[i], true);
                        pruned++;
                    }
                    catch { }
                }
            }

            if (pruned > 0)
                NativeOptionsAudioVideoPlugin.Log.LogInfo(
                    $"TempClips_Kept: borradas {pruned} carpeta(s) vieja(s) (limite: {MaxKeptClipFolders} videos / 500 MB).");
        }

        private static string NormalizePath(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch { return p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        }
    }

    // --- 1. FPS de grabacion sincronizado (VideoRecorder + LibVEEncoder) ---

    [HarmonyPatch(typeof(VideoRecorder), "Start")]
    internal static class VideoRecorderFpsPatch
    {
        private static readonly FieldInfo? FrameTimeField = AccessTools.Field(typeof(VideoRecorder), "frameTime");

        private static void Postfix(VideoRecorder __instance)
        {
            if (__instance == null) return;
            byte fps = CameraManager.GetConfiguredFps();
            FrameTimeField?.SetValue(__instance, 1f / fps);
        }
    }

    [HarmonyPatch(typeof(LibVEEncoder), MethodType.Constructor, new[] { typeof(RecordingSession), typeof(byte), typeof(bool) })]
    internal static class LibVeEncoderFpsPatch
    {
        private static void Prefix(ref byte framerate)
        {
            framerate = CameraManager.GetConfiguredFps();
        }
    }

    /// <summary>
    /// Corrige los planos U y V hardcodeados a 210x210 en YuvTextureTriplet..ctor para cualquier resolucion.
    /// </summary>
    [HarmonyPatch(typeof(YuvTextureTriplet), MethodType.Constructor, new[] { typeof(int), typeof(int) })]
    internal static class YuvTextureTripletChromaFixPatch
    {
        private static void Postfix(YuvTextureTriplet __instance, int textureWidth, int textureHeight)
        {
            CameraManager.EnsureChromaSize(__instance, textureWidth, textureHeight);
        }
    }

    /// <summary>
    /// Critico: LibVEInitializer.GetNewVeConfig le pasa FPS, resolucion y calidad al muxer nativo WebM.
    /// </summary>
    [HarmonyPatch(typeof(LibVEInitializer), nameof(LibVEInitializer.GetNewVeConfig))]
    internal static class LibVeConfigFpsPatch
    {
        private static void Postfix(ref ve_config __result)
        {
            CameraManager.ApplyVeConfig(ref __result);
        }
    }

    // --- 2. Ruta fija para clips temporales (fuera de %TEMP%\Rec) ---

    [HarmonyPatch(typeof(RecordingsHandler), nameof(RecordingsHandler.GetDirectory))]
    internal static class RecordingsHandlerDirectoryPatch
    {
        private static bool Prefix(ref string __result)
        {
            if (ModConfig.UseCustomClipsFolder == null || !ModConfig.UseCustomClipsFolder.Value)
                return true;

            __result = CameraManager.GetClipsStagingDir();
            return false;
        }
    }

    [HarmonyPatch(typeof(RecordingsHandler), "DeleteDirectory")]
    internal static class RecordingsHandlerKeepClipsPatch
    {
        private static bool Prefix(DirectoryInfo directory)
        {
            if (directory == null) return false;
            CameraManager.CleanupTempFolderAsync(directory.FullName);
            return false;
        }
    }

    [HarmonyPatch(typeof(MainMenuHandler), "DeleteTempFolder")]
    internal static class MainMenuDeleteTempFolderArchivePatch
    {
        private static bool Prefix()
        {
            // Reemplazar el DirectoryInfo.Delete(true) sincrono y fragil del juego base:
            // limpia (y archiva si KeepClipsOnExit=ON) en segundo plano sin congelar la carga
            // ni tirar el cartel "FAILED TO DELETE TEMP FOLDER" cuando Windows/NVIDIA bloquea un output.webm.
            CameraManager.CleanupTempFolderAsync();
            return false;
        }
    }

    [HarmonyPatch(typeof(RecordingsHandler), "OnCreated")]
    internal static class RecordingsHandlerOnCreatedArchivePatch
    {
        private static void Prefix()
        {
            if (ModConfig.KeepClipsOnExit != null && ModConfig.KeepClipsOnExit.Value)
                CameraManager.ArchiveTempClipsAndPrune();
        }
    }

    // --- 3. Guardar videos finales en carpeta elegida SIN duplicar en el Escritorio ---

    [HarmonyPatch(typeof(CameraRecording), nameof(CameraRecording.SaveToDesktop))]
    internal static class CameraRecordingSavePatch
    {
        private static bool Prefix(CameraRecording __instance, out string videoFileName, ref bool __result)
        {
            videoFileName = string.Empty;
            if (ModConfig.UseCustomVideoSaveFolder == null || !ModConfig.UseCustomVideoSaveFolder.Value)
                return true;

            if (__instance == null)
            {
                __result = false;
                return false;
            }

            try
            {
                if (!RecordingsHandler.TryGetRecordingPath(__instance.videoHandle, out string source) ||
                    string.IsNullOrEmpty(source) || !File.Exists(source))
                {
                    NativeOptionsAudioVideoPlugin.Log.LogWarning($"SaveToDesktop: archivo origen no encontrado ('{source}').");
                    __result = false;
                    return false;
                }

                string targetDir = CameraManager.GetFinalVideoSaveDir();
                string baseName = ModConfig.TimestampVideoNames.Value
                    ? $"CW_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}"
                    : $"content_warning_{__instance.videoHandle.id.ToShortString()}";

                string targetPath = Path.Combine(targetDir, baseName + ".webm");
                int suffix = 1;
                while (ModConfig.TimestampVideoNames.Value && File.Exists(targetPath))
                {
                    targetPath = Path.Combine(targetDir, $"{baseName}_{suffix++}.webm");
                }

                // Copia directa al destino elegido (con overwrite seguro, sin escribir nada en Escritorio).
                File.Copy(source, targetPath, overwrite: true);
                videoFileName = Path.GetFileName(targetPath);
                CameraManager.RecordSavedVideoBanner(targetDir, videoFileName);
                __result = true;

                NativeOptionsAudioVideoPlugin.Log.LogInfo($"Video guardado en: {targetPath}");
                return false;
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogError($"Error guardando video en carpeta personalizada: {ex}");
                __result = false;
                return false;
            }
        }
    }

    /// <summary>
    /// Reemplaza el texto del modal "Saved to Desktop" por el nombre real de la carpeta configurada,
    /// conservando el logro de Steam y los botones nativos del juego.
    /// </summary>
    [HarmonyPatch(typeof(Modal), nameof(Modal.Show), new[] { typeof(string), typeof(string), typeof(ModalOption[]), typeof(Action) })]
    internal static class SaveVideoModalTextPatch
    {
        private static void Prefix(ref string __1)
        {
            if (CameraManager.ConsumeSavedVideoBanner(out string folderName, out string fileName))
            {
                __1 = $"Video saved in '{folderName}':\n{fileName}";
            }
        }
    }

    // --- 4. VideoCamera: opciones de mic/beep + blindaje anti-crash en StopRecording y OnDestroy ---

    [HarmonyPatch(typeof(VideoCamera), nameof(VideoCamera.StartRecording), new[] { typeof(Clip) })]
    internal static class VideoCameraRecordingPatch
    {
        private static readonly FieldInfo? BleepField = AccessTools.Field(typeof(VideoCamera), "bleepInterval");
        private static readonly FieldInfo? FrameTimeField = AccessTools.Field(typeof(VideoRecorder), "frameTime");

        private static void Prefix(VideoCamera __instance)
        {
            if (__instance != null)
                CameraManager.ApplyCameraResolution(__instance);
        }

        private static void Postfix(VideoCamera __instance, Clip clip)
        {
            if (__instance == null) return;
            try
            {
                BleepField?.SetValue(__instance, ModConfig.CameraBleepInterval.Value);

                VideoRecorder? rec = clip?.GetRecorder();
                if (rec != null)
                {
                    rec.m_recordMicrophone = ModConfig.CameraRecordMic.Value;
                    FrameTimeField?.SetValue(rec, 1f / CameraManager.GetConfiguredFps());
                }
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"VideoCamera.StartRecording postfix: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(VideoCamera), nameof(VideoCamera.StopRecording))]
    internal static class VideoCameraStopCleanupPatch
    {
        private static readonly FieldInfo? ClipField = AccessTools.Field(typeof(VideoCamera), "m_clip");
        private static readonly FieldInfo? ContentBufField = AccessTools.Field(typeof(VideoCamera), "contentBuffer");
        private static readonly FieldInfo? CamField = AccessTools.Field(typeof(VideoCamera), "m_camera");

        private static bool Prefix(VideoCamera __instance)
        {
            if (ModConfig.SafeRecorderCleanup == null || !ModConfig.SafeRecorderCleanup.Value || __instance == null)
                return true;

            try
            {
                Clip? clip = ClipField?.GetValue(__instance) as Clip;
                VideoRecorder? rec = clip?.GetRecorder();
                object? contentBuf = ContentBufField?.GetValue(__instance);
                Camera? cam = CamField?.GetValue(__instance) as Camera;
                RecorderAudioListener? listener = Singleton<RecorderAudioListener>.Instance;

                // Si todo es valido, dejamos correr el metodo original normalmente.
                if (clip != null && rec != null && contentBuf != null && cam != null && listener != null)
                    return true;

                // Camino seguro anti-crash: evita NullReferenceException si algo se destruyo antes de tiempo.
                NativeOptionsAudioVideoPlugin.Log.LogWarning("VideoCamera.StopRecording: se detecto referencia nula, aplicando limpieza segura anti-crash.");
                ContentBufField?.SetValue(__instance, null);

                if (cam != null && !__instance.isHeldByMe)
                    cam.gameObject.SetActive(false);

                if (rec != null)
                {
                    rec.m_record = false;
                    if (listener != null)
                        listener.RemoveRecorder(rec);
                }
                return false;
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"VideoCamera.StopRecording safe prefix: {ex.Message}");
                return true;
            }
        }

        private static Exception? Finalizer(Exception? __exception, VideoCamera __instance)
        {
            if (__exception == null || ModConfig.SafeRecorderCleanup == null || !ModConfig.SafeRecorderCleanup.Value)
                return __exception;

            NativeOptionsAudioVideoPlugin.Log.LogWarning($"VideoCamera.StopRecording atrapo excepcion para evitar crash: {__exception.Message}");
            try
            {
                Clip? clip = ClipField?.GetValue(__instance) as Clip;
                VideoRecorder? rec = clip?.GetRecorder();
                if (rec != null)
                {
                    rec.m_record = false;
                    Singleton<RecorderAudioListener>.Instance?.RemoveRecorder(rec);
                }
            }
            catch { /* defensivo */ }
            return null;
        }
    }

    [HarmonyPatch(typeof(VideoCamera), "OnDestroy")]
    internal static class VideoCameraOnDestroyPatch
    {
        private static readonly FieldInfo? ClipField = AccessTools.Field(typeof(VideoCamera), "m_clip");

        private static void Prefix(VideoCamera __instance)
        {
            if (ModConfig.SafeRecorderCleanup == null || !ModConfig.SafeRecorderCleanup.Value || __instance == null)
                return;

            try
            {
                Clip? clip = ClipField?.GetValue(__instance) as Clip;
                VideoRecorder? rec = clip?.GetRecorder();
                if (rec != null)
                {
                    rec.m_record = false;
                    if (Singleton<RecorderAudioListener>.Instance != null)
                        Singleton<RecorderAudioListener>.Instance.RemoveRecorder(rec);
                }
            }
            catch { /* defensivo */ }
        }
    }

    /// <summary>
    /// Fix bug vanilla de la TV en negro infinita:
    /// Si un clip quedo con 0 bytes ("CLIP HAS NO FRAMES!", por ej. cuando Snatcho te hace soltar
    /// la camara justo al empezar a grabar) o no llego a un cliente, UploadCompleteUI.PlayVideosAsync
    /// queda bloqueado para siempre esperando m_videoPlayer.isPrepared (pantalla negra) o tira Modal.ShowError.
    /// Filtrar clips vacios/faltantes/sin cabecera WebM valida antes de reproducir permite ver el video entero.
    /// </summary>
    [HarmonyPatch(typeof(UploadCompleteUI), nameof(UploadCompleteUI.PlayVideos))]
    internal static class TvSkipCorruptOrEmptyClipsPatch
    {
        private static readonly AccessTools.FieldRef<CameraRecording, System.Collections.Generic.List<Clip>?> ClipsRef =
            AccessTools.FieldRefAccess<CameraRecording, System.Collections.Generic.List<Clip>?>("m_clips");

        private static bool IsValidWebmFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    return false;

                var info = new FileInfo(path);
                if (info.Length < 64)
                    return false;

                byte[] header = new byte[4];
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Read(header, 0, 4) < 4)
                        return false;
                }

                // Cabecera EBML estandar de archivos .webm / Matroska: 1A 45 DF A3
                return header[0] == 0x1A && header[1] == 0x45 && header[2] == 0xDF && header[3] == 0xA3;
            }
            catch
            {
                return false;
            }
        }

        private static void Prefix(CameraRecording playableVideo)
        {
            if (playableVideo == null)
                return;

            try
            {
                System.Collections.Generic.List<Clip>? clips = ClipsRef(playableVideo);
                if (clips == null || clips.Count == 0)
                    return;

                int removed = 0;
                for (int i = clips.Count - 1; i >= 0; i--)
                {
                    Clip? clip = clips[i];
                    string path = clip != null ? Path.Combine(clip.GetClipDirectory(), "output.webm") : string.Empty;
                    if (!IsValidWebmFile(path))
                    {
                        clips.RemoveAt(i);
                        removed++;
                    }
                }

                if (removed > 0)
                    NativeOptionsAudioVideoPlugin.Log.LogInfo(
                        $"TV playback: skipped {removed} empty/missing/corrupt clip(s) to prevent black screen freeze.");
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"TvSkipCorruptOrEmptyClipsPatch: {ex.Message}");
            }
        }
    }
}
