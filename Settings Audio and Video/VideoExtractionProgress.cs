using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Progreso real mejorado en la pantalla de la Maquina de Extraccion (ExtractVideoMachine):
    ///  - Sin recuadro superpuesto: usa los mismos colores y tipografia nativa del monitor.
    ///  - Fase 1 (Subida): muestra cuantos clips locales faltan por enviar.
    ///  - Fase 2 (Descarga / Codificacion): progreso real chunk a chunk (0-99%) + "Clips: X / Y".
    ///  - Fase 3 (Compilado): indica cuando ya llegaron todos los clips y se esta uniendo el WebM.
    ///  - Fase 4 (Esperando jugadores): indica cuando tu disco ya esta listo y cuantos amigos faltan.
    /// </summary>
    internal static class VideoExtractionProgress
    {
        private static readonly AccessTools.FieldRef<ExtractVideoMachine, GameObject?> LoadingUiRef =
            AccessTools.FieldRefAccess<ExtractVideoMachine, GameObject?>("m_loadingStateUI");
        private static readonly AccessTools.FieldRef<ExtractVideoMachine, GameObject?> ExtractionUiRef =
            AccessTools.FieldRefAccess<ExtractVideoMachine, GameObject?>("m_extractionStateUI");
        private static readonly AccessTools.FieldRef<ExtractVideoMachine, TextMeshProUGUI?> VideosLeftUiRef =
            AccessTools.FieldRefAccess<ExtractVideoMachine, TextMeshProUGUI?>("m_videosLeftUI");
        private static readonly AccessTools.FieldRef<ExtractVideoMachine, VideoHandle> VideoHandleRef =
            AccessTools.FieldRefAccess<ExtractVideoMachine, VideoHandle>("m_videoHandle");
        private static readonly AccessTools.FieldRef<ExtractVideoMachine, bool> SuccessRef =
            AccessTools.FieldRefAccess<ExtractVideoMachine, bool>("m_success");
        private static readonly AccessTools.FieldRef<ExtractVideoMachine, Dictionary<int, bool>?> PlayersDoneRef =
            AccessTools.FieldRefAccess<ExtractVideoMachine, Dictionary<int, bool>?>("m_arePlayersDone");

        private static readonly AccessTools.FieldRef<PhotonSendVideoHandler, Dictionary<ClipID, VideoChunk>?> ChunkDicRef =
            AccessTools.FieldRefAccess<PhotonSendVideoHandler, Dictionary<ClipID, VideoChunk>?>("m_VideoChunkDic");
        private static readonly AccessTools.FieldRef<VideoChunk, byte[][]?> ChunkArrayRef =
            AccessTools.FieldRefAccess<VideoChunk, byte[][]?>("m_chunks");

        private static ExtractVideoMachine? _trackedMachine;
        private static VideoHandle _activeHandle;
        private static GameObject? _panel;
        private static TextMeshProUGUI? _statusText;
        private static Image? _fillImage;
        private static Color _nativeScreenTextColor = new Color(0.86f, 0.88f, 0.92f, 0.90f);
        private static TMP_FontAsset? _cachedUniformFont;
        private static ModLang _cachedFontLang = (ModLang)(-1);
        private static float _displayFill;
        private static float _nextRefreshTime;
        private static int _uploadInitialPending;
        private static float _stitchStartTime = -1f;
        private static float _stitchBaseFill;

        private const string RequiredLatinGlyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789%:|/. ";
        private const string RequiredCyrillicGlyphs = "АБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ0123456789%:|/. ";

        private static readonly StringBuilder StatusSb = new StringBuilder(80);

        // Tonos sobrios que combinan con la pantalla gris pizarra y el spinner de la maquina
        private static readonly Color BarUploading = new Color(0.95f, 0.84f, 0.52f, 0.88f);
        private static readonly Color BarDownloading = new Color(0.84f, 0.87f, 0.92f, 0.88f);
        private static readonly Color BarStitching = new Color(0.80f, 0.92f, 0.78f, 0.90f);
        private static readonly Color BarDone = new Color(0.55f, 0.92f, 0.68f, 0.92f);

        public static void OnSceneLoaded()
        {
            _trackedMachine = null;
            _activeHandle = default;
            _panel = null;
            _statusText = null;
            _fillImage = null;
            _displayFill = 0f;
            _uploadInitialPending = 0;
            _stitchStartTime = -1f;
            _stitchBaseFill = 0f;
            _nextRefreshTime = 0f;
        }

        internal static void OnExtractStarted(ExtractVideoMachine machine, VideoHandle handle)
        {
            _trackedMachine = machine;
            _activeHandle = handle;
            _displayFill = 0f;
            _uploadInitialPending = 0;
            _stitchStartTime = -1f;
            _stitchBaseFill = 0f;
            _nextRefreshTime = 0f;
        }

        internal static void TickMachine(ExtractVideoMachine machine)
        {
            if (machine == null)
                return;

            bool enabled = !ModCompat.HasExternalVideoProgress &&
                           ModConfig.ShowVideoExtractionProgress != null &&
                           ModConfig.ShowVideoExtractionProgress.Value;
            GameObject? loadingUi = LoadingUiRef(machine);
            GameObject? extractUi = ExtractionUiRef(machine);

            bool loadingActive = loadingUi != null && loadingUi.activeInHierarchy;
            bool extractActive = extractUi != null && extractUi.activeInHierarchy;

            // Ocultar el numero nativo grande ("2") de m_videosLeftUI mientras nuestro progreso esta activo
            // para que no se superponga con "Subiendo clips: 0% | Pendientes: 2"
            TextMeshProUGUI? nativeLeftTxt = VideosLeftUiRef(machine);
            if (nativeLeftTxt != null)
            {
                float wantAlpha = (enabled && loadingActive) ? 0f : 1f;
                if (Mathf.Abs(nativeLeftTxt.alpha - wantAlpha) > 0.01f)
                    nativeLeftTxt.alpha = wantAlpha;
            }

            if (!enabled || (!loadingActive && !extractActive))
            {
                if (_panel != null && _panel.activeSelf)
                    _panel.SetActive(false);
                _uploadInitialPending = 0;
                _stitchStartTime = -1f;
                _stitchBaseFill = 0f;
                return;
            }

            EnsureUiBuilt(machine, loadingUi, extractUi);
            if (_panel == null || _statusText == null || _fillImage == null)
                return;

            if (!_panel.activeSelf)
                _panel.SetActive(true);

            float now = Time.unscaledTime;
            if (now >= _nextRefreshTime)
            {
                _nextRefreshTime = now + 0.12f;
                RefreshProgress(machine, loadingActive);
            }

            _fillImage.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(_displayFill), 1f);
        }

        private static void RefreshProgress(ExtractVideoMachine machine, bool loadingActive)
        {
            VideoHandle handle = _activeHandle.id != Guid.Empty ? _activeHandle : VideoHandleRef(machine);
            bool localSuccess = SuccessRef(machine);

            float targetFill = 0f;
            Color barColor = BarDownloading;
            StatusSb.Clear();

            // Fase 1: SOLO cuando la maquina esta realmente en m_loadingStateUI esperando envios
            // (en solitario o con camaras rotas, DoneSendingClips puede quedar false aunque ya este extrayendo).
            RecordingsHandler? recHandler = RecordingsHandler.Instance;
            if (loadingActive && !localSuccess)
            {
                int left = recHandler != null ? Math.Max(0, recHandler.ClipsLeftToSend) : 0;
                if (left > _uploadInitialPending)
                    _uploadInitialPending = left;

                float sentFrac = _uploadInitialPending > 0
                    ? Mathf.Clamp01((float)(_uploadInitialPending - left) / _uploadInitialPending)
                    : 0.25f;
                int pct = Mathf.Clamp(Mathf.RoundToInt(sentFrac * 100f), 0, 99);

                targetFill = Mathf.Max(0.08f, sentFrac);
                barColor = BarUploading;

                // TODO EN MAYUSCULAS para coincidir con el monitor y evitar glifos en negrita
                StatusSb.Append(ModLocale.Pick("UPLOADING CLIPS: ", "SUBIENDO CLIPS: ", "ЗАГРУЗКА КЛИПОВ: ")).Append(pct)
                        .Append(ModLocale.Pick("%   |   LEFT: ", "%   |   PENDIENTES: ", "%   |   ОСТАЛОСЬ: ")).Append(left);
            }
            // Fase 4: Nuestro video ya se compilo (m_success == true), esperando al resto de jugadores
            else if (localSuccess)
            {
                targetFill = 1f;
                barColor = BarDone;

                int totalPlayers = PhotonNetwork.InRoom && PhotonNetwork.PlayerList != null
                    ? Math.Max(1, PhotonNetwork.PlayerList.Length)
                    : 1;
                Dictionary<int, bool>? doneMap = PlayersDoneRef(machine);
                int doneCount = doneMap != null ? doneMap.Count : 0;

                if (PhotonNetwork.IsMasterClient && totalPlayers > 1 && doneCount > 0)
                {
                    int clampedDone = Math.Min(doneCount, totalPlayers);
                    StatusSb.Append(ModLocale.Pick("WAITING FOR PLAYERS: ", "ESPERANDO JUGADORES: ", "ОЖИДАНИЕ ИГРОКОВ: "))
                            .Append(clampedDone).Append(" / ").Append(totalPlayers).Append("   (100%)");
                }
                else
                {
                    StatusSb.Append(ModLocale.Pick("VIDEO READY: 100%", "VIDEO LISTO: 100%", "ВИДЕО ГОТОВО: 100%"));
                }
            }
            // Fases 2 y 3: Descargando chunks / codificando clips -> Compilando (stitching) WebM final
            else if (handle.id != Guid.Empty && RecordingsHandler.TryGetRecording(handle, out CameraRecording rec) && rec != null)
            {
                List<Clip>? clips = rec.GetAllClips();
                int totalClips = 0;
                int readyClips = 0;
                float sumProgress = 0f;

                PhotonSendVideoHandler? netHandler = PhotonSendVideoHandler.Instance;
                Dictionary<ClipID, VideoChunk>? chunkDic = netHandler != null ? ChunkDicRef(netHandler) : null;

                if (clips != null)
                {
                    for (int i = 0; i < clips.Count; i++)
                    {
                        Clip c = clips[i];
                        if (c == null || !c.Valid) continue;
                        totalClips++;

                        if (c.local)
                        {
                            if (c.encoded)
                            {
                                readyClips++;
                                sumProgress += 1f;
                            }
                            else if (c.encodingQueued)
                            {
                                sumProgress += 0.55f;
                            }
                            else
                            {
                                sumProgress += 0.15f;
                            }
                        }
                        else
                        {
                            if (c.hasBeenRecieved)
                            {
                                readyClips++;
                                sumProgress += 1f;
                            }
                            else if (chunkDic != null && chunkDic.TryGetValue(c.clipID, out VideoChunk chunk) && chunk != null)
                            {
                                if (chunk.Completed)
                                {
                                    readyClips++;
                                    sumProgress += 1f;
                                }
                                else
                                {
                                    byte[][]? arr = ChunkArrayRef(chunk);
                                    if (arr != null && arr.Length > 0)
                                    {
                                        int gotChunks = 0;
                                        for (int k = 0; k < arr.Length; k++)
                                        {
                                            if (arr[k] != null) gotChunks++;
                                        }
                                        sumProgress += Mathf.Clamp01((float)gotChunks / arr.Length) * 0.98f;
                                    }
                                }
                            }
                        }
                    }
                }

                bool allReady = totalClips > 0 && (readyClips >= totalClips || rec.ReadyToExtract(out _));
                if (allReady)
                {
                    if (_stitchStartTime < 0f)
                    {
                        _stitchStartTime = Time.unscaledTime;
                        _stitchBaseFill = _displayFill > 0.35f ? Mathf.Min(_displayFill, 0.82f) : 0.22f;
                    }
                    float elapsed = Mathf.Max(0f, Time.unscaledTime - _stitchStartTime);
                    // Curva suave hacia 99% mientras LibVeStitcher compila el WebM en segundo plano
                    float stitchFrac = _stitchBaseFill + (0.99f - _stitchBaseFill) * (1f - Mathf.Exp(-elapsed * 0.65f));
                    int stitchPct = Mathf.Clamp(Mathf.RoundToInt(stitchFrac * 100f), 1, 99);
                    targetFill = Mathf.Clamp(stitchFrac, 0.10f, 0.99f);
                    barColor = BarStitching;
                    StatusSb.Append(ModLocale.Pick("STITCHING: ", "COMPILANDO: ", "СБОРКА: ")).Append(stitchPct)
                            .Append(ModLocale.Pick("%   |   CLIPS: ", "%   |   CLIPS: ", "%   |   КЛИПЫ: ")).Append(totalClips).Append(" / ").Append(totalClips);
                }
                else if (totalClips > 0)
                {
                    _stitchStartTime = -1f;
                    float frac = Mathf.Clamp01(sumProgress / totalClips);
                    int pct = Mathf.Clamp(Mathf.RoundToInt(frac * 100f), 0, 99);
                    targetFill = Mathf.Max(0.04f, frac);
                    barColor = BarDownloading;
                    StatusSb.Append(ModLocale.Pick("LOADING: ", "CARGANDO: ", "ЗАГРУЗКА: ")).Append(pct)
                            .Append(ModLocale.Pick("%   |   CLIPS: ", "%   |   CLIPS: ", "%   |   КЛИПЫ: ")).Append(readyClips).Append(" / ").Append(totalClips);
                }
                else
                {
                    targetFill = 0.15f;
                    barColor = BarDownloading;
                    StatusSb.Append(ModLocale.Pick("PREPARING VIDEO...", "PREPARANDO VIDEO...", "ПОДГОТОВКА ВИДЕО..."));
                }
            }
            else
            {
                targetFill = 0.12f;
                barColor = BarDownloading;
                StatusSb.Append(ModLocale.Pick("STARTING EXTRACTION...", "INICIANDO EXTRACCION...", "ЗАПУСК ИЗВЛЕЧЕНИЯ..."));
            }

            _displayFill = _displayFill <= 0.001f
                ? targetFill
                : Mathf.Lerp(_displayFill, targetFill, 0.45f);

            _statusText!.SetText(StatusSb);
            _fillImage!.color = barColor;
            _statusText.color = Color.Lerp(_nativeScreenTextColor, barColor, 0.25f);
        }

        private static void EnsureUiBuilt(ExtractVideoMachine machine, GameObject? loadingUi, GameObject? extractUi)
        {
            if (_panel != null && _trackedMachine == machine)
                return;

            if (_panel != null)
            {
                UnityEngine.Object.Destroy(_panel);
                _panel = null;
                _statusText = null;
                _fillImage = null;
            }

            Transform? screenParent = (extractUi != null ? extractUi.transform.parent : null)
                ?? (loadingUi != null ? loadingUi.transform.parent : null);
            if (screenParent == null || !(screenParent is RectTransform))
                return;

            // Tomar referencia directa del texto nativo "EXTRAYENDO VIDEO..." para heredar
            // exactamente su escala, fuente, material y color gris claro del monitor.
            TextMeshProUGUI? refTxt = (extractUi != null ? extractUi.GetComponentInChildren<TextMeshProUGUI>(true) : null)
                ?? VideosLeftUiRef(machine)
                ?? screenParent.GetComponentInChildren<TextMeshProUGUI>(true);

            if (refTxt != null && refTxt.color.a > 0.2f)
                _nativeScreenTextColor = refTxt.color;

            var panelGo = new GameObject("CWMod_ExtractProgressUI", typeof(RectTransform));
            panelGo.layer = screenParent.gameObject.layer;
            panelGo.transform.SetParent(screenParent, false);

            var le = panelGo.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            // Franja inferior limpia SIN fondo opaco, completamente debajo de "EXTRAYENDO VIDEO..."
            var rt = (RectTransform)panelGo.transform;
            rt.anchorMin = new Vector2(0.08f, 0.05f);
            rt.anchorMax = new Vector2(0.92f, 0.22f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, -0.001f);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;

            // Clonar el TMP nativo para heredar su escala exacta y evitar desajustes de WorldSpace Canvas
            GameObject txtGo;
            TextMeshProUGUI tmp;
            if (refTxt != null)
            {
                txtGo = UnityEngine.Object.Instantiate(refTxt.gameObject, panelGo.transform, false);
                txtGo.name = "ProgressText";
                txtGo.layer = panelGo.layer;
                for (int i = txtGo.transform.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.Destroy(txtGo.transform.GetChild(i).gameObject);
                foreach (Component c in txtGo.GetComponents<Component>())
                {
                    if (c == null || c is RectTransform || c is CanvasRenderer || c is TextMeshProUGUI)
                        continue;
                    UnityEngine.Object.Destroy(c);
                }
                tmp = txtGo.GetComponent<TextMeshProUGUI>();
            }
            else
            {
                txtGo = new GameObject("ProgressText", typeof(RectTransform));
                txtGo.layer = panelGo.layer;
                txtGo.transform.SetParent(panelGo.transform, false);
                tmp = txtGo.AddComponent<TextMeshProUGUI>();
            }

            var txtRt = (RectTransform)txtGo.transform;
            txtRt.anchorMin = new Vector2(0f, 0.40f);
            txtRt.anchorMax = new Vector2(1f, 1.0f);
            txtRt.pivot = new Vector2(0.5f, 0.5f);
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;
            txtRt.localPosition = new Vector3(txtRt.localPosition.x, txtRt.localPosition.y, 0f);
            txtRt.localScale = Vector3.one;
            txtRt.localRotation = Quaternion.identity;

            // Calcular tamano proporcional exacto al texto nativo "EXTRAYENDO VIDEO..." (considerando su localScale)
            float nativeEffectiveSize = refTxt != null
                ? Mathf.Max(0.01f, refTxt.fontSize * Mathf.Abs(refTxt.transform.localScale.y))
                : 36f;

            tmp.enabled = true;
            tmp.fontStyle = FontStyles.Normal;
            tmp.fontWeight = FontWeight.Regular;

            // Garantizar una sola fuente TMP que contenga TODOS los caracteres (A-Z, 0-9, %)
            // sin caer en fallback en negrita para numeros ni letras.
            TMP_FontAsset? uniformFont = ResolveUniformFont(refTxt, VideosLeftUiRef(machine));
            if (uniformFont != null && tmp.font != uniformFont)
            {
                tmp.font = uniformFont;
                if (uniformFont.material != null)
                    tmp.fontSharedMaterial = uniformFont.material;
            }

            tmp.margin = Vector4.zero;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = Mathf.Max(0.002f, nativeEffectiveSize * 0.25f);
            tmp.fontSizeMax = Mathf.Max(0.005f, nativeEffectiveSize * 0.52f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = _nativeScreenTextColor;
            tmp.raycastTarget = false;
            _statusText = tmp;

            // Barra de progreso fina en los tonos claros del monitor (sin fondo pesado)
            var trackGo = new GameObject("Track", typeof(RectTransform));
            trackGo.layer = panelGo.layer;
            trackGo.transform.SetParent(panelGo.transform, false);
            var trackRt = (RectTransform)trackGo.transform;
            trackRt.anchorMin = new Vector2(0.04f, 0.06f);
            trackRt.anchorMax = new Vector2(0.96f, 0.26f);
            trackRt.offsetMin = Vector2.zero;
            trackRt.offsetMax = Vector2.zero;

            var trackImg = trackGo.AddComponent<Image>();
            trackImg.sprite = null;
            trackImg.type = Image.Type.Simple;
            trackImg.color = new Color(1f, 1f, 1f, 0.16f);
            trackImg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.layer = panelGo.layer;
            fillGo.transform.SetParent(trackGo.transform, false);
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0.05f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            _fillImage = fillGo.AddComponent<Image>();
            _fillImage.sprite = null;
            _fillImage.type = Image.Type.Simple;
            _fillImage.color = BarDownloading;
            _fillImage.raycastTarget = false;

            _trackedMachine = machine;
            _panel = panelGo;
            _panel.SetActive(false);
        }

        private static TMP_FontAsset? ResolveUniformFont(TextMeshProUGUI? refTxt, TextMeshProUGUI? leftTxt)
        {
            ModLang lang = ModLocale.Current;
            if (_cachedUniformFont != null && _cachedFontLang == lang)
                return _cachedUniformFont;

            string glyphs = lang == ModLang.Ru ? RequiredCyrillicGlyphs : RequiredLatinGlyphs;
            TMP_FontAsset? refFont = refTxt != null ? refTxt.font : null;
            TMP_FontAsset? leftFont = leftTxt != null ? leftTxt.font : null;

            if (FontHasAllGlyphs(refFont, glyphs))
            {
                _cachedFontLang = lang;
                return _cachedUniformFont = refFont;
            }
            if (FontHasAllGlyphs(leftFont, glyphs))
            {
                _cachedFontLang = lang;
                return _cachedUniformFont = leftFont;
            }

            // Buscar entre todas las fuentes TMP cargadas una uniforme (prefiriendo Thin/Light/Regular sobre Bold)
            TMP_FontAsset[] allFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            TMP_FontAsset? bestLight = null;
            TMP_FontAsset? bestAny = null;
            for (int i = 0; i < allFonts.Length; i++)
            {
                TMP_FontAsset f = allFonts[i];
                if (!FontHasAllGlyphs(f, glyphs)) continue;

                string fn = f.name ?? string.Empty;
                bool isBold = fn.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              fn.IndexOf("Heavy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              fn.IndexOf("Black", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isLight = fn.IndexOf("Thin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               fn.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               fn.IndexOf("Regular", StringComparison.OrdinalIgnoreCase) >= 0;

                if (isLight && !isBold)
                {
                    bestLight = f;
                    break;
                }
                if (!isBold && bestAny == null)
                    bestAny = f;
                else if (bestAny == null)
                    bestAny = f;
            }

            if (bestLight != null) { _cachedFontLang = lang; return _cachedUniformFont = bestLight; }
            if (bestAny != null) { _cachedFontLang = lang; return _cachedUniformFont = bestAny; }
            if (TMP_Settings.defaultFontAsset != null && FontHasAllGlyphs(TMP_Settings.defaultFontAsset, glyphs))
            {
                _cachedFontLang = lang;
                return _cachedUniformFont = TMP_Settings.defaultFontAsset;
            }
            return leftFont ?? refFont;
        }

        private static bool FontHasAllGlyphs(TMP_FontAsset? font, string glyphs)
        {
            if (font == null) return false;
            try
            {
                if (font.atlasPopulationMode == AtlasPopulationMode.Dynamic)
                    font.TryAddCharacters(glyphs, out string _);
                return font.HasCharacters(glyphs, out _, searchFallbacks: false, tryAddCharacter: false);
            }
            catch
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(ExtractVideoMachine), "ExtractVideo")]
    internal static class ExtractVideoProgressStartPatch
    {
        private static void Prefix(ExtractVideoMachine __instance, VideoHandle handle)
        {
            VideoExtractionProgress.OnExtractStarted(__instance, handle);
        }
    }

    [HarmonyPatch(typeof(ExtractVideoMachine), "Update")]
    internal static class ExtractVideoProgressUpdatePatch
    {
        private static void Postfix(ExtractVideoMachine __instance)
        {
            VideoExtractionProgress.TickMachine(__instance);
        }
    }
}
