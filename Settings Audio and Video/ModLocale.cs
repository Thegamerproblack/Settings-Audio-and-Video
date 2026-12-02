using System;
using System.Collections.Generic;
using UnityEngine;

namespace CW_NativeOptionsAudioVideo
{
    internal enum ModLang
    {
        En = 0,
        Es = 1,
        Ru = 2
    }

    /// <summary>
    /// Localizacion automatica EN / ES / RU sincronizada con el LanguageSetting nativo del juego.
    /// Permite traducir todos los nombres de ajustes, tooltips (?), botones, combos, guia de puntos
    /// y monitor de extraccion sin agregar complejidad ni opciones extra al menu.
    /// </summary>
    internal static class ModLocale
    {
        private static ModLang _cachedLang = ModLang.En;
        private static float _nextCheckTime = -1f;

        public static ModLang Current
        {
            get
            {
                float now = Time.unscaledTime;
                if (now >= _nextCheckTime)
                {
                    _nextCheckTime = now + 0.5f;
                    _cachedLang = DetectLanguage();
                }
                return _cachedLang;
            }
        }

        public static void InvalidateCache() => _nextCheckTime = -1f;

        private static ModLang DetectLanguage()
        {
            try
            {
                var gh = GameHandler.Instance;
                if (gh != null && gh.SettingsHandler != null)
                {
                    var lang = gh.SettingsHandler.GetSetting<LanguageSetting>();
                    if (lang != null)
                    {
                        var choices = lang.GetChoices();
                        if (choices != null && lang.Value >= 0 && lang.Value < choices.Count)
                        {
                            string cur = choices[lang.Value];
                            if (!string.IsNullOrEmpty(cur))
                            {
                                if (cur.IndexOf("Espa", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    cur.IndexOf("Span", StringComparison.OrdinalIgnoreCase) >= 0)
                                    return ModLang.Es;
                                if (cur.IndexOf("Русс", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    cur.IndexOf("Russ", StringComparison.OrdinalIgnoreCase) >= 0)
                                    return ModLang.Ru;
                                return ModLang.En;
                            }
                        }
                    }
                }
            }
            catch { }

            if (Application.systemLanguage == SystemLanguage.Spanish) return ModLang.Es;
            if (Application.systemLanguage == SystemLanguage.Russian) return ModLang.Ru;
            return ModLang.En;
        }

        public static string Pick(string en, string es, string ru)
        {
            switch (Current)
            {
                case ModLang.Es: return es;
                case ModLang.Ru: return ru;
                default: return en;
            }
        }

        public static string Tr(string? english)
        {
            if (string.IsNullOrEmpty(english))
                return english ?? string.Empty;

            ModLang lang = Current;
            if (lang == ModLang.En)
                return english!;

            if (Entries.TryGetValue(english!, out var pair))
                return lang == ModLang.Es ? pair.Es : pair.Ru;

            return english!;
        }

        public static List<string> TrList(List<string> englishChoices)
        {
            if (Current == ModLang.En)
                return englishChoices;

            var translated = new List<string>(englishChoices.Count);
            for (int i = 0; i < englishChoices.Count; i++)
                translated.Add(Tr(englishChoices[i]));
            return translated;
        }

        // Diccionario completo EN -> (ES, RU) para nombres, tooltips (?), botones y opciones de desplegables.
        private static readonly Dictionary<string, (string Es, string Ru)> Entries =
            new Dictionary<string, (string Es, string Ru)>(StringComparer.Ordinal)
        {
            // ---- Pestanas y Botones de accion ----
            ["CAMERA"] = ("CÁMARA", "КАМЕРА"),
            ["QoL"] = ("QoL", "QoL"),
            ["OPEN"] = ("ABRIR", "ОТКР."),
            ["PICK"] = ("ELEGIR", "ВЫБР."),
            ["RELOAD"] = ("RECARGAR", "ОБНОВ."),
            ["VIEW"] = ("VER", "ГИД"),
            ["RESET"] = ("RESTAURAR", "СБРОС"),
            ["CLOSE"] = ("CERRAR", "ЗАКРЫТЬ"),

            // ---- Opciones de desplegables ----
            ["420p (Vanilla)"] = ("420p (Original)", "420p (Ваниль)"),
            ["512p (Medium)"] = ("512p (Media)", "512p (Среднее)"),
            ["640p (High)"] = ("640p (Alta)", "640p (Высокое)"),
            ["720p (HD)"] = ("720p (HD)", "720p (HD)"),
            ["960p (Ultra)"] = ("960p (Ultra)", "960p (Ультра)"),
            ["Vanilla"] = ("Original", "Ваниль"),
            ["Balanced (800 kbps)"] = ("Equilibrada (800 kbps)", "Сбалансир. (800 кбит/с)"),
            ["High (2000 kbps)"] = ("Alta (2000 kbps)", "Высокое (2000 кбит/с)"),
            ["Ultra (4500 kbps)"] = ("Ultra (4500 kbps)", "Ультра (4500 кбит/с)"),
            ["Custom"] = ("Personalizado", "Свои настройки"),
            ["Original"] = ("Original", "Оригинал"),
            ["Balanced"] = ("Equilibrado", "Баланс"),
            ["Max FPS"] = ("Máximo FPS", "Макс. FPS"),
            ["Off"] = ("Desactivado", "Выкл."),
            ["2x (MSAA + FXAA)"] = ("2x (MSAA + FXAA)", "2x (MSAA + FXAA)"),
            ["4x (MSAA + SMAA)"] = ("4x (MSAA + SMAA)", "4x (MSAA + SMAA)"),
            ["8x (MSAA + SMAA High)"] = ("8x (MSAA + SMAA Alto)", "8x (MSAA + SMAA Выс.)"),

            // ============================== AUDIO ==============================
            ["Smooth Volume Sliders (Master/SFX/Voice)"] = (
                "Sliders de volumen suaves (Master/SFX/Voz)",
                "Плавные ползунки громкости (Общ./SFX/Голос)"),
            ["Fixes the game's Master, SFX, and Voice sliders with a smooth perceptual volume curve and removes the sudden mute drop near zero."] = (
                "Mejora los sliders Master, SFX y Voz con una curva perceptual suave y elimina el corte brusco cerca de cero.",
                "Исправляет ползунки общей громкости, эффектов и голоса плавной кривой без резкого обрыва у нуля."),

            ["Mic Boost (Live Voice)"] = (
                "Ganancia de micrófono (Voz en vivo)",
                "Усиление микрофона (Голосовой чат)"),
            ["Multiplies your microphone volume sent to other players via Photon Voice (1.0 = default, up to 5.0x)."] = (
                "Multiplica el volumen de tu micrófono enviado a otros jugadores por Photon Voice (1.0 = normal, hasta 5.0x).",
                "Усиливает громкость вашего микрофона для других игроков в Photon Voice (1.0 = по умолчанию, до 5.0x)."),

            ["Mic Soft Limiter (Anti-Clipping)"] = (
                "Limitador suave de micrófono (Anti-saturación)",
                "Мягкий лимитер микрофона (Анти-клиппинг)"),
            ["Applies a smooth tanh soft-clipper to both live voice and camera mic recordings to prevent harsh distortion when boosting gain."] = (
                "Aplica un limitador suave tanto a tu voz en vivo como a las grabaciones de cámara para evitar distorsión al subir la ganancia.",
                "Применяет мягкое ограничение в чате и на записях камеры, убирая резкие искажения при высоком усилении."),

            ["Mic Noise Gate (0=Off)"] = (
                "Puerta de ruido del micrófono (0=Off)",
                "Шумоподавление микрофона (0=Выкл.)"),
            ["Mutes quiet background noise (fans, breathing, keyboard) below this level in both live voice and recordings. Leave at 0 to disable."] = (
                "Silencia ruido de fondo suave (ventilador, teclado, respiración) por debajo de este umbral en voz y grabaciones. Dejar en 0 para desactivar.",
                "Убирает тихий фоновый шум (вентилятор, клавиатура, дыхание) ниже порога в чате и записях. 0 = выключено."),

            ["Anti-Jumpscare Audio Limiter"] = (
                "Limitador anti-sustos (Audio)",
                "Лимитер громких звуков (Анти-скример)"),
            ["Soft-compresses sudden loud spikes (screams, explosions, jumpscares) above the ceiling without lowering quiet footsteps or whispers."] = (
                "Suaviza picos repentinos de volumen (gritos, explosiones, sustos) sin bajar el volumen de pasos o sonidos suaves.",
                "Мягко приглушает резкие громкие звуки (крики, взрывы, скримеры), не снижая громкость тихих шагов."),

            ["Audio Limiter Ceiling"] = (
                "Techo del limitador de audio",
                "Порог лимитера громкости"),
            ["Maximum loudness threshold for the Anti-Jumpscare Audio Limiter (lower = stronger protection against loud spikes, 0.65 = balanced)."] = (
                "Nivel máximo permitido por el limitador anti-sustos (más bajo = mayor protección contra picos fuertes, 0.65 = equilibrado).",
                "Максимальный порог громкости для лимитера (ниже = сильнее защита от резких звуков, 0.65 = баланс)."),

            ["Live Mic Volume Meter (HUD)"] = (
                "Medidor de micrófono en pantalla (HUD)",
                "Индикатор громкости микрофона (HUD)"),
            ["Shows a compact live mic bar in the bottom-left corner displaying your real post-boost and post-noise-gate microphone level (turns red on clipping)."] = (
                "Muestra una barra compacta abajo a la izquierda con el nivel real de tu micrófono (se pone roja si satura).",
                "Показывает компактную полосу уровня микрофона в левом нижнем углу (краснеет при перегрузе)."),

            ["Loud Sound Visual Alert (HUD)"] = (
                "Alerta visual de sonido fuerte (HUD)",
                "Визуальный сигнал громкого звука (HUD)"),
            ["Accessibility option: flashes a subtle visual indicator at the top of the screen when a loud sound plays (useful when playing at low volume)."] = (
                "Opción de accesibilidad: muestra un aviso discreto arriba en pantalla cuando suena un ruido fuerte (útil jugando a volumen bajo).",
                "Для доступности: показывает аккуратное уведомление сверху экрана при громком звуке (удобно на низкой громкости)."),

            ["Quick Mic Mute Toggle"] = (
                "Silenciado rápido de micrófono",
                "Быстрое отключение микрофона"),
            ["Enables the quick mic mute hotkey (default: M) to instantly mute/unmute both live voice and camera recordings with a Discord-style sound and discrete 'MIC MUTED' HUD badge."] = (
                "Activa la tecla rápida (por defecto M) para mutear/desmutear tu micrófono en voz y grabaciones con sonido estilo Discord y aviso en pantalla.",
                "Включает горячую клавишу (по умолч. M) для мгновенного мута микрофона в чате и на камере со звуком как в Discord."),

            ["Quick Mic Mute Key"] = (
                "Tecla de silenciado rápido",
                "Клавиша отключения микрофона"),
            ["Click and press any key to rebind the Quick Mic Mute hotkey (default: M)."] = (
                "Hacé clic y presioná cualquier tecla para cambiar el atajo de silenciado rápido (por defecto M).",
                "Нажмите и выберите любую клавишу для быстрого отключения микрофона (по умолчанию M)."),

            ["Radio Volume"] = (
                "Volumen de la radio",
                "Громкость радио"),
            ["Adjusts the volume multiplier of the Artifact Radio in real time (1.0 = default, 0.0 = mute)."] = (
                "Ajusta el multiplicador de volumen de la Radio en tiempo real (1.0 = normal, 0.0 = silencio).",
                "Регулирует громкость радио-артефакта в реальном времени (1.0 = по умолчанию, 0.0 = без звука)."),

            ["TV Video Volume"] = (
                "Volumen de la TV (Videos)",
                "Громкость телевизора (Видео)"),
            ["Adjusts the playback volume of recorded videos on the house TV independently from game SFX (1.0 = default, 0.0 = mute)."] = (
                "Ajusta el volumen de los videos reproducidos en la TV de la casa de forma independiente al SFX del juego (1.0 = normal, 0.0 = silencio).",
                "Регулирует громкость видео на телевизоре в доме отдельно от звуков игры (1.0 = обычно, 0.0 = без звука)."),

            ["Mute Radio & Ambient During TV"] = (
                "Silenciar radio y ambiente al ver la TV",
                "Глушить радио и фон во время ТВ"),
            ["Automatically mutes the lobby radio and ambient audio loops while watching recorded videos on the house TV so you can hear the clip clearly."] = (
                "Silencia automáticamente la radio del lobby y el sonido ambiente mientras mirás videos en la TV para escuchar mejor la grabación.",
                "Автоматически приглушает радио и фоновые звуки в лобби во время просмотра видео на телевизоре."),

            ["Volume When Alt-Tabbed (1=Normal)"] = (
                "Volumen al minimizar / Alt-Tab (1=Normal)",
                "Громкость при сворачивании (Alt-Tab)"),
            ["Automatically lowers or mutes game audio when the game window loses focus (0 = mute on Alt-Tab, 1 = no change)."] = (
                "Baja o silencia el audio del juego automáticamente cuando cambiás de ventana (0 = silencio, 1 = sin cambios).",
                "Снижает или отключает звук игры при переключении на другое окно (0 = тишина, 1 = без изменений)."),

            ["Custom Radio Audio (Folder)"] = (
                "Música personalizada en Radio (Carpeta)",
                "Своя музыка для радио (Папка)"),
            ["Adds .wav, .ogg, and .mp3 songs from CustomAudio/Radio to the Artifact Radio pool. Syncs in multiplayer if all players have the same files."] = (
                "Agrega canciones .wav, .ogg y .mp3 de CustomAudio/Radio a la Radio. Se sincroniza en multijugador si todos tienen los mismos archivos.",
                "Добавляет треки .wav/.ogg/.mp3 из CustomAudio/Radio в радио. Синхронизируется в мультиплеере при одинаковых файлах."),

            ["Custom Soundboard (Shop 24-Sound Box)"] = (
                "Sonidos personalizados (Caja de sonidos)",
                "Свои звуки для саундборда (24 слота)"),
            ["Loads .wav/.ogg/.mp3 files from CustomAudio/Soundboard into the shop Sound Player. Prefix with 01_..24_ to replace a slot, or use any name to add extra sounds beyond 24."] = (
                "Carga archivos .wav/.ogg/.mp3 desde CustomAudio/Soundboard en la caja de sonidos de la tienda. Usá 01_..24_ para reemplazar un slot o cualquier nombre para sumar extras.",
                "Загружает .wav/.ogg/.mp3 из CustomAudio/Soundboard в плеер из магазина. Префикс 01_..24_ заменяет слот, другие имена добавляются сверху."),

            ["Custom SFX Override (Folder)"] = (
                "Reemplazar efectos de sonido (SFX)",
                "Замена звуковых эффектов (SFX)"),
            ["Replaces game sounds with files from CustomAudio/SFX whose filename (without extension) matches either the AudioClip name or the SFX_Instance name."] = (
                "Reemplaza sonidos del juego usando archivos en CustomAudio/SFX cuyo nombre coincida con el AudioClip o SFX_Instance.",
                "Заменяет звуки игры файлами из CustomAudio/SFX, чьё имя совпадает с AudioClip или SFX_Instance."),

            ["Custom SFX: Log Sound Names"] = (
                "SFX personalizado: Registrar nombres en log",
                "Свои SFX: Записывать имена звуков в лог"),
            ["Prints each unique SFX_Instance and AudioClip name to BepInEx/LogOutput.log as sounds play, so you know the exact filename to use in CustomAudio/SFX. Turn this back OFF when done to keep your log clean."] = (
                "Imprime en BepInEx/LogOutput.log el nombre exacto de cada sonido al reproducirse para que sepas cómo nombrar tus archivos en CustomAudio/SFX. Apagalo al terminar.",
                "Записывает имена проигрываемых звуков в BepInEx/LogOutput.log, чтобы узнать точные имена для CustomAudio/SFX. Отключите после настройки."),

            ["Custom Radio Audio: Browse Folder"] = (
                "Radio personalizada: Abrir carpeta",
                "Своё радио: Открыть папку"),
            ["Opens CustomAudio/Radio in File Explorer. Drop .wav, .ogg, or .mp3 files here and click Reload Files."] = (
                "Abre CustomAudio/Radio en el Explorador. Pegá tus archivos .wav, .ogg o .mp3 y tocá Recargar.",
                "Открывает папку CustomAudio/Radio. Поместите туда .wav/.ogg/.mp3 и нажмите «Обновить»."),

            ["Custom SFX: Browse Folder"] = (
                "SFX personalizados: Abrir carpeta",
                "Свои SFX: Открыть папку"),
            ["Opens CustomAudio/SFX in File Explorer. Name files after the AudioClip or SFX_Instance name (use 'Log Sound Names' to find them)."] = (
                "Abre CustomAudio/SFX en el Explorador. Nombrá los archivos igual que el AudioClip o SFX_Instance.",
                "Открывает папку CustomAudio/SFX. Назовите файлы по имени AudioClip или SFX_Instance."),

            ["Custom Soundboard: Browse Folder"] = (
                "Soundboard personalizado: Abrir carpeta",
                "Свой саундборд: Открыть папку"),
            ["Opens CustomAudio/Soundboard in File Explorer. Name files 01_Name.mp3..24_Name.mp3 to replace slots, or any name to append extra sounds, then click Reload Files."] = (
                "Abre CustomAudio/Soundboard en el Explorador. Usá 01_Nombre.mp3..24_Nombre.mp3 para reemplazar slots o cualquier nombre para agregar sonidos extra.",
                "Открывает CustomAudio/Soundboard. Имена 01_..24_ заменяют слоты, остальные добавляют новые звуки."),

            ["Custom Audio: Reload Files"] = (
                "Audio personalizado: Recargar archivos",
                "Своё аудио: Перезагрузить файлы"),
            ["Unloads previous custom clips and reloads Radio, Soundboard, and SFX folders live without restarting the game."] = (
                "Recarga en vivo las carpetas de Radio, Soundboard y SFX sin necesidad de reiniciar el juego.",
                "Перезагружает все файлы из папок Radio, Soundboard и SFX на лету без перезапуска игры."),

            // ============================== CAMERA =============================
            ["Recording FPS (24=Vanilla)"] = (
                "FPS de grabación (24=Original)",
                "FPS записи камеры (24=Ваниль)"),
            ["Frames per second for recorded camera videos (15 to 60, vanilla = 24). Syncs both capture rate and WebM encoder so playback stays at normal speed. Higher FPS creates slightly larger clips."] = (
                "Cuadros por segundo de los videos grabados (15 a 60, original = 24). Sincroniza captura y codificador WebM para mantener la velocidad real.",
                "Кадров в секунду для записей камеры (от 15 до 60, ваниль = 24). Сохраняет нормальную скорость воспроизведения."),

            ["Recording Resolution"] = (
                "Resolución de grabación",
                "Разрешение записи камеры"),
            ["Square camera capture & saved video resolution (420x420 vanilla up to 960x960 Ultra). Solo: any resolution works. Multiplayer: 512p-640p is recommended because 960p creates huge clips that can hit the game's 60s transfer timeout."] = (
                "Resolución cuadrada del video (420p original hasta 960p Ultra). En solitario podés usar cualquiera; en multijugador se recomienda 512p-640p porque 960p genera clips muy pesados que pueden exceder el límite de 60s de envío del juego.",
                "Квадратное разрешение видео (420p–960p Ультра). В соло подойдёт любое; в мультиплеере лучше 512p–640p, так как 960p создаёт слишком большие клипы и может не успеть за таймаут игры 60с."),

            ["Recording Video Quality"] = (
                "Calidad de video (Bitrate)",
                "Качество видео (Битрейт)"),
            ["Controls WebM video bitrate and compression quality. Solo: High/Ultra work great. Multiplayer: Balanced (800 kbps) is recommended so clips transfer reliably within the game's 60-second extraction timeout."] = (
                "Controla el bitrate y nitidez del WebM. En solitario Alta/Ultra andan perfecto; en multijugador se recomienda Equilibrada (800 kbps) para que los clips se transfieran rápido sin superar el timeout de 60s del juego.",
                "Битрейт и качество WebM. В соло отлично работают Высокое/Ультра; в мультиплеере рекомендуется Сбалансир. (800 кбит/с), чтобы клипы успели передаться за таймаут 60с."),

            ["Record My Microphone"] = (
                "Grabar mi micrófono",
                "Записывать мой микрофон"),
            ["Choose whether your own microphone is recorded into camera video clips."] = (
                "Elegí si tu propio micrófono se graba dentro de los clips de la cámara.",
                "Определяет, будет ли ваш микрофон записываться в видеоклипы камеры."),

            ["Mic Boost in Recordings"] = (
                "Ganancia de micrófono en videos",
                "Усиление микрофона на записях"),
            ["Boosts your microphone volume inside recorded camera videos independently of live voice chat (1.5 = game default, up to 10.0x)."] = (
                "Sube el volumen de tu voz dentro de los videos grabados de forma independiente al chat de voz (1.5 = normal, hasta 10.0x).",
                "Регулирует громкость вашего голоса в сохранённых видео отдельно от голосового чата (1.5 = по умолчанию)."),

            ["Game Audio in Recordings"] = (
                "Audio del juego en videos",
                "Громкость игры на записях"),
            ["Controls how loud game sounds and teammates' voices are inside recorded camera videos (1.0 = default)."] = (
                "Controla el volumen del juego y de tus amigos dentro de los videos grabados (1.0 = normal).",
                "Управляет громкостью звуков игры и голосов друзей внутри записанных видео (1.0 = по умолчанию)."),

            ["Find-Me Beep Interval (s)"] = (
                "Intervalo del pitido de cámara (s)",
                "Интервал писка камеры на земле (с)"),
            ["Seconds between 'find-me' locator beeps when a camera is dropped on the ground (lower = faster beeps)."] = (
                "Segundos entre cada pitido localizador cuando la cámara está tirada en el piso (menor = pita más rápido).",
                "Секунды между сигналами маячка, когда камера лежит на земле (меньше = чаще)."),

            ["Video Machine: Extraction Progress Bar"] = (
                "Máquina de video: Barra de progreso",
                "Машина извлечения: Шкала прогресса"),
            ["Displays a live progress bar, real chunk-by-chunk download percentage, clips ready count, and waiting-for-players status on the Video Extraction Machine screen."] = (
                "Muestra una barra de progreso nativa en la pantalla de la máquina de extracción con el porcentaje real, clips listos y estado de jugadores.",
                "Показывает на экране машины извлечения шкалу прогресса, процент загрузки, готовые клипы и ожидание игроков."),

            ["Custom Saved Videos Folder"] = (
                "Carpeta personalizada de videos guardados",
                "Своя папка для сохранённых видео"),
            ["Saves final videos directly to your chosen folder instead of your Desktop. IMPORTANT: Pick a folder with 'Saved Videos: Choose Folder' (PICK) — if Windows/OneDrive blocks the default Videos folder, saving may fail until you assign one."] = (
                "Guarda los videos finales en la carpeta que elijas en vez del Escritorio. IMPORTANTE: elegí una carpeta con 'ELEGIR' para evitar bloqueos de Windows/OneDrive.",
                "Сохраняет готовые видео в выбранную папку вместо Рабочего стола. ВАЖНО: укажите папку кнопкой «ВЫБР.», чтобы избежать блокировок Windows/OneDrive."),

            ["Timestamp Saved Filenames"] = (
                "Fecha y hora en nombres de videos",
                "Дата и время в имени видеофайла"),
            ["Names saved videos with date and time (CW_2026-11-30_18-05-12.webm) instead of random IDs."] = (
                "Nombra los videos guardados con fecha y hora (CW_2026-11-30_18-05-12.webm) en lugar de IDs aleatorios.",
                "Сохраняет видео с датой и временем в названии (CW_2026-11-30_18-05-12.webm) вместо случайных ID."),

            ["Dedicated Clips Folder (No %TEMP%)"] = (
                "Carpeta dedicada de clips (Sin %TEMP%)",
                "Отдельная папка клипов (Без %TEMP%)"),
            ["Stores raw clips in a dedicated TempClips folder (outside Windows %TEMP%\\Rec) until stitched into the final video. IMPORTANT: Pick a folder with 'Raw Clips: Choose Folder' (PICK) to avoid Windows permission errors. Takes effect on the next match."] = (
                "Guarda los clips temporales en una carpeta TempClips dedicada (fuera de %TEMP%). Elegí carpeta con 'ELEGIR'. Toma efecto en la próxima partida.",
                "Хранит временные клипы в отдельной папке TempClips (вне %TEMP%). Укажите папку кнопкой «ВЫБР.». Применяется со следующего матча."),

            ["Keep Raw Clips on Exit"] = (
                "Conservar clips temporales al salir",
                "Сохранять клипы после выхода"),
            ["OFF by default: temporary clips are deleted automatically when leaving a match or closing the game. If turned ON, keeps up to the last 5 videos (max 500 MB) in 'TempClips_Kept' and automatically deletes the oldest one when the limit is crossed."] = (
                "Apagado por defecto: los clips temporales se borran solos al salir de la partida o cerrar el juego. Si lo activás, guarda hasta los últimos 5 videos (máx. 500 MB) en 'TempClips_Kept' y borra automáticamente el más viejo al superar el límite.",
                "Выкл. по умолчанию: временные клипы удаляются при выходе из матча или игры. Если включить, сохраняет до 5 последних видео (макс. 500 МБ) в 'TempClips_Kept' и автоматически удаляет самое старое при превышении лимита."),

            ["Anti-Crash Recorder Cleanup"] = (
                "Protección anti-crasheos de cámara",
                "Защита камеры от вылетов"),
            ["Guards VideoCamera.StopRecording and OnDestroy against null references so broken/dropped cameras never crash or freeze the Extract Video Machine."] = (
                "Protege el cierre de grabación de la cámara para que cámaras rotas o caídas no cuelguen ni rompan la máquina de extracción.",
                "Защищает остановку записи от ошибок, чтобы сломанные камеры не вешали игру или машину извлечения."),

            ["Saved Videos: Choose Folder"] = (
                "Videos guardados: Elegir carpeta",
                "Сохранённые видео: Выбрать папку"),
            ["Opens a Windows folder picker to choose where final saved .webm videos are stored."] = (
                "Abre el selector de carpetas de Windows para elegir dónde guardar los videos .webm finales.",
                "Открывает окно выбора папки Windows для сохранения итоговых .webm видео."),

            ["Saved Videos: Open Folder"] = (
                "Videos guardados: Abrir carpeta",
                "Сохранённые видео: Открыть папку"),
            ["Opens the current final videos folder in File Explorer (defaults to Videos\\Content Warning)."] = (
                "Abre en el Explorador la carpeta actual donde se guardan tus videos finales.",
                "Открывает текущую папку сохранённых видео в Проводнике."),

            ["Raw Clips: Choose Folder"] = (
                "Clips temporales: Elegir carpeta",
                "Временные клипы: Выбрать папку"),
            ["Opens a folder picker for the dedicated TempClips staging folder (outside %TEMP%). A TempClips subfolder is used automatically to protect your other files."] = (
                "Abre el selector de carpetas para TempClips (se crea una subcarpeta TempClips automática para proteger tus otros archivos).",
                "Выбор папки для временных клипов (внутри автоматически создаётся подпапка TempClips)."),

            ["Raw Clips: Open Folder"] = (
                "Clips temporales: Abrir carpeta",
                "Временные клипы: Открыть папку"),
            ["Opens the dedicated TempClips staging folder where raw clips are stored until compiled into a full video."] = (
                "Abre la carpeta TempClips donde se guardan los clips antes de compilar el video final.",
                "Открывает папку TempClips, где хранятся исходные клипы до сборки видео."),

            // ============================= GRAPHICS ============================
            ["Quick Graphics Preset"] = (
                "Perfil rápido de gráficos",
                "Быстрый пресет графики"),
            ["One-click graphics profile: Original (native visuals), Balanced (85% + FSR 1 + 2x MSAA), or Max FPS (65% + FSR 1 + no shadows/fog). Automatically switches to Custom when you tweak sliders manually."] = (
                "Perfil de un clic: Original (nativo), Equilibrado (85% + FSR 1 + 2x MSAA) o Máximo FPS (65% + FSR 1 sin sombras/niebla). Pasa a Personalizado si tocás sliders a mano.",
                "Профиль в один клик: Оригинал, Баланс (85% + FSR 1 + 2x MSAA) или Макс. FPS (65% + FSR 1 без теней/тумана)."),

            ["Render Scale (URP)"] = (
                "Escala de renderizado (URP)",
                "Масштаб рендера (URP)"),
            ["Internal 3D rendering resolution scale (0.50 to 1.00). Lower values boost FPS, especially when combined with FSR 1 upscaling."] = (
                "Escala interna de resolución 3D (0.50 a 1.00). Bajarla sube los FPS, ideal combinada con FSR 1.",
                "Внутреннее разрешение 3D (0.50–1.00). Снижение повышает FPS, особенно вместе с FSR 1."),

            ["Upscaling Filter: FSR 1"] = (
                "Reescalado: AMD FSR 1",
                "Масштабирование: AMD FSR 1"),
            ["Enables Unity URP's built-in AMD FSR 1 upscaler (works on both AMD and NVIDIA GPUs) to sharpen lower Render Scales."] = (
                "Activa el reescalado AMD FSR 1 integrado de Unity (funciona en AMD y NVIDIA) para mantener nitidez al bajar la escala.",
                "Включает встроенный AMD FSR 1 (работает на AMD и NVIDIA) для чёткой картинки при сниженном масштабе."),

            ["FSR 1 Sharpness"] = (
                "Nitidez de FSR 1",
                "Резкость FSR 1"),
            ["Controls FSR 1 edge sharpening intensity (0.0 = soft, 0.92 = balanced, up to 2.0 = very sharp). Avoid stacking with driver sharpening."] = (
                "Intensidad de nitidez de FSR 1 (0.0 = suave, 0.92 = equilibrado, hasta 2.0 = muy nítido).",
                "Сила резкости FSR 1 (0.0 = мягко, 0.92 = баланс, до 2.0 = очень резко)."),

            ["Anti-Aliasing"] = (
                "Antialiasing (Suavizado)",
                "Сглаживание (Anti-Aliasing)"),
            ["Controls hardware URP MSAA and post-process anti-aliasing (FXAA/SMAA) on the main camera. Lowering to Off or 2x saves GPU power and boosts FPS."] = (
                "Controla MSAA por hardware y FXAA/SMAA en la cámara principal. Bajarlo a Desactivado o 2x ahorra GPU y sube FPS.",
                "Управляет MSAA и FXAA/SMAA на основной камере. Снижение до Выкл. или 2x повышает FPS."),

            ["Disable Shadows (FPS Boost)"] = (
                "Desactivar sombras (Más FPS)",
                "Отключить тени (+FPS)"),
            ["Completely disables real-time shadows for a major FPS boost. Turning it back OFF cleanly restores your native Shadow Quality setting."] = (
                "Desactiva las sombras en tiempo real para ganar muchos FPS. Al apagarlo restaura tu calidad de sombras original.",
                "Полностью отключает тени для заметного прироста FPS. При выключении возвращает исходные настройки."),

            ["Shadow Distance Scale"] = (
                "Distancia de sombras",
                "Дальность прорисовки теней"),
            ["Multiplies your native Shadow Quality draw distance (0.25 to 1.00). Great way to gain FPS while keeping close-range shadows visible."] = (
                "Multiplica la distancia de dibujado de sombras (0.25 a 1.00). Gana FPS manteniendo las sombras cercanas.",
                "Множитель дальности теней (0.25–1.00). Повышает FPS, сохраняя тени вблизи."),

            ["Max Additional Lights (0-8)"] = (
                "Máx. luces adicionales (0-8)",
                "Макс. доп. источников света (0-8)"),
            ["Limits how many secondary lights (flashlights, flares, lamps) shade each object in URP. Lowering from 8 to 2-4 improves FPS in dark areas."] = (
                "Limita cuántas luces secundarias (linternas, bengalas, lámparas) iluminan cada objeto. Bajarlo a 2-4 mejora FPS en zonas oscuras.",
                "Ограничивает число доп. источников света (фонарики, фальшфейеры) на объект. 2–4 повышают FPS в темноте."),

            ["Texture Mipmap Limit (0=Max)"] = (
                "Calidad de texturas / Mipmap (0=Máx)",
                "Качество текстур / Mipmap (0=Макс.)"),
            ["Reduces texture resolution to save VRAM and improve performance (0 = full quality, 1 = half, 2 = quarter, 3 = eighth)."] = (
                "Reduce resolución de texturas para ahorrar VRAM y subir FPS (0 = máxima, 1 = mitad, 2 = cuarto, 3 = octavo).",
                "Снижает разрешение текстур для экономии VRAM (0 = максимум, 1 = 1/2, 2 = 1/4, 3 = 1/8)."),

            ["VSync"] = (
                "Sincronización vertical (VSync)",
                "Вертикальная синхронизация (VSync)"),
            ["Synchronizes frame presentation with your monitor refresh rate to prevent screen tearing (may add slight input latency)."] = (
                "Sincroniza los cuadros con la tasa de refresco del monitor para evitar cortes de imagen (tearing).",
                "Синхронизирует кадры с частотой монитора, убирая разрывы изображения."),

            ["Disable Fog"] = (
                "Desactivar niebla",
                "Отключить туман"),
            ["Disables scene fog for clearer visibility and a small FPS boost. Turning it OFF restores the scene's original fog immediately."] = (
                "Desactiva la niebla para ver con más claridad y ganar algunos FPS. Al apagarlo restaura la niebla original al instante.",
                "Убирает туман для лучшей видимости и небольшого прироста FPS. При выключении сразу возвращает туман."),

            ["Field of View (70=Vanilla)"] = (
                "Campo de visión / FOV (70=Original)",
                "Поле зрения / FOV (70=Ваниль)"),
            ["Adjusts your camera Field of View (60 to 115 degrees; 70 = game default). Preserves terminal zoom and effects automatically."] = (
                "Ajusta el campo de visión de la cámara (60 a 115 grados; 70 = original) manteniendo el HUD del casco nítido y alineado.",
                "Настраивает угол обзора камеры (60–115°, 70 = по умолчанию), сохраняя чёткий HUD шлема."),

            ["FPS & GPU Stats Overlay (HUD)"] = (
                "Contador de FPS y GPU (HUD curvo)",
                "Счётчик FPS и GPU (HUD шлема)"),
            ["Displays FPS, GPU usage (%), and GPU edge temperature (°C, not hotspot) in the top-left corner (supports AMD & NVIDIA GPUs)."] = (
                "Muestra FPS, uso de GPU (%) y temperatura (°C) curvos arriba de ESTADO (adapta automáticamente el HUD en AMD y NVIDIA).",
                "Показывает FPS, загрузку (%) и температуру GPU (°C) на изогнутом HUD шлема над статусом (AMD и NVIDIA)."),

            // =============================== QoL ===============================
            ["Lobby: Infinite Stamina"] = (
                "Lobby: Energía infinita",
                "Лобби: Бесконечная выносливость"),
            ["Grants unlimited sprint stamina ONLY while at the Surface house/lobby. Automatically disabled during Old World dives."] = (
                "Otorga stamina infinita al correr SOLO en la casa/lobby de la superficie. Se desactiva automáticamente al bajar al Viejo Mundo.",
                "Бесконечная выносливость ТОЛЬКО в доме/лобби на поверхности. Автоматически отключается под землёй."),

            ["Lobby: Move Speed Multiplier"] = (
                "Lobby: Multiplicador de velocidad",
                "Лобби: Множитель скорости бега"),
            ["Multiplies movement speed ONLY in the Surface lobby (1.0 = normal, up to 2.5x). Never applies inside Old World matches."] = (
                "Multiplica tu velocidad de movimiento SOLO en el lobby de la superficie (1.0 = normal, hasta 2.5x).",
                "Увеличивает скорость передвижения ТОЛЬКО в лобби на поверхности (1.0 = обычно, до 2.5x)."),

            ["Lobby: Jump Height Multiplier"] = (
                "Lobby: Multiplicador de salto",
                "Лобби: Множитель высоты прыжка"),
            ["Multiplies jump height ONLY in the Surface lobby (1.0 = normal, up to 2.5x). Never applies inside Old World matches."] = (
                "Multiplica la altura de salto SOLO en el lobby de la superficie (1.0 = normal, hasta 2.5x).",
                "Увеличивает высоту прыжка ТОЛЬКО в лобби на поверхности (1.0 = обычно, до 2.5x)."),

            ["Lobby: Drone Rescues Fallen Items"] = (
                "Lobby: El dron rescata objetos caídos",
                "Лобби: Дрон возвращает упавшие предметы"),
            ["Host/Lobby only: if any item (including the Video Camera) falls under the ground or off the island in SurfaceScene, the shop delivery drone automatically returns it in a crate with its battery and recorded clips intact."] = (
                "Solo Host/Lobby: si cualquier objeto (incluida la Cámara) cae fuera de la isla o bajo tierra en la casa, el dron de la tienda te lo devuelve en una caja con su batería y clips intactos.",
                "Только хост/лобби: если любой предмет (включая камеру) упадёт за пределы острова, дрон магазина вернёт его в ящике с зарядом и записанными клипами."),

            ["Sprint in Any Direction"] = (
                "Correr en cualquier dirección",
                "Бег в любом направлении"),
            ["OFF by default: allows sprinting sideways, diagonally, or backwards while holding Sprint (ideal for filming monsters while backing up). Improved over vanilla: holding Sprint while standing still never drains stamina or breaks crouch."] = (
                "Apagado por defecto: permite correr hacia los costados, en diagonal o hacia atrás con Shift (ideal para grabar monstruos retrocediendo). Mejorado: mantener Shift quieto nunca gasta energía ni te levanta si estás agachado.",
                "Выкл. по умолчанию: позволяет бежать вбок, по диагонали или назад с Shift (удобно снимать монстров отступая). Улучшено: удержание Shift на месте не тратит выносливость и не сбивает присед."),

            ["Mouse Wheel Hotbar Switching"] = (
                "Cambiar inventario con rueda del mouse",
                "Смена слотов колесом мыши"),
            ["Scroll the mouse wheel to switch inventory slots (1-3). Automatically pauses while holding the Video Camera or Sound Player so zoom and sound selection still work."] = (
                "Usá la rueda del mouse para cambiar de hueco (1-3). Se pausa automáticamente al sostener la Cámara o Caja de Sonidos.",
                "Переключение слотов инвентаря (1–3) колесом мыши. Автоматически паузится с камерой или саундбордом в руках."),

            ["Shoulder Flashlight"] = (
                "Linterna en el pecho (Manos libres)",
                "Нагрудный фонарик (Свободные руки)"),
            ["Tap the Shoulder Flashlight key (default: F) while holding any flashlight to wear it invisibly centered on your chest (frees the slot). Tap to toggle ON/OFF or HOLD to drop. Friends with the mod see your light beam; vanilla friends will not see it."] = (
                "Tocá la tecla (por defecto F) sosteniendo una linterna para llevarla centrada en el pecho sin ocupar inventario. Toque = prender/apagar, Mantener = soltar. Amigos con el mod ven tu haz de luz; amigos en vanilla no lo verán.",
                "Нажмите клавишу (по умолч. F) с фонариком в руках, чтобы закрепить его на груди (освобождает слот). Нажатие = вкл/выкл, удержание = бросить. Друзья с модом видят луч света; игроки на ванили его не увидят."),

            ["Shoulder Flashlight Key"] = (
                "Tecla de linterna en el pecho",
                "Клавиша нагрудного фонарика"),
            ["Click and press any key to rebind the Shoulder Flashlight hotkey (default: F)."] = (
                "Hacé clic y presioná cualquier tecla para cambiar el atajo de la linterna de pecho (por defecto F).",
                "Нажмите и выберите любую клавишу для нагрудного фонарика (по умолчанию F)."),

            ["Shoulder Flashlight: Show Battery (HUD)"] = (
                "Linterna de pecho: Mostrar batería (HUD)",
                "Нагрудный фонарик: Заряд на HUD"),
            ["Shows a compact warm-toned battery bar next to the inventory whenever a flashlight is mounted on your chest/shoulder (displays ON/OFF status, percentage, and charging state)."] = (
                "Muestra el indicador curvo de batería junto a INVENTARIO cuando llevás linterna en el pecho (estado ON/OFF/CHG, porcentaje y aviso en rojo al bajar del 15%).",
                "Показывает компактный индикатор заряда рядом с инвентарём (ON/OFF/CHG, процент и красный сигнал при <15%)."),

            ["Third Person Camera (Toggleable)"] = (
                "Cámara en tercera persona",
                "Камера от третьего лица"),
            ["Allows toggling between First Person and smooth wall-aware Third Person camera using the Third Person Toggle Key (default: V). Automatically switches back to First Person in terminals, spectate, or death."] = (
                "Permite alternar entre Primera y Tercera persona (con colisión de paredes) usando la tecla configurada (por defecto V).",
                "Переключает вид от 1-го и 3-го лица с учётом стен по клавише (по умолч. V). В терминалах и при смерти возвращается 1-е лицо."),

            ["Third Person Toggle Key"] = (
                "Tecla de tercera persona",
                "Клавиша третьего лица"),
            ["Click and press any key to rebind the Third Person Camera toggle key (default: V)."] = (
                "Hacé clic y presioná cualquier tecla para cambiar el atajo de tercera persona (por defecto V).",
                "Нажмите и выберите клавишу для переключения третьего лица (по умолчанию V)."),

            ["Third Person Camera Distance"] = (
                "Distancia de cámara en tercera persona",
                "Дистанция камеры 3-го лица"),
            ["Controls how far behind your character the Third Person camera sits (1.5 to 4.5 meters, default 2.6)."] = (
                "Distancia en metros detrás de tu personaje en tercera persona (1.5 a 4.5m, por defecto 2.6).",
                "Расстояние камеры за спиной персонажа в метрах (1.5–4.5 м, по умолчанию 2.6)."),

            ["Recover Lost Cameras on Last Day"] = (
                "Recuperar cámaras perdidas (Último día)",
                "Возврат потерянных камер (Последний день)"),
            ["Host only: if you lose 1 to 3 cameras with recorded videos by the final quota day, the shop drone delivers all lost cameras in a crate so you can extract, watch, and save every video. LAST MOMENT TO CHANGE: must be ON BEFORE returning to the surface on the final day."] = (
                "Solo Host: si perdés de 1 a 3 cámaras con video para el último día de cuota, el dron de la tienda te las entrega en una caja con sus clips intactos. ÚLTIMA INSTANCIA: debe estar en ON ANTES de volver a la superficie el último día.",
                "Только хост: в последний день квоты дрон доставит 1–3 потерянные камеры с записанными клипами. ВАЖНО: включите ДО возвращения на поверхность в последний день."),

            ["Recovered Cameras: Count Toward Score"] = (
                "Cámaras recuperadas: Sumar puntos (Score)",
                "Возвращённые камеры: Засчитывать очки"),
            ["OFF by default: videos from recovered last-day cameras do NOT add quota score (watch & save only). Turn ON if you want them to count. LAST MOMENT TO CHANGE: anytime BEFORE inserting the extracted disc (CD) into the TV."] = (
                "OFF por defecto: los videos de cámaras recuperadas NO suman cuota (solo para ver/guardar). ÚLTIMA INSTANCIA: podés cambiarlo en cualquier momento ANTES de poner el CD en la TV.",
                "По умолч. ВЫКЛ.: видео с возвращённых камер не идут в квоту (только просмотр/сохранение). Можно менять в любой момент ДО вставки диска в ТВ."),

            ["Recovered Cameras: Give Money"] = (
                "Cámaras recuperadas: Dar dinero",
                "Возвращённые камеры: Давать деньги"),
            ["OFF by default: videos from recovered last-day cameras do NOT grant ad revenue money when played on the TV. Turn ON if you want them to pay money. LAST MOMENT TO CHANGE: anytime BEFORE inserting the extracted disc (CD) into the TV."] = (
                "OFF por defecto: los videos de cámaras recuperadas NO otorgan dinero al reproducirlos en la TV. ÚLTIMA INSTANCIA: podés cambiarlo en cualquier momento ANTES de poner el CD en la TV.",
                "По умолч. ВЫКЛ.: видео с возвращённых камер не приносят деньги на ТВ. Можно менять в любой момент ДО вставки диска в ТВ."),

            ["Show Real Numeric Score"] = (
                "Mostrar Score numérico real",
                "Показывать точные очки (Score)"),
            ["Displays the exact underlying numeric score next to views on the quota HUD and TV evaluation screen."] = (
                "Muestra el puntaje numérico real debajo de las visualizaciones en el cuadro de ESTADO (agrandándolo automáticamente) y en la pantalla de la TV.",
                "Показывает точные числовые очки под просмотрами в блоке статуса (автоматически расширяя рамку) и на экране ТВ."),

            ["Practice Mode (Videos Give No Score)"] = (
                "Modo Práctica (Videos sin puntos)",
                "Режим тренировки (Видео без очков)"),
            ["OFF by default (videos count toward quota normally). Turn ON for practice runs where uploading/watching videos on the TV will NOT add score to your quota."] = (
                "OFF por defecto. Prendelo en partidas de práctica para que subir/ver videos en la TV NO sume puntos a la cuota.",
                "По умолч. ВЫКЛ. Включите для тренировок, чтобы просмотр видео на ТВ не добавлял очки к квоте."),

            ["Monster & Action Points Guide"] = (
                "Guía de puntos y amenaza de monstruos",
                "Справочник очков и угрозы монстров"),
            ["Opens an in-game guide listing the exact filming score and estimated views for every monster and player action (read live from the game's BigNumbers data)."] = (
                "Abre una guía dentro del juego con los puntos exactos, vistas estimadas y nivel de amenaza de cada monstruo y acción (leídos en vivo del juego).",
                "Открывает справочник с точными очками, примерными просмотрами и уровнем угрозы каждого монстра и действия (данные берутся прямо из игры)."),

            ["Reset All Mod Settings to Default"] = (
                "Restaurar ajustes del mod por defecto",
                "Сбросить все настройки мода"),
            ["Restores every setting in CW Audio, Video and QoL (Audio, Camera, Graphics, QoL) back to its default value immediately."] = (
                "Restaura al instante todas las opciones del mod (Audio, Cámara, Gráficos y QoL) a sus valores originales.",
                "Мгновенно сбрасывает все настройки мода (Аудио, Камера, Графика, QoL) к значениям по умолчанию.")
        };
    }
}
