using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace CW_NativeOptionsAudioVideo
{
    [ContentWarningPlugin(PluginGuid, PluginVersion, true)]
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class NativeOptionsAudioVideoPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.custom.cwnativeoptionsaudiovideo";
        public const string PluginName = "CW Audio, Video and QoL";
        public const string PluginVersion = "1.3.0";

        internal static NativeOptionsAudioVideoPlugin Instance { get; private set; } = null!;
        internal static ManualLogSource Log { get; private set; } = null!;

        internal readonly List<AudioClip> RadioClips = new List<AudioClip>();
        internal readonly List<AudioClip> SoundboardClips = new List<AudioClip>();
        internal readonly Dictionary<string, AudioClip> SfxByName = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        /// <summary>AudioLoop y SFX_Instance creados por el mod (para limpiarlos al recargar).</summary>
        internal readonly List<AudioLoop> InjectedLoops = new List<AudioLoop>();
        internal readonly List<SFX_Instance> CreatedSoundboardSfx = new List<SFX_Instance>();

        private Harmony? _harmony;
        private bool _reloading;
        private bool _dimmedByAltTab;
        private float _preFocusListenerVolume = 1f;

        internal string BaseAudioDir => Path.Combine(Path.GetDirectoryName(Info.Location) ?? Paths.PluginPath, "CustomAudio");
        internal string RadioDir => Path.Combine(BaseAudioDir, "Radio");
        internal string SoundboardDir => Path.Combine(BaseAudioDir, "Soundboard");
        internal string SfxDir => Path.Combine(BaseAudioDir, "SFX");

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            ModConfig.Init(Config);
            // El guardado del .cfg se agrupa en Deferred (evita escribir disco al arrastrar sliders).
            Config.SaveOnConfigSet = false;

            CameraManager.ApplyCameraFps();
            if (ModConfig.UseCustomVideoSaveFolder.Value)
                CameraManager.GetFinalVideoSaveDir();

            Directory.CreateDirectory(RadioDir);
            Directory.CreateDirectory(SoundboardDir);
            Directory.CreateDirectory(SfxDir);
            WriteAudioReadme();
            StartCoroutine(LoadAllRoutine());

            SceneManager.sceneLoaded += OnSceneLoaded;

            _harmony = new Harmony(PluginGuid);
            ApplyHarmonyPatchesSafely();
            Log.LogInfo($"{PluginName} v{PluginVersion} inicializado.");

            HudOverlay.RefreshVisibility();
        }

        /// <summary>
        /// Parchea cada clase [HarmonyPatch] de forma aislada para que si un parche falla
        /// en una futura actualizacion del juego, el resto del mod y el menu sigan funcionando.
        /// </summary>
        private void ApplyHarmonyPatchesSafely()
        {
            if (_harmony == null) return;
            int ok = 0;
            int failed = 0;

            foreach (Type type in typeof(NativeOptionsAudioVideoPlugin).Assembly.GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0)
                    continue;
                try
                {
                    _harmony.CreateClassProcessor(type).Patch();
                    ok++;
                }
                catch (Exception ex)
                {
                    failed++;
                    Log.LogError($"Parche Harmony '{type.Name}' fallo: {ex.Message}");
                }
            }

            Log.LogInfo($"Parches Harmony aplicados: {ok}" + (failed > 0 ? $" ({failed} fallaron)" : ""));
        }

        private void Update()
        {
            Deferred.Tick();
            MicMuteController.Tick();
            ThirdPersonCamera.Tick();
            LobbyDroneRescue.Tick();
            ShoulderFlashlight.Tick();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (ModConfig.AltTabVolume == null) return;
            float altVol = Mathf.Clamp01(ModConfig.AltTabVolume.Value);

            if (!hasFocus && altVol < 0.999f)
            {
                if (!_dimmedByAltTab)
                    _preFocusListenerVolume = AudioListener.volume;
                AudioListener.volume = _preFocusListenerVolume * altVol;
                _dimmedByAltTab = true;
            }
            else if (hasFocus && _dimmedByAltTab)
            {
                AudioListener.volume = _preFocusListenerVolume;
                _dimmedByAltTab = false;
            }
        }

        private void OnApplicationQuit()
        {
            try
            {
                if (ShoulderFlashlight.HasMounted && Photon.Pun.PhotonNetwork.InRoom && !Photon.Pun.PhotonNetwork.IsMasterClient)
                {
                    Player? local = Player.localPlayer;
                    if (local != null && local.IsLocal)
                    {
                        ShoulderFlashlight.TryDropMounted(local, showHint: false);
                        Photon.Pun.PhotonNetwork.SendAllOutgoingCommands();
                    }
                }
            }
            catch { }

            Deferred.Flush();
            GpuMonitor.Shutdown();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            GpuMonitor.Shutdown();
            ShoulderFlashlight.ClearRemoteVisuals();
            ShoulderFlashlight.ClearAll();
            _harmony?.UnpatchSelf();
            ClearAudio();
        }

        internal void SaveConfigNow()
        {
            try { Config.Save(); }
            catch (Exception ex) { Log.LogWarning($"No se pudo guardar el .cfg: {ex.Message}"); }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            LobbyHelper.OnSceneLoaded(scene);
            GraphicsManager.OnSceneLoaded();
            CameraManager.ApplyCameraResolution();
            LobbyDroneRescue.OnSceneLoaded();
            ModCompat.EnsureScanned();
            ModLocale.InvalidateCache();
            ShoulderFlashlight.OnSceneLoaded(scene.name);
            ThirdPersonCamera.OnSceneLoaded();
            EquippedItemFloorGuard.OnSceneLoaded();
            VideoExtractionProgress.OnSceneLoaded();
            TrueScoreUiViewsPatch.ResetCache();
            HudFovScalePatch.OnSceneLoaded();
            MouseWheelHotbarPatch.OnSceneLoaded();
            TvAudioDucking.Clear();
            TooltipManager.OnSceneLoaded();
            MasterAudioLimiter.RefreshEnabled();
            if (scene.name.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0)
                RecoverCameraLastDayPatch.Reset();
            HudOverlay.RefreshVisibility();
        }

        /// <summary>Restaura todos los ConfigEntry del mod a sus valores por defecto y reaplica todo.</summary>
        public void ResetAllSettingsToDefaults()
        {
            try
            {
                foreach (var kv in Config)
                {
                    ConfigEntryBase entry = kv.Value;
                    if (entry != null)
                        entry.BoxedValue = entry.DefaultValue;
                }

                MicMuteController.SetMuted(false);
                ThirdPersonCamera.SetActive(false);
                SaveConfigNow();
                GraphicsManager.Apply();
                CameraManager.ApplyCameraResolution();
                VolumeCurveHelper.ReapplyNativeVolumes();
                RadioInjector.ApplyRadioVolumeToScene();
                TvAudioDucking.ApplyTvVolume();
                MasterAudioLimiter.RefreshEnabled();
                HudOverlay.RefreshVisibility();

                SettingsMenu? menu = SettingsMenu.Instance;
                if (menu != null && menu.isActiveAndEnabled && menu.gameObject.activeInHierarchy)
                    menu.SelectCategory(ModCategories.QoL);

                Log.LogInfo("Todos los ajustes del mod fueron restaurados a sus valores por defecto.");
            }
            catch (Exception ex)
            {
                Log.LogWarning($"ResetAllSettingsToDefaults: {ex.Message}");
            }
        }

        // ------------------------- Audio personalizado -------------------------

        private IEnumerator LoadAllRoutine()
        {
            yield return LoadFolderClips(RadioDir, clip => RadioClips.Add(clip));
            yield return LoadFolderClips(SoundboardDir, clip => SoundboardClips.Add(clip));
            yield return LoadFolderClips(SfxDir, clip => SfxByName[clip.name] = clip);
        }

        /// <summary>Libera los clips anteriores y vuelve a leer Radio, Soundboard y SFX.</summary>
        public void ReloadAllCustomAudio()
        {
            if (!_reloading)
                StartCoroutine(ReloadRoutine());
        }

        private IEnumerator ReloadRoutine()
        {
            _reloading = true;
            ClearAudio();
            SfxOverrideHelper.ClearLoggedNames();
            yield return LoadAllRoutine();

            ArtifactRadio[] radios = FindObjectsByType<ArtifactRadio>(FindObjectsSortMode.None);
            for (int i = 0; i < radios.Length; i++)
                RadioInjector.ReloadOnRadio(radios[i]);

            SoundPlayerItem[] boards = FindObjectsByType<SoundPlayerItem>(FindObjectsSortMode.None);
            for (int i = 0; i < boards.Length; i++)
                SoundboardInjector.Apply(boards[i]);

            Log.LogInfo($"Audio recargado: {RadioClips.Count} radio, {SoundboardClips.Count} soundboard, {SfxByName.Count} SFX.");
            _reloading = false;
        }

        private void ClearAudio()
        {
            for (int i = 0; i < InjectedLoops.Count; i++)
                if (InjectedLoops[i] != null) Destroy(InjectedLoops[i]);
            InjectedLoops.Clear();

            for (int i = 0; i < CreatedSoundboardSfx.Count; i++)
                if (CreatedSoundboardSfx[i] != null) Destroy(CreatedSoundboardSfx[i]);
            CreatedSoundboardSfx.Clear();

            for (int i = 0; i < RadioClips.Count; i++)
                if (RadioClips[i] != null) Destroy(RadioClips[i]);
            RadioClips.Clear();

            for (int i = 0; i < SoundboardClips.Count; i++)
                if (SoundboardClips[i] != null) Destroy(SoundboardClips[i]);
            SoundboardClips.Clear();

            foreach (var kv in SfxByName)
                if (kv.Value != null) Destroy(kv.Value);
            SfxByName.Clear();
        }

        internal static void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                string fullPath = Path.GetFullPath(path);
                Application.OpenURL(new Uri(fullPath).AbsoluteUri);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"No se pudo abrir '{path}': {ex.Message}");
            }
        }

        private IEnumerator LoadFolderClips(string folder, Action<AudioClip> onLoaded)
        {
            string[] files = Directory.GetFiles(folder, "*.*", SearchOption.TopDirectoryOnly);
            // Orden alfabetico deterministico para sincronizar Radio y Soundboard en multijugador.
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                AudioType type = GetAudioType(Path.GetExtension(files[i]));
                if (type == AudioType.UNKNOWN)
                    continue;

                string uri = new Uri(files[i]).AbsoluteUri;
                using (UnityWebRequest req = UnityWebRequestMultimedia.GetAudioClip(uri, type))
                {
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Log.LogWarning($"Error cargando '{Path.GetFileName(files[i])}': {req.error}");
                        continue;
                    }

                    AudioClip clip = DownloadHandlerAudioClip.GetContent(req);
                    if (clip != null)
                    {
                        clip.name = Path.GetFileNameWithoutExtension(files[i]);
                        clip.hideFlags = HideFlags.DontSave;
                        onLoaded(clip);
                        Log.LogInfo($"Clip cargado: {clip.name}");
                    }
                }
            }
        }

        private static AudioType GetAudioType(string ext)
        {
            switch (ext.ToLowerInvariant())
            {
                case ".wav": return AudioType.WAV;
                case ".ogg": return AudioType.OGGVORBIS;
                case ".mp3": return AudioType.MPEG;
                default: return AudioType.UNKNOWN;
            }
        }

        private void WriteAudioReadme()
        {
            try
            {
                string path = Path.Combine(BaseAudioDir, "LEEME.txt");
                File.WriteAllText(path,
                    "CW Audio, Video and QoL - Audios personalizados\r\n" +
                    "================================================\r\n\r\n" +
                    "Radio\\      -> canciones extra para la radio (ArtifactRadio). Formatos: .wav .ogg .mp3\r\n" +
                    "               Se cargan en orden alfabetico para sincronizar en multijugador.\r\n\r\n" +
                    "Soundboard\\ -> sonidos para la cajita de la tienda (SoundPlayerItem, 24 sonidos).\r\n" +
                    "               - Si el archivo empieza con 01_..24_ (ej: '01_Bruh.mp3'), REEMPLAZA ese slot\r\n" +
                    "                 y muestra 'Bruh' en la pantallita del objeto.\r\n" +
                    "               - Si NO empieza con numero (ej: 'VineBoom.mp3'), AGREGA un sonido nuevo (25, 26...).\r\n\r\n" +
                    "SFX\\        -> reemplaza cualquier sonido del juego (SFX_Instance, PlayOneShot y Play).\r\n" +
                    "               El nombre del archivo (sin extension) puede coincidir con:\r\n" +
                    "                 - el nombre del AudioClip individual, o\r\n" +
                    "                 - el nombre del SFX_Instance completo (reemplaza todas sus variaciones).\r\n" +
                    "               Tip: activa 'Custom SFX: Log Sound Names' en Settings > Audio para ver los nombres en el log.\r\n\r\n" +
                    "Desde Settings > Audio podes abrir estas carpetas y pulsar Reload Files sin reiniciar.\r\n");
            }
            catch { /* no critico */ }
        }
    }
}
