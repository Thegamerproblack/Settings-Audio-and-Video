using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zorro.Settings;
using Zorro.Settings.UI;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Sprites procedurales (pildora redondeada y perilla circular) generados una sola vez
    /// para dibujar switches deslizantes nitidos dentro del menu nativo de Unity UI.
    /// </summary>
    internal static class SwitchSprites
    {
        private static Sprite? _pill;
        private static Sprite? _circle;
        private static Sprite? _outlineBox;

        public static Sprite Pill => _pill ??= CreatePill(96, 40);
        public static Sprite Circle => _circle ??= CreateCircle(40);
        public static Sprite OutlineBox => _outlineBox ??= CreateOutlineBox(64, 64, 9f, 3f);

        private static Sprite CreateOutlineBox(int w, int h, float cornerRadius, float thickness)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            float halfW = (w - 2f) * 0.5f;
            float halfH = (h - 2f) * 0.5f;
            float cx = (w - 1f) * 0.5f;
            float cy = (h - 1f) * 0.5f;
            float r = Mathf.Min(cornerRadius, Mathf.Min(halfW, halfH) - 1f);

            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float py = Mathf.Abs(y - cy) - (halfH - r);
                for (int x = 0; x < w; x++)
                {
                    float px = Mathf.Abs(x - cx) - (halfW - r);
                    float qx = Mathf.Max(px, 0f);
                    float qy = Mathf.Max(py, 0f);
                    float sd = Mathf.Sqrt(qx * qx + qy * qy) + Mathf.Min(Mathf.Max(px, py), 0f) - r;

                    // Solo dibuja el borde exterior (interior 100% transparente)
                    float outerAlpha = Mathf.Clamp01(-sd + 0.5f);
                    float innerCut = Mathf.Clamp01(-(sd + thickness) + 0.5f);
                    float alpha = Mathf.Clamp01(outerAlpha - innerCut);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int border = Mathf.CeilToInt(cornerRadius + thickness + 2f);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        private static Sprite CreatePill(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            float r = (h - 2) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float leftCx = r + 1f;
            float rightCx = w - 1f - r - 1f;

            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float dy = y - cy;
                for (int x = 0; x < w; x++)
                {
                    float dx = x < leftCx ? (x - leftCx) : (x > rightCx ? (x - rightCx) : 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(r - dist + 0.75f);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int border = h / 2;
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        private static Sprite CreateCircle(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            float c = (size - 1) * 0.5f;
            float r = c - 1f;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float dy = y - c;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(r - dist + 0.75f);
                    byte shade = (byte)Mathf.Lerp(232f, 255f, (float)y / (size - 1));
                    pixels[y * size + x] = new Color32(shade, shade, shade, (byte)(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }

    // ------------------------------------------------------------------
    // 1. Switches deslizantes ON/OFF y botones pildora
    // ------------------------------------------------------------------

    internal sealed class SwitchVisual : MonoBehaviour
    {
        private static readonly Color OnColor = new Color(0.18f, 0.76f, 0.39f, 1f);
        private static readonly Color OffColor = new Color(0.28f, 0.29f, 0.33f, 1f);
        private static readonly Color ButtonColor = new Color(0.19f, 0.48f, 0.88f, 1f);
        private static readonly Color ButtonFlash = new Color(0.32f, 0.65f, 1.00f, 1f);

        private const float TrackWidth = 96f;
        private const float TrackHeight = 36f;
        private const float KnobSize = 28f;
        private const float KnobPad = 4f;
        private const float AnimSpeed = 14f;

        public Toggle Toggle = null!;
        public Image? Track;
        public RectTransform? KnobRect;
        public Image? KnobImage;
        public TMP_Text? Label;
        public RectTransform? LabelRect;
        public string? ButtonLabel;

        private float _t;
        private float _flash;

        public void Configure(string? buttonLabel)
        {
            ButtonLabel = buttonLabel;
            bool isButton = ButtonLabel != null;

            if (KnobImage != null)
                KnobImage.enabled = !isButton;

            if (isButton)
            {
                _t = 0f;
                if (Track != null) Track.color = ButtonColor;
                if (Label != null)
                {
                    Label.text = ButtonLabel;
                    Label.alignment = TextAlignmentOptions.Center;
                }
                if (LabelRect != null)
                {
                    LabelRect.offsetMin = Vector2.zero;
                    LabelRect.offsetMax = Vector2.zero;
                }
            }
            else
            {
                _t = Toggle.isOn ? 1f : 0f;
                ApplySwitchState(_t, Toggle.isOn);
            }

            enabled = false;
        }

        public void OnValueChanged(bool isOn)
        {
            if (ButtonLabel != null)
            {
                if (isOn)
                {
                    Toggle.SetIsOnWithoutNotify(false);
                    _flash = 1f;
                    if (Track != null) Track.color = ButtonFlash;
                    enabled = true;
                }
                return;
            }

            enabled = true;
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (ButtonLabel != null)
            {
                _flash = Mathf.MoveTowards(_flash, 0f, dt * 4f);
                if (Track != null) Track.color = Color.Lerp(ButtonColor, ButtonFlash, _flash);
                if (_flash <= 0.001f) enabled = false;
                return;
            }

            float target = Toggle.isOn ? 1f : 0f;
            _t = Mathf.MoveTowards(_t, target, dt * AnimSpeed);
            ApplySwitchState(_t, Toggle.isOn);

            if (Mathf.Abs(_t - target) <= 0.001f)
            {
                _t = target;
                ApplySwitchState(_t, Toggle.isOn);
                enabled = false;
            }
        }

        private void ApplySwitchState(float t, bool isOn)
        {
            if (Track != null)
                Track.color = Color.Lerp(OffColor, OnColor, t);

            if (KnobRect != null)
            {
                float halfTravel = (TrackWidth - KnobSize) * 0.5f - KnobPad;
                float s = t * t * (3f - 2f * t);
                KnobRect.anchoredPosition = new Vector2(Mathf.Lerp(-halfTravel, halfTravel, s), 0f);
            }

            if (Label != null && LabelRect != null)
            {
                Label.text = isOn ? "ON" : "OFF";
                Label.alignment = TextAlignmentOptions.Center;
                if (isOn)
                {
                    LabelRect.offsetMin = new Vector2(8f, 0f);
                    LabelRect.offsetMax = new Vector2(-(KnobSize + KnobPad + 2f), 0f);
                }
                else
                {
                    LabelRect.offsetMin = new Vector2(KnobSize + KnobPad + 2f, 0f);
                    LabelRect.offsetMax = new Vector2(-8f, 0f);
                }
            }
        }

        public static SwitchVisual Build(Toggle toggle)
        {
            var vis = toggle.gameObject.AddComponent<SwitchVisual>();
            vis.Toggle = toggle;

            if (toggle.transform is RectTransform toggleRt)
            {
                toggleRt.localScale = Vector3.one;
                toggleRt.sizeDelta = new Vector2(TrackWidth, TrackHeight);
            }

            var layout = toggle.GetComponent<LayoutElement>() ?? toggle.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = TrackWidth;
            layout.preferredWidth = TrackWidth;
            layout.minHeight = TrackHeight;
            layout.preferredHeight = TrackHeight;

            if (toggle.graphic != null)
                toggle.graphic.enabled = false;

            Image? bg = toggle.targetGraphic as Image;
            if (bg != null)
            {
                bg.sprite = SwitchSprites.Pill;
                bg.type = Image.Type.Sliced;
                bg.pixelsPerUnitMultiplier = 1f;
                if (bg.transform is RectTransform bgRt && bg.transform != toggle.transform)
                {
                    bgRt.anchorMin = Vector2.zero;
                    bgRt.anchorMax = Vector2.one;
                    bgRt.offsetMin = Vector2.zero;
                    bgRt.offsetMax = Vector2.zero;
                }
                vis.Track = bg;
            }

            var colors = toggle.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.92f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            toggle.colors = colors;

            var labelGo = new GameObject("SwitchLabel", typeof(RectTransform));
            labelGo.transform.SetParent(toggle.transform, false);
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            var label = labelGo.AddComponent<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = 15f;
            label.fontStyle = FontStyles.Bold;
            label.color = Color.white;
            label.raycastTarget = false;
            vis.Label = label;
            vis.LabelRect = labelRt;

            var knobGo = new GameObject("SwitchKnob", typeof(RectTransform));
            knobGo.transform.SetParent(toggle.transform, false);
            var knobRt = (RectTransform)knobGo.transform;
            knobRt.anchorMin = new Vector2(0.5f, 0.5f);
            knobRt.anchorMax = new Vector2(0.5f, 0.5f);
            knobRt.pivot = new Vector2(0.5f, 0.5f);
            knobRt.sizeDelta = new Vector2(KnobSize, KnobSize);

            var knobImg = knobGo.AddComponent<Image>();
            knobImg.sprite = SwitchSprites.Circle;
            knobImg.color = Color.white;
            knobImg.raycastTarget = false;
            vis.KnobRect = knobRt;
            vis.KnobImage = knobImg;

            toggle.onValueChanged.AddListener(vis.OnValueChanged);
            return vis;
        }
    }

    [HarmonyPatch(typeof(BoolSettingUI), nameof(BoolSettingUI.Setup))]
    internal static class BoolSettingUiPatch
    {
        private static void Postfix(BoolSettingUI __instance, Setting setting)
        {
            if (!ModConfig.SwitchToggles.Value || __instance == null)
                return;

            try
            {
                Toggle toggle = __instance.toggle;
                if (toggle == null) return;

                SwitchVisual vis = toggle.GetComponent<SwitchVisual>() ?? SwitchVisual.Build(toggle);
                vis.Configure(setting is ActionButtonSetting act ? ModLocale.Tr(act.ButtonLabel) : null);
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"Switch UI: {ex.Message}");
            }
        }
    }

    // ------------------------------------------------------------------
    // 2. Sistema de Tooltips (?): Canvas propio ScreenSpaceOverlay (sortingOrder 32000)
    //    + deteccion geometrica de hover (inmune a raycast bloqueados o masks de ScrollRect).
    // ------------------------------------------------------------------

    internal sealed class TooltipManager : MonoBehaviour
    {
        private static readonly Color BgColor = new Color(0.08f, 0.09f, 0.13f, 0.97f);
        private static readonly Color BorderColor = new Color(0.35f, 0.62f, 0.98f, 0.95f);
        private const float MaxWidth = 360f;
        private const float PadX = 14f;
        private const float PadY = 10f;

        private static TooltipManager? _instance;
        private static readonly List<TooltipBadge> ActiveBadges = new List<TooltipBadge>();

        private RectTransform _canvasRt = null!;
        private RectTransform _panelRt = null!;
        private GameObject _panelGo = null!;
        private TMP_Text _text = null!;
        private TooltipBadge? _hovered;
        private Vector2 _lastMouse = new Vector2(-9999f, -9999f);
        private bool _anyLayoutPending = true;

        public static void Register(TooltipBadge badge)
        {
            if (badge == null) return;
            EnsureInstance();
            if (!ActiveBadges.Contains(badge))
                ActiveBadges.Add(badge);
            if (_instance != null)
            {
                _instance._anyLayoutPending = true;
                _instance._lastMouse = new Vector2(-9999f, -9999f);
                _instance.enabled = true;
            }
        }

        public static void OnSceneLoaded()
        {
            for (int i = ActiveBadges.Count - 1; i >= 0; i--)
                if (ActiveBadges[i] == null) ActiveBadges.RemoveAt(i);
            if (_instance != null && ActiveBadges.Count == 0)
            {
                _instance.ClearHover();
                _instance.enabled = false;
            }
        }

        public static void Unregister(TooltipBadge badge)
        {
            ActiveBadges.Remove(badge);
            if (_instance != null && _instance._hovered == badge)
                _instance.ClearHover();
            if (_instance != null && ActiveBadges.Count == 0)
                _instance.enabled = false;
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;

            var canvasGo = new GameObject("CWMod_TooltipCanvas", typeof(RectTransform));
            DontDestroyOnLoad(canvasGo);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var borderGo = new GameObject("TooltipPanel", typeof(RectTransform));
            borderGo.transform.SetParent(canvasGo.transform, false);

            var borderRt = (RectTransform)borderGo.transform;
            borderRt.anchorMin = Vector2.zero;
            borderRt.anchorMax = Vector2.zero;
            borderRt.pivot = new Vector2(0f, 1f);

            var borderImg = borderGo.AddComponent<Image>();
            borderImg.sprite = SwitchSprites.Pill;
            borderImg.type = Image.Type.Sliced;
            borderImg.pixelsPerUnitMultiplier = 2.5f;
            borderImg.color = BorderColor;
            borderImg.raycastTarget = false;

            var bgGo = new GameObject("InnerBg", typeof(RectTransform));
            bgGo.transform.SetParent(borderGo.transform, false);
            var bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = new Vector2(2f, 2f);
            bgRt.offsetMax = new Vector2(-2f, -2f);

            var bgImg = bgGo.AddComponent<Image>();
            bgImg.sprite = SwitchSprites.Pill;
            bgImg.type = Image.Type.Sliced;
            bgImg.pixelsPerUnitMultiplier = 2.5f;
            bgImg.color = BgColor;
            bgImg.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(bgGo.transform, false);
            var textRt = (RectTransform)textGo.transform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(PadX, PadY);
            textRt.offsetMax = new Vector2(-PadX, -PadY);

            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = 18f;
            tmp.color = new Color(0.96f, 0.97f, 1f, 1f);
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;

            var mgr = canvasGo.AddComponent<TooltipManager>();
            mgr._canvasRt = (RectTransform)canvasGo.transform;
            mgr._panelGo = borderGo;
            mgr._panelRt = borderRt;
            mgr._text = tmp;
            borderGo.SetActive(false);
            mgr.enabled = false;
            _instance = mgr;
        }

        private void Update()
        {
            if (ActiveBadges.Count == 0)
            {
                ClearHover();
                enabled = false;
                return;
            }

            Vector2 mouse = Input.mousePosition;
            bool mouseMoved = (mouse - _lastMouse).sqrMagnitude > 0.25f;
            if (!mouseMoved && !_anyLayoutPending)
                return;
            _lastMouse = mouse;

            TooltipBadge? found = null;
            bool stillPendingLayout = false;

            for (int i = ActiveBadges.Count - 1; i >= 0; i--)
            {
                TooltipBadge b = ActiveBadges[i];
                if (b == null || !b.gameObject.activeInHierarchy)
                {
                    if (b == null) ActiveBadges.RemoveAt(i);
                    continue;
                }

                if (b.TickLayout())
                    stillPendingLayout = true;

                if (found == null && b.ContainsScreenPoint(mouse))
                    found = b;
            }
            _anyLayoutPending = stillPendingLayout;

            if (found != _hovered)
            {
                if (_hovered != null) _hovered.SetHighlighted(false);
                _hovered = found;
                if (_hovered != null)
                {
                    _hovered.SetHighlighted(true);
                    ShowFor(_hovered, mouse);
                }
                else
                {
                    _panelGo.SetActive(false);
                }
            }
            else if (_hovered != null)
            {
                PositionAt(mouse, _panelRt.sizeDelta.x, _panelRt.sizeDelta.y);
            }
        }

        private void ClearHover()
        {
            if (_hovered != null)
            {
                _hovered.SetHighlighted(false);
                _hovered = null;
            }
            if (_panelGo != null)
                _panelGo.SetActive(false);
        }

        private void ShowFor(TooltipBadge badge, Vector2 mouseScreen)
        {
            if (badge.Title != null && badge.Title.font != null && _text.font != badge.Title.font)
                _text.font = badge.Title.font;

            _panelGo.SetActive(true);
            _text.text = badge.Tip;

            Vector2 pref = _text.GetPreferredValues(badge.Tip, MaxWidth - PadX * 2f, 0f);
            float w = Mathf.Clamp(pref.x + PadX * 2f + 10f, 150f, MaxWidth);
            float h = Mathf.Max(pref.y + PadY * 2f + 10f, 44f);
            _panelRt.sizeDelta = new Vector2(w, h);

            PositionAt(mouseScreen, w, h);
        }

        private void PositionAt(Vector2 mouseScreen, float w, float h)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, mouseScreen, null, out Vector2 local))
                return;

            // El canvas tiene pivot (0.5, 0.5); nuestro panel tiene anchor (0, 0) y pivot (0, 1).
            Rect bounds = _canvasRt.rect;
            float x = (local.x - bounds.xMin) + 18f;
            float y = (local.y - bounds.yMin) + 10f;

            float maxX = bounds.width - 14f;
            float maxY = bounds.height - 14f;

            if (x + w > maxX)
                x = (local.x - bounds.xMin) - w - 18f;
            if (x < 14f)
                x = 14f;

            if (y - h < 14f)
                y = h + 14f;
            if (y > maxY)
                y = maxY;

            _panelRt.anchoredPosition = new Vector2(x, y);
        }
    }

    internal sealed class TooltipBadge : MonoBehaviour
    {
        private static readonly Color BadgeIdle = new Color(0.24f, 0.45f, 0.78f, 0.94f);
        private static readonly Color BadgeHover = new Color(0.36f, 0.66f, 1.00f, 1f);

        public TMP_Text Title = null!;
        public string Tip = string.Empty;

        private RectTransform _rt = null!;
        private Image _bg = null!;
        private Canvas? _parentCanvas;
        private int _layoutFrames;

        public void Init(TMP_Text title, Image bg, string tip)
        {
            Title = title;
            _bg = bg;
            _rt = (RectTransform)transform;
            Tip = tip;
            _parentCanvas = title.GetComponentInParent<Canvas>();
            _bg.color = BadgeIdle;
            _layoutFrames = 6;
            UpdatePosition();
            TooltipManager.Register(this);
        }

        public bool TickLayout()
        {
            if (_layoutFrames <= 0) return false;
            _layoutFrames--;
            UpdatePosition();
            return _layoutFrames > 0;
        }

        public void SetHighlighted(bool highlighted)
        {
            if (_bg != null)
                _bg.color = highlighted ? BadgeHover : BadgeIdle;
        }

        public bool ContainsScreenPoint(Vector2 screenPos)
        {
            if (_rt == null) return false;
            Camera? cam = (_parentCanvas != null && _parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? _parentCanvas.worldCamera
                : null;
            return RectTransformUtility.RectangleContainsScreenPoint(_rt, screenPos, cam);
        }

        private void UpdatePosition()
        {
            if (Title == null || _rt == null) return;
            RectTransform titleRt = Title.rectTransform;
            float maxW = titleRt.rect.width;
            float textW = Title.GetPreferredValues(Title.text).x;

            float x = textW + 16f;
            if (maxW > 36f)
                x = Mathf.Min(x, maxW - 14f);

            _rt.anchoredPosition = new Vector2(x, 0f);
        }

        private void OnEnable()
        {
            if (!string.IsNullOrEmpty(Tip))
                TooltipManager.Register(this);
        }

        private void OnDisable()
        {
            SetHighlighted(false);
            TooltipManager.Unregister(this);
        }

        private void OnDestroy() => TooltipManager.Unregister(this);
    }

    [HarmonyPatch(typeof(SettingsCell), nameof(SettingsCell.Setup))]
    internal static class SettingsCellTooltipPatch
    {
        private static readonly Dictionary<Type, string> NativeTooltips = new Dictionary<Type, string>
        {
            { typeof(MasterVolumeSetting), "Master volume (improved with a smooth perceptual curve when 'Smooth Volume Sliders' is ON)." },
            { typeof(SFXVolumeSetting), "Sound effects volume (improved with a smooth perceptual curve when 'Smooth Volume Sliders' is ON)." },
            { typeof(VoiceVolumeSetting), "Teammates' voice chat volume (improved with a smooth perceptual curve when 'Smooth Volume Sliders' is ON)." },
            { typeof(MaxFramerateSetting), "Maximum FPS limit. Applied after you stop dragging the slider (~0.4s) so the game never freezes while adjusting." }
        };

        private static void Postfix(SettingsCell __instance, Setting setting)
        {
            if (!ModConfig.ShowTooltips.Value || __instance == null || setting == null || __instance.title == null)
                return;

            string? tip = (setting as IModSettingTooltip)?.Tooltip;
            if (string.IsNullOrEmpty(tip))
                NativeTooltips.TryGetValue(setting.GetType(), out tip);

            if (string.IsNullOrEmpty(tip))
                return;

            try
            {
                Vector4 m = __instance.title.margin;
                if (m.z < 30f)
                    __instance.title.margin = new Vector4(m.x, m.y, 30f, m.w);

                Transform? existing = __instance.title.transform.Find("CWMod_HelpBadge");
                TooltipBadge badge;
                Image bg;

                if (existing != null)
                {
                    badge = existing.GetComponent<TooltipBadge>();
                    bg = existing.GetComponent<Image>();
                }
                else
                {
                    var go = new GameObject("CWMod_HelpBadge", typeof(RectTransform));
                    go.transform.SetParent(__instance.title.transform, false);

                    var rt = (RectTransform)go.transform;
                    rt.anchorMin = new Vector2(0f, 0.5f);
                    rt.anchorMax = new Vector2(0f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(24f, 24f);

                    bg = go.AddComponent<Image>();
                    bg.sprite = SwitchSprites.Circle;
                    bg.raycastTarget = false;

                    var qGo = new GameObject("Q", typeof(RectTransform));
                    qGo.transform.SetParent(go.transform, false);
                    var qRt = (RectTransform)qGo.transform;
                    qRt.anchorMin = Vector2.zero;
                    qRt.anchorMax = Vector2.one;
                    qRt.offsetMin = Vector2.zero;
                    qRt.offsetMax = Vector2.zero;

                    var qTxt = qGo.AddComponent<TextMeshProUGUI>();
                    qTxt.text = "?";
                    qTxt.fontSize = 15f;
                    qTxt.fontStyle = FontStyles.Bold;
                    qTxt.alignment = TextAlignmentOptions.Center;
                    qTxt.color = Color.white;
                    qTxt.raycastTarget = false;
                    if (__instance.title.font != null)
                        qTxt.font = __instance.title.font;

                    badge = go.AddComponent<TooltipBadge>();
                }

                badge.Init(__instance.title, bg, tip!);
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"Tooltip UI: {ex.Message}");
            }
        }
    }

    // ------------------------------------------------------------------
    // 3. Pestanas nativas "CAMERA" y "QoL" en SettingsMenu (clonan CW_TAB)
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(SettingsMenu), "OnEnable")]
    internal static class SettingsMenuCustomTabsPatch
    {
        private static readonly FieldInfo? FirstTabField = AccessTools.Field(typeof(SettingsMenu), "firstTab");
        private static readonly FieldInfo? CategoryTabsField = AccessTools.Field(typeof(SettingsMenu), "categoryTabs");
        private static readonly FieldInfo? ButtonsListField = AccessTools.Field(typeof(CW_TABS), "buttons");
        private static readonly FieldInfo? TabCategoryField = AccessTools.Field(typeof(SettingCategoryTab), "settingCategory");
        private static readonly FieldInfo? TabMenuField = AccessTools.Field(typeof(SettingCategoryTab), "settingsMenu");

        private static void Postfix(SettingsMenu __instance)
        {
            if (__instance == null) return;

            try
            {
                CW_TAB? firstTab = FirstTabField?.GetValue(__instance) as CW_TAB;
                CW_TABS? categoryTabs = CategoryTabsField?.GetValue(__instance) as CW_TABS;
                if (firstTab == null || categoryTabs == null) return;

                ModLocale.InvalidateCache();
                EnsureTab(__instance, firstTab, categoryTabs, "CWMod_CameraTab", ModLocale.Tr("CAMERA"), ModCategories.Camera, 2);
                EnsureTab(__instance, firstTab, categoryTabs, "CWMod_QolTab", ModLocale.Tr("QoL"), ModCategories.QoL, 3);
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"No se pudieron agregar pestanas personalizadas: {ex.Message}");
            }
        }

        private static void EnsureTab(SettingsMenu menu, CW_TAB template, CW_TABS categoryTabs,
            string goName, string labelText, SettingCategory category, int desiredIndex)
        {
            Transform tabParent = template.transform.parent;
            if (tabParent == null)
                return;

            Transform? existing = tabParent.Find(goName);
            if (existing != null)
            {
                CW_TAB? existingTab = existing.GetComponent<CW_TAB>();
                if (existingTab != null && existingTab.text != null)
                    existingTab.text.SetText(labelText);
                return;
            }

            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, tabParent);
            clone.name = goName;
            clone.SetActive(true);

            int insertIdx = Mathf.Min(desiredIndex, tabParent.childCount - 1);
            clone.transform.SetSiblingIndex(insertIdx);

            // Quitar componentes de localizacion para que no sobreescriban el nombre por "GRAPHICS"
            MonoBehaviour[] comps = clone.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] == null) continue;
                string tn = comps[i].GetType().Name;
                if (tn.IndexOf("Localize", StringComparison.OrdinalIgnoreCase) >= 0)
                    UnityEngine.Object.Destroy(comps[i]);
            }

            CW_TAB newTab = clone.GetComponent<CW_TAB>();
            if (newTab != null)
            {
                if (newTab.text != null)
                    newTab.text.SetText(labelText);
                newTab.Deselect();

                if (ButtonsListField?.GetValue(categoryTabs) is List<CW_TAB> buttons && !buttons.Contains(newTab))
                {
                    int btnIdx = Mathf.Min(insertIdx, buttons.Count);
                    buttons.Insert(btnIdx, newTab);
                }
            }

            TMP_Text? anyLabel = clone.GetComponentInChildren<TMP_Text>(true);
            if (anyLabel != null)
                anyLabel.SetText(labelText);

            SettingCategoryTab catTab = clone.GetComponent<SettingCategoryTab>();
            if (catTab != null)
            {
                TabMenuField?.SetValue(catTab, menu);
                TabCategoryField?.SetValue(catTab, category);
            }
        }
    }

    // ------------------------------------------------------------------
    // 4. Fix de caja numerica en sliders (FloatSettingUI): aplica al confirmar
    //    (Enter / salir del campo) en lugar de clamplear en cada tecla presionada.
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(FloatSettingUI), nameof(FloatSettingUI.Setup))]
    internal static class FloatSettingUiInputPatch
    {
        private static readonly AccessTools.FieldRef<FloatSettingUI, Slider?> SliderRef =
            AccessTools.FieldRefAccess<FloatSettingUI, Slider?>("slider");
        private static readonly AccessTools.FieldRef<FloatSettingUI, TMP_InputField?> InputRef =
            AccessTools.FieldRefAccess<FloatSettingUI, TMP_InputField?>("inputField");

        private static void Postfix(FloatSettingUI __instance, Setting setting, ISettingHandler settingHandler)
        {
            if (__instance == null || setting is not FloatSetting floatSetting)
                return;

            TMP_InputField? input = InputRef(__instance);
            Slider? slider = SliderRef(__instance);
            if (input == null || slider == null)
                return;

            // Reemplazar completamente los UnityEvent (limpia listeners de codigo Y persistentes del Inspector)
            // para que puedas borrar y escribir libremente "95" o "60" y confirmar con Enter / clic afuera.
            input.onValueChanged = new TMP_InputField.OnChangeEvent();
            input.onEndEdit = new TMP_InputField.SubmitEvent();
            input.onSubmit = new TMP_InputField.SubmitEvent();
            input.contentType = TMP_InputField.ContentType.Standard;
            input.characterLimit = 8;

            void CommitTyped(string raw)
            {
                string trimmed = raw != null ? raw.Trim().Replace(',', '.') : string.Empty;
                if (float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
                {
                    float clamped = floatSetting.Clamp(parsed);
                    floatSetting.SetValue(clamped, settingHandler);
                    slider.SetValueWithoutNotify(clamped);
                    input.SetTextWithoutNotify(floatSetting.Expose(clamped));
                }
                else
                {
                    input.SetTextWithoutNotify(floatSetting.Expose(floatSetting.Value));
                }
            }

            input.onEndEdit.AddListener(CommitTyped);
        }
    }
}
