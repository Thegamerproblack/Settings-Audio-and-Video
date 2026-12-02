using System;
using System.Text;
using CurvedUI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Overlay minimalista opcional (0 GC alloc por frame):
    ///  1. Contador FPS / Frametime (ms) / 1% Low (esquina superior izquierda).
    ///  2. Medidor de microfono en vivo post-boost / post-gate (esquina inferior izquierda).
    ///  3. Indicador visual de sonido fuerte cercano (parte superior central, accesibilidad).
    /// Solo corre Update cuando al menos uno de los tres esta activado.
    /// </summary>
    internal sealed class HudOverlay : MonoBehaviour
    {
        private static HudOverlay? _instance;

        // Datos compartidos desde hilos de audio (volatiles, sin locks)
        private static volatile float _pendingMicPeak;
        private static volatile float _pendingLoudPeak;

        // Promedio simple de FPS (sin 1% low ni asignaciones)
        private float _fpsSumDt;
        private int _fpsFrameCount;
        private float _fpsRefreshTimer;
        private readonly StringBuilder _sb = new StringBuilder(64);

        // Estado suavizado de mic y alerta de sonido fuerte
        private float _micDisplay;
        private float _micClipHold;
        private float _loudHold;

        // Referencias UI
        private GameObject _fpsPanel = null!;
        private TMP_Text _fpsText = null!;

        // Version integrada en el casco (curva, arriba de ESTADO) cuando estamos en partida
        private GameObject? _helmetFpsPanel;
        private TMP_Text? _helmetFpsText;
        private CurvedUITMP? _helmetFpsCurvedTmp;
        private RectTransform? _helmetFpsHeaderRef;

        private GameObject _micPanel = null!;
        private Image _micFill = null!;
        private TMP_Text _micLabel = null!;

        private GameObject _loudPanel = null!;
        private Image _loudBg = null!;
        private TMP_Text _loudText = null!;

        private GameObject _mutedPanel = null!;
        private TMP_Text _mutedText = null!;

        // Badge de bateria de la linterna integrado dentro del HotbarUI nativo del casco
        // (borde amarillento igual al inventario, interior transparente, sin barra, junto a "INVENTARIO")
        private static readonly AccessTools.FieldRef<UserInterface, HotbarUI?> HotbarUiRef =
            AccessTools.FieldRefAccess<UserInterface, HotbarUI?>("hotbarUI");
        private static readonly AccessTools.FieldRef<HotbarUI, HotbarSlotUI[]?> HotbarSlotsRef =
            AccessTools.FieldRefAccess<HotbarUI, HotbarSlotUI[]?>("slots");
        private static readonly AccessTools.FieldRef<HotbarSlotUI, TextMeshProUGUI?> SlotKeybindRef =
            AccessTools.FieldRefAccess<HotbarSlotUI, TextMeshProUGUI?>("m_keybind");
        private static readonly AccessTools.FieldRef<HotbarSlotUI, Image?> SlotIconRef =
            AccessTools.FieldRefAccess<HotbarSlotUI, Image?>("m_icon");

        private GameObject? _shoulderPanel;
        private Image? _shoulderBorder;
        private TMP_Text? _shoulderLabel;
        private CurvedUITMP? _shoulderCurvedTmp;
        private HotbarUI? _shoulderAttachedHotbar;
        private Color _shoulderBaseColor = new Color(0.98f, 0.86f, 0.42f, 1f);
        private int _lastShoulderPct = -1;
        private bool _lastShoulderOn;
        private bool _lastShoulderCharging;
        private KeyCode _lastShoulderKey = KeyCode.None;

        private static readonly Color MicGreen = new Color(0.20f, 0.82f, 0.42f, 1f);
        private static readonly Color MicYellow = new Color(0.95f, 0.78f, 0.18f, 1f);
        private static readonly Color MicRed = new Color(0.95f, 0.25f, 0.22f, 1f);
        private static readonly Color ChargeCyan = new Color(0.35f, 0.92f, 0.78f, 1f);

        public static void ReportMicPeak(float peak)
        {
            if (peak > _pendingMicPeak)
                _pendingMicPeak = peak;
        }

        public static void ReportMasterPeak(float peak)
        {
            if (peak > _pendingLoudPeak)
                _pendingLoudPeak = peak;
        }

        public static void RefreshVisibility()
        {
            bool fpsOn = ModConfig.ShowFpsHud != null && ModConfig.ShowFpsHud.Value;
            bool micOn = ModConfig.ShowMicMeter != null && ModConfig.ShowMicMeter.Value;
            bool alertOn = ModConfig.ShowLoudSoundAlert != null && ModConfig.ShowLoudSoundAlert.Value;
            bool shoulderOn = ModConfig.ShowShoulderBatteryHud != null && ModConfig.ShowShoulderBatteryHud.Value && ShoulderFlashlight.HasMounted;
            bool mutedOn = MicMuteController.IsMuted;

            bool needUpdate = fpsOn || micOn || alertOn || shoulderOn;
            if (!needUpdate && !mutedOn)
            {
                if (_instance != null)
                {
                    _instance._fpsPanel.SetActive(false);
                    if (_instance._helmetFpsPanel != null)
                        _instance._helmetFpsPanel.SetActive(false);
                    _instance._micPanel.SetActive(false);
                    _instance._loudPanel.SetActive(false);
                    _instance._mutedPanel.SetActive(false);
                    if (_instance._shoulderPanel != null)
                        _instance._shoulderPanel.SetActive(false);
                    _instance.enabled = false;
                }
                TrueScoreUiViewsPatch.SetFpsHudOffsetActive(false);
                return;
            }

            EnsureInstance();
            if (_instance == null) return;

            if (fpsOn)
            {
                GpuMonitor.EnsureStarted();
                _instance.SyncFpsOverlayContainer();
            }
            else
            {
                _instance._fpsPanel.SetActive(false);
                if (_instance._helmetFpsPanel != null)
                    _instance._helmetFpsPanel.SetActive(false);
                TrueScoreUiViewsPatch.SetFpsHudOffsetActive(false);
            }
            _instance._micPanel.SetActive(micOn);
            if (shoulderOn)
            {
                _instance._lastShoulderPct = -1; // Forzar refresco inmediato al mostrarse
                _instance.EnsureShoulderBadgeAttached();
                if (_instance._shoulderPanel != null)
                    _instance._shoulderPanel.SetActive(true);
            }
            else if (_instance._shoulderPanel != null)
            {
                _instance._shoulderPanel.SetActive(false);
            }
            if (!alertOn)
                _instance._loudPanel.SetActive(false);

            _instance._mutedPanel.SetActive(mutedOn);
            if (mutedOn)
            {
                KeyCode key = ModConfig.MicMuteKey != null ? ModConfig.MicMuteKey.Value : KeyCode.M;
                _instance._mutedText.SetText($"MIC MUTED [{key}]");
                var rt = (RectTransform)_instance._mutedPanel.transform;
                rt.anchoredPosition = new Vector2(18f, micOn ? 58f : 18f);
            }

            // Si solo esta el cartel estatico de MIC MUTED, no hace falta correr Update()
            _instance.enabled = needUpdate;
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;

            var go = new GameObject("CWMod_HudCanvas", typeof(RectTransform));
            DontDestroyOnLoad(go);

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var hud = go.AddComponent<HudOverlay>();
            hud.BuildFpsWidget(go.transform);
            hud.BuildMicWidget(go.transform);
            hud.BuildLoudAlertWidget(go.transform);
            hud.BuildMicMutedWidget(go.transform);
            _instance = hud;
        }

        private void BuildFpsWidget(Transform root)
        {
            _fpsPanel = CreatePillPanel("FpsPanel", root, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(16f, -16f), new Vector2(290f, 34f), new Color(0.06f, 0.07f, 0.10f, 0.78f));

            var txtGo = new GameObject("Text", typeof(RectTransform));
            txtGo.transform.SetParent(_fpsPanel.transform, false);
            var rt = (RectTransform)txtGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(12f, 0f);
            rt.offsetMax = new Vector2(-12f, 0f);

            _fpsText = txtGo.AddComponent<TextMeshProUGUI>();
            _fpsText.fontSize = 16f;
            _fpsText.fontStyle = FontStyles.Bold;
            _fpsText.alignment = TextAlignmentOptions.MidlineLeft;
            _fpsText.color = new Color(0.92f, 0.96f, 1f, 0.96f);
            _fpsText.raycastTarget = false;
            _fpsText.SetText("FPS --");
            _fpsPanel.SetActive(false);
        }

        private void BuildMicWidget(Transform root)
        {
            _micPanel = CreatePillPanel("MicPanel", root, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(0f, 0f), new Vector2(18f, 18f), new Vector2(220f, 34f), new Color(0.06f, 0.07f, 0.10f, 0.78f));

            var lblGo = new GameObject("Label", typeof(RectTransform));
            lblGo.transform.SetParent(_micPanel.transform, false);
            var lblRt = (RectTransform)lblGo.transform;
            lblRt.anchorMin = new Vector2(0f, 0f);
            lblRt.anchorMax = new Vector2(0f, 1f);
            lblRt.pivot = new Vector2(0f, 0.5f);
            lblRt.anchoredPosition = new Vector2(10f, 0f);
            lblRt.sizeDelta = new Vector2(46f, 0f);

            _micLabel = lblGo.AddComponent<TextMeshProUGUI>();
            _micLabel.fontSize = 14f;
            _micLabel.fontStyle = FontStyles.Bold;
            _micLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _micLabel.color = new Color(0.9f, 0.93f, 0.98f, 1f);
            _micLabel.raycastTarget = false;
            _micLabel.SetText("MIC");

            var trackGo = new GameObject("Track", typeof(RectTransform));
            trackGo.transform.SetParent(_micPanel.transform, false);
            var trackRt = (RectTransform)trackGo.transform;
            trackRt.anchorMin = new Vector2(0f, 0.5f);
            trackRt.anchorMax = new Vector2(1f, 0.5f);
            trackRt.offsetMin = new Vector2(58f, -6f);
            trackRt.offsetMax = new Vector2(-12f, 6f);

            var trackImg = trackGo.AddComponent<Image>();
            trackImg.sprite = SwitchSprites.Pill;
            trackImg.type = Image.Type.Sliced;
            trackImg.color = new Color(0.22f, 0.24f, 0.28f, 1f);
            trackImg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(trackGo.transform, false);
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            _micFill = fillGo.AddComponent<Image>();
            _micFill.sprite = SwitchSprites.Pill;
            _micFill.type = Image.Type.Sliced;
            _micFill.color = MicGreen;
            _micFill.raycastTarget = false;

            _micPanel.SetActive(false);
        }

        private void BuildLoudAlertWidget(Transform root)
        {
            _loudPanel = CreatePillPanel("LoudAlertPanel", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(210f, 34f), new Color(0.85f, 0.28f, 0.14f, 0.88f));
            _loudBg = _loudPanel.GetComponent<Image>();

            var txtGo = new GameObject("Text", typeof(RectTransform));
            txtGo.transform.SetParent(_loudPanel.transform, false);
            var rt = (RectTransform)txtGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _loudText = txtGo.AddComponent<TextMeshProUGUI>();
            _loudText.fontSize = 15f;
            _loudText.fontStyle = FontStyles.Bold;
            _loudText.alignment = TextAlignmentOptions.Center;
            _loudText.color = Color.white;
            _loudText.raycastTarget = false;
            _loudText.SetText("! LOUD SOUND !");
            _loudPanel.SetActive(false);
        }

        private void BuildMicMutedWidget(Transform root)
        {
            _mutedPanel = CreatePillPanel("MicMutedPanel", root, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(0f, 0f), new Vector2(18f, 18f), new Vector2(168f, 32f), new Color(0.76f, 0.14f, 0.14f, 0.90f));

            var txtGo = new GameObject("Text", typeof(RectTransform));
            txtGo.transform.SetParent(_mutedPanel.transform, false);
            var rt = (RectTransform)txtGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _mutedText = txtGo.AddComponent<TextMeshProUGUI>();
            _mutedText.fontSize = 14f;
            _mutedText.fontStyle = FontStyles.Bold;
            _mutedText.alignment = TextAlignmentOptions.Center;
            _mutedText.color = Color.white;
            _mutedText.raycastTarget = false;
            _mutedText.SetText("MIC MUTED [M]");
            _mutedPanel.SetActive(false);
        }

        private void EnsureShoulderBadgeAttached()
        {
            UserInterface? ui = UserInterface.Instance;
            if (ui == null) return;

            HotbarUI? hotbar = HotbarUiRef(ui);
            if (hotbar == null || !hotbar.gameObject.activeInHierarchy) return;

            if (_shoulderPanel != null && _shoulderAttachedHotbar == hotbar)
                return;

            if (_shoulderPanel != null)
            {
                Destroy(_shoulderPanel);
                _shoulderPanel = null;
                _shoulderBorder = null;
                _shoulderLabel = null;
                _shoulderCurvedTmp = null;
            }

            HotbarSlotUI[]? slots = HotbarSlotsRef(hotbar);
            if (slots == null || slots.Length < 2 || slots[0] == null || slots[1] == null)
                return;

            Transform containerTr = hotbar.transform.parent != null ? hotbar.transform.parent : hotbar.transform;
            if (!(containerTr is RectTransform container))
                return;

            // Forzar layout antes de medir esquinas: en el 1er frame de carga de escena,
            // el HorizontalLayoutGroup del Hotbar todavia puede tener slots apilados en (0,0).
            Canvas.ForceUpdateCanvases();
            if (hotbar.transform is RectTransform hotbarRt)
                LayoutRebuilder.ForceRebuildLayoutImmediate(hotbarRt);

            // Calcular esquinas de slot 0 (1er hueco) y slot 1 (2do hueco) en coordenadas locales de container
            Vector3[] c0 = new Vector3[4];
            Vector3[] c1 = new Vector3[4];
            ((RectTransform)slots[0].transform).GetWorldCorners(c0);
            ((RectTransform)slots[1].transform).GetWorldCorners(c1);

            Vector3 s0BL = container.InverseTransformPoint(c0[0]);
            Vector3 s0TL = container.InverseTransformPoint(c0[1]);
            Vector3 s0TR = container.InverseTransformPoint(c0[2]);
            Vector3 s1TR = container.InverseTransformPoint(c1[2]);

            float measuredSlotW = Mathf.Abs(s0TR.x - s0BL.x);
            float measuredSpanW = Mathf.Abs(s1TR.x - s0BL.x);
            // Si los 2 primeros huecos aun no estan desplegados uno al lado del otro, reintentar en el proximo frame
            if (measuredSlotW < 35f || measuredSpanW < measuredSlotW * 1.4f)
                return;

            // Buscar el texto nativo "INVENTARIO" / "INVENTORY" justo encima de los slots (ignorando "$ 490" / "21550 MC")
            TextMeshProUGUI? invTitle = FindInventoryTitleText(container, slots, s0TL.y);

            // Tomar fuente y color amarillento exactos del HUD nativo de inventario
            TextMeshProUGUI? styleSrc = invTitle ?? SlotKeybindRef(slots[0]);
            Color nativeColor = ResolveInventoryAccentColor(invTitle, slots[0]);
            _shoulderBaseColor = nativeColor;

            float s0Left = s0BL.x;
            float s0Top = s0TL.y;
            float slotW = Mathf.Max(40f, measuredSlotW);
            float s1Right = s1TR.x;

            float badgeW = Mathf.Clamp((s1Right - s0Left) * 0.68f, 108f, 154f);
            float badgeH = 26f;
            float centerY = s0Top + badgeH * 0.5f + 8f;
            float centerX = s0Left + badgeW * 0.5f - slotW * 0.08f;

            if (invTitle != null)
            {
                invTitle.ForceMeshUpdate();
                Vector3[] tc = new Vector3[4];
                ((RectTransform)invTitle.transform).GetWorldCorners(tc);
                Vector3 tBL = container.InverseTransformPoint(tc[0]);
                Vector3 tTL = container.InverseTransformPoint(tc[1]);
                Vector3 tTR = container.InverseTransformPoint(tc[2]);

                float titleCenterY = (tBL.y + tTL.y) * 0.5f;
                float titleH = Mathf.Abs(tTL.y - tBL.y);
                badgeH = Mathf.Clamp(titleH * 1.38f, 30f, 40f);
                centerY = Mathf.Max(titleCenterY + 2f, s0Top + badgeH * 0.5f + 7f);

                // Determinar borde izquierdo real del texto visible ("INVENTARIO")
                float rectW = Mathf.Abs(tTR.x - tBL.x);
                float visW = Mathf.Min(rectW, Mathf.Max(invTitle.preferredWidth, invTitle.renderedWidth));
                float textLeftX;
                if (invTitle.alignment == TextAlignmentOptions.Left ||
                    invTitle.alignment == TextAlignmentOptions.MidlineLeft ||
                    invTitle.alignment == TextAlignmentOptions.TopLeft ||
                    invTitle.alignment == TextAlignmentOptions.BottomLeft)
                {
                    textLeftX = tBL.x;
                }
                else if (invTitle.alignment == TextAlignmentOptions.Right ||
                         invTitle.alignment == TextAlignmentOptions.MidlineRight ||
                         invTitle.alignment == TextAlignmentOptions.TopRight ||
                         invTitle.alignment == TextAlignmentOptions.BottomRight)
                {
                    textLeftX = tTR.x - visW;
                }
                else
                {
                    textLeftX = (tBL.x + tTR.x) * 0.5f - visW * 0.5f;
                }

                // Colocar justo a la izquierda de la palabra INVENTARIO, arriba del 1er y 2do hueco,
                // permitiendo sobresalir solo un poco a la izquierda del 1er hueco si hace falta
                float desiredRight = textLeftX - 10f;
                float minCenterX = s0Left - slotW * 0.35f + badgeW * 0.5f;
                float maxCenterX = s1Right - badgeW * 0.5f;
                centerX = Mathf.Clamp(desiredRight - badgeW * 0.5f, minCenterX, Mathf.Max(minCenterX, maxCenterX));
            }

            var go = new GameObject("CWMod_ShoulderBatteryBadge", typeof(RectTransform));
            go.layer = container.gameObject.layer;
            go.transform.SetParent(container, false);

            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(badgeW, badgeH);
            rt.localPosition = new Vector3(centerX, centerY, 0f);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;

            // Marco fino amarillento igual al inventario, interior 100% transparente
            var borderImg = go.AddComponent<Image>();
            borderImg.sprite = SwitchSprites.OutlineBox;
            borderImg.type = Image.Type.Sliced;
            borderImg.pixelsPerUnitMultiplier = 1.6f;
            borderImg.color = nativeColor;
            borderImg.raycastTarget = false;

            bool hasCurvedUi = container.GetComponentInParent<CurvedUISettings>() != null;
            if (hasCurvedUi)
                go.AddComponent<CurvedUIVertexEffect>();

            // Clonar directamente el TextMeshProUGUI nativo ("INVENTARIO" o keybind del slot)
            // para heredar exactamente su shader CurvedUI, layer, material, fuente y renderizado.
            GameObject txtGo;
            TextMeshProUGUI tmp;
            CurvedUITMP? ctmp = null;

            if (styleSrc != null)
            {
                txtGo = Instantiate(styleSrc.gameObject, go.transform, false);
                txtGo.name = "Text";
                txtGo.layer = container.gameObject.layer;
                // Destruir hijos o scripts extra (como LocalizeStringEvent) para que nada pise nuestro texto
                for (int i = txtGo.transform.childCount - 1; i >= 0; i--)
                    Destroy(txtGo.transform.GetChild(i).gameObject);

                foreach (Component comp in txtGo.GetComponents<Component>())
                {
                    if (comp == null || comp is RectTransform || comp is CanvasRenderer ||
                        comp is TextMeshProUGUI || comp is CurvedUITMP || comp is CurvedUIVertexEffect)
                        continue;
                    Destroy(comp);
                }

                tmp = txtGo.GetComponent<TextMeshProUGUI>();
                if (hasCurvedUi && txtGo.GetComponent<CurvedUIVertexEffect>() == null)
                    txtGo.AddComponent<CurvedUIVertexEffect>();
                ctmp = txtGo.GetComponent<CurvedUITMP>();
                if (hasCurvedUi && ctmp == null)
                    ctmp = txtGo.AddComponent<CurvedUITMP>();
            }
            else
            {
                txtGo = new GameObject("Text", typeof(RectTransform));
                txtGo.layer = container.gameObject.layer;
                txtGo.transform.SetParent(go.transform, false);
                tmp = txtGo.AddComponent<TextMeshProUGUI>();
                if (hasCurvedUi)
                {
                    txtGo.AddComponent<CurvedUIVertexEffect>();
                    ctmp = txtGo.AddComponent<CurvedUITMP>();
                }
            }

            var txtRt = (RectTransform)txtGo.transform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.pivot = new Vector2(0.5f, 0.5f);
            txtRt.offsetMin = new Vector2(8f, 3f);
            txtRt.offsetMax = new Vector2(-8f, -3f);
            txtRt.localPosition = new Vector3(txtRt.localPosition.x, txtRt.localPosition.y, 0f);
            txtRt.localScale = Vector3.one;
            txtRt.localRotation = Quaternion.identity;

            tmp.enabled = true;
            tmp.margin = Vector4.zero;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 9f;
            tmp.fontSizeMax = styleSrc != null ? Mathf.Clamp(styleSrc.fontSize * 0.84f, 12f, 18f) : 14f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = nativeColor;
            tmp.raycastTarget = false;
            tmp.SetText("[F] ON 100%");
            tmp.ForceMeshUpdate(true, true);

            _shoulderPanel = go;
            _shoulderBorder = borderImg;
            _shoulderLabel = tmp;
            _shoulderCurvedTmp = ctmp;
            _shoulderAttachedHotbar = hotbar;
            _lastShoulderPct = -1;

            HudFovScalePatch.RefreshCurvedTmp(ctmp);
            HudFovScalePatch.InvalidateCache();
        }

        private static TextMeshProUGUI? FindInventoryTitleText(Transform container, HotbarSlotUI[] slots, float slotTopY)
        {
            TextMeshProUGUI[] texts = container.GetComponentsInChildren<TextMeshProUGUI>(true);
            TextMeshProUGUI? best = null;
            float bestDy = float.MaxValue;
            Vector3[] corners = new Vector3[4];

            for (int i = 0; i < texts.Length; i++)
            {
                TextMeshProUGUI t = texts[i];
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                if (t.name == "Text" && t.transform.parent != null && t.transform.parent.name == "CWMod_ShoulderBatteryBadge")
                    continue;

                bool insideSlot = false;
                for (int s = 0; s < slots.Length; s++)
                {
                    if (slots[s] != null && t.transform.IsChildOf(slots[s].transform))
                    {
                        insideSlot = true;
                        break;
                    }
                }
                if (insideSlot) continue;

                string txt = t.text;
                if (string.IsNullOrWhiteSpace(txt) || txt.Length < 4) continue;
                // Ignorar contadores de dinero ("$ 490") y MetaCoins ("21550 MC") que viven mas arriba
                if (txt.IndexOf('$') >= 0 || txt.IndexOf("MC", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                t.rectTransform.GetWorldCorners(corners);
                float midY = (container.InverseTransformPoint(corners[0]).y + container.InverseTransformPoint(corners[1]).y) * 0.5f;
                float dy = midY - slotTopY;
                if (dy >= -15f && dy < 120f && Mathf.Abs(dy) < bestDy)
                {
                    bestDy = Mathf.Abs(dy);
                    best = t;
                }
            }
            return best;
        }

        private static Color ResolveInventoryAccentColor(TextMeshProUGUI? invTitle, HotbarSlotUI slot0)
        {
            // Preferir el color del texto de "INVENTARIO" si tiene tinte amarillento/crema nativo
            if (invTitle != null && invTitle.color.a > 0.2f)
            {
                Color c = invTitle.color;
                c.a = 1f;
                return c;
            }

            // Si no, buscar el color del borde/marco del primer slot
            Image? icon = SlotIconRef(slot0);
            Image[] imgs = slot0.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < imgs.Length; i++)
            {
                Image img = imgs[i];
                if (img == null || img == icon || img.color.a < 0.25f) continue;
                if (img.color.r > 0.5f && img.color.g > 0.45f)
                {
                    Color c = img.color;
                    c.a = 1f;
                    return c;
                }
            }

            return new Color(0.98f, 0.86f, 0.42f, 1f);
        }

        private static GameObject CreatePillPanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.sprite = SwitchSprites.Pill;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 2f;
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (ModConfig.ShowFpsHud.Value)
                UpdateFps(dt);

            if (ModConfig.ShowMicMeter.Value)
                UpdateMic(dt);

            if (ModConfig.ShowLoudSoundAlert.Value)
                UpdateLoudAlert(dt);

            if (ModConfig.ShowShoulderBatteryHud.Value && ShoulderFlashlight.HasMounted)
                UpdateShoulderBattery();
        }

        private void SyncFpsOverlayContainer()
        {
            RectTransform? headerRt = TrueScoreUiViewsPatch.StatusHeaderRt;
            Transform? container = TrueScoreUiViewsPatch.StatusContainer;

            // Si estamos en partida con el casco visible, montar el contador FPS/GPU curvo arriba de ESTADO
            // y desplazar ligeramente hacia abajo todo el bloque de ESTADO para que nada se corte arriba.
            if (headerRt != null && container != null && headerRt.gameObject.activeInHierarchy)
            {
                if (_helmetFpsPanel == null || _helmetFpsHeaderRef != headerRt)
                    BuildHelmetFpsBadge(container, headerRt, TrueScoreUiViewsPatch.StatusHeaderTmp);

                if (_helmetFpsPanel != null)
                {
                    if (!_helmetFpsPanel.activeSelf) _helmetFpsPanel.SetActive(true);
                    if (_fpsPanel.activeSelf) _fpsPanel.SetActive(false);
                    TrueScoreUiViewsPatch.SetFpsHudOffsetActive(true);
                    return;
                }
            }

            // En el menu principal (sin casco), usar el overlay plano normal arriba a la izquierda
            TrueScoreUiViewsPatch.SetFpsHudOffsetActive(false);
            if (_helmetFpsPanel != null && _helmetFpsPanel.activeSelf)
                _helmetFpsPanel.SetActive(false);
            if (!_fpsPanel.activeSelf)
                _fpsPanel.SetActive(true);
        }

        internal static void InvalidateHelmetFpsBadge()
        {
            if (_instance == null) return;
            if (_instance._helmetFpsPanel != null)
            {
                Destroy(_instance._helmetFpsPanel);
                _instance._helmetFpsPanel = null;
                _instance._helmetFpsText = null;
                _instance._helmetFpsCurvedTmp = null;
            }
            _instance._helmetFpsHeaderRef = null;
        }

        private void BuildHelmetFpsBadge(Transform container, RectTransform headerRt, TextMeshProUGUI? styleSrc)
        {
            if (_helmetFpsPanel != null)
            {
                Destroy(_helmetFpsPanel);
                _helmetFpsPanel = null;
                _helmetFpsText = null;
                _helmetFpsCurvedTmp = null;
                _helmetFpsHeaderRef = null;
            }

            // Esperar a que "ESTADO" / "STATUS" / "СТАТУС" tenga malla real generada (evita usar el RectTransform
            // que trae ~40px de padding vacio arriba y hacia saltar el badge fuera del borde superior del visor).
            if (styleSrc == null)
                return;

            styleSrc.ForceMeshUpdate(true, true);
            Bounds tb = styleSrc.textBounds;
            if (tb.size.x <= 5f || tb.size.y <= 5f)
                return;

            // Posicionar ARRIBA de "ESTADO" alineado a su borde izquierdo usando textBounds reales;
            // TrueScoreUiViewsPatch.SetFpsHudOffsetActive(true) baja todo el bloque NextStep (-42px)
            // para que el borde superior del badge ocupe exactamente el lugar original de "ESTADO" sin cortarse nunca.
            float badgeW = 252f;
            Vector3 worldTopLeft = headerRt.TransformPoint(new Vector3(tb.min.x, tb.max.y, 0f));
            Vector3 worldBotLeft = headerRt.TransformPoint(new Vector3(tb.min.x, tb.min.y, 0f));
            Vector3 localTopLeft = container.InverseTransformPoint(worldTopLeft);
            float visH = Mathf.Abs(localTopLeft.y - container.InverseTransformPoint(worldBotLeft).y);
            float badgeH = Mathf.Clamp(visH * 1.30f, 24f, 28f);
            float centerX = localTopLeft.x + badgeW * 0.5f;
            float centerY = localTopLeft.y + badgeH * 0.5f + 6f;

            var go = new GameObject("CWMod_HelmetFpsBadge", typeof(RectTransform));
            go.layer = container.gameObject.layer;
            go.transform.SetParent(container, false);

            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(badgeW, badgeH);
            rt.localPosition = new Vector3(centerX, centerY, 0f);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;

            var bg = go.AddComponent<Image>();
            bg.sprite = SwitchSprites.Pill;
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 2f;
            bg.color = new Color(0.06f, 0.07f, 0.09f, 0.72f);
            bg.raycastTarget = false;

            bool hasCurvedUi = container.GetComponentInParent<CurvedUISettings>() != null;
            if (hasCurvedUi)
                go.AddComponent<CurvedUIVertexEffect>();

            GameObject txtGo;
            TextMeshProUGUI tmp;
            CurvedUITMP? ctmp = null;

            if (styleSrc != null)
            {
                txtGo = Instantiate(styleSrc.gameObject, go.transform, false);
                txtGo.name = "Text";
                txtGo.layer = go.layer;
                for (int i = txtGo.transform.childCount - 1; i >= 0; i--)
                    Destroy(txtGo.transform.GetChild(i).gameObject);

                foreach (Component comp in txtGo.GetComponents<Component>())
                {
                    if (comp == null || comp is RectTransform || comp is CanvasRenderer ||
                        comp is TextMeshProUGUI || comp is CurvedUITMP || comp is CurvedUIVertexEffect)
                        continue;
                    Destroy(comp);
                }

                tmp = txtGo.GetComponent<TextMeshProUGUI>();
                if (hasCurvedUi && txtGo.GetComponent<CurvedUIVertexEffect>() == null)
                    txtGo.AddComponent<CurvedUIVertexEffect>();
                ctmp = txtGo.GetComponent<CurvedUITMP>();
                if (hasCurvedUi && ctmp == null)
                    ctmp = txtGo.AddComponent<CurvedUITMP>();
            }
            else
            {
                txtGo = new GameObject("Text", typeof(RectTransform));
                txtGo.layer = go.layer;
                txtGo.transform.SetParent(go.transform, false);
                tmp = txtGo.AddComponent<TextMeshProUGUI>();
                if (hasCurvedUi)
                {
                    txtGo.AddComponent<CurvedUIVertexEffect>();
                    ctmp = txtGo.AddComponent<CurvedUITMP>();
                }
            }

            var txtRt = (RectTransform)txtGo.transform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.pivot = new Vector2(0.5f, 0.5f);
            txtRt.offsetMin = new Vector2(10f, 2f);
            txtRt.offsetMax = new Vector2(-10f, -2f);
            txtRt.localPosition = new Vector3(txtRt.localPosition.x, txtRt.localPosition.y, 0f);
            txtRt.localScale = Vector3.one;
            txtRt.localRotation = Quaternion.identity;

            tmp.enabled = true;
            tmp.margin = Vector4.zero;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 10f;
            tmp.fontSizeMax = 15f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.95f, 0.96f, 0.98f, 0.96f);
            tmp.raycastTarget = false;
            tmp.SetText(_sb.Length > 0 ? _sb.ToString() : "FPS --");
            tmp.ForceMeshUpdate(true, true);

            _helmetFpsPanel = go;
            _helmetFpsText = tmp;
            _helmetFpsCurvedTmp = ctmp;
            _helmetFpsHeaderRef = headerRt;

            HudFovScalePatch.RefreshCurvedTmp(ctmp);
            HudFovScalePatch.InvalidateCache();
        }

        private void UpdateFps(float dt)
        {
            if (dt > 0.0001f && dt < 1f)
            {
                _fpsSumDt += dt;
                _fpsFrameCount++;
            }

            _fpsRefreshTimer += dt;
            if (_fpsRefreshTimer < 0.35f || _fpsFrameCount == 0)
                return;

            SyncFpsOverlayContainer();

            float avgDt = _fpsSumDt / _fpsFrameCount;
            int avgFps = Mathf.RoundToInt(1f / Mathf.Max(avgDt, 0.0001f));
            _fpsSumDt = 0f;
            _fpsFrameCount = 0;
            _fpsRefreshTimer = 0f;

            _sb.Clear();
            _sb.Append(avgFps).Append(" FPS");
            if (GpuMonitor.Available)
            {
                _sb.Append("  |  GPU ")
                   .Append(GpuMonitor.UsagePercent).Append("%  ")
                   .Append(GpuMonitor.TempCelsius).Append("°C");
            }
            else
            {
                int tenths = Mathf.RoundToInt(avgDt * 10000f);
                _sb.Append("  |  ").Append(tenths / 10).Append('.').Append(tenths % 10).Append(" ms");
            }

            if (_helmetFpsPanel != null && _helmetFpsPanel.activeSelf && _helmetFpsText != null)
            {
                _helmetFpsText.SetText(_sb);
                _helmetFpsText.ForceMeshUpdate(true, true);
                HudFovScalePatch.RefreshCurvedTmp(_helmetFpsCurvedTmp);
            }
            else
            {
                _fpsText.SetText(_sb);
            }
        }

        private void UpdateMic(float dt)
        {
            float rawPeak = _pendingMicPeak;
            _pendingMicPeak = 0f;

            // Fallback al nivel del jugador local si Photon Voice no reporto en este frame
            if (rawPeak <= 0.0001f && Player.localPlayer != null && Player.localPlayer.data != null)
                rawPeak = Mathf.Clamp01(Player.localPlayer.data.microphoneValue);

            // Escala logaritmica en dB (-42 dB .. 0 dB) para que hablar normal mueva bien la barra
            float visual = 0f;
            if (rawPeak > 0.0008f)
            {
                float db = 20f * Mathf.Log10(rawPeak);
                visual = Mathf.Clamp01(Mathf.InverseLerp(-42f, 0f, db));
            }

            if (visual > _micDisplay)
                _micDisplay = visual;
            else
                _micDisplay = Mathf.MoveTowards(_micDisplay, visual, dt * 1.8f);

            if (rawPeak >= 0.94f)
                _micClipHold = 0.6f;
            else if (_micClipHold > 0f)
                _micClipHold -= dt;

            RectTransform fillRt = _micFill.rectTransform;
            fillRt.anchorMax = new Vector2(Mathf.Clamp01(_micDisplay), 1f);

            if (_micClipHold > 0f || _micDisplay > 0.88f)
            {
                _micFill.color = MicRed;
                _micLabel.color = MicRed;
            }
            else if (_micDisplay > 0.62f)
            {
                _micFill.color = MicYellow;
                _micLabel.color = Color.white;
            }
            else
            {
                _micFill.color = MicGreen;
                _micLabel.color = Color.white;
            }
        }

        private void UpdateLoudAlert(float dt)
        {
            float peak = _pendingLoudPeak;
            _pendingLoudPeak = 0f;

            if (peak >= 0.62f)
                _loudHold = 0.85f;
            else if (_loudHold > 0f)
                _loudHold -= dt;

            bool show = _loudHold > 0f;
            if (_loudPanel.activeSelf != show)
                _loudPanel.SetActive(show);

            if (show)
            {
                float alpha = Mathf.Clamp01(_loudHold * 1.4f);
                Color bg = _loudBg.color;
                bg.a = 0.85f * alpha;
                _loudBg.color = bg;

                Color tc = _loudText.color;
                tc.a = alpha;
                _loudText.color = tc;
            }
        }

        private void UpdateShoulderBattery()
        {
            if (_shoulderPanel == null)
            {
                EnsureShoulderBadgeAttached();
                if (_shoulderPanel == null)
                    return;
            }

            if (!_shoulderPanel.activeSelf)
                _shoulderPanel.SetActive(true);

            float frac = ShoulderFlashlight.MountedBatteryPercent;
            int pct = Mathf.RoundToInt(frac * 100f);
            bool isOn = ShoulderFlashlight.IsMountedOn;
            bool isCharging = ShoulderFlashlight.IsCharging;
            KeyCode key = ModConfig.ShoulderFlashlightKey != null ? ModConfig.ShoulderFlashlightKey.Value : KeyCode.F;

            bool lowPulse = !isCharging && isOn && pct <= 15 && pct > 0;
            if (!lowPulse && pct == _lastShoulderPct && isOn == _lastShoulderOn &&
                isCharging == _lastShoulderCharging && key == _lastShoulderKey)
                return;

            bool textDirty = pct != _lastShoulderPct || isOn != _lastShoulderOn ||
                             isCharging != _lastShoulderCharging || key != _lastShoulderKey;

            _lastShoulderPct = pct;
            _lastShoulderOn = isOn;
            _lastShoulderCharging = isCharging;
            _lastShoulderKey = key;

            Color accent;
            if (isCharging)
                accent = ChargeCyan;
            else if (lowPulse)
            {
                // Pulso suave entre rojo y naranja para avisar bateria critica (<15%) sin agregar ruido
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7.5f);
                accent = Color.Lerp(new Color(1f, 0.48f, 0.14f, 1f), MicRed, pulse);
            }
            else if (pct <= 15)
                accent = MicRed;
            else if (!isOn)
                accent = new Color(_shoulderBaseColor.r, _shoulderBaseColor.g, _shoulderBaseColor.b, 0.58f);
            else
                accent = _shoulderBaseColor;

            if (_shoulderLabel != null)
            {
                if (textDirty)
                {
                    _sb.Clear();
                    _sb.Append('[').Append(key).Append("] ");
                    if (isCharging)
                        _sb.Append("CHG ");
                    else if (pct <= 0)
                        _sb.Append("LOW ");
                    else
                        _sb.Append(isOn ? "ON " : "OFF ");
                    _sb.Append(pct).Append('%');
                    _shoulderLabel.SetText(_sb);
                }
                _shoulderLabel.color = accent;
                if (textDirty)
                {
                    _shoulderLabel.ForceMeshUpdate(true, true);
                    HudFovScalePatch.RefreshCurvedTmp(_shoulderCurvedTmp);
                }
            }
            if (_shoulderBorder != null)
                _shoulderBorder.color = accent;
        }
    }
}
