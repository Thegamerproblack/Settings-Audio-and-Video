using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Controla todos los ajustes graficos de URP / QualitySettings, presets rapidos
    /// y la coordinacion con ShadowQualitySetting del juego.
    /// </summary>
    internal static class GraphicsManager
    {
        private static readonly int[] MsaaSamples = { 1, 2, 4, 8 };

        private static bool _sceneDefaultFog;
        private static bool _hasSceneFog;
        private static bool _shadowsDisabledByUs;
        private static bool _applyingShadowsFromNative;
        private static bool _applyingPreset;
        private static float _baseNativeShadowDistance = 75f;
        private static int _baseNativeShadowCascades = 1;

        internal static bool IsApplyingPreset => _applyingPreset;

        public static void OnSceneLoaded()
        {
            _sceneDefaultFog = RenderSettings.fog;
            _hasSceneFog = true;
            Apply();
        }

        public static void MarkManualGraphicsChange()
        {
            if (_applyingPreset || ModConfig.GraphicsPreset == null)
                return;
            if (ModConfig.GraphicsPreset.Value != 0)
                ModConfig.GraphicsPreset.Value = 0; // vuelve a "Custom"
        }

        /// <summary>
        /// Aplica un preset rapido (1=Original, 2=Balanced, 3=Max FPS) actualizando los ConfigEntry,
        /// reaplicando URP/QualitySettings y refrescando los controles visibles en Settings > Graphics.
        /// </summary>
        public static void ApplyPreset(int preset)
        {
            if (preset <= 0 || _applyingPreset)
                return;

            _applyingPreset = true;
            try
            {
                switch (preset)
                {
                    case 1: // Original
                        ModConfig.RenderScale.Value = 1.00f;
                        ModConfig.UseFsr1.Value = false;
                        ModConfig.FsrSharpness.Value = 0.80f;
                        ModConfig.DisableShadows.Value = false;
                        ModConfig.ShadowDistanceScale.Value = 1.00f;
                        ModConfig.MaxAdditionalLights.Value = 8;
                        ModConfig.MsaaMode.Value = 2; // 4x
                        ModConfig.MipmapLimit.Value = 0;
                        ModConfig.DisableFog.Value = false;
                        break;

                    case 2: // Balanced
                        ModConfig.RenderScale.Value = 0.85f;
                        ModConfig.UseFsr1.Value = true;
                        ModConfig.FsrSharpness.Value = 0.92f;
                        ModConfig.DisableShadows.Value = false;
                        ModConfig.ShadowDistanceScale.Value = 0.75f;
                        ModConfig.MaxAdditionalLights.Value = 4;
                        ModConfig.MsaaMode.Value = 1; // 2x
                        ModConfig.MipmapLimit.Value = 0;
                        ModConfig.DisableFog.Value = false;
                        break;

                    case 3: // Max FPS
                        ModConfig.RenderScale.Value = 0.65f;
                        ModConfig.UseFsr1.Value = true;
                        ModConfig.FsrSharpness.Value = 1.10f;
                        ModConfig.DisableShadows.Value = true;
                        ModConfig.ShadowDistanceScale.Value = 0.25f;
                        ModConfig.MaxAdditionalLights.Value = 1;
                        ModConfig.MsaaMode.Value = 0; // Off (1x)
                        ModConfig.MipmapLimit.Value = 1;
                        ModConfig.DisableFog.Value = true;
                        break;
                }

                Deferred.MarkConfigDirty();
                Apply();
                RefreshGraphicsTabIfOpen();
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ApplyPreset({preset}): {ex.Message}");
            }
            finally
            {
                _applyingPreset = false;
            }
        }

        private static void RefreshGraphicsTabIfOpen()
        {
            try
            {
                SettingsMenu? menu = SettingsMenu.Instance;
                if (menu != null && menu.isActiveAndEnabled && menu.gameObject.activeInHierarchy)
                {
                    menu.SelectCategory(SettingCategory.Graphics);
                }
            }
            catch { /* no critico */ }
        }

        public static void OnNativeShadowQualityApplied()
        {
            if (_applyingShadowsFromNative)
                return;

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                _baseNativeShadowDistance = urp.shadowDistance;
                _baseNativeShadowCascades = urp.shadowCascadeCount;
            }

            ApplyShadowCoordination();
        }

        public static void Apply()
        {
            if (ModConfig.EnableVideoTweaks == null || !ModConfig.EnableVideoTweaks.Value)
                return;

            try
            {
                QualitySettings.vSyncCount = ModConfig.VSync.Value ? 1 : 0;
                QualitySettings.globalTextureMipmapLimit = Mathf.Clamp(ModConfig.MipmapLimit.Value, 0, 3);

                if (ModConfig.DisableFog.Value)
                    RenderSettings.fog = false;
                else if (_hasSceneFog)
                    RenderSettings.fog = _sceneDefaultFog;

                if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                {
                    urp.renderScale = Mathf.Clamp(ModConfig.RenderScale.Value, 0.5f, 1f);

                    if (ModConfig.UseFsr1.Value)
                    {
                        urp.upscalingFilter = UpscalingFilterSelection.FSR;
                        urp.fsrOverrideSharpness = true;
                        urp.fsrSharpness = Mathf.Clamp(ModConfig.FsrSharpness.Value, 0f, 2f);
                    }
                    else
                    {
                        urp.upscalingFilter = UpscalingFilterSelection.Auto;
                        urp.fsrOverrideSharpness = false;
                    }

                    int msaaIdx = Mathf.Clamp(ModConfig.MsaaMode.Value, 0, MsaaSamples.Length - 1);
                    int samples = MsaaSamples[msaaIdx];
                    urp.msaaSampleCount = samples;
                    QualitySettings.antiAliasing = samples > 1 ? samples : 0;

                    urp.maxAdditionalLightsCount = Mathf.Clamp(ModConfig.MaxAdditionalLights.Value, 0, 8);
                }

                ApplyCameraAntiAliasing();
                ApplyShadowCoordination();
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"GraphicsManager.Apply: {ex.Message}");
            }
        }

        /// <summary>
        /// Aplica MSAA en MainCamera (allowMSAA) y coordina el anti-aliasing post-proceso de URP
        /// (FXAA/SMAA) para que los bordes y contornos cel-shaded realmente se suavicen al cambiar el nivel.
        /// </summary>
        internal static void ApplyCameraAntiAliasing(Camera? targetCam = null)
        {
            if (ModConfig.EnableVideoTweaks == null || !ModConfig.EnableVideoTweaks.Value)
                return;

            Camera? cam = targetCam != null ? targetCam : (MainCamera.instance != null ? MainCamera.instance.Cam : null);
            if (cam == null)
                return;

            int msaaIdx = Mathf.Clamp(ModConfig.MsaaMode != null ? ModConfig.MsaaMode.Value : 1, 0, MsaaSamples.Length - 1);
            cam.allowMSAA = msaaIdx > 0;

            var camData = cam.GetUniversalAdditionalCameraData();
            if (camData == null)
                return;

            switch (msaaIdx)
            {
                case 0: // Off
                    camData.antialiasing = AntialiasingMode.None;
                    break;
                case 1: // 2x MSAA + FXAA
                    camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                    break;
                case 2: // 4x MSAA + SMAA Medium
                    camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    camData.antialiasingQuality = AntialiasingQuality.Medium;
                    break;
                default: // 8x MSAA + SMAA High
                    camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    camData.antialiasingQuality = AntialiasingQuality.High;
                    break;
            }
        }

        private static void ApplyShadowCoordination()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp))
                return;

            if (ModConfig.DisableShadows.Value)
            {
                if (!_shadowsDisabledByUs && urp.shadowDistance > 1f)
                {
                    _baseNativeShadowDistance = urp.shadowDistance;
                    _baseNativeShadowCascades = urp.shadowCascadeCount;
                }
                _shadowsDisabledByUs = true;
                QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
                urp.shadowDistance = 0f;
                urp.shadowCascadeCount = 1;
            }
            else
            {
                if (_shadowsDisabledByUs)
                {
                    _shadowsDisabledByUs = false;
                    QualitySettings.shadows = UnityEngine.ShadowQuality.All;

                    // Restaura los valores nativos del ShadowQualitySetting del juego
                    var nativeShadow = GameHandler.Instance?.SettingsHandler?.GetSetting<ShadowQualitySetting>();
                    if (nativeShadow != null)
                    {
                        _applyingShadowsFromNative = true;
                        try
                        {
                            nativeShadow.ApplyValue();
                            _baseNativeShadowDistance = urp.shadowDistance;
                            _baseNativeShadowCascades = urp.shadowCascadeCount;
                        }
                        finally { _applyingShadowsFromNative = false; }
                    }
                    else
                    {
                        urp.shadowDistance = _baseNativeShadowDistance;
                        urp.shadowCascadeCount = Mathf.Clamp(_baseNativeShadowCascades, 1, 4);
                    }
                }

                float scale = Mathf.Clamp(ModConfig.ShadowDistanceScale.Value, 0.25f, 1.0f);
                if (_baseNativeShadowDistance > 1f)
                    urp.shadowDistance = _baseNativeShadowDistance * scale;
            }
        }
    }

    // --- Coordinar con ShadowQualitySetting nativo ---

    [HarmonyPatch(typeof(ShadowQualitySetting), nameof(ShadowQualitySetting.ApplyValue))]
    internal static class ShadowQualityCoordinationPatch
    {
        private static void Postfix()
        {
            try { GraphicsManager.OnNativeShadowQualityApplied(); }
            catch (Exception ex) { NativeOptionsAudioVideoPlugin.Log.LogWarning($"ShadowQuality coord: {ex.Message}"); }
        }
    }

    [HarmonyPatch(typeof(MainCamera), "Awake")]
    internal static class MainCameraAntiAliasingPatch
    {
        private static void Postfix(MainCamera __instance)
        {
            if (__instance != null && __instance.Cam != null)
                GraphicsManager.ApplyCameraAntiAliasing(__instance.Cam);
        }
    }

    // --- Fix del bug vanilla RenderFeatureHandler.Start / OnDisable (NullReferenceException en cada cambio de escena) ---

    [HarmonyPatch(typeof(RenderFeatureHandler), "Start")]
    internal static class RenderFeatureHandlerStartFixPatch
    {
        private static readonly FieldInfo? HighField = AccessTools.Field(typeof(RenderFeatureHandler), "m_HighFidelity");

        private static bool Prefix(RenderFeatureHandler __instance)
        {
            if (__instance == null) return false;
            return HighField?.GetValue(__instance) != null;
        }
    }

    [HarmonyPatch(typeof(RenderFeatureHandler), "OnDisable")]
    internal static class RenderFeatureHandlerOnDisableFixPatch
    {
        private static readonly FieldInfo? JellyField = AccessTools.Field(typeof(RenderFeatureHandler), "jelly");

        private static bool Prefix(RenderFeatureHandler __instance)
        {
            if (__instance == null) return false;
            return JellyField?.GetValue(__instance) != null;
        }
    }
}
