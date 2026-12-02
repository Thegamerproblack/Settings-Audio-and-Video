using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Unity.Mathematics;
using UnityEngine;
using Zorro.Settings;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>Categorias personalizadas agregadas como pestanas al menu nativo de Settings.</summary>
    internal static class ModCategories
    {
        // IDs altos unicos para evitar cualquier colision con otros mods que agreguen pestanas a Settings
        public const SettingCategory Camera = (SettingCategory)42801;
        public const SettingCategory QoL = (SettingCategory)42802;
    }

    /// <summary>Provee un texto de ayuda en ingles mostrado al pasar el mouse sobre el icono (?).</summary>
    internal interface IModSettingTooltip
    {
        string? Tooltip { get; }
    }

    // ------------------------------------------------------------------
    // Bases: cada ajuste nativo esta respaldado por un ConfigEntry<T>.
    // ------------------------------------------------------------------

    public abstract class CfgBoolSetting : BoolSetting, IExposedSetting, IModSettingTooltip
    {
        private ConfigEntry<bool>? _entry;
        private EventHandler? _handler;

        internal abstract ConfigEntry<bool> GetEntry();
        protected abstract string DisplayName { get; }
        protected virtual string? TooltipText => null;
        protected virtual SettingCategory Category => SettingCategory.Audio;
        protected virtual void OnChanged() { }

        public string? Tooltip => TooltipText != null ? ModLocale.Tr(TooltipText) : null;
        private ConfigEntry<bool>? Entry => _entry ??= SafeGet();
        private ConfigEntry<bool>? SafeGet() { try { return GetEntry(); } catch { return null; } }

        public SettingCategory GetSettingCategory() => Category;
        public string GetDisplayName() => ModLocale.Tr(DisplayName);
        protected override bool GetDefaultValue() => Entry != null && (bool)Entry.DefaultValue;

        public override void Load(ISettingsSaveLoad loader)
        {
            base.Load(loader);
            if (Entry != null)
            {
                Value = Entry.Value;
                Subscribe();
            }
        }

        public override void ApplyValue()
        {
            if (Entry != null && Entry.Value != Value)
                Entry.Value = Value;
            Deferred.MarkConfigDirty();
            OnChanged();
        }

        private void Subscribe()
        {
            if (_handler != null || Entry == null) return;
            _handler = (_, __) => { if (Value != Entry!.Value) { Value = Entry.Value; OnChanged(); } };
            Entry.SettingChanged += _handler;
        }

        public override void Dispose()
        {
            if (_handler != null && Entry != null) Entry.SettingChanged -= _handler;
            _handler = null;
            base.Dispose();
        }
    }

    public abstract class CfgFloatSetting : FloatSetting, IExposedSetting, IModSettingTooltip
    {
        private ConfigEntry<float>? _entry;
        private EventHandler? _handler;

        internal abstract ConfigEntry<float> GetEntry();
        protected abstract string DisplayName { get; }
        protected virtual string? TooltipText => null;
        protected virtual SettingCategory Category => SettingCategory.Audio;
        protected virtual void OnChanged() { }

        public string? Tooltip => TooltipText != null ? ModLocale.Tr(TooltipText) : null;
        private ConfigEntry<float>? Entry => _entry ??= SafeGet();
        private ConfigEntry<float>? SafeGet() { try { return GetEntry(); } catch { return null; } }

        public SettingCategory GetSettingCategory() => Category;
        public string GetDisplayName() => ModLocale.Tr(DisplayName);
        protected override float GetDefaultValue() => Entry != null ? (float)Entry.DefaultValue : 0f;

        protected override float2 GetMinMaxValue()
        {
            if (Entry?.Description.AcceptableValues is AcceptableValueRange<float> r)
                return new float2(r.MinValue, r.MaxValue);
            return new float2(0f, 1f);
        }

        public override void Load(ISettingsSaveLoad loader)
        {
            base.Load(loader);
            if (Entry != null)
            {
                Value = Clamp(Entry.Value);
                Subscribe();
            }
        }

        public override void ApplyValue()
        {
            if (Entry != null && !Mathf.Approximately(Entry.Value, Value))
                Entry.Value = Value;
            Deferred.MarkConfigDirty();
            OnChanged();
        }

        private void Subscribe()
        {
            if (_handler != null || Entry == null) return;
            _handler = (_, __) =>
            {
                float v = Clamp(Entry!.Value);
                if (!Mathf.Approximately(Value, v)) { Value = v; OnChanged(); }
            };
            Entry.SettingChanged += _handler;
        }

        public override void Dispose()
        {
            if (_handler != null && Entry != null) Entry.SettingChanged -= _handler;
            _handler = null;
            base.Dispose();
        }
    }

    /// <summary>Slider nativo (float) respaldado por un ConfigEntry&lt;int&gt;.</summary>
    public abstract class CfgIntSliderSetting : FloatSetting, IExposedSetting, IModSettingTooltip
    {
        private ConfigEntry<int>? _entry;
        private EventHandler? _handler;

        internal abstract ConfigEntry<int> GetEntry();
        protected abstract string DisplayName { get; }
        protected virtual string? TooltipText => null;
        protected virtual SettingCategory Category => SettingCategory.Graphics;
        protected virtual void OnChanged() { }

        public string? Tooltip => TooltipText != null ? ModLocale.Tr(TooltipText) : null;
        private ConfigEntry<int>? Entry => _entry ??= SafeGet();
        private ConfigEntry<int>? SafeGet() { try { return GetEntry(); } catch { return null; } }

        public SettingCategory GetSettingCategory() => Category;
        public string GetDisplayName() => ModLocale.Tr(DisplayName);
        protected override float GetDefaultValue() => Entry != null ? (int)Entry.DefaultValue : 0;

        protected override float2 GetMinMaxValue()
        {
            if (Entry?.Description.AcceptableValues is AcceptableValueRange<int> r)
                return new float2(r.MinValue, r.MaxValue);
            return new float2(0f, 1f);
        }

        public override float Clamp(float value) => Mathf.RoundToInt(base.Clamp(value));
        public override string Expose(float result) => Mathf.RoundToInt(result).ToString();

        public override void Load(ISettingsSaveLoad loader)
        {
            base.Load(loader);
            if (Entry != null)
            {
                Value = Clamp(Entry.Value);
                Subscribe();
            }
        }

        public override void ApplyValue()
        {
            int v = Mathf.RoundToInt(Value);
            if (Entry != null && Entry.Value != v)
                Entry.Value = v;
            Deferred.MarkConfigDirty();
            OnChanged();
        }

        private void Subscribe()
        {
            if (_handler != null || Entry == null) return;
            _handler = (_, __) =>
            {
                float v = Clamp(Entry!.Value);
                if (Mathf.RoundToInt(Value) != Entry.Value) { Value = v; OnChanged(); }
            };
            Entry.SettingChanged += _handler;
        }

        public override void Dispose()
        {
            if (_handler != null && Entry != null) Entry.SettingChanged -= _handler;
            _handler = null;
            base.Dispose();
        }
    }

    /// <summary>Dropdown nativo (EnumSetting) respaldado por un ConfigEntry&lt;int&gt;.</summary>
    public abstract class CfgEnumSetting : EnumSetting, IExposedSetting, IModSettingTooltip
    {
        private ConfigEntry<int>? _entry;
        private EventHandler? _handler;

        internal abstract ConfigEntry<int> GetEntry();
        protected abstract string DisplayName { get; }
        protected virtual string? TooltipText => null;
        protected virtual SettingCategory Category => SettingCategory.Graphics;
        protected virtual void OnChanged() { }

        public string? Tooltip => TooltipText != null ? ModLocale.Tr(TooltipText) : null;
        private ConfigEntry<int>? Entry => _entry ??= SafeGet();
        private ConfigEntry<int>? SafeGet() { try { return GetEntry(); } catch { return null; } }

        public SettingCategory GetSettingCategory() => Category;
        public string GetDisplayName() => ModLocale.Tr(DisplayName);
        public override int GetDefaultValue() => Entry != null ? (int)Entry.DefaultValue : 0;

        public override void Load(ISettingsSaveLoad loader)
        {
            base.Load(loader);
            if (Entry != null)
            {
                int v = Entry.Value;
                if (IsValidValue(v)) Value = v;
                Subscribe();
            }
        }

        public override void ApplyValue()
        {
            if (Entry != null && Entry.Value != Value)
                Entry.Value = Value;
            Deferred.MarkConfigDirty();
            OnChanged();
        }

        private void Subscribe()
        {
            if (_handler != null || Entry == null) return;
            _handler = (_, __) =>
            {
                int v = Entry!.Value;
                if (IsValidValue(v) && Value != v) { Value = v; OnChanged(); }
            };
            Entry.SettingChanged += _handler;
        }

        public override void Dispose()
        {
            if (_handler != null && Entry != null) Entry.SettingChanged -= _handler;
            _handler = null;
            base.Dispose();
        }
    }

    /// <summary>Tecla rebindable nativa (KeyCodeSettingUI) respaldada por un ConfigEntry&lt;KeyCode&gt;.</summary>
    public abstract class CfgKeyCodeSetting : KeyCodeSetting, IExposedSetting, IModSettingTooltip
    {
        private ConfigEntry<KeyCode>? _entry;
        private EventHandler? _handler;

        internal abstract ConfigEntry<KeyCode> GetEntry();
        protected abstract string DisplayName { get; }
        protected virtual string? TooltipText => null;
        protected virtual SettingCategory Category => SettingCategory.Audio;
        protected virtual void OnChanged() { }

        public string? Tooltip => TooltipText != null ? ModLocale.Tr(TooltipText) : null;
        private ConfigEntry<KeyCode>? Entry => _entry ??= SafeGet();
        private ConfigEntry<KeyCode>? SafeGet() { try { return GetEntry(); } catch { return null; } }

        public SettingCategory GetSettingCategory() => Category;
        public string GetDisplayName() => ModLocale.Tr(DisplayName);
        protected override KeyCode GetDefaultKey() => Entry != null ? (KeyCode)Entry.DefaultValue : KeyCode.None;

        public override void Load(ISettingsSaveLoad loader)
        {
            base.Load(loader);
            if (Entry != null)
            {
                Value = (int)Entry.Value;
                Subscribe();
            }
        }

        public override void ApplyValue()
        {
            base.ApplyValue();
            KeyCode kc = (KeyCode)Value;
            if (Entry != null && Entry.Value != kc)
                Entry.Value = kc;
            Deferred.MarkConfigDirty();
            OnChanged();
        }

        private void Subscribe()
        {
            if (_handler != null || Entry == null) return;
            _handler = (_, __) =>
            {
                int v = (int)Entry!.Value;
                if (Value != v) { Value = v; OnChanged(); }
            };
            Entry.SettingChanged += _handler;
        }

        public override void Dispose()
        {
            if (_handler != null && Entry != null) Entry.SettingChanged -= _handler;
            _handler = null;
            base.Dispose();
        }
    }

    // ------------------------------ AUDIO ------------------------------

    [ContentWarningSetting]
    public class SmoothVolumeCurvesSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.SmoothVolumeCurves;
        protected override string DisplayName => "Smooth Volume Sliders (Master/SFX/Voice)";
        protected override string TooltipText =>
            "Fixes the game's Master, SFX, and Voice sliders with a smooth perceptual volume curve and removes the sudden mute drop near zero.";
        protected override void OnChanged() => VolumeCurveHelper.ReapplyNativeVolumes();
    }

    [ContentWarningSetting]
    public class MicGainSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.MicGain;
        protected override string DisplayName => "Mic Boost (Live Voice)";
        protected override string TooltipText =>
            "Multiplies your microphone volume sent to other players via Photon Voice (1.0 = default, up to 5.0x).";
    }

    [ContentWarningSetting]
    public class MicSoftLimiterSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.MicSoftLimiter;
        protected override string DisplayName => "Mic Soft Limiter (Anti-Clipping)";
        protected override string TooltipText =>
            "Applies a smooth tanh soft-clipper to both live voice and camera mic recordings to prevent harsh distortion when boosting gain.";
    }

    [ContentWarningSetting]
    public class MicNoiseGateSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.MicNoiseGate;
        protected override string DisplayName => "Mic Noise Gate (0=Off)";
        protected override string TooltipText =>
            "Mutes quiet background noise (fans, breathing, keyboard) below this level in both live voice and recordings. Leave at 0 to disable.";
    }

    [ContentWarningSetting]
    public class MasterLimiterSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.MasterLimiter;
        protected override string DisplayName => "Anti-Jumpscare Audio Limiter";
        protected override string TooltipText =>
            "Soft-compresses sudden loud spikes (screams, explosions, jumpscares) above the ceiling without lowering quiet footsteps or whispers.";
        protected override void OnChanged() => MasterAudioLimiter.RefreshEnabled();
    }

    [ContentWarningSetting]
    public class MasterLimiterCeilingSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.MasterLimiterCeiling;
        protected override string DisplayName => "Audio Limiter Ceiling";
        protected override string TooltipText =>
            "Maximum loudness threshold for the Anti-Jumpscare Audio Limiter (lower = stronger protection against loud spikes, 0.65 = balanced).";
    }

    [ContentWarningSetting]
    public class ShowMicMeterSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ShowMicMeter;
        protected override string DisplayName => "Live Mic Volume Meter (HUD)";
        protected override string TooltipText =>
            "Shows a compact live mic bar in the bottom-left corner displaying your real post-boost and post-noise-gate microphone level (turns red on clipping).";
        protected override void OnChanged() => HudOverlay.RefreshVisibility();
    }

    [ContentWarningSetting]
    public class ShowLoudSoundAlertSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ShowLoudSoundAlert;
        protected override string DisplayName => "Loud Sound Visual Alert (HUD)";
        protected override string TooltipText =>
            "Accessibility option: flashes a subtle visual indicator at the top of the screen when a loud sound plays (useful when playing at low volume).";
        protected override void OnChanged()
        {
            MasterAudioLimiter.RefreshEnabled();
            HudOverlay.RefreshVisibility();
        }
    }

    [ContentWarningSetting]
    public class QuickMicMuteSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.QuickMicMuteEnabled;
        protected override string DisplayName => "Quick Mic Mute Toggle";
        protected override string TooltipText =>
            "Enables the quick mic mute hotkey (default: M) to instantly mute/unmute both live voice and camera recordings with a Discord-style sound and discrete 'MIC MUTED' HUD badge.";
        protected override void OnChanged()
        {
            if (!Value)
                MicMuteController.SetMuted(false);
        }
    }

    [ContentWarningSetting]
    public class MicMuteKeySetting : CfgKeyCodeSetting
    {
        internal override ConfigEntry<KeyCode> GetEntry() => ModConfig.MicMuteKey;
        protected override string DisplayName => "Quick Mic Mute Key";
        protected override SettingCategory Category => SettingCategory.Audio;
        protected override string TooltipText =>
            "Click and press any key to rebind the Quick Mic Mute hotkey (default: M).";
        protected override void OnChanged() => HudOverlay.RefreshVisibility();
    }

    [ContentWarningSetting]
    public class RadioVolumeSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.RadioVolume;
        protected override string DisplayName => "Radio Volume";
        protected override string TooltipText =>
            "Adjusts the volume multiplier of the Artifact Radio in real time (1.0 = default, 0.0 = mute).";
        protected override void OnChanged() => RadioInjector.ApplyRadioVolumeToScene();
    }

    [ContentWarningSetting]
    public class TvVolumeSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.TvVolume;
        protected override string DisplayName => "TV Video Volume";
        protected override string TooltipText =>
            "Adjusts the playback volume of recorded videos on the house TV independently from game SFX (1.0 = default, 0.0 = mute).";
        protected override void OnChanged() => TvAudioDucking.ApplyTvVolume();
    }

    [ContentWarningSetting]
    public class MuteAmbientOnTvSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.MuteAmbientOnTv;
        protected override string DisplayName => "Mute Radio & Ambient During TV";
        protected override string TooltipText =>
            "Automatically mutes the lobby radio and ambient audio loops while watching recorded videos on the house TV so you can hear the clip clearly.";
    }

    [ContentWarningSetting]
    public class AltTabVolumeSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.AltTabVolume;
        protected override string DisplayName => "Volume When Alt-Tabbed (1=Normal)";
        protected override string TooltipText =>
            "Automatically lowers or mutes game audio when the game window loses focus (0 = mute on Alt-Tab, 1 = no change).";
    }

    [ContentWarningSetting]
    public class CustomRadioAudioSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.CustomRadio;
        protected override string DisplayName => "Custom Radio Audio (Folder)";
        protected override string TooltipText =>
            "Adds .wav, .ogg, and .mp3 songs from CustomAudio/Radio to the Artifact Radio pool. Syncs in multiplayer if all players have the same files.";
    }

    [ContentWarningSetting]
    public class CustomSoundboardAudioSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.CustomSoundboard;
        protected override string DisplayName => "Custom Soundboard (Shop 24-Sound Box)";
        protected override string TooltipText =>
            "Loads .wav/.ogg/.mp3 files from CustomAudio/Soundboard into the shop Sound Player. Prefix with 01_..24_ to replace a slot, or use any name to add extra sounds beyond 24.";
    }

    [ContentWarningSetting]
    public class CustomSfxAudioSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.CustomSfx;
        protected override string DisplayName => "Custom SFX Override (Folder)";
        protected override string TooltipText =>
            "Replaces game sounds with files from CustomAudio/SFX whose filename (without extension) matches either the AudioClip name or the SFX_Instance name.";
    }

    [ContentWarningSetting]
    public class LogSfxNamesSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.LogSfxNames;
        protected override string DisplayName => "Custom SFX: Log Sound Names";
        protected override string TooltipText =>
            "Prints each unique SFX_Instance and AudioClip name to BepInEx/LogOutput.log as sounds play, so you know the exact filename to use in CustomAudio/SFX. Turn this back OFF when done to keep your log clean.";
    }

    // ------------------------------ CAMERA -----------------------------

    [ContentWarningSetting]
    public class CameraFpsSetting : CfgIntSliderSetting
    {
        internal override ConfigEntry<int> GetEntry() => ModConfig.CameraFps;
        protected override string DisplayName => "Recording FPS (24=Vanilla)";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Frames per second for recorded camera videos (15 to 60, vanilla = 24). Syncs both capture rate and WebM encoder so playback stays at normal speed. Higher FPS creates slightly larger clips.";
        protected override void OnChanged()
        {
            CameraManager.ApplyCameraFps();
            CameraManager.CheckMultiplayerHighQualityWarning();
        }
    }

    [ContentWarningSetting]
    public class CameraResolutionSetting : CfgEnumSetting
    {
        private static readonly List<string> Choices = new List<string>
        {
            "420p (Vanilla)",
            "512p (Medium)",
            "640p (High)",
            "720p (HD)",
            "960p (Ultra)"
        };
        internal override ConfigEntry<int> GetEntry() => ModConfig.CameraResolution;
        protected override string DisplayName => "Recording Resolution";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Square camera capture & saved video resolution (420x420 vanilla up to 960x960 Ultra). Solo: any resolution works. Multiplayer: 512p-640p is recommended because 960p creates huge clips that can hit the game's 60s transfer timeout.";
        public override List<string> GetChoices() => ModLocale.TrList(Choices);
        protected override void OnChanged()
        {
            CameraManager.ApplyCameraResolution();
            CameraManager.CheckMultiplayerHighQualityWarning();
        }
    }

    [ContentWarningSetting]
    public class CameraQualitySetting : CfgEnumSetting
    {
        private static readonly List<string> Choices = new List<string>
        {
            "Vanilla",
            "Balanced (800 kbps)",
            "High (2000 kbps)",
            "Ultra (4500 kbps)"
        };
        internal override ConfigEntry<int> GetEntry() => ModConfig.CameraQuality;
        protected override string DisplayName => "Recording Video Quality";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Controls WebM video bitrate and compression quality. Solo: High/Ultra work great. Multiplayer: Balanced (800 kbps) is recommended so clips transfer reliably within the game's 60-second extraction timeout.";
        public override List<string> GetChoices() => ModLocale.TrList(Choices);
        protected override void OnChanged() => CameraManager.CheckMultiplayerHighQualityWarning();
    }

    [ContentWarningSetting]
    public class CameraMicRecordingSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.CameraRecordMic;
        protected override string DisplayName => "Record My Microphone";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Choose whether your own microphone is recorded into camera video clips.";
    }

    [ContentWarningSetting]
    public class RecordingMicGainSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.RecordingMicGain;
        protected override string DisplayName => "Mic Boost in Recordings";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Boosts your microphone volume inside recorded camera videos independently of live voice chat (1.5 = game default, up to 10.0x).";
    }

    [ContentWarningSetting]
    public class RecordingGameAudioGainSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.RecordingGameAudioGain;
        protected override string DisplayName => "Game Audio in Recordings";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Controls how loud game sounds and teammates' voices are inside recorded camera videos (1.0 = default).";
    }

    [ContentWarningSetting]
    public class CameraBeepIntervalSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.CameraBleepInterval;
        protected override string DisplayName => "Find-Me Beep Interval (s)";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Seconds between 'find-me' locator beeps when a camera is dropped on the ground (lower = faster beeps).";
    }

    [ContentWarningSetting]
    public class ShowVideoExtractionProgressSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ShowVideoExtractionProgress;
        protected override string DisplayName => "Video Machine: Extraction Progress Bar";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Displays a live progress bar, real chunk-by-chunk download percentage, clips ready count, and waiting-for-players status on the Video Extraction Machine screen.";
    }

    [ContentWarningSetting]
    public class UseCustomVideoSaveFolderSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.UseCustomVideoSaveFolder;
        protected override string DisplayName => "Custom Saved Videos Folder";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Saves final videos directly to your chosen folder instead of your Desktop. IMPORTANT: Pick a folder with 'Saved Videos: Choose Folder' (PICK) — if Windows/OneDrive blocks the default Videos folder, saving may fail until you assign one.";
    }

    [ContentWarningSetting]
    public class TimestampVideoNamesSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.TimestampVideoNames;
        protected override string DisplayName => "Timestamp Saved Filenames";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Names saved videos with date and time (CW_2026-11-30_18-05-12.webm) instead of random IDs.";
    }

    [ContentWarningSetting]
    public class UseCustomClipsFolderSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.UseCustomClipsFolder;
        protected override string DisplayName => "Dedicated Clips Folder (No %TEMP%)";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Stores raw clips in a dedicated TempClips folder (outside Windows %TEMP%\\Rec) until stitched into the final video. IMPORTANT: Pick a folder with 'Raw Clips: Choose Folder' (PICK) to avoid Windows permission errors. Takes effect on the next match.";
    }

    [ContentWarningSetting]
    public class KeepClipsOnExitSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.KeepClipsOnExit;
        protected override string DisplayName => "Keep Raw Clips on Exit";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "OFF by default: temporary clips are deleted automatically when leaving a match or closing the game. If turned ON, keeps up to the last 5 videos (max 500 MB) in 'TempClips_Kept' and automatically deletes the oldest one when the limit is crossed.";
    }

    [ContentWarningSetting]
    public class SafeRecorderCleanupSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.SafeRecorderCleanup;
        protected override string DisplayName => "Anti-Crash Recorder Cleanup";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Guards VideoCamera.StopRecording and OnDestroy against null references so broken/dropped cameras never crash or freeze the Extract Video Machine.";
    }

    // ----------------------------- GRAPHICS ----------------------------

    [ContentWarningSetting]
    public class GraphicsPresetSetting : CfgEnumSetting
    {
        private static readonly List<string> Choices = new List<string> { "Custom", "Original", "Balanced", "Max FPS" };
        internal override ConfigEntry<int> GetEntry() => ModConfig.GraphicsPreset;
        protected override string DisplayName => "Quick Graphics Preset";
        protected override string TooltipText =>
            "One-click graphics profile: Original (native visuals), Balanced (85% + FSR 1 + 2x MSAA), or Max FPS (65% + FSR 1 + no shadows/fog). Automatically switches to Custom when you tweak sliders manually.";
        public override List<string> GetChoices() => ModLocale.TrList(Choices);
        protected override void OnChanged()
        {
            if (Value > 0)
                GraphicsManager.ApplyPreset(Value);
        }
    }

    [ContentWarningSetting]
    public class UrpRenderScaleSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.RenderScale;
        protected override string DisplayName => "Render Scale (URP)";
        protected override string TooltipText =>
            "Internal 3D rendering resolution scale (0.50 to 1.00). Lower values boost FPS, especially when combined with FSR 1 upscaling.";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class UrpFsr1EnabledSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.UseFsr1;
        protected override string DisplayName => "Upscaling Filter: FSR 1";
        protected override string TooltipText =>
            "Enables Unity URP's built-in AMD FSR 1 upscaler (works on both AMD and NVIDIA GPUs) to sharpen lower Render Scales.";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class UrpFsrSharpnessSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.FsrSharpness;
        protected override string DisplayName => "FSR 1 Sharpness";
        protected override string TooltipText =>
            "Controls FSR 1 edge sharpening intensity (0.0 = soft, 0.92 = balanced, up to 2.0 = very sharp). Avoid stacking with driver sharpening.";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class MsaaQualitySetting : CfgEnumSetting
    {
        private static readonly List<string> Choices = new List<string> { "Off", "2x (MSAA + FXAA)", "4x (MSAA + SMAA)", "8x (MSAA + SMAA High)" };
        internal override ConfigEntry<int> GetEntry() => ModConfig.MsaaMode;
        protected override string DisplayName => "Anti-Aliasing";
        protected override string TooltipText =>
            "Controls hardware URP MSAA and post-process anti-aliasing (FXAA/SMAA) on the main camera. Lowering to Off or 2x saves GPU power and boosts FPS.";
        public override List<string> GetChoices() => ModLocale.TrList(Choices);
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class DisableRealtimeShadowsSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.DisableShadows;
        protected override string DisplayName => "Disable Shadows (FPS Boost)";
        protected override string TooltipText =>
            "Completely disables real-time shadows for a major FPS boost. Turning it back OFF cleanly restores your native Shadow Quality setting.";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class ShadowDistanceScaleSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.ShadowDistanceScale;
        protected override string DisplayName => "Shadow Distance Scale";
        protected override string TooltipText =>
            "Multiplies your native Shadow Quality draw distance (0.25 to 1.00). Great way to gain FPS while keeping close-range shadows visible.";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class MaxAdditionalLightsSetting : CfgIntSliderSetting
    {
        internal override ConfigEntry<int> GetEntry() => ModConfig.MaxAdditionalLights;
        protected override string DisplayName => "Max Additional Lights (0-8)";
        protected override string TooltipText =>
            "Limits how many secondary lights (flashlights, flares, lamps) shade each object in URP. Lowering from 8 to 2-4 improves FPS in dark areas.";
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class TextureMipmapLimitSetting : CfgIntSliderSetting
    {
        internal override ConfigEntry<int> GetEntry() => ModConfig.MipmapLimit;
        protected override string DisplayName => "Texture Mipmap Limit (0=Max)";
        protected override string TooltipText =>
            "Reduces texture resolution to save VRAM and improve performance (0 = full quality, 1 = half, 2 = quarter, 3 = eighth).";
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class VSyncToggleSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.VSync;
        protected override string DisplayName => "VSync";
        protected override string TooltipText =>
            "Synchronizes frame presentation with your monitor refresh rate to prevent screen tearing (may add slight input latency).";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() => Deferred.RequestGraphics();
    }

    [ContentWarningSetting]
    public class DisableFogSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.DisableFog;
        protected override string DisplayName => "Disable Fog";
        protected override string TooltipText =>
            "Disables scene fog for clearer visibility and a small FPS boost. Turning it OFF restores the scene's original fog immediately.";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() { GraphicsManager.MarkManualGraphicsChange(); Deferred.RequestGraphics(); }
    }

    [ContentWarningSetting]
    public class CustomFovSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.CustomFov;
        protected override string DisplayName => "Field of View (70=Vanilla)";
        protected override string TooltipText =>
            "Adjusts your camera Field of View (60 to 115 degrees; 70 = game default). Preserves terminal zoom and effects automatically.";
        protected override SettingCategory Category => SettingCategory.Graphics;
    }

    [ContentWarningSetting]
    public class ShowFpsHudSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ShowFpsHud;
        protected override string DisplayName => "FPS & GPU Stats Overlay (HUD)";
        protected override string TooltipText =>
            "Displays FPS, GPU usage (%), and GPU edge temperature (°C, not hotspot) in the top-left corner (supports AMD & NVIDIA GPUs).";
        protected override SettingCategory Category => SettingCategory.Graphics;
        protected override void OnChanged() => HudOverlay.RefreshVisibility();
    }

    // ------------------------------- QoL -------------------------------

    [ContentWarningSetting]
    public class LobbyInfiniteStaminaSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.LobbyInfiniteStamina;
        protected override string DisplayName => "Lobby: Infinite Stamina";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Grants unlimited sprint stamina ONLY while at the Surface house/lobby. Automatically disabled during Old World dives.";
    }

    [ContentWarningSetting]
    public class LobbyMoveSpeedSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.LobbyMoveSpeed;
        protected override string DisplayName => "Lobby: Move Speed Multiplier";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Multiplies movement speed ONLY in the Surface lobby (1.0 = normal, up to 2.5x). Never applies inside Old World matches.";
    }

    [ContentWarningSetting]
    public class LobbyJumpMultiplierSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.LobbyJumpMultiplier;
        protected override string DisplayName => "Lobby: Jump Height Multiplier";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Multiplies jump height ONLY in the Surface lobby (1.0 = normal, up to 2.5x). Never applies inside Old World matches.";
    }

    [ContentWarningSetting]
    public class LobbyDroneRescueSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.LobbyDroneRescue;
        protected override string DisplayName => "Lobby: Drone Rescues Fallen Items";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Host/Lobby only: if any item (including the Video Camera) falls under the ground or off the island in SurfaceScene, the shop delivery drone automatically returns it in a crate with its battery and recorded clips intact.";
    }

    [ContentWarningSetting]
    public class AnyDirectionSprintSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.AnyDirectionSprint;
        protected override string DisplayName => "Sprint in Any Direction";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "OFF by default: allows sprinting sideways, diagonally, or backwards while holding Sprint (ideal for filming monsters while backing up). Improved over vanilla: holding Sprint while standing still never drains stamina or breaks crouch.";
    }

    [ContentWarningSetting]
    public class MouseWheelHotbarSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.MouseWheelHotbar;
        protected override string DisplayName => "Mouse Wheel Hotbar Switching";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Scroll the mouse wheel to switch inventory slots (1-3). Automatically pauses while holding the Video Camera or Sound Player so zoom and sound selection still work.";
    }

    [ContentWarningSetting]
    public class ShoulderFlashlightSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ShoulderFlashlightEnabled;
        protected override string DisplayName => "Shoulder Flashlight";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Tap the Shoulder Flashlight key (default: F) while holding any flashlight to wear it invisibly centered on your chest (frees the slot). Tap to toggle ON/OFF or HOLD to drop. Friends with the mod see your light beam; vanilla friends will not see it.";
    }

    [ContentWarningSetting]
    public class ShoulderFlashlightKeySetting : CfgKeyCodeSetting
    {
        internal override ConfigEntry<KeyCode> GetEntry() => ModConfig.ShoulderFlashlightKey;
        protected override string DisplayName => "Shoulder Flashlight Key";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Click and press any key to rebind the Shoulder Flashlight hotkey (default: F).";
        protected override void OnChanged() => HudOverlay.RefreshVisibility();
    }

    [ContentWarningSetting]
    public class ShowShoulderBatteryHudSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ShowShoulderBatteryHud;
        protected override string DisplayName => "Shoulder Flashlight: Show Battery (HUD)";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Shows a compact warm-toned battery bar next to the inventory whenever a flashlight is mounted on your chest/shoulder (displays ON/OFF status, percentage, and charging state).";
        protected override void OnChanged() => HudOverlay.RefreshVisibility();
    }

    [ContentWarningSetting]
    public class ThirdPersonEnabledSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ThirdPersonEnabled;
        protected override string DisplayName => "Third Person Camera (Toggleable)";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Allows toggling between First Person and smooth wall-aware Third Person camera using the Third Person Toggle Key (default: V). Automatically switches back to First Person in terminals, spectate, or death.";
        protected override void OnChanged()
        {
            if (!Value)
                ThirdPersonCamera.SetActive(false);
        }
    }

    [ContentWarningSetting]
    public class ThirdPersonKeySetting : CfgKeyCodeSetting
    {
        internal override ConfigEntry<KeyCode> GetEntry() => ModConfig.ThirdPersonKey;
        protected override string DisplayName => "Third Person Toggle Key";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Click and press any key to rebind the Third Person Camera toggle key (default: V).";
    }

    [ContentWarningSetting]
    public class ThirdPersonDistanceSetting : CfgFloatSetting
    {
        internal override ConfigEntry<float> GetEntry() => ModConfig.ThirdPersonDistance;
        protected override string DisplayName => "Third Person Camera Distance";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Controls how far behind your character the Third Person camera sits (1.5 to 4.5 meters, default 2.6).";
    }

    [ContentWarningSetting]
    public class RecoverCameraLastDaySetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.RecoverCameraLastDay;
        protected override string DisplayName => "Recover Lost Cameras on Last Day";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Host only: if you lose 1 to 3 cameras with recorded videos by the final quota day, the shop drone delivers all lost cameras in a crate so you can extract, watch, and save every video. LAST MOMENT TO CHANGE: must be ON BEFORE returning to the surface on the final day.";
    }

    [ContentWarningSetting]
    public class RecoverCameraCountsScoreSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.RecoverCameraCountsScore;
        protected override string DisplayName => "Recovered Cameras: Count Toward Score";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "OFF by default: videos from recovered last-day cameras do NOT add quota score (watch & save only). Turn ON if you want them to count. LAST MOMENT TO CHANGE: anytime BEFORE inserting the extracted disc (CD) into the TV.";
    }

    [ContentWarningSetting]
    public class RecoverCameraGivesMoneySetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.RecoverCameraGivesMoney;
        protected override string DisplayName => "Recovered Cameras: Give Money";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "OFF by default: videos from recovered last-day cameras do NOT grant ad revenue money when played on the TV. Turn ON if you want them to pay money. LAST MOMENT TO CHANGE: anytime BEFORE inserting the extracted disc (CD) into the TV.";
    }

    [ContentWarningSetting]
    public class ShowRealScoreSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.ShowRealScore;
        protected override string DisplayName => "Show Real Numeric Score";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "Displays the exact underlying numeric score next to views on the quota HUD and TV evaluation screen.";
    }

    [ContentWarningSetting]
    public class PracticeModeNoScoreSetting : CfgBoolSetting
    {
        internal override ConfigEntry<bool> GetEntry() => ModConfig.PracticeModeNoScore;
        protected override string DisplayName => "Practice Mode (Videos Give No Score)";
        protected override SettingCategory Category => ModCategories.QoL;
        protected override string TooltipText =>
            "OFF by default (videos count toward quota normally). Turn ON for practice runs where uploading/watching videos on the TV will NOT add score to your quota.";
    }
}
