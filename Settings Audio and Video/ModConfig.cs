using BepInEx.Configuration;
using UnityEngine;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Fuente unica de verdad de todos los ajustes. Cada entrada se refleja en el .cfg de BepInEx
    /// (compatible con ConfigurationManager) y en el menu nativo (ver NativeSettings.cs).
    /// </summary>
    internal static class ModConfig
    {
        // ---- Audio ----
        public static ConfigEntry<bool> CustomRadio = null!;
        public static ConfigEntry<bool> CustomSfx = null!;
        public static ConfigEntry<bool> CustomSoundboard = null!;
        public static ConfigEntry<bool> LogSfxNames = null!;
        public static ConfigEntry<bool> SmoothVolumeCurves = null!;
        public static ConfigEntry<float> VolumeFloor = null!;
        public static ConfigEntry<float> MicGain = null!;
        public static ConfigEntry<bool> MicSoftLimiter = null!;
        public static ConfigEntry<float> MicNoiseGate = null!;
        public static ConfigEntry<bool> MasterLimiter = null!;
        public static ConfigEntry<float> MasterLimiterCeiling = null!;
        public static ConfigEntry<bool> ShowMicMeter = null!;
        public static ConfigEntry<bool> ShowLoudSoundAlert = null!;
        public static ConfigEntry<float> RecordingMicGain = null!;
        public static ConfigEntry<float> RecordingGameAudioGain = null!;
        public static ConfigEntry<float> RadioVolume = null!;
        public static ConfigEntry<float> TvVolume = null!;
        public static ConfigEntry<bool> MuteAmbientOnTv = null!;
        public static ConfigEntry<bool> QuickMicMuteEnabled = null!;
        public static ConfigEntry<KeyCode> MicMuteKey = null!;
        public static ConfigEntry<float> AltTabVolume = null!;

        // ---- Camara ----
        public static ConfigEntry<int> CameraFps = null!;
        public static ConfigEntry<int> CameraResolution = null!;
        public static ConfigEntry<int> CameraQuality = null!;
        public static ConfigEntry<bool> CameraRecordMic = null!;
        public static ConfigEntry<float> CameraBleepInterval = null!;
        public static ConfigEntry<bool> SafeRecorderCleanup = null!;
        public static ConfigEntry<bool> UseCustomClipsFolder = null!;
        public static ConfigEntry<string> ClipsFolder = null!;
        public static ConfigEntry<bool> KeepClipsOnExit = null!;
        public static ConfigEntry<bool> ShowVideoExtractionProgress = null!;
        public static ConfigEntry<bool> UseCustomVideoSaveFolder = null!;
        public static ConfigEntry<string> VideoSaveFolder = null!;
        public static ConfigEntry<bool> TimestampVideoNames = null!;

        // ---- Graficos & UI ----
        public static ConfigEntry<bool> EnableVideoTweaks = null!;
        public static ConfigEntry<bool> SwitchToggles = null!;
        public static ConfigEntry<bool> ShowTooltips = null!;
        public static ConfigEntry<int> GraphicsPreset = null!;
        public static ConfigEntry<float> RenderScale = null!;
        public static ConfigEntry<bool> UseFsr1 = null!;
        public static ConfigEntry<float> FsrSharpness = null!;
        public static ConfigEntry<bool> DisableShadows = null!;
        public static ConfigEntry<float> ShadowDistanceScale = null!;
        public static ConfigEntry<int> MaxAdditionalLights = null!;
        public static ConfigEntry<int> MsaaMode = null!;
        public static ConfigEntry<int> MipmapLimit = null!;
        public static ConfigEntry<bool> VSync = null!;
        public static ConfigEntry<bool> DisableFog = null!;
        public static ConfigEntry<float> CustomFov = null!;
        public static ConfigEntry<bool> ShowFpsHud = null!;

        // ---- QoL (Lobby, Gameplay y Score) ----
        public static ConfigEntry<bool> LobbyInfiniteStamina = null!;
        public static ConfigEntry<float> LobbyMoveSpeed = null!;
        public static ConfigEntry<float> LobbyJumpMultiplier = null!;
        public static ConfigEntry<bool> LobbyDroneRescue = null!;
        public static ConfigEntry<bool> AnyDirectionSprint = null!;
        public static ConfigEntry<bool> MouseWheelHotbar = null!;
        public static ConfigEntry<bool> ShoulderFlashlightEnabled = null!;
        public static ConfigEntry<KeyCode> ShoulderFlashlightKey = null!;
        public static ConfigEntry<bool> ShowShoulderBatteryHud = null!;
        public static ConfigEntry<bool> ThirdPersonEnabled = null!;
        public static ConfigEntry<KeyCode> ThirdPersonKey = null!;
        public static ConfigEntry<float> ThirdPersonDistance = null!;
        public static ConfigEntry<bool> RecoverCameraLastDay = null!;
        public static ConfigEntry<bool> RecoverCameraCountsScore = null!;
        public static ConfigEntry<bool> RecoverCameraGivesMoney = null!;
        public static ConfigEntry<bool> ShowRealScore = null!;
        public static ConfigEntry<bool> PracticeModeNoScore = null!;

        public static void Init(ConfigFile cfg)
        {
            const string audio = "Audio";
            SmoothVolumeCurves = cfg.Bind(audio, "SmoothVolumeCurves", true,
                "Reemplaza la curva logaritmica brusca de Master, SFX y Voice por una curva perceptual suave.");
            VolumeFloor = cfg.Bind(audio, "VolumeFloor", 0.005f,
                new ConfigDescription("Valor minimo antes de silenciar (-80 dB).", new AcceptableValueRange<float>(0.0005f, 0.03f)));
            MicGain = cfg.Bind(audio, "MicGain", 1.0f,
                new ConfigDescription("Multiplicador de ganancia de tu microfono en vivo (Photon Voice).", new AcceptableValueRange<float>(0f, 5f)));
            MicSoftLimiter = cfg.Bind(audio, "MicSoftLimiter", true,
                "Limitador suave (tanh) para evitar clipping al subir la ganancia del microfono (en vivo y grabaciones).");
            MicNoiseGate = cfg.Bind(audio, "MicNoiseGate", 0.0f,
                new ConfigDescription("Umbral de puerta de ruido (0 = desactivado). Corta ruido de fondo cuando no hablas.", new AcceptableValueRange<float>(0f, 0.15f)));
            MasterLimiter = cfg.Bind(audio, "MasterAudioLimiter", false,
                "Compresor / limitador suave anti-jumpscare: suaviza picos repentinos (gritos, explosiones) sin bajar pasos ni voces bajitas.");
            MasterLimiterCeiling = cfg.Bind(audio, "MasterLimiterCeiling", 0.65f,
                new ConfigDescription("Techo de volumen donde actua el limitador anti-jumpscare (menor = mas proteccion).", new AcceptableValueRange<float>(0.25f, 0.95f)));
            ShowMicMeter = cfg.Bind(audio, "ShowMicMeterHud", false,
                "Muestra una barra discreta de volumen de microfono en vivo (post-boost y post-gate) en la esquina inferior izquierda.");
            ShowLoudSoundAlert = cfg.Bind(audio, "ShowLoudSoundAlert", false,
                "Accesibilidad: muestra un aviso visual discreto en pantalla cuando hay un sonido muy fuerte.");
            RecordingMicGain = cfg.Bind(audio, "RecordingMicGain", 1.5f,
                new ConfigDescription("Multiplicador de tu microfono en los videos de la camara (vanilla = 1.5, max 10).", new AcceptableValueRange<float>(0f, 10f)));
            RecordingGameAudioGain = cfg.Bind(audio, "RecordingGameAudioGain", 1.0f,
                new ConfigDescription("Volumen del sonido del juego y amigos dentro de los videos grabados (vanilla = 1.0).", new AcceptableValueRange<float>(0f, 3f)));
            RadioVolume = cfg.Bind(audio, "RadioVolume", 1.0f,
                new ConfigDescription("Multiplicador de volumen de la radio (ArtifactRadio).", new AcceptableValueRange<float>(0f, 2f)));
            TvVolume = cfg.Bind(audio, "TvVolume", 1.0f,
                new ConfigDescription("Multiplicador de volumen de los videos reproducidos en la TV de la casa (0 = silencio, 1 = normal).", new AcceptableValueRange<float>(0f, 2f)));
            MuteAmbientOnTv = cfg.Bind(audio, "MuteAmbientOnTv", true,
                "Silencia automaticamente la radio y el audio ambiente del lobby mientras se reproduce un video en la TV.");
            QuickMicMuteEnabled = cfg.Bind(audio, "QuickMicMuteEnabled", true,
                "Activa la tecla rapida para mutear/desmutear tu microfono (en vivo y grabaciones) con indicador en pantalla.");
            MicMuteKey = cfg.Bind(audio, "MicMuteKey", KeyCode.M,
                "Tecla para mutear/desmutear rapidamente el microfono (por defecto M).");
            AltTabVolume = cfg.Bind(audio, "AltTabVolume", 1.0f,
                new ConfigDescription("Volumen del juego cuando esta minimizado / sin foco (1 = sin cambios, 0 = silencio).", new AcceptableValueRange<float>(0f, 1f)));
            CustomRadio = cfg.Bind(audio, "CustomRadioAudio", true,
                "Inyecta los audios de CustomAudio/Radio en ArtifactRadio.");
            CustomSoundboard = cfg.Bind(audio, "CustomSoundboardAudio", true,
                "Reemplaza o agrega sonidos en la Soundboard de la tienda (SoundPlayerItem) desde CustomAudio/Soundboard.");
            CustomSfx = cfg.Bind(audio, "CustomSfxOverride", false,
                "Reemplaza SFX por nombre de archivo (CustomAudio/SFX).");
            LogSfxNames = cfg.Bind(audio, "LogSfxNames", false,
                "Imprime en el log de BepInEx el nombre de cada SFX/AudioClip reproducido.");

            const string cam = "Camera";
            CameraFps = cfg.Bind(cam, "RecordingFps", 24,
                new ConfigDescription("FPS de grabacion de la camara (vanilla = 24). Sincroniza captura y encoder WebM.", new AcceptableValueRange<int>(15, 60)));
            CameraResolution = cfg.Bind(cam, "RecordingResolution", 0,
                new ConfigDescription("Resolucion cuadrada de grabacion: 0=420p (Vanilla), 1=512p, 2=640p, 3=720p (HD), 4=960p (Ultra).", new AcceptableValueRange<int>(0, 4)));
            CameraQuality = cfg.Bind(cam, "RecordingQuality", 0,
                new ConfigDescription("Calidad / bitrate del encoder WebM: 0=Vanilla, 1=Balanced (800 kbps), 2=High (2000 kbps), 3=Ultra (4500 kbps).", new AcceptableValueRange<int>(0, 3)));
            CameraRecordMic = cfg.Bind(cam, "RecordMicrophone", true,
                "Grabar el microfono en los videos de la camara.");
            CameraBleepInterval = cfg.Bind(cam, "FindMeBeepInterval", 1f,
                new ConfigDescription("Intervalo (s) del sonido de busqueda de la camara.", new AcceptableValueRange<float>(0.25f, 3f)));
            SafeRecorderCleanup = cfg.Bind(cam, "SafeRecorderCleanup", true,
                "Blindaje anti-crash en VideoCamera.StopRecording y OnDestroy para evitar grabadoras colgadas.");
            UseCustomClipsFolder = cfg.Bind(cam, "UseCustomClipsFolder", true,
                "Guarda los clips de grabacion fuera de %TEMP%\\Rec en una carpeta dedicada hasta compilar el video final.");
            ClipsFolder = cfg.Bind(cam, "ClipsFolder", "",
                "Carpeta de trabajo para recortes/clips (vacio = usa Videos\\Content Warning\\TempClips). Nunca apuntar a la carpeta de videos finales.");
            KeepClipsOnExit = cfg.Bind(cam, "KeepClipsOnExit", false,
                "Apagado por defecto: borra los clips temporales al salir o empezar otra partida. Si esta ON, conserva hasta los ultimos 5 videos (max. 500 MB) en TempClips_Kept y borra automaticamente los mas viejos.");
            UseCustomVideoSaveFolder = cfg.Bind(cam, "UseCustomVideoSaveFolder", true,
                "Guarda los videos finales directo en tu carpeta elegida sin dejar duplicados en el Escritorio.");
            VideoSaveFolder = cfg.Bind(cam, "VideoSaveFolder", "",
                "Carpeta donde se guardan los videos finales (vacio = crea Videos\\Content Warning automaticamente).");
            TimestampVideoNames = cfg.Bind(cam, "TimestampVideoNames", true,
                "Nombra los videos guardados con fecha y hora (CW_yyyy-MM-dd_HH-mm-ss.webm).");
            ShowVideoExtractionProgress = cfg.Bind(cam, "ShowVideoExtractionProgress", true,
                "Muestra en la pantalla de la maquina de extraccion una barra de progreso real, clips listos, fase actual y jugadores listos.");

            const string gfx = "Graphics";
            SwitchToggles = cfg.Bind("UI", "SwitchStyleToggles", true,
                "Muestra los casilleros del menu como switches deslizantes ON/OFF.");
            ShowTooltips = cfg.Bind("UI", "ShowHelpTooltips", true,
                "Muestra un icono (?) junto a las opciones para explicar que hace cada una al pasar el mouse.");
            EnableVideoTweaks = cfg.Bind(gfx, "EnableVideoTweaks", true,
                "Interruptor general de los ajustes graficos del mod.");
            GraphicsPreset = cfg.Bind(gfx, "GraphicsPreset", 0,
                new ConfigDescription("Preset rapido: 0=Custom, 1=Original, 2=Balanced, 3=Max FPS.", new AcceptableValueRange<int>(0, 3)));
            RenderScale = cfg.Bind(gfx, "RenderScale", 0.85f,
                new ConfigDescription("Escala de renderizado URP.", new AcceptableValueRange<float>(0.5f, 1f)));
            UseFsr1 = cfg.Bind(gfx, "UseFSR1", true,
                "Usa el filtro de reescalado FSR 1 de URP.");
            FsrSharpness = cfg.Bind(gfx, "FsrSharpness", 0.92f,
                new ConfigDescription("Nitidez FSR 1.", new AcceptableValueRange<float>(0f, 2f)));
            DisableShadows = cfg.Bind(gfx, "DisableShadows", false,
                "Desactiva sombras en tiempo real.");
            ShadowDistanceScale = cfg.Bind(gfx, "ShadowDistanceScale", 1.0f,
                new ConfigDescription("Multiplicador de distancia de sombras coordinado con la calidad nativa (0.25 a 1.0).", new AcceptableValueRange<float>(0.25f, 1.0f)));
            MaxAdditionalLights = cfg.Bind(gfx, "MaxAdditionalLights", 4,
                new ConfigDescription("Maximo de luces adicionales por objeto en URP (0 a 8).", new AcceptableValueRange<int>(0, 8)));
            MsaaMode = cfg.Bind(gfx, "MsaaMode", 1,
                new ConfigDescription("Antialiasing MSAA URP: 0=Off (1x), 1=2x, 2=4x, 3=8x.", new AcceptableValueRange<int>(0, 3)));
            MipmapLimit = cfg.Bind(gfx, "TextureMipmapLimit", 0,
                new ConfigDescription("0 = maxima calidad, 3 = texturas mas chicas.", new AcceptableValueRange<int>(0, 3)));
            VSync = cfg.Bind(gfx, "VSync", false,
                "Sincronizacion vertical.");
            DisableFog = cfg.Bind(gfx, "DisableFog", false,
                "Desactiva la niebla.");
            CustomFov = cfg.Bind(gfx, "CustomFov", 70f,
                new ConfigDescription("Campo de vision (FOV). 70 = original del juego.", new AcceptableValueRange<float>(60f, 115f)));
            ShowFpsHud = cfg.Bind(gfx, "ShowFpsHud", false,
                "Muestra un contador minimalista de FPS, uso de GPU (%) y temperatura (°C) en la esquina superior izquierda.");

            const string qol = "QoL";
            LobbyInfiniteStamina = cfg.Bind(qol, "LobbyInfiniteStamina", true,
                "Estamina infinita SOLO en el lobby/casa (SurfaceScene). Nunca actua en expediciones.");
            LobbyMoveSpeed = cfg.Bind(qol, "LobbyMoveSpeed", 1.0f,
                new ConfigDescription("Multiplicador de velocidad SOLO en el lobby/casa (1.0 = normal).", new AcceptableValueRange<float>(1.0f, 2.5f)));
            LobbyJumpMultiplier = cfg.Bind(qol, "LobbyJumpMultiplier", 1.0f,
                new ConfigDescription("Multiplicador de salto SOLO en el lobby/casa (1.0 = normal).", new AcceptableValueRange<float>(1.0f, 2.5f)));
            LobbyDroneRescue = cfg.Bind(qol, "LobbyDroneRescue", true,
                "Si un objeto cae bajo tierra o fuera del mapa en el lobby (SurfaceScene), el dron de la tienda te lo devuelve.");
            AnyDirectionSprint = cfg.Bind(qol, "AnyDirectionSprint", false,
                "Apagado por defecto: permite correr hacia los costados, en diagonal o hacia atras con Shift (sin gastar estamina si te quedas quieto).");
            MouseWheelHotbar = cfg.Bind(qol, "MouseWheelHotbar", false,
                "Cambia de slot (1-3) con la rueda del mouse (se pausa automaticamente al sostener la Camara o Soundboard).");
            ShoulderFlashlightEnabled = cfg.Bind(qol, "ShoulderFlashlight", true,
                "Permite montar cualquier linterna en el pecho/hombro con F (sin ocupar inventario). Toque = montar/prender, Mantener F = soltar al piso.");
            ShoulderFlashlightKey = cfg.Bind(qol, "ShoulderFlashlightKey", KeyCode.F,
                "Tecla para montar, prender/apagar o soltar (manteniendo) la linterna del hombro.");
            ShowShoulderBatteryHud = cfg.Bind(qol, "ShowShoulderBatteryHud", true,
                "Muestra una barra discreta de bateria en pantalla cuando llevas una linterna equipada en el pecho.");
            ThirdPersonEnabled = cfg.Bind(qol, "ThirdPersonEnabled", true,
                "Habilita el cambio rapido entre camara en primera y tercera persona (con colision de paredes).");
            ThirdPersonKey = cfg.Bind(qol, "ThirdPersonKey", KeyCode.V,
                "Tecla para alternar camara en primera/tercera persona (por defecto V).");
            ThirdPersonDistance = cfg.Bind(qol, "ThirdPersonDistance", 2.6f,
                new ConfigDescription("Distancia de la camara en tercera persona detras del personaje (metros).", new AcceptableValueRange<float>(1.5f, 4.5f)));
            RecoverCameraLastDay = cfg.Bind(qol, "RecoverCameraLastDay", false,
                "Host: si perdes 1 a 3 camaras con video para el ultimo dia de cuota, el dron de la tienda las devuelve en una caja para ver/guardar los videos.");
            RecoverCameraCountsScore = cfg.Bind(qol, "RecoverCameraCountsScore", false,
                "Si esta en OFF (por defecto), los videos de camaras recuperadas NO suman puntos a la cuota (se evalua al poner el disco en la TV).");
            RecoverCameraGivesMoney = cfg.Bind(qol, "RecoverCameraGivesMoney", false,
                "Si esta en OFF (por defecto), los videos de camaras recuperadas NO dan dinero al verlos en la TV (se evalua al poner el disco en la TV).");
            ShowRealScore = cfg.Bind(qol, "ShowRealScore", true,
                "Muestra el puntaje real numerico (Score) junto a las visitas en la cuota y en la TV (estilo TrueScore).");
            PracticeModeNoScore = cfg.Bind(qol, "PracticeModeNoScore", false,
                "Modo Practica (OFF por defecto): si se activa (ON), subir/ver videos en la TV no suma puntos a la cuota de la partida.");
        }
    }
}
