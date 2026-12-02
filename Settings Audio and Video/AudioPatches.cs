using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Photon.Voice;
using Photon.Voice.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;
using Zorro.Recorder;

namespace CW_NativeOptionsAudioVideo
{
    // --- Tecla rapida de Mute de Microfono (en vivo + grabaciones, 0 GC) ---

    internal static class MicMuteController
    {
        public static volatile bool IsMuted;

        private static AudioSource? _sfxSource;
        private static AudioClip? _muteClip;
        private static AudioClip? _unmuteClip;

        public static void SetMuted(bool muted, bool playSound = false)
        {
            if (IsMuted == muted) return;
            IsMuted = muted;
            HudOverlay.RefreshVisibility();
            if (playSound)
                PlayChime(muted);
        }

        private static void PlayChime(bool muted)
        {
            try
            {
                if (_sfxSource == null)
                {
                    var go = new GameObject("CWMod_MicMuteAudio");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _sfxSource = go.AddComponent<AudioSource>();
                    _sfxSource.playOnAwake = false;
                    _sfxSource.spatialBlend = 0f;
                    _sfxSource.ignoreListenerPause = true;
                    _sfxSource.bypassListenerEffects = true;
                    _sfxSource.volume = 0.28f;
                }

                if (_muteClip == null)
                    _muteClip = BuildTwoToneClip("CWMod_MuteChime", 560f, 390f);
                if (_unmuteClip == null)
                    _unmuteClip = BuildTwoToneClip("CWMod_UnmuteChime", 400f, 600f);

                _sfxSource.PlayOneShot(muted ? _muteClip : _unmuteClip);
            }
            catch { /* no critico */ }
        }

        private static AudioClip BuildTwoToneClip(string name, float freqA, float freqB)
        {
            const int sr = 44100;
            const float toneLen = 0.068f;
            const float gapLen = 0.018f;
            int nTone = (int)(sr * toneLen);
            int nGap = (int)(sr * gapLen);
            int total = nTone * 2 + nGap;
            var samples = new float[total];

            WriteTone(samples, 0, nTone, sr, freqA);
            WriteTone(samples, nTone + nGap, nTone, sr, freqB);

            AudioClip clip = AudioClip.Create(name, total, 1, sr, false);
            clip.SetData(samples, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;
            return clip;
        }

        private static void WriteTone(float[] dst, int offset, int count, int sr, float freq)
        {
            float twoPiF = 2f * Mathf.PI * freq / sr;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                // Envolvente suave (ataque corto + caida exponencial) estilo Discord
                float env = Mathf.Min(t * 14f, 1f) * Mathf.Pow(1f - t, 1.35f);
                float s = Mathf.Sin(i * twoPiF) * 0.85f + Mathf.Sin(i * twoPiF * 2f) * 0.15f;
                dst[offset + i] = s * env * 0.8f;
            }
        }

        public static void Tick()
        {
            if (ModConfig.QuickMicMuteEnabled == null || !ModConfig.QuickMicMuteEnabled.Value)
                return;

            KeyCode key = ModConfig.MicMuteKey != null ? ModConfig.MicMuteKey.Value : KeyCode.M;
            if (key == KeyCode.None || !Input.GetKeyDown(key))
                return;

            // Nunca mutear si esta abierto el cursor/menu o escribiendo en un campo de texto
            if (Cursor.visible)
                return;

            Player? local = Player.localPlayer;
            if (local == null || local.HasLockedInput())
                return;

            EventSystem? es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null)
            {
                GameObject sel = es.currentSelectedGameObject;
                if (sel.GetComponent<TMP_InputField>() != null || sel.GetComponent<InputField>() != null)
                    return;
            }

            SetMuted(!IsMuted, playSound: true);
        }
    }

    // --- DSP compartido: Noise Gate suave + Ganancia + Limitador (tanh) ---

    internal struct NoiseGateState
    {
        private float _envelope;
        private int _holdFrames;

        /// <summary>Calcula la atenuacion [0..1] para este bloque segun su pico.</summary>
        public float Evaluate(float peak, float threshold)
        {
            if (threshold <= 0.0001f)
            {
                _envelope = 1f;
                return 1f;
            }

            if (peak >= threshold)
            {
                _holdFrames = 6; // mantiene abierto ~120ms para no cortar finales de palabra
                _envelope = Mathf.Min(1f, _envelope + 0.35f);
            }
            else if (_holdFrames > 0)
            {
                _holdFrames--;
            }
            else
            {
                _envelope = Mathf.Max(0f, _envelope - 0.12f);
            }

            return _envelope;
        }
    }

    // --- Procesadores de ganancia para Photon Voice (voz en vivo) ---

    internal sealed class MicGainFloatProcessor : IProcessor<float>
    {
        private NoiseGateState _gate;

        public float[] Process(float[] buf)
        {
            if (buf == null || buf.Length == 0)
                return buf!;

            bool meterOn = ModConfig.ShowMicMeter != null && ModConfig.ShowMicMeter.Value;

            if (MicMuteController.IsMuted)
            {
                Array.Clear(buf, 0, buf.Length);
                if (meterOn) HudOverlay.ReportMicPeak(0f);
                return buf;
            }

            float gain = ModConfig.MicGain.Value;
            float gateThresh = ModConfig.MicNoiseGate.Value;
            bool limiter = ModConfig.MicSoftLimiter.Value;

            if (!meterOn && gateThresh <= 0.0001f && Mathf.Approximately(gain, 1f))
                return buf;

            float gateMul = 1f;
            if (gateThresh > 0.0001f)
            {
                float peak = 0f;
                for (int i = 0; i < buf.Length; i++)
                {
                    float a = buf[i] < 0f ? -buf[i] : buf[i];
                    if (a > peak) peak = a;
                }
                gateMul = _gate.Evaluate(peak, gateThresh);
            }

            float totalGain = gain * gateMul;
            float outPeak = 0f;
            bool modify = !Mathf.Approximately(totalGain, 1f) || limiter;

            for (int i = 0; i < buf.Length; i++)
            {
                float s = buf[i];
                if (modify)
                {
                    s *= totalGain;
                    if (limiter) s = (float)Math.Tanh(s);
                    s = Mathf.Clamp(s, -1f, 1f);
                    buf[i] = s;
                }
                if (meterOn)
                {
                    float a = s < 0f ? -s : s;
                    if (a > outPeak) outPeak = a;
                }
            }

            if (meterOn)
                HudOverlay.ReportMicPeak(outPeak);
            return buf;
        }

        public void Dispose() { }
    }

    internal sealed class MicGainShortProcessor : IProcessor<short>
    {
        private NoiseGateState _gate;

        public short[] Process(short[] buf)
        {
            if (buf == null || buf.Length == 0)
                return buf!;

            bool meterOn = ModConfig.ShowMicMeter != null && ModConfig.ShowMicMeter.Value;

            if (MicMuteController.IsMuted)
            {
                Array.Clear(buf, 0, buf.Length);
                if (meterOn) HudOverlay.ReportMicPeak(0f);
                return buf;
            }

            float gain = ModConfig.MicGain.Value;
            float gateThresh = ModConfig.MicNoiseGate.Value;
            bool limiter = ModConfig.MicSoftLimiter.Value;

            if (!meterOn && gateThresh <= 0.0001f && Mathf.Approximately(gain, 1f))
                return buf;

            float gateMul = 1f;
            if (gateThresh > 0.0001f)
            {
                float peak = 0f;
                for (int i = 0; i < buf.Length; i++)
                {
                    float a = Mathf.Abs(buf[i] / 32767f);
                    if (a > peak) peak = a;
                }
                gateMul = _gate.Evaluate(peak, gateThresh);
            }

            float totalGain = gain * gateMul;
            float outPeak = 0f;
            bool modify = !Mathf.Approximately(totalGain, 1f) || limiter;

            for (int i = 0; i < buf.Length; i++)
            {
                float norm = buf[i] / 32767f;
                if (modify)
                {
                    norm *= totalGain;
                    if (limiter) norm = (float)Math.Tanh(norm);
                    norm = Mathf.Clamp(norm, -1f, 1f);
                    buf[i] = (short)(norm * 32767f);
                }
                if (meterOn)
                {
                    float a = norm < 0f ? -norm : norm;
                    if (a > outPeak) outPeak = a;
                }
            }

            if (meterOn)
                HudOverlay.ReportMicPeak(outPeak);
            return buf;
        }

        public void Dispose() { }
    }

    // --- Microfono en vivo: se engancha cuando Photon Voice crea el LocalVoice (sin escaneos) ---

    [HarmonyPatch(typeof(Recorder), "CreateLocalVoiceAudioAndSource")]
    internal static class PhotonLocalVoiceCreatedPatch
    {
        private static void Postfix(LocalVoice __result)
        {
            try
            {
                if (__result is LocalVoiceAudioFloat fv)
                    fv.AddPostProcessor(new MicGainFloatProcessor());
                else if (__result is LocalVoiceAudioShort sv)
                    sv.AddPostProcessor(new MicGainShortProcessor());
                else if (__result != null)
                    NativeOptionsAudioVideoPlugin.Log.LogWarning($"LocalVoice no soportado para boost: {__result.GetType().Name}");
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"No se pudo enganchar procesador de mic: {ex.Message}");
            }
        }
    }

    // --- Microfono y audio del juego en GRABACIONES DE CAMARA (Zorro.Recorder.RecordingSession) ---

    [HarmonyPatch(typeof(RecordingSession), nameof(RecordingSession.PushMicAudio))]
    internal static class RecordingSessionMicBoostPatch
    {
        private static readonly AccessTools.FieldRef<RecordingSession, float>? AmplitudeRef = TryGetAmpRef();

        [ThreadStatic] private static float[]? _scratch;
        [ThreadStatic] private static NoiseGateState _gate;

        private static AccessTools.FieldRef<RecordingSession, float>? TryGetAmpRef()
        {
            try { return AccessTools.FieldRefAccess<RecordingSession, float>("amplitude"); }
            catch { return null; }
        }

        private static void Prefix(RecordingSession __instance, ref float[] data)
        {
            if (data == null || data.Length == 0 || __instance == null)
                return;

            if (_scratch == null || _scratch.Length != data.Length)
                _scratch = new float[data.Length];

            if (MicMuteController.IsMuted)
            {
                Array.Clear(_scratch, 0, _scratch.Length);
                data = _scratch;
                return;
            }

            float gain = ModConfig.RecordingMicGain.Value;
            float gateThresh = ModConfig.MicNoiseGate.Value;
            bool limiter = ModConfig.MicSoftLimiter.Value;

            // Si tenemos acceso a amplitude lo dejamos en 1f y aplicamos ganancia + limitador nosotros.
            if (AmplitudeRef != null)
                AmplitudeRef(__instance) = 1f;
            else
                gain /= 1.5f; // fallback si no se pudo leer el campo (vanilla = 1.5f)

            float gateMul = 1f;
            if (gateThresh > 0.0001f)
            {
                float peak = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    float a = data[i] < 0f ? -data[i] : data[i];
                    if (a > peak) peak = a;
                }
                gateMul = _gate.Evaluate(peak, gateThresh);
            }

            float totalGain = gain * gateMul;
            for (int i = 0; i < data.Length; i++)
            {
                float s = data[i] * totalGain;
                if (limiter) s = (float)Math.Tanh(s);
                _scratch[i] = Mathf.Clamp(s, -1f, 1f);
            }

            data = _scratch;
        }
    }

    [HarmonyPatch(typeof(RecordingSession), nameof(RecordingSession.PushAudio))]
    internal static class RecordingSessionGameAudioPatch
    {
        [ThreadStatic] private static float[]? _scratch;

        private static void Prefix(ref float[] data)
        {
            if (data == null || data.Length == 0)
                return;

            float gain = ModConfig.RecordingGameAudioGain.Value;
            if (Mathf.Approximately(gain, 1f))
                return;

            if (_scratch == null || _scratch.Length != data.Length)
                _scratch = new float[data.Length];

            for (int i = 0; i < data.Length; i++)
                _scratch[i] = Mathf.Clamp(data[i] * gain, -1f, 1f);

            data = _scratch;
        }
    }

    // --- Curva perceptual suave para los 3 sliders nativos (Master, SFX, Voice) ---

    internal static class VolumeCurveHelper
    {
        /// <summary>
        /// Convierte un valor de slider [0..1] a dB [-80..0] con curva perceptual progresiva y sin salto en 0.01.
        /// 1.0 -> 0 dB, 0.5 -> ~-10.6 dB, 0.25 -> ~-21.3 dB, <= floor -> -80 dB.
        /// </summary>
        public static bool TryApply(float rawValue, AudioMixerGroup? grp, string paramName)
        {
            if (!ModConfig.SmoothVolumeCurves.Value || grp == null || grp.audioMixer == null)
                return false;

            float floor = Mathf.Clamp(ModConfig.VolumeFloor.Value, 0.0005f, 0.03f);
            float db;
            if (rawValue <= floor)
            {
                db = -80f;
            }
            else
            {
                float t = Mathf.InverseLerp(floor, 1f, Mathf.Clamp01(rawValue));
                float shaped = Mathf.Pow(t, 1.75f);
                db = Mathf.Clamp(Mathf.Log10(Mathf.Max(shaped, 0.0001f)) * 20f, -80f, 0f);
            }

            grp.audioMixer.SetFloat(paramName, db);
            return true;
        }

        public static void ReapplyNativeVolumes()
        {
            try
            {
                var handler = GameHandler.Instance?.SettingsHandler;
                if (handler == null) return;
                handler.GetSetting<MasterVolumeSetting>()?.ApplyValue();
                handler.GetSetting<SFXVolumeSetting>()?.ApplyValue();
                handler.GetSetting<VoiceVolumeSetting>()?.ApplyValue();
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ReapplyNativeVolumes: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(MasterVolumeSetting), nameof(MasterVolumeSetting.ApplyValue))]
    internal static class MasterVolumeCurvePatch
    {
        private static bool Prefix(MasterVolumeSetting __instance) =>
            __instance == null || !VolumeCurveHelper.TryApply(__instance.Value, __instance.mixerGroup, "MasterVolume");
    }

    [HarmonyPatch(typeof(SFXVolumeSetting), nameof(SFXVolumeSetting.ApplyValue))]
    internal static class SfxVolumeCurvePatch
    {
        private static bool Prefix(SFXVolumeSetting __instance) =>
            __instance == null || !VolumeCurveHelper.TryApply(__instance.Value, __instance.mixerGroup, "SFXVolume");
    }

    [HarmonyPatch(typeof(VoiceVolumeSetting), nameof(VoiceVolumeSetting.ApplyValue))]
    internal static class VoiceVolumeCurvePatch
    {
        private static bool Prefix(VoiceVolumeSetting __instance) =>
            __instance == null || !VolumeCurveHelper.TryApply(__instance.Value, __instance.mixerGroup, "VoiceVolume");
    }

    // --- Radio (volumen + clips personalizados) ---

    internal static class RadioInjector
    {
        private sealed class FloatBox { public float Value; }
        private static readonly ConditionalWeakTable<AudioLoop, FloatBox> BaseVolumes = new ConditionalWeakTable<AudioLoop, FloatBox>();

        private static float GetBaseVolume(AudioLoop loop)
        {
            if (BaseVolumes.TryGetValue(loop, out FloatBox box))
                return box.Value;
            box = new FloatBox { Value = loop.volume };
            BaseVolumes.Add(loop, box);
            return box.Value;
        }

        public static void ApplyVolume(ArtifactRadio radio)
        {
            if (radio == null) return;
            float mul = ModConfig.RadioVolume.Value;
            AudioLoop[] loops = radio.GetComponents<AudioLoop>();
            for (int i = 0; i < loops.Length; i++)
            {
                if (loops[i] == null) continue;
                loops[i].volume = GetBaseVolume(loops[i]) * mul;
            }
        }

        public static void ApplyRadioVolumeToScene()
        {
            ArtifactRadio[] radios = UnityEngine.Object.FindObjectsByType<ArtifactRadio>(FindObjectsSortMode.None);
            for (int i = 0; i < radios.Length; i++)
                ApplyVolume(radios[i]);
        }

        /// <summary>
        /// Agrega los AudioLoop personalizados a la radio evitando duplicados.
        /// Al ejecutarse antes de ArtifactRadio.ConfigItem, el juego usa GameAPI.seed sobre
        /// todos los loops (originales + personalizados) y sincroniza la cancion en multijugador.
        /// </summary>
        public static void AddCustomLoops(ArtifactRadio radio)
        {
            var p = NativeOptionsAudioVideoPlugin.Instance;
            if (p == null || radio == null || !ModConfig.CustomRadio.Value || p.RadioClips.Count == 0)
                return;

            AudioLoop[] loops = radio.GetComponents<AudioLoop>();
            if (loops.Length == 0)
                return;

            AudioLoop template = loops[0];
            float templateBaseVol = GetBaseVolume(template);

            for (int c = 0; c < p.RadioClips.Count; c++)
            {
                AudioClip clip = p.RadioClips[c];
                if (clip == null || HasLoopWithClip(loops, clip))
                    continue;

                AudioLoop added = radio.gameObject.AddComponent<AudioLoop>();
                added.enabled = false;
                added.clip = clip;
                added.mixerGroup = template.mixerGroup;
                added.volume = templateBaseVol;
                BaseVolumes.Add(added, new FloatBox { Value = templateBaseVol });
                added.pitch = template.pitch;
                added.minDistance = template.minDistance;
                added.maxDistance = template.maxDistance;
                added.obstrability = template.obstrability;
                added.blend = template.blend;
                p.InjectedLoops.Add(added);
            }
        }

        /// <summary>Reinyecta en caliente tras pulsar Reload Files en el menu.</summary>
        public static void ReloadOnRadio(ArtifactRadio radio)
        {
            if (radio == null) return;
            AddCustomLoops(radio);

            AudioLoop[] all = radio.GetComponents<AudioLoop>();
            if (all.Length > 0 && (radio.music == null || radio.music.clip == null))
            {
                AudioLoop pick = all[UnityEngine.Random.Range(0, all.Length)];
                radio.music = pick;
            }

            ApplyVolume(radio);
        }

        private static bool HasLoopWithClip(AudioLoop[] loops, AudioClip clip)
        {
            for (int i = 0; i < loops.Length; i++)
                if (loops[i] != null && loops[i].clip == clip) return true;
            return false;
        }
    }

    [HarmonyPatch(typeof(ArtifactRadio), nameof(ArtifactRadio.ConfigItem))]
    internal static class RadioAudioLoopPatch
    {
        private static void Prefix(ArtifactRadio __instance)
        {
            try { RadioInjector.AddCustomLoops(__instance); }
            catch (Exception ex) { NativeOptionsAudioVideoPlugin.Log.LogWarning($"Radio Prefix: {ex.Message}"); }
        }

        private static void Postfix(ArtifactRadio __instance)
        {
            try
            {
                if (__instance == null) return;
                // Asegura que solo quede activo el loop elegido (si corresponde) y aplica volumen.
                AudioLoop[] all = __instance.GetComponents<AudioLoop>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i] != __instance.music && all[i].enabled)
                        all[i].enabled = false;
                }
                RadioInjector.ApplyVolume(__instance);
            }
            catch (Exception ex) { NativeOptionsAudioVideoPlugin.Log.LogWarning($"Radio Postfix: {ex.Message}"); }
        }
    }

    // --- Reemplazo completo de SFX (SFX_Instance + PlayOneShot + Play) + Logger de nombres ---

    internal static class SfxOverrideHelper
    {
        private static readonly System.Collections.Generic.HashSet<string> LoggedKeys =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void ClearLoggedNames() => LoggedKeys.Clear();

        public static bool IsActive =>
            (ModConfig.LogSfxNames != null && ModConfig.LogSfxNames.Value) ||
            (ModConfig.CustomSfx != null && ModConfig.CustomSfx.Value &&
             NativeOptionsAudioVideoPlugin.Instance != null &&
             NativeOptionsAudioVideoPlugin.Instance.SfxByName.Count > 0);

        public static AudioClip? Resolve(string? instanceName, AudioClip? original)
        {
            if (original == null)
                return null;

            bool logOn = ModConfig.LogSfxNames != null && ModConfig.LogSfxNames.Value;
            bool customOn = ModConfig.CustomSfx != null && ModConfig.CustomSfx.Value;
            if (!logOn && !customOn)
                return original;

            string clipName = original.name;

            if (logOn)
            {
                string key = string.IsNullOrEmpty(instanceName) ? clipName : (instanceName + "|" + clipName);
                if (LoggedKeys.Add(key))
                {
                    if (string.IsNullOrEmpty(instanceName))
                        NativeOptionsAudioVideoPlugin.Log.LogInfo($"[SFX] Clip='{clipName}'");
                    else
                        NativeOptionsAudioVideoPlugin.Log.LogInfo($"[SFX] Instance='{instanceName}' | Clip='{clipName}'");
                }
            }

            if (!customOn)
                return original;

            var p = NativeOptionsAudioVideoPlugin.Instance;
            if (p == null || p.SfxByName.Count == 0)
                return original;

            if (!string.IsNullOrEmpty(clipName) && p.SfxByName.TryGetValue(clipName, out AudioClip byClip) && byClip != null)
                return byClip;

            if (!string.IsNullOrEmpty(instanceName) && p.SfxByName.TryGetValue(instanceName, out AudioClip byInst) && byInst != null)
                return byInst;

            return original;
        }
    }

    [HarmonyPatch(typeof(SFX_Instance), nameof(SFX_Instance.GetClip))]
    internal static class SfxInstanceGetClipPatch
    {
        private static void Postfix(SFX_Instance __instance, ref AudioClip __result)
        {
            if (__result == null || !SfxOverrideHelper.IsActive) return;
            AudioClip? resolved = SfxOverrideHelper.Resolve(__instance != null ? __instance.name : null, __result);
            if (resolved != null)
                __result = resolved;
        }
    }

    [HarmonyPatch(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip), typeof(float) })]
    internal static class AudioSourcePlayOneShotPatch
    {
        private static void Prefix(ref AudioClip clip)
        {
            if (clip == null || !SfxOverrideHelper.IsActive) return;
            AudioClip? resolved = SfxOverrideHelper.Resolve(null, clip);
            if (resolved != null)
                clip = resolved;
        }
    }

    [HarmonyPatch(typeof(AudioSource), nameof(AudioSource.Play), new Type[0])]
    internal static class AudioSourcePlayPatch
    {
        private static void Prefix(AudioSource __instance)
        {
            if (__instance == null || !SfxOverrideHelper.IsActive) return;
            AudioClip current = __instance.clip;
            if (current == null) return;

            AudioClip? resolved = SfxOverrideHelper.Resolve(null, current);
            if (resolved != null && resolved != current)
                __instance.clip = resolved;
        }
    }

    // --- Soundboard de la tienda (SoundPlayerItem: 24 sonidos + extras) ---

    internal static class SoundboardInjector
    {
        private static readonly System.Reflection.FieldInfo? SelectionEntryField =
            AccessTools.Field(typeof(SoundPlayerItem), "selectionEntry");

        private static readonly ConditionalWeakTable<SoundPlayerItem, SFX_Instance[]> BaseSounds =
            new ConditionalWeakTable<SoundPlayerItem, SFX_Instance[]>();

        private static void SyncSelectionRange(SoundPlayerItem item)
        {
            if (SelectionEntryField?.GetValue(item) is IntRangeEntry entry)
            {
                entry.maxValue = item.sounds.Length;
                entry.selectedValue = Mathf.Clamp(entry.selectedValue, 0, Mathf.Max(0, item.sounds.Length - 1));
            }
        }

        public static void Apply(SoundPlayerItem item)
        {
            var p = NativeOptionsAudioVideoPlugin.Instance;
            if (p == null || item == null || item.sounds == null || item.sounds.Length == 0)
                return;

            // Guarda copia de los sonidos originales la primera vez (para poder recargar limpio)
            if (!BaseSounds.TryGetValue(item, out SFX_Instance[] original))
            {
                original = (SFX_Instance[])item.sounds.Clone();
                BaseSounds.Add(item, original);
            }

            if (!ModConfig.CustomSoundboard.Value || p.SoundboardClips.Count == 0)
            {
                item.sounds = (SFX_Instance[])original.Clone();
                SyncSelectionRange(item);
                return;
            }

            SFX_Instance template = original[0];
            var list = new System.Collections.Generic.List<SFX_Instance>(original);

            for (int i = 0; i < p.SoundboardClips.Count; i++)
            {
                AudioClip clip = p.SoundboardClips[i];
                if (clip == null) continue;

                // Si empieza con numero (ej: "01_Bruh" o "12 - Meme" o "5"), reemplaza ese slot (1-indexed).
                // Cualquier otro nombre se agrega al final como sonido extra (25, 26, ...).
                ParseSlotAndLabel(clip.name, out int slotIndex, out string displayName);

                SFX_Instance customSfx = UnityEngine.Object.Instantiate(template);
                customSfx.name = displayName;
                customSfx.clips = new[] { clip };
                customSfx.hideFlags = HideFlags.DontSave;
                p.CreatedSoundboardSfx.Add(customSfx);

                if (slotIndex >= 0 && slotIndex < list.Count)
                    list[slotIndex] = customSfx;
                else
                    list.Add(customSfx);
            }

            item.sounds = list.ToArray();
            SyncSelectionRange(item);
        }

        private static void ParseSlotAndLabel(string rawName, out int zeroBasedSlot, out string label)
        {
            zeroBasedSlot = -1;
            label = rawName;
            if (string.IsNullOrEmpty(rawName)) return;

            int digits = 0;
            while (digits < rawName.Length && char.IsDigit(rawName[digits]))
                digits++;

            if (digits > 0 && digits <= 2 && int.TryParse(rawName.Substring(0, digits), out int oneBased) && oneBased >= 1 && oneBased <= 24)
            {
                if (digits == rawName.Length)
                {
                    zeroBasedSlot = oneBased - 1;
                    label = $"Custom {oneBased}";
                }
                else
                {
                    char sep = rawName[digits];
                    if (sep == '_' || sep == '-' || sep == ' ' || sep == '.')
                    {
                        zeroBasedSlot = oneBased - 1;
                        string rest = rawName.Substring(digits).TrimStart('_', '-', ' ', '.');
                        label = string.IsNullOrEmpty(rest) ? $"Custom {oneBased}" : rest;
                    }
                }
            }
        }
    }

    [HarmonyPatch(typeof(SoundPlayerItem), nameof(SoundPlayerItem.ConfigItem))]
    internal static class SoundPlayerItemConfigPatch
    {
        private static void Prefix(SoundPlayerItem __instance)
        {
            try { SoundboardInjector.Apply(__instance); }
            catch (Exception ex) { NativeOptionsAudioVideoPlugin.Log.LogWarning($"Soundboard: {ex.Message}"); }
        }
    }

    // --- Silenciar radio y audio ambiente del lobby mientras se ve un video en la TV ---

    internal static class TvAudioDucking
    {
        private static readonly AccessTools.FieldRef<UploadCompleteUI, VideoPlayer?> VideoPlayerRef =
            AccessTools.FieldRefAccess<UploadCompleteUI, VideoPlayer?>("m_videoPlayer");

        internal static VideoPlayer? ActiveTvPlayer;
        private static AudioSource? _trackedTvSource;
        private static float _baseTvSourceVol = 1f;

        public static void Track(UploadCompleteUI? ui)
        {
            if (ui != null)
            {
                ActiveTvPlayer = VideoPlayerRef(ui);
                _trackedTvSource = null;
                ApplyTvVolume();
            }
        }

        public static void ApplyTvVolume()
        {
            VideoPlayer? vp = ActiveTvPlayer;
            if (vp == null)
                return;

            float mult = ModConfig.TvVolume != null ? Mathf.Clamp(ModConfig.TvVolume.Value, 0f, 2f) : 1f;
            try
            {
                AudioSource? src = null;
                if (vp.audioOutputMode == VideoAudioOutputMode.AudioSource)
                    src = vp.GetTargetAudioSource(0);
                if (src == null)
                    src = vp.GetComponent<AudioSource>();

                if (src != null)
                {
                    if (_trackedTvSource != src)
                    {
                        _trackedTvSource = src;
                        _baseTvSourceVol = src.volume > 0.01f ? src.volume : 1f;
                    }
                    src.volume = Mathf.Clamp01(_baseTvSourceVol * mult);
                }

                if (vp.audioOutputMode == VideoAudioOutputMode.Direct && vp.audioTrackCount > 0)
                    vp.SetDirectAudioVolume(0, Mathf.Clamp01(mult));
            }
            catch { }
        }

        public static void Clear()
        {
            ActiveTvPlayer = null;
            _trackedTvSource = null;
            _baseTvSourceVol = 1f;
        }
    }

    [HarmonyPatch(typeof(UploadCompleteUI), nameof(UploadCompleteUI.PlayVideo))]
    internal static class TvTrackPlayVideoPatch
    {
        private static void Postfix(UploadCompleteUI __instance) => TvAudioDucking.Track(__instance);
    }

    [HarmonyPatch(typeof(UploadCompleteUI), nameof(UploadCompleteUI.PlayVideos))]
    internal static class TvTrackPlayVideosPatch
    {
        private static void Postfix(UploadCompleteUI __instance) => TvAudioDucking.Track(__instance);
    }

    [HarmonyPatch(typeof(UploadCompleteUI), "RPCA_Replay")]
    internal static class TvTrackReplayPatch
    {
        private static void Postfix(UploadCompleteUI __instance) => TvAudioDucking.Track(__instance);
    }

    [HarmonyPatch(typeof(AudioLoopHandler), "LateUpdate")]
    internal static class TvMuteAmbientLoopsPatch
    {
        private static readonly AccessTools.FieldRef<AudioLoopHandler, Dictionary<AudioLoop, AudioSource>?> AudioSourcesRef =
            AccessTools.FieldRefAccess<AudioLoopHandler, Dictionary<AudioLoop, AudioSource>?>("audioSources");

        private static void Postfix(AudioLoopHandler __instance)
        {
            if (!LobbyHelper.IsInSurfaceLobby())
                return;

            VideoPlayer? vp = TvAudioDucking.ActiveTvPlayer;
            if (vp == null || !vp.isPlaying)
                return;

            if (ModConfig.TvVolume != null && Mathf.Abs(ModConfig.TvVolume.Value - 1f) > 0.005f)
                TvAudioDucking.ApplyTvVolume();

            if (ModConfig.MuteAmbientOnTv == null || !ModConfig.MuteAmbientOnTv.Value)
                return;

            Dictionary<AudioLoop, AudioSource>? sources = AudioSourcesRef(__instance);
            if (sources == null || sources.Count == 0)
                return;

            foreach (var kv in sources)
            {
                if (kv.Value != null)
                    kv.Value.volume = 0f;
            }
        }
    }

    // --- Fix efecto Doppler 3D en voz de jugadores (evita distorsion de tono al correr rapido en lobby o vibrar) ---

    [HarmonyPatch(typeof(PlayerVoiceHandler))]
    internal static class PlayerVoiceDopplerFixPatch
    {
        private static readonly AccessTools.FieldRef<PlayerVoiceHandler, AudioSource?> AudioSourceRef =
            AccessTools.FieldRefAccess<PlayerVoiceHandler, AudioSource?>("audioSource");

        [HarmonyPatch("Awake")]
        [HarmonyPostfix]
        private static void OnAwake(PlayerVoiceHandler __instance) => ZeroDoppler(__instance);

        [HarmonyPatch("OnEnable")]
        [HarmonyPostfix]
        private static void OnEnable(PlayerVoiceHandler __instance) => ZeroDoppler(__instance);

        [HarmonyPatch("Update")]
        [HarmonyPostfix]
        private static void OnUpdate(PlayerVoiceHandler __instance) => ZeroDoppler(__instance);

        private static void ZeroDoppler(PlayerVoiceHandler handler)
        {
            if (handler == null) return;
            AudioSource? src = AudioSourceRef(handler);
            if (src != null && src.dopplerLevel != 0f)
                src.dopplerLevel = 0f;
        }
    }

    // --- FPS nativo: aplicar recien cuando se suelta/estabiliza el slider ---

    [HarmonyPatch(typeof(MaxFramerateSetting), nameof(MaxFramerateSetting.ApplyValue))]
    internal static class MaxFramerateDebouncePatch
    {
        private static bool Prefix(MaxFramerateSetting __instance)
        {
            if (Deferred.FlushingFps)
                return true;
            Deferred.RequestFps(__instance);
            return false;
        }
    }
}
