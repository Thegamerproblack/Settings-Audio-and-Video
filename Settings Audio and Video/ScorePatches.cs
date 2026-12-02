using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CurvedUI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zorro.Core;

namespace CW_NativeOptionsAudioVideo
{
    // ------------------------------------------------------------------
    // 1. TrueScore: mostrar score real en UI_Views (cuota) y UploadCompleteUI (TV)
    //    con ajuste dinamico del rectangulo de ESTADO para que nunca se pise con el borde.
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(UI_Views), "Update")]
    internal static class TrueScoreUiViewsPatch
    {
        private sealed class OrigRectSnapshot
        {
            public Vector2 OffsetMin;
            public Vector2 OffsetMax;
            public Vector2 SizeDelta;
            public Vector3 LocalPosition;
        }

        private static readonly ConditionalWeakTable<RectTransform, OrigRectSnapshot> OrigRects =
            new ConditionalWeakTable<RectTransform, OrigRectSnapshot>();

        private static OrigRectSnapshot GetOrCaptureOrig(RectTransform rt)
        {
            if (OrigRects.TryGetValue(rt, out OrigRectSnapshot existing))
                return existing;

            var snap = new OrigRectSnapshot
            {
                OffsetMin = rt.offsetMin,
                OffsetMax = rt.offsetMax,
                SizeDelta = rt.sizeDelta,
                LocalPosition = rt.localPosition,
            };
            OrigRects.Add(rt, snap);
            return snap;
        }

        private static readonly AccessTools.FieldRef<UI_Views, TMP_Text?> TextRef =
            AccessTools.FieldRefAccess<UI_Views, TMP_Text?>("text");
        private static readonly AccessTools.FieldRef<UI_Views, string?> ViewsLabelRef =
            AccessTools.FieldRefAccess<UI_Views, string?>("m_ViewsText");
        private static readonly AccessTools.FieldRef<NextStepUI, TextMeshProUGUI?> ObjectiveTextRef =
            AccessTools.FieldRefAccess<NextStepUI, TextMeshProUGUI?>("objectiveText");

        private static int _lastQuota = -1;
        private static int _lastTarget = -1;
        private static bool _lastEnabled;
        private static string? _lastFormattedText;

        // Referencias cacheadas para agrandar / restaurar limpiamente el marco de ESTADO
        // y exponer el encabezado "ESTADO" para que HudOverlay monte el contador FPS/GPU curvo arriba.
        internal static RectTransform? StatusHeaderRt;
        internal static TextMeshProUGUI? StatusHeaderTmp;
        internal static Transform? StatusContainer;

        private static UI_Views? _trackedViews;
        private static RectTransform? _boxRt;
        private static bool _boxIsAncestor;
        private static readonly List<(RectTransform Rt, Vector3 OrigPos)> _origBoxChildren =
            new List<(RectTransform, Vector3)>(8);
        private static RectTransform? _txtRt;
        private static RectTransform? _nextStepRt;
        private static Vector3 _cachedOrigNextStepPos;
        private static CurvedUITMP? _nextStepCurvedTmp;
        private static RectTransform? _statusRootRt;
        private static bool _fpsOffsetApplied;
        private static bool _layoutExpanded;
        private static bool _hasVerticalLayout;
        private static int _layoutRetryCount;
        private static float _nextLayoutRetryTime;

        private const float ExtraBoxHeight = 26f;
        private const float ObjectiveDownShift = 30f;
        private const float FpsHudDownShift = 42f;

        internal static void ResetCache()
        {
            // Si UserInterface sobrevivio al cambio de escena (DontDestroyOnLoad / carga aditiva),
            // restaurar antes de limpiar para que nunca se acumulen desplazamientos entre escenas.
            if (_boxRt != null)
            {
                OrigRectSnapshot origBox = GetOrCaptureOrig(_boxRt);
                _boxRt.offsetMin = origBox.OffsetMin;
                _boxRt.offsetMax = origBox.OffsetMax;
                _boxRt.localPosition = origBox.LocalPosition;
                if (_boxIsAncestor)
                {
                    for (int i = 0; i < _origBoxChildren.Count; i++)
                    {
                        var entry = _origBoxChildren[i];
                        if (entry.Rt != null)
                            entry.Rt.localPosition = entry.OrigPos;
                    }
                }
            }
            if (_nextStepRt != null)
                _nextStepRt.localPosition = GetOrCaptureOrig(_nextStepRt).LocalPosition;
            if (_statusRootRt != null)
                _statusRootRt.localPosition = GetOrCaptureOrig(_statusRootRt).LocalPosition;

            _trackedViews = null;
            _boxRt = null;
            _txtRt = null;
            _nextStepRt = null;
            _nextStepCurvedTmp = null;
            _statusRootRt = null;
            _fpsOffsetApplied = false;
            _origBoxChildren.Clear();
            _layoutExpanded = false;
            _hasVerticalLayout = false;
            _layoutRetryCount = 0;
            _nextLayoutRetryTime = 0f;
            _lastQuota = -1;
            _lastTarget = -1;
            _lastFormattedText = null;
            StatusHeaderRt = null;
            StatusHeaderTmp = null;
            StatusContainer = null;
        }

        internal static void OnLanguageSwitched()
        {
            // Forzar re-evaluacion del texto y re-anclaje limpio del marco y del badge FPS/GPU
            _lastQuota = -1;
            _lastTarget = -1;
            _lastFormattedText = null;
            if (_trackedViews != null)
            {
                TMP_Text? txt = TextRef(_trackedViews);
                if (txt != null && _layoutExpanded)
                {
                    _layoutExpanded = false;
                    ApplyBoxLayout(expanded: true, txt);
                }
            }
            HudOverlay.InvalidateHelmetFpsBadge();
        }

        /// <summary>
        /// Desplaza hacia abajo todo el bloque de ESTADO (NextStep) cuando el contador FPS/GPU curvo
        /// esta visible arriba de ESTADO, y lo restaura a su posicion vanilla al desactivar la opcion.
        /// </summary>
        internal static void SetFpsHudOffsetActive(bool active)
        {
            if (_statusRootRt == null)
                return;

            Vector3 origPos = GetOrCaptureOrig(_statusRootRt).LocalPosition;
            Vector3 desiredPos = active
                ? new Vector3(origPos.x, origPos.y - FpsHudDownShift, origPos.z)
                : origPos;

            if (_fpsOffsetApplied == active &&
                (_statusRootRt.localPosition - desiredPos).sqrMagnitude < 0.01f)
            {
                return;
            }

            _fpsOffsetApplied = active;
            _statusRootRt.localPosition = desiredPos;

            foreach (CurvedUIVertexEffect ve in _statusRootRt.GetComponentsInChildren<CurvedUIVertexEffect>(true))
            {
                if (ve != null) ve.CurvingRequired = true;
            }
            foreach (Graphic g in _statusRootRt.GetComponentsInChildren<Graphic>(true))
            {
                if (g != null) g.SetVerticesDirty();
            }
            foreach (CurvedUITMP ct in _statusRootRt.GetComponentsInChildren<CurvedUITMP>(true))
            {
                if (ct != null) HudFovScalePatch.RefreshCurvedTmp(ct);
            }
        }

        private static void CacheLayoutTargets(UI_Views views, TMP_Text txt)
        {
            _trackedViews = views;
            _boxRt = null;
            _boxIsAncestor = false;
            _txtRt = txt.rectTransform;
            _origBoxChildren.Clear();
            _nextStepRt = null;
            _layoutExpanded = false;
            _hasVerticalLayout = false;
            StatusHeaderRt = null;
            StatusHeaderTmp = null;
            StatusContainer = null;

            // Usar rootCanvas (NO txt.canvas): si UI_Views vive dentro de un sub-Canvas,
            // txt.canvas solo devuelve ese sub-Canvas y no ve el marco ni el titulo "ESTADO".
            Canvas? rootCanvas = txt.canvas != null ? txt.canvas.rootCanvas : null;
            Transform canvasRoot = rootCanvas != null
                ? rootCanvas.transform
                : (UserInterface.Instance != null ? UserInterface.Instance.transform : views.transform.root);

            UI_DaysLeft? daysLeft = canvasRoot.GetComponentInChildren<UI_DaysLeft>(true);
            NextStepUI? nextStepComp = UserInterface.Instance != null ? UserInterface.Instance.nextStepUI : null;
            TextMeshProUGUI? objectiveTxt = nextStepComp != null ? ObjectiveTextRef(nextStepComp) : null;

            Vector3[] corners = new Vector3[4];
            _txtRt.GetWorldCorners(corners);
            Vector3 viewsBLCanvas = canvasRoot.InverseTransformPoint(corners[0]);
            Vector3 viewsTRCanvas = canvasRoot.InverseTransformPoint(corners[2]);

            // Usar UI_DaysLeft ("ULTIMO DIA" / "QUEDAN 2 DIAS") como punto de prueba principal porque
            // siempre vive 100% adentro del rectangulo amarillento de ESTADO (UI_Views queda sobre el borde inferior).
            Vector3 probeCanvas = new Vector3((viewsBLCanvas.x + viewsTRCanvas.x) * 0.5f, viewsTRCanvas.y, 0f);
            float probeMinX = Mathf.Min(viewsBLCanvas.x, viewsTRCanvas.x);
            float probeMaxY = Mathf.Max(viewsBLCanvas.y, viewsTRCanvas.y);
            if (daysLeft != null && daysLeft.transform is RectTransform daysRt)
            {
                daysRt.GetWorldCorners(corners);
                Vector3 dBL = canvasRoot.InverseTransformPoint(corners[0]);
                Vector3 dTR = canvasRoot.InverseTransformPoint(corners[2]);
                probeCanvas = (dBL + dTR) * 0.5f;
                probeMinX = Mathf.Min(dBL.x, dTR.x);
                probeMaxY = Mathf.Max(dBL.y, dTR.y);
            }

            float canvasW = canvasRoot is RectTransform crtRoot && crtRoot.rect.width > 10f ? crtRoot.rect.width : 1920f;
            float canvasH = canvasRoot is RectTransform crtRoot2 && crtRoot2.rect.height > 10f ? crtRoot2.rect.height : 1080f;

            // 1) Buscar en TODO el Canvas raiz del casco el grafico no-texto (Image, RawImage, etc.)
            //    mas ajustado que envuelve a UI_DaysLeft / UI_Views.
            Graphic? bestBoxGraphic = null;
            float bestArea = float.MaxValue;
            float bestBoxMinX = probeMinX;
            float bestBoxMaxY = probeMaxY;

            Graphic[] allGraphics = canvasRoot.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < allGraphics.Length; i++)
            {
                Graphic g = allGraphics[i];
                if (g == null || g is TMP_Text || !g.gameObject.activeInHierarchy) continue;
                if (g.name.StartsWith("CWMod_", StringComparison.Ordinal)) continue;
                if (!(g.transform is RectTransform irt)) continue;

                irt.GetWorldCorners(corners);
                Vector3 bl = canvasRoot.InverseTransformPoint(corners[0]);
                Vector3 tr = canvasRoot.InverseTransformPoint(corners[2]);
                float w = Mathf.Abs(tr.x - bl.x);
                float h = Mathf.Abs(tr.y - bl.y);

                if (w < 80f || h < 28f || w > canvasW * 0.72f || h > canvasH * 0.50f)
                    continue;

                float minX = Mathf.Min(bl.x, tr.x);
                float maxX = Mathf.Max(bl.x, tr.x);
                float minY = Mathf.Min(bl.y, tr.y);
                float maxY = Mathf.Max(bl.y, tr.y);

                if (probeCanvas.x >= minX - 25f && probeCanvas.x <= maxX + 25f &&
                    probeCanvas.y >= minY - 25f && probeCanvas.y <= maxY + 25f)
                {
                    float area = w * h;
                    if (area < bestArea)
                    {
                        bestArea = area;
                        bestBoxGraphic = g;
                        bestBoxMinX = minX;
                        bestBoxMaxY = maxY;
                    }
                }
            }

            if (bestBoxGraphic != null && bestBoxGraphic.transform is RectTransform brt)
            {
                _boxRt = brt;
                _boxIsAncestor = views.transform.IsChildOf(brt);
                GetOrCaptureOrig(brt);
                _hasVerticalLayout = brt.parent != null && brt.parent.GetComponent<VerticalLayoutGroup>() != null;
                if (_boxIsAncestor)
                {
                    for (int i = 0; i < brt.childCount; i++)
                    {
                        if (brt.GetChild(i) is RectTransform childRt)
                            _origBoxChildren.Add((childRt, GetOrCaptureOrig(childRt).LocalPosition));
                    }
                }
            }

            // 2) Buscar el titulo "ESTADO" / "STATUS" exactamente ARRIBA del recuadro en coordenadas de Canvas
            //    (NO excluir todo NextStepUI porque ESTADO, LINE (1), DAYS y VIEWS son hijos de NextStep!)
            TextMeshProUGUI[] allTmps = canvasRoot.GetComponentsInChildren<TextMeshProUGUI>(true);
            float bestHeaderScore = float.MaxValue;
            for (int i = 0; i < allTmps.Length; i++)
            {
                TextMeshProUGUI t = allTmps[i];
                if (t == null || t == txt || !t.gameObject.activeInHierarchy) continue;
                if (t.transform.parent != null && t.transform.parent.name.StartsWith("CWMod_", StringComparison.Ordinal)) continue;
                if (daysLeft != null && t.transform.IsChildOf(daysLeft.transform)) continue;
                if (objectiveTxt != null && (t == objectiveTxt || t.transform.IsChildOf(objectiveTxt.transform))) continue;

                t.rectTransform.GetWorldCorners(corners);
                Vector3 bl = canvasRoot.InverseTransformPoint(corners[0]);
                Vector3 tr = canvasRoot.InverseTransformPoint(corners[2]);
                float tMinX = Mathf.Min(bl.x, tr.x);
                float tCenterY = (bl.y + tr.y) * 0.5f;

                float dy = tCenterY - bestBoxMaxY;
                float dx = Mathf.Abs(tMinX - bestBoxMinX);
                if (dy > -10f && dy < 180f && dx < 180f)
                {
                    float score = Mathf.Abs(dy) + dx * 0.5f;
                    if (score < bestHeaderScore)
                    {
                        bestHeaderScore = score;
                        StatusHeaderTmp = t;
                        StatusHeaderRt = t.rectTransform;
                        StatusContainer = t.transform.parent;
                    }
                }
            }

            if (StatusHeaderRt == null && _boxRt != null)
            {
                StatusHeaderRt = _boxRt;
                StatusHeaderTmp = txt as TextMeshProUGUI;
                StatusContainer = _boxRt.parent;
            }

            // 3) Guardar SOLO objectiveText ("TIRA LA CAMARA..." / "VETE A LA CAMA." / "ENTRA EN LA CAPSULA...")
            //    y tambien el contenedor raiz NextStep para bajar todo el bloque cuando el contador FPS/GPU esta activo arriba de ESTADO.
            if (nextStepComp != null && nextStepComp.transform is RectTransform rootRt)
            {
                _statusRootRt = rootRt;
                GetOrCaptureOrig(rootRt);
                _fpsOffsetApplied = false;
            }

            if (objectiveTxt != null)
            {
                RectTransform objRt = objectiveTxt.rectTransform;
                if (_boxRt == null || !objRt.IsChildOf(_boxRt))
                {
                    _nextStepRt = objRt;
                    _cachedOrigNextStepPos = GetOrCaptureOrig(objRt).LocalPosition;
                    _nextStepCurvedTmp = objRt.GetComponentInChildren<CurvedUITMP>(true);
                }
            }
        }

        private static float MeasureRequiredExtraWidth(TMP_Text txt, RectTransform boxRt, OrigRectSnapshot origBox)
        {
            if (boxRt.parent == null) return 0f;

            // Medir en estado vanilla para saber cuanto sobresale "VISUALIZACIONES" / "ПРОСМОТРОВ" del borde derecho
            txt.ForceMeshUpdate(true, true);
            Bounds tb = txt.textBounds;
            if (tb.size.x <= 5f) return 0f;

            Vector3 txtRightWorld = txt.rectTransform.TransformPoint(new Vector3(tb.max.x, 0f, 0f));
            float txtRightParentX = boxRt.parent.InverseTransformPoint(txtRightWorld).x;

            Vector3[] corners = new Vector3[4];
            boxRt.GetWorldCorners(corners);
            float boxRightParentX = boxRt.parent.InverseTransformPoint(corners[2]).x;

            float overflow = (txtRightParentX + 14f) - boxRightParentX;
            return overflow > 2f ? Mathf.Min(overflow, 180f) : 0f;
        }

        private static void ApplyBoxGeometry(bool expanded, TMP_Text txt, float extraWidthParent)
        {
            if (_boxRt == null) return;

            OrigRectSnapshot orig = GetOrCaptureOrig(_boxRt);
            Transform? parent = _boxRt.parent;

            // 1) Partir siempre de la geometria vanilla exacta (imposible acumular corrimientos)
            _boxRt.offsetMin = orig.OffsetMin;
            _boxRt.offsetMax = orig.OffsetMax;
            _boxRt.localPosition = orig.LocalPosition;

            if (_boxIsAncestor)
            {
                for (int i = 0; i < _origBoxChildren.Count; i++)
                {
                    var entry = _origBoxChildren[i];
                    if (entry.Rt != null)
                        entry.Rt.localPosition = entry.OrigPos;
                }
            }

            if (expanded)
            {
                Vector3[] corners = new Vector3[4];
                _boxRt.GetWorldCorners(corners);
                Vector3 beforeTL = parent != null ? parent.InverseTransformPoint(corners[1]) : corners[1];

                List<Vector3>? childWorldPos = null;
                if (_boxIsAncestor && _origBoxChildren.Count > 0)
                {
                    childWorldPos = new List<Vector3>(_origBoxChildren.Count);
                    for (int i = 0; i < _origBoxChildren.Count; i++)
                        childWorldPos.Add(_origBoxChildren[i].Rt != null ? _origBoxChildren[i].Rt.position : Vector3.zero);
                }

                // Expandir SOLO hacia abajo (offsetMin.y) y si hace falta hacia la derecha (offsetMax.x)
                float scaleX = Mathf.Max(0.01f, Mathf.Abs(_boxRt.localScale.x));
                float scaleY = Mathf.Max(0.01f, Mathf.Abs(_boxRt.localScale.y));
                _boxRt.offsetMin = new Vector2(orig.OffsetMin.x, orig.OffsetMin.y - ExtraBoxHeight / scaleY);
                if (extraWidthParent > 0.5f)
                    _boxRt.offsetMax = new Vector2(orig.OffsetMax.x + extraWidthParent / scaleX, orig.OffsetMax.y);

                // Bloquear al sub-pixel la esquina superior izquierda (beforeTL == afterTL) sin importar pivot/anchors/escala
                _boxRt.GetWorldCorners(corners);
                Vector3 afterTL = parent != null ? parent.InverseTransformPoint(corners[1]) : corners[1];
                Vector3 drift = beforeTL - afterTL;
                if (!_hasVerticalLayout && (Mathf.Abs(drift.x) > 0.001f || Mathf.Abs(drift.y) > 0.001f))
                    _boxRt.localPosition = new Vector3(_boxRt.localPosition.x + drift.x, _boxRt.localPosition.y + drift.y, _boxRt.localPosition.z);

                if (childWorldPos != null)
                {
                    for (int i = 0; i < _origBoxChildren.Count; i++)
                    {
                        var entry = _origBoxChildren[i];
                        if (entry.Rt != null)
                            entry.Rt.position = childWorldPos[i];
                    }
                }
            }

            if (_hasVerticalLayout && parent is RectTransform vlgRt)
                LayoutRebuilder.ForceRebuildLayoutImmediate(vlgRt);

            CurvedUIVertexEffect? ve = _boxRt.GetComponent<CurvedUIVertexEffect>();
            if (ve != null) ve.CurvingRequired = true;
            Graphic? g = _boxRt.GetComponent<Graphic>();
            if (g != null) g.SetVerticesDirty();
        }

        private static void ApplyBoxLayout(bool expanded, TMP_Text txt)
        {
            if (_layoutExpanded == expanded)
            {
                if (expanded && _nextStepRt != null)
                {
                    Vector3 desiredNext = new Vector3(_cachedOrigNextStepPos.x, _cachedOrigNextStepPos.y - ObjectiveDownShift, _cachedOrigNextStepPos.z);
                    if ((_nextStepRt.localPosition - desiredNext).sqrMagnitude > 0.5f)
                    {
                        _nextStepRt.localPosition = desiredNext;
                        if (_nextStepCurvedTmp != null) HudFovScalePatch.RefreshCurvedTmp(_nextStepCurvedTmp);
                    }
                }
                return;
            }
            _layoutExpanded = expanded;

            if (_boxRt != null)
            {
                float extraW = 0f;
                if (expanded)
                {
                    // Medir overflow horizontal respecto del rectangulo vanilla
                    OrigRectSnapshot orig = GetOrCaptureOrig(_boxRt);
                    ApplyBoxGeometry(expanded: false, txt, 0f);
                    extraW = MeasureRequiredExtraWidth(txt, _boxRt, orig);
                }
                ApplyBoxGeometry(expanded, txt, extraW);
            }

            // Dejar _txtRt en su posicion original para que "0/3.0K VISUALIZACIONES" no se mueva hacia abajo;
            // solo permitir overflow para que la 2da linea "(0/300 SCORE)" salga limpia debajo dentro del marco ampliado.
            txt.overflowMode = TextOverflowModes.Overflow;
            CurvedUITMP? ctmp = txt.GetComponent<CurvedUITMP>();
            if (ctmp != null)
                HudFovScalePatch.RefreshCurvedTmp(ctmp);

            if (_nextStepRt != null)
            {
                _nextStepRt.localPosition = expanded
                    ? new Vector3(_cachedOrigNextStepPos.x, _cachedOrigNextStepPos.y - ObjectiveDownShift, _cachedOrigNextStepPos.z)
                    : _cachedOrigNextStepPos;
                if (_nextStepCurvedTmp != null)
                    HudFovScalePatch.RefreshCurvedTmp(_nextStepCurvedTmp);
            }
        }

        private static void RefreshBoxWidthIfNeeded(TMP_Text txt)
        {
            if (!_layoutExpanded || _boxRt == null) return;
            OrigRectSnapshot orig = GetOrCaptureOrig(_boxRt);
            ApplyBoxGeometry(expanded: false, txt, 0f);
            float neededW = MeasureRequiredExtraWidth(txt, _boxRt, orig);
            ApplyBoxGeometry(expanded: true, txt, neededW);
        }

        private static void Postfix(UI_Views __instance)
        {
            if (__instance == null || SurfaceNetworkHandler.RoomStats == null)
                return;

            TMP_Text? txt = TextRef(__instance);
            if (txt == null) return;

            if (_trackedViews != __instance)
            {
                _layoutRetryCount = 0;
                _nextLayoutRetryTime = 0f;
                CacheLayoutTargets(__instance, txt);
            }
            else if (_boxRt == null && _layoutRetryCount < 4 && Time.unscaledTime >= _nextLayoutRetryTime)
            {
                _layoutRetryCount++;
                _nextLayoutRetryTime = Time.unscaledTime + 0.5f;
                CacheLayoutTargets(__instance, txt);
            }

            bool show = !ModCompat.HasExternalScoreHud && ModConfig.ShowRealScore != null && ModConfig.ShowRealScore.Value;
            if (!show)
            {
                if (_lastEnabled || _layoutExpanded)
                {
                    _lastEnabled = false;
                    _lastQuota = -1;
                    _lastTarget = -1;
                    _lastFormattedText = null;
                    ApplyBoxLayout(expanded: false, txt);

                    // Restaurar texto vanilla de inmediato al desactivar la opcion
                    int d = GameAPI.CurrentDay;
                    int cv = BigNumbers.GetScoreToViews(SurfaceNetworkHandler.RoomStats.CurrentQuota, d);
                    int rv = BigNumbers.GetScoreToViews(SurfaceNetworkHandler.RoomStats.QuotaToReach, d);
                    string vw = ViewsLabelRef(__instance) ?? "Views";
                    txt.text = $"{BigNumbers.ViewsToString(cv)}/{BigNumbers.ViewsToString(rv)} {vw}";
                    CurvedUITMP? ctmp = txt.GetComponent<CurvedUITMP>();
                    if (ctmp != null) HudFovScalePatch.RefreshCurvedTmp(ctmp);
                }
                return;
            }

            int curQuota = SurfaceNetworkHandler.RoomStats.CurrentQuota;
            int targetQuota = SurfaceNetworkHandler.RoomStats.QuotaToReach;

            bool textChanged = !_lastEnabled || _lastQuota != curQuota || _lastTarget != targetQuota ||
                !string.ReferenceEquals(txt.text, _lastFormattedText);

            if (textChanged)
            {
                _lastEnabled = true;
                _lastQuota = curQuota;
                _lastTarget = targetQuota;

                int day = GameAPI.CurrentDay;
                int curViews = BigNumbers.GetScoreToViews(curQuota, day);
                int reqViews = BigNumbers.GetScoreToViews(targetQuota, day);
                string viewsWord = ViewsLabelRef(__instance) ?? "Views";

                // Poner siempre el Score en su propia linea inferior prolija dentro del marco ampliado
                _lastFormattedText = $"{BigNumbers.ViewsToString(curViews)}/{BigNumbers.ViewsToString(reqViews)} {viewsWord}\n<size=82%>({curQuota}/{targetQuota} Score)</size>";
                txt.text = _lastFormattedText;
                CurvedUITMP? curvedTmp = txt.GetComponent<CurvedUITMP>();
                if (curvedTmp != null) HudFovScalePatch.RefreshCurvedTmp(curvedTmp);
            }

            ApplyBoxLayout(expanded: true, txt);
            if (textChanged)
                RefreshBoxWidthIfNeeded(txt);
        }
    }

    [HarmonyPatch(typeof(LanguageSetting), nameof(LanguageSetting.ApplyValue))]
    internal static class StatusHudLanguageSwitchPatch
    {
        private static void Postfix()
        {
            try
            {
                ModLocale.InvalidateCache();
                TrueScoreUiViewsPatch.OnLanguageSwitched();
            }
            catch { /* no critico */ }
        }
    }

    [HarmonyPatch(typeof(UploadCompleteState), nameof(UploadCompleteState.PlayVideo))]
    internal static class TrueScoreUploadVideoPatch
    {
        internal static int LastVideoScore = -1;
        internal static bool LastVideoWasRecoveredNonScoring;
        internal static bool LastVideoWasRecoveredNoMoney;

        private static void Prefix(CameraRecording recording, int score)
        {
            LastVideoScore = score;
            bool isRecovered = recording != null &&
                RecoverCameraLastDayPatch.RecoveredVideoIds.Contains(recording.videoHandle.id);

            if (recording != null)
                RecoverCameraLastDayPatch.MarkVideoExtracted(recording.videoHandle.id);

            LastVideoWasRecoveredNonScoring = isRecovered &&
                (ModConfig.RecoverCameraCountsScore == null || !ModConfig.RecoverCameraCountsScore.Value);
            LastVideoWasRecoveredNoMoney = isRecovered &&
                (ModConfig.RecoverCameraGivesMoney == null || !ModConfig.RecoverCameraGivesMoney.Value);
        }
    }

    [HarmonyPatch(typeof(UploadCompleteUI), nameof(UploadCompleteUI.PlayVideo))]
    internal static class TrueScoreUploadUiPatch
    {
        private static readonly FieldInfo? ViewsTextField = AccessTools.Field(typeof(UploadCompleteUI), "m_views");

        private static void Postfix(UploadCompleteUI __instance, int views)
        {
            if (ModConfig.ShowRealScore == null || !ModConfig.ShowRealScore.Value || __instance == null)
                return;

            try
            {
                int score = TrueScoreUploadVideoPatch.LastVideoScore;
                if (score < 0 && SurfaceNetworkHandler.RoomStats != null)
                {
                    int perPoint = Math.Max(1, BigNumbers.GetScoreToViews(1f, SurfaceNetworkHandler.RoomStats.CurrentDay));
                    score = Mathf.FloorToInt((float)views / perPoint);
                }

                if (HelmetText.Instance != null && score >= 0)
                    HelmetText.Instance.SetHelmetText($"Video Real Score: {score} pts  ({BigNumbers.ViewsToString(views)} views)", 5f);

                if (ViewsTextField?.GetValue(__instance) is TMP_Text txt && score >= 0)
                    txt.text = $"{BigNumbers.ViewsToString(views)} ({score} Score)";
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"TrueScoreUploadUiPatch: {ex.Message}");
            }
        }
    }

    // ------------------------------------------------------------------
    // 2. Opcion para elegir si los videos cuentan o no para la cuota/score
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(RoomStatsHolder), nameof(RoomStatsHolder.AddQuota))]
    internal static class CountVideoQuotaPatch
    {
        private static bool Prefix(int quotaToAdd)
        {
            if (TrueScoreUploadVideoPatch.LastVideoWasRecoveredNonScoring)
            {
                TrueScoreUploadVideoPatch.LastVideoWasRecoveredNonScoring = false;
                NativeOptionsAudioVideoPlugin.Log.LogInfo($"Last-day recovered camera: omitiendo +{quotaToAdd} de cuota (solo para ver/guardar).");
                if (HelmetText.Instance != null)
                    HelmetText.Instance.SetHelmetText($"Recovered camera video: +{quotaToAdd} pts not counted (save-only)", 4f);
                return false;
            }

            if (ModConfig.PracticeModeNoScore != null && ModConfig.PracticeModeNoScore.Value)
            {
                NativeOptionsAudioVideoPlugin.Log.LogInfo($"PracticeModeNoScore=ON: ignorando +{quotaToAdd} de cuota.");
                if (HelmetText.Instance != null)
                    HelmetText.Instance.SetHelmetText($"Practice mode: +{quotaToAdd} score not added to quota", 3.5f);
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(RoomStatsHolder), nameof(RoomStatsHolder.AddMoney))]
    internal static class RecoveredCameraMoneyPatch
    {
        private static bool Prefix(int money)
        {
            if (TrueScoreUploadVideoPatch.LastVideoWasRecoveredNoMoney)
            {
                TrueScoreUploadVideoPatch.LastVideoWasRecoveredNoMoney = false;
                NativeOptionsAudioVideoPlugin.Log.LogInfo($"Last-day recovered camera: omitiendo +${money} (RecoverCameraGivesMoney=OFF).");
                return false;
            }
            return true;
        }
    }

    // ------------------------------------------------------------------
    // 2b. Fix vanilla de Acuerdos de Patrocinio (NetworkJackass_4 / NetworkLongClip_6):
    //     Al recargar un guardado, el juego restaura ProgressInt pero deja totalDamage / totalViews en 0,
    //     haciendo que el siguiente video borre el progreso acumulado de dias anteriores.
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(NetworkJackass_4), nameof(NetworkJackass_4.ReviewUploadContent))]
    internal static class FixJackassDealReloadPatch
    {
        private static readonly AccessTools.FieldRef<NetworkJackass_4, float> TotalDamageRef =
            AccessTools.FieldRefAccess<NetworkJackass_4, float>("totalDamage");

        private static void Prefix(NetworkJackass_4 __instance)
        {
            if (__instance == null) return;
            if (TotalDamageRef(__instance) < __instance.ProgressInt)
                TotalDamageRef(__instance) = __instance.ProgressInt;
        }
    }

    [HarmonyPatch(typeof(NetworkLongClip_6), nameof(NetworkLongClip_6.ReviewUploadContent))]
    internal static class FixLongClipDealReloadPatch
    {
        private static readonly AccessTools.FieldRef<NetworkLongClip_6, int> TotalViewsRef =
            AccessTools.FieldRefAccess<NetworkLongClip_6, int>("totalViews");

        private static void Prefix(NetworkLongClip_6 __instance)
        {
            if (__instance == null) return;
            if (TotalViewsRef(__instance) < __instance.ProgressInt)
                TotalViewsRef(__instance) = __instance.ProgressInt;
        }
    }

    // ------------------------------------------------------------------
    // 3. Guia interactiva de puntos por enemigo / accion (leida directo de BigNumbers)
    // ------------------------------------------------------------------

    internal sealed class PointsGuideOverlay : MonoBehaviour
    {
        private static PointsGuideOverlay? _instance;

        private GameObject _root = null!;
        private TMP_Text _titleText = null!;
        private TMP_Text _closeText = null!;
        private TMP_Text _contentText = null!;
        private ScrollRect _scroll = null!;

        // Presupuesto de spawn (BudgetCost) oficial de Content Warning por prefijo de campo en BigNumbers.
        // Si los prefabs BudgetCost estan cargados en memoria, se sobreescribe en vivo con el valor real del juego.
        private static readonly Dictionary<string, (int Cost, string[] PrefabHints)> DefaultMonsterBudgets =
            new Dictionary<string, (int, string[])>(StringComparer.OrdinalIgnoreCase)
        {
            ["BarnacleBallScore"] = (7, new[] { "barnacle" }),
            ["BigSlapAgro"] = (12, new[] { "bigslap" }),
            ["BigSlapPeaceful"] = (12, new[] { "bigslap" }),
            ["EarScore"] = (6, new[] { "ear" }),
            ["FlickerScore"] = (12, new[] { "flicker" }),
            ["JelloScore"] = (3, new[] { "jello" }),
            ["KnifoScore"] = (6, new[] { "knifo" }),
            ["bombsScore"] = (8, new[] { "bomb" }),
            ["spiderScore"] = (7, new[] { "spider" }),
            ["larvaScore"] = (6, new[] { "larva" }),
            ["walloScore"] = (6, new[] { "wallo", "arms" }),
            ["mimeScore"] = (7, new[] { "mime" }),
            ["wormScore"] = (4, new[] { "worm" }),
            ["fireMonsterScore"] = (9, new[] { "fire" }),
            ["blackHoleBotScore"] = (9, new[] { "blackhole" }),
            ["snailSpawnerScore"] = (4, new[] { "snailspawner" }),
            ["streamerScore"] = (9, new[] { "streamer" }),
            ["harpoonerScore"] = (8, new[] { "harpoon" }),
            ["robotButton"] = (5, new[] { "button", "robot" }),
            ["dogScore"] = (7, new[] { "dog" }),
            ["camCreepScore"] = (5, new[] { "camcreep" }),
            ["eyeGuyScore"] = (3, new[] { "eyeguy" }),
            ["MouthScore"] = (3, new[] { "mouth" }),
            ["SlurperScore"] = (3, new[] { "slurper" }),
            ["SnatchoScore"] = (5, new[] { "snatcho" }),
            ["ToolkitWhiskScore"] = (5, new[] { "whisk" }),
            ["WeepingScoreIdle"] = (9, new[] { "weeping" }),
            ["WeepingScoreSuccuess"] = (9, new[] { "weeping" }),
            ["WeepingScoreFail"] = (9, new[] { "weeping" }),
            ["WeepingScoreCaptured"] = (9, new[] { "weeping" }),
            ["ZombieScore"] = (2, new[] { "zombe", "zombie", "snail" }),
            ["puffoScore"] = (5, new[] { "puffo" })
        };

        public static void Open()
        {
            EnsureInstance();
            if (_instance == null) return;
            _instance.Populate();
            _instance._root.SetActive(true);
            _instance.enabled = true;
            _instance.transform.SetAsLastSibling();
            _instance._scroll.verticalNormalizedPosition = 1f;
        }

        public static void Close()
        {
            if (_instance != null)
            {
                if (_instance._root != null)
                    _instance._root.SetActive(false);
                _instance.enabled = false;
            }
        }

        private void Update()
        {
            if (_root.activeSelf && Input.GetKeyDown(KeyCode.Escape))
                Close();
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;

            var canvasGo = new GameObject("CWMod_PointsGuideCanvas", typeof(RectTransform));
            DontDestroyOnLoad(canvasGo);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32500;
            canvasGo.AddComponent<GraphicRaycaster>();

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Fondo oscurecido
            var dimGo = new GameObject("Backdrop", typeof(RectTransform));
            dimGo.transform.SetParent(canvasGo.transform, false);
            var dimRt = (RectTransform)dimGo.transform;
            dimRt.anchorMin = Vector2.zero;
            dimRt.anchorMax = Vector2.one;
            dimRt.offsetMin = Vector2.zero;
            dimRt.offsetMax = Vector2.zero;
            var dimImg = dimGo.AddComponent<Image>();
            dimImg.color = new Color(0f, 0f, 0f, 0.72f);

            // Panel central
            var panelGo = new GameObject("Panel", typeof(RectTransform));
            panelGo.transform.SetParent(dimGo.transform, false);
            var panelRt = (RectTransform)panelGo.transform;
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(820f, 760f);

            var panelImg = panelGo.AddComponent<Image>();
            panelImg.sprite = SwitchSprites.Pill;
            panelImg.type = Image.Type.Sliced;
            panelImg.pixelsPerUnitMultiplier = 2.5f;
            panelImg.color = new Color(0.08f, 0.09f, 0.13f, 0.98f);

            // Titulo
            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(panelGo.transform, false);
            var titleRt = (RectTransform)titleGo.transform;
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -18f);
            titleRt.sizeDelta = new Vector2(-140f, 40f);

            var titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
            titleTmp.text = "MONSTER & ACTION FILMING POINTS GUIDE";
            titleTmp.fontSize = 24f;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
            titleTmp.color = new Color(0.45f, 0.75f, 1f, 1f);

            // Boton Cerrar
            var closeGo = new GameObject("CloseBtn", typeof(RectTransform));
            closeGo.transform.SetParent(panelGo.transform, false);
            var closeRt = (RectTransform)closeGo.transform;
            closeRt.anchorMin = new Vector2(1f, 1f);
            closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(1f, 1f);
            closeRt.anchoredPosition = new Vector2(-20f, -18f);
            closeRt.sizeDelta = new Vector2(96f, 36f);

            var closeImg = closeGo.AddComponent<Image>();
            closeImg.sprite = SwitchSprites.Pill;
            closeImg.type = Image.Type.Sliced;
            closeImg.color = new Color(0.75f, 0.22f, 0.22f, 1f);

            var closeBtn = closeGo.AddComponent<Button>();
            closeBtn.targetGraphic = closeImg;
            closeBtn.onClick.AddListener(Close);

            var closeTxtGo = new GameObject("Text", typeof(RectTransform));
            closeTxtGo.transform.SetParent(closeGo.transform, false);
            var closeTxtRt = (RectTransform)closeTxtGo.transform;
            closeTxtRt.anchorMin = Vector2.zero;
            closeTxtRt.anchorMax = Vector2.one;
            closeTxtRt.offsetMin = Vector2.zero;
            closeTxtRt.offsetMax = Vector2.zero;
            var closeTxt = closeTxtGo.AddComponent<TextMeshProUGUI>();
            closeTxt.text = "CLOSE";
            closeTxt.fontSize = 15f;
            closeTxt.fontStyle = FontStyles.Bold;
            closeTxt.alignment = TextAlignmentOptions.Center;
            closeTxt.color = Color.white;

            // ScrollView (Image transparente raycastTarget=true habilita rueda del mouse en toda el area!)
            var scrollGo = new GameObject("Scroll", typeof(RectTransform));
            scrollGo.transform.SetParent(panelGo.transform, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(24f, 22f);
            scrollRt.offsetMax = new Vector2(-42f, -70f);
            var scrollHitImg = scrollGo.AddComponent<Image>();
            scrollHitImg.color = new Color(0f, 0f, 0f, 0.01f);
            scrollHitImg.raycastTarget = true;
            scrollGo.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRt = (RectTransform)contentGo.transform;
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 1400f);

            var contentTmp = contentGo.AddComponent<TextMeshProUGUI>();
            contentTmp.fontSize = 19f;
            contentTmp.color = new Color(0.94f, 0.96f, 0.99f, 1f);
            contentTmp.alignment = TextAlignmentOptions.TopLeft;
            contentTmp.textWrappingMode = TextWrappingModes.Normal;
            contentTmp.raycastTarget = false;

            // Barra de desplazamiento vertical visible a la derecha
            var sbGo = new GameObject("Scrollbar", typeof(RectTransform));
            sbGo.transform.SetParent(panelGo.transform, false);
            var sbRt = (RectTransform)sbGo.transform;
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.offsetMin = new Vector2(-32f, 22f);
            sbRt.offsetMax = new Vector2(-18f, -70f);

            var sbBg = sbGo.AddComponent<Image>();
            sbBg.sprite = SwitchSprites.Pill;
            sbBg.type = Image.Type.Sliced;
            sbBg.color = new Color(0.20f, 0.22f, 0.28f, 0.9f);

            var slideArea = new GameObject("SlidingArea", typeof(RectTransform));
            slideArea.transform.SetParent(sbGo.transform, false);
            var slideRt = (RectTransform)slideArea.transform;
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 2f);
            slideRt.offsetMax = new Vector2(-2f, -2f);

            var handleGo = new GameObject("Handle", typeof(RectTransform));
            handleGo.transform.SetParent(slideArea.transform, false);
            var handleRt = (RectTransform)handleGo.transform;
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;

            var handleImg = handleGo.AddComponent<Image>();
            handleImg.sprite = SwitchSprites.Pill;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = new Color(0.45f, 0.72f, 1f, 0.95f);

            var scrollbar = sbGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handleRt;
            scrollbar.targetGraphic = handleImg;

            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.content = contentRt;
            scroll.viewport = scrollRt;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45f;

            var guide = canvasGo.AddComponent<PointsGuideOverlay>();
            guide._root = dimGo;
            guide._titleText = titleTmp;
            guide._closeText = closeTxt;
            guide._contentText = contentTmp;
            guide._scroll = scroll;
            dimGo.SetActive(false);
            guide.enabled = false;
            _instance = guide;
        }

        private void Populate()
        {
            _titleText.text = ModLocale.Pick(
                "MONSTER & ACTION FILMING POINTS GUIDE",
                "GUÍA DE PUNTOS Y AMENAZA DE MONSTRUOS",
                "СПРАВОЧНИК ОЧКОВ И УГРОЗЫ МОНСТРОВ");
            _closeText.text = ModLocale.Tr("CLOSE");

            BigNumbers? bn = SingletonAsset<BigNumbers>.Instance;
            if (bn == null)
            {
                _contentText.text = ModLocale.Pick(
                    "BigNumbers asset not loaded yet.",
                    "Los datos de BigNumbers todavía no cargaron.",
                    "Данные BigNumbers ещё не загружены.");
                return;
            }

            int day = SurfaceNetworkHandler.RoomStats != null ? SurfaceNetworkHandler.RoomStats.CurrentDay : 1;

            // Leer costos de amenaza en vivo desde BudgetCost cargados en memoria (si existen)
            Dictionary<string, int> liveBudgets = CollectLiveMonsterBudgets();

            var monsters = new List<(string field, string name, float score, int threatCost)>();
            var playerEvents = new List<(string name, float score)>();

            foreach (FieldInfo f in typeof(BigNumbers).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.FieldType != typeof(float)) continue;
                string fn = f.Name;
                if (fn.IndexOf("Factor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    fn.IndexOf("Budget", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    fn.IndexOf("Wait", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    fn.IndexOf("Size", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                bool isScoreField = fn.IndexOf("Score", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    fn.IndexOf("BigSlap", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    fn.IndexOf("robotButton", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    fn.IndexOf("Bounus", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isScoreField) continue;

                float val = (float)f.GetValue(bn);
                string pretty = PrettifyName(fn);
                if (fn.StartsWith("player", StringComparison.OrdinalIgnoreCase))
                    playerEvents.Add((pretty, val));
                else
                    monsters.Add((fn, pretty, val, ResolveMonsterBudget(fn, liveBudgets)));
            }

            monsters.Sort((a, b) => b.score.CompareTo(a.score));
            playerEvents.Sort((a, b) => b.score.CompareTo(a.score));

            int wave1 = BigNumbers.GetMonsterBudgetForDayFirstWave(day);
            int wave2 = BigNumbers.GetMonsterBudgetForSecondWave(day);
            int maxSingle = BigNumbers.GetBiggestMonsterPurchaseForDay(day);

            var sb = new System.Text.StringBuilder(3072);
            sb.AppendLine($"<color=#99C2FF>{ModLocale.Pick($"Values read live from BigNumbers (Estimated Views for Day {day})", $"Valores leídos en vivo de BigNumbers (Vistas estimadas para Día {day})", $"Данные напрямую из BigNumbers (Примерные просмотры для Дня {day})")}</color>");
            sb.AppendLine($"<color=#FDE68A>{ModLocale.Pick($"Day {day} Spawn Budget: Wave 1 = {wave1} | Wave 2 = {wave2} | Max Threat Cost = {maxSingle}", $"Presupuesto de monstruos (Día {day}): Oleada 1 = {wave1} | Oleada 2 = {wave2} | Costo máx. = {maxSingle}", $"Бюджет монстров (День {day}): Волна 1 = {wave1} | Волна 2 = {wave2} | Макс. угроза = {maxSingle}")}</color>");
            sb.AppendLine($"<color=#AAAAAA>{ModLocale.Pick("Scroll with mouse wheel. Press ESC or CLOSE to exit.", "Desplazá con la rueda del mouse. Presioná ESC o CERRAR para salir.", "Прокручивайте колесом мыши. Нажмите ESC или ЗАКРЫТЬ для выхода.")}</color>\n");

            string viewsWord = ModLocale.Pick("views", "vistas", "просм.");
            sb.AppendLine($"<color=#FFD166><b>{ModLocale.Pick("--- MONSTERS (Base Score & Game Threat Cost) ---", "--- MONSTRUOS (Puntos base y Nivel de Amenaza) ---", "--- МОНСТРЫ (Очки и Уровень угрозы в игре) ---")}</b></color>");
            foreach (var (_, name, score, threatCost) in monsters)
            {
                int views = BigNumbers.GetScoreToViews(score, day);
                string threatTag = FormatThreatBadge(threatCost);
                sb.AppendLine($"  • <b>{name}</b>:  <color=#6EE7B7>{score:0.#} pts</color>  (~{BigNumbers.ViewsToString(views)} {viewsWord}){threatTag}");
            }

            sb.AppendLine($"\n<color=#FFD166><b>{ModLocale.Pick("--- PLAYER & ITEM ACTIONS ---", "--- ACCIONES DE JUGADORES E ÍTEMS ---", "--- ДЕЙСТВИЯ ИГРОКОВ И ПРЕДМЕТОВ ---")}</b></color>");
            foreach (var (name, score) in playerEvents)
            {
                int views = BigNumbers.GetScoreToViews(score, day);
                sb.AppendLine($"  • <b>{name}</b>:  <color=#6EE7B7>{score:0.#} pts</color>  (~{BigNumbers.ViewsToString(views)} {viewsWord})");
            }

            _contentText.text = sb.ToString();
            Vector2 pref = _contentText.GetPreferredValues(_contentText.text, 760f, 0f);
            _contentText.rectTransform.sizeDelta = new Vector2(0f, Mathf.Max(pref.y + 40f, 700f));
        }

        private static Dictionary<string, int> CollectLiveMonsterBudgets()
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                BudgetCost[] loaded = Resources.FindObjectsOfTypeAll<BudgetCost>();
                for (int i = 0; i < loaded.Length; i++)
                {
                    BudgetCost bc = loaded[i];
                    if (bc == null || bc.Cost <= 0) continue;
                    string n = bc.gameObject.name.Replace("(Clone)", "").Trim();
                    if (!string.IsNullOrEmpty(n) && !map.ContainsKey(n))
                        map[n] = bc.Cost;
                }
            }
            catch { }
            return map;
        }

        private static int ResolveMonsterBudget(string fieldName, Dictionary<string, int> liveBudgets)
        {
            if (DefaultMonsterBudgets.TryGetValue(fieldName, out var info))
            {
                if (liveBudgets.Count > 0 && info.PrefabHints != null)
                {
                    foreach (var kv in liveBudgets)
                    {
                        for (int i = 0; i < info.PrefabHints.Length; i++)
                        {
                            if (kv.Key.IndexOf(info.PrefabHints[i], StringComparison.OrdinalIgnoreCase) >= 0)
                                return kv.Value;
                        }
                    }
                }
                return info.Cost;
            }
            return -1;
        }

        private static string FormatThreatBadge(int cost)
        {
            if (cost <= 0)
                return string.Empty;

            string color;
            string tier;
            if (cost <= 3)
            {
                color = "#6EE7B7";
                tier = ModLocale.Pick("Low", "Baja", "Низкая");
            }
            else if (cost <= 6)
            {
                color = "#FDE047";
                tier = ModLocale.Pick("Medium", "Media", "Средняя");
            }
            else if (cost <= 9)
            {
                color = "#FB923C";
                tier = ModLocale.Pick("High", "Alta", "Высокая");
            }
            else
            {
                color = "#F87171";
                tier = ModLocale.Pick("Extreme", "Extrema", "Экстр.");
            }

            string label = ModLocale.Pick("Threat", "Amenaza", "Угроза");
            return $"   <color={color}>[{label}: {tier} · {cost}]</color>";
        }

        private static string PrettifyName(string raw)
        {
            string s = raw.Replace("Score", "").Replace("Bounus", " Bonus");
            var sb = new System.Text.StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (i == 0) sb.Append(char.ToUpperInvariant(c));
                else
                {
                    if (char.IsUpper(c) && s[i - 1] != ' ' && !char.IsUpper(s[i - 1]))
                        sb.Append(' ');
                    sb.Append(c);
                }
            }
            return sb.ToString().Trim();
        }
    }
}
