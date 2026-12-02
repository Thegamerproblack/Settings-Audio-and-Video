using System;
using HarmonyLib;
using UnityEngine;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Compresor / limitador suave anti-jumpscare sobre el AudioListener principal
    /// (OnAudioFilterRead, 0 GC alloc). Baja picos repentinos (gritos, explosiones, sustos)
    /// por encima del techo configurado sin bajar pasos ni voces bajitas.
    /// Tambien mide picos fuertes para el indicador visual de accesibilidad.
    /// </summary>
    internal sealed class MasterAudioLimiter : MonoBehaviour
    {
        private static MasterAudioLimiter? _active;
        private float _gain = 1f;

        private void Awake()
        {
            _active = this;
            RefreshEnabled();
        }

        private void OnDestroy()
        {
            if (_active == this)
                _active = null;
        }

        public static void RefreshEnabled()
        {
            if (_active == null) return;
            bool need = (ModConfig.MasterLimiter != null && ModConfig.MasterLimiter.Value) ||
                        (ModConfig.ShowLoudSoundAlert != null && ModConfig.ShowLoudSoundAlert.Value);
            if (_active.enabled != need)
            {
                _active._gain = 1f;
                _active.enabled = need;
            }
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (data == null || data.Length == 0)
                return;

            bool limitOn = ModConfig.MasterLimiter != null && ModConfig.MasterLimiter.Value;
            bool alertOn = ModConfig.ShowLoudSoundAlert != null && ModConfig.ShowLoudSoundAlert.Value;
            if (!limitOn && !alertOn)
            {
                _gain = 1f;
                return;
            }

            float blockPeak = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float a = data[i] < 0f ? -data[i] : data[i];
                if (a > blockPeak) blockPeak = a;
            }

            if (alertOn && blockPeak > 0.5f)
                HudOverlay.ReportMasterPeak(blockPeak);

            if (!limitOn)
            {
                _gain = 1f;
                return;
            }

            float ceiling = Mathf.Clamp(ModConfig.MasterLimiterCeiling.Value, 0.25f, 0.95f);
            float targetGain = blockPeak > ceiling ? (ceiling / blockPeak) : 1f;

            // Ataque muy rapido para atrapar sustos/gritos, recuperacion suave para no bombear
            float smooth = targetGain < _gain ? 0.65f : 0.04f;
            _gain += (targetGain - _gain) * smooth;

            if (_gain < 0.999f || blockPeak > ceiling)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    float s = data[i] * _gain;
                    if (s > ceiling) s = ceiling + (float)Math.Tanh((s - ceiling) * 2f) * (1f - ceiling) * 0.5f;
                    else if (s < -ceiling) s = -ceiling + (float)Math.Tanh((s + ceiling) * 2f) * (1f - ceiling) * 0.5f;
                    data[i] = s;
                }
            }
        }
    }

    [HarmonyPatch(typeof(MainCamera), "Awake")]
    internal static class MainCameraAttachAudioLimiterPatch
    {
        private static void Postfix(MainCamera __instance)
        {
            if (__instance == null) return;
            try
            {
                AudioListener? listener = __instance.GetComponent<AudioListener>() ?? __instance.GetComponentInChildren<AudioListener>();
                if (listener != null && listener.GetComponent<MasterAudioLimiter>() == null)
                    listener.gameObject.AddComponent<MasterAudioLimiter>();
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"MasterAudioLimiter attach: {ex.Message}");
            }
        }
    }
}
