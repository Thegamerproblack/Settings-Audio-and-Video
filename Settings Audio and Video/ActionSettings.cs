using System;
using Zorro.Settings;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// "Boton" en el menu nativo: reutiliza el casillero booleano del juego. Al activarlo ejecuta
    /// una accion y vuelve a OFF (no se guarda nada). UiPatches.cs lo dibuja como boton.
    /// </summary>
    public abstract class ActionButtonSetting : BoolSetting, IExposedSetting, IModSettingTooltip
    {
        protected abstract string DisplayName { get; }
        protected virtual string? TooltipText => null;
        protected virtual SettingCategory Category => SettingCategory.Audio;
        protected abstract void Run();
        internal virtual string ButtonLabel => "OPEN";

        public string? Tooltip => TooltipText != null ? ModLocale.Tr(TooltipText) : null;
        public SettingCategory GetSettingCategory() => Category;
        public string GetDisplayName() => ModLocale.Tr(DisplayName);
        protected override bool GetDefaultValue() => false;

        public override void Load(ISettingsSaveLoad loader) { Value = false; }
        public override void Save(ISettingsSaveLoad saver) { }

        public override void ApplyValue()
        {
            if (!Value) return;
            Value = false;
            try { Run(); }
            catch (Exception ex) { NativeOptionsAudioVideoPlugin.Log.LogWarning($"{DisplayName}: {ex.Message}"); }
        }
    }

    // ---- Audio Actions ----

    [ContentWarningSetting]
    public class OpenRadioFolderSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Custom Radio Audio: Browse Folder";
        protected override string TooltipText =>
            "Opens CustomAudio/Radio in File Explorer. Drop .wav, .ogg, or .mp3 files here and click Reload Files.";
        protected override void Run() => NativeOptionsAudioVideoPlugin.OpenFolder(NativeOptionsAudioVideoPlugin.Instance.RadioDir);
    }

    [ContentWarningSetting]
    public class OpenSfxFolderSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Custom SFX: Browse Folder";
        protected override string TooltipText =>
            "Opens CustomAudio/SFX in File Explorer. Name files after the AudioClip or SFX_Instance name (use 'Log Sound Names' to find them).";
        protected override void Run() => NativeOptionsAudioVideoPlugin.OpenFolder(NativeOptionsAudioVideoPlugin.Instance.SfxDir);
    }

    [ContentWarningSetting]
    public class OpenSoundboardFolderSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Custom Soundboard: Browse Folder";
        protected override string TooltipText =>
            "Opens CustomAudio/Soundboard in File Explorer. Name files 01_Name.mp3..24_Name.mp3 to replace slots, or any name to append extra sounds, then click Reload Files.";
        protected override void Run() => NativeOptionsAudioVideoPlugin.OpenFolder(NativeOptionsAudioVideoPlugin.Instance.SoundboardDir);
    }

    [ContentWarningSetting]
    public class ReloadCustomAudioSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Custom Audio: Reload Files";
        protected override string TooltipText =>
            "Unloads previous custom clips and reloads Radio, Soundboard, and SFX folders live without restarting the game.";
        internal override string ButtonLabel => "RELOAD";
        protected override void Run() => NativeOptionsAudioVideoPlugin.Instance.ReloadAllCustomAudio();
    }

    // ---- Camera Actions ----

    [ContentWarningSetting]
    public class PickVideoSaveFolderSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Saved Videos: Choose Folder";
        protected override SettingCategory Category => ModCategories.Camera;
        internal override string ButtonLabel => "PICK";
        protected override string TooltipText =>
            "Opens a Windows folder picker to choose where final saved .webm videos are stored.";
        protected override void Run() => CameraManager.PickVideoSaveFolder();
    }

    [ContentWarningSetting]
    public class OpenVideoSaveFolderSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Saved Videos: Open Folder";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Opens the current final videos folder in File Explorer (defaults to Videos\\Content Warning).";
        protected override void Run() => NativeOptionsAudioVideoPlugin.OpenFolder(CameraManager.GetFinalVideoSaveDir());
    }

    [ContentWarningSetting]
    public class PickClipsFolderSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Raw Clips: Choose Folder";
        protected override SettingCategory Category => ModCategories.Camera;
        internal override string ButtonLabel => "PICK";
        protected override string TooltipText =>
            "Opens a folder picker for the dedicated TempClips staging folder (outside %TEMP%). A TempClips subfolder is used automatically to protect your other files.";
        protected override void Run() => CameraManager.PickClipsFolder();
    }

    [ContentWarningSetting]
    public class OpenClipsFolderSetting : ActionButtonSetting
    {
        protected override string DisplayName => "Raw Clips: Open Folder";
        protected override SettingCategory Category => ModCategories.Camera;
        protected override string TooltipText =>
            "Opens the dedicated TempClips staging folder where raw clips are stored until compiled into a full video.";
        protected override void Run() => NativeOptionsAudioVideoPlugin.OpenFolder(CameraManager.GetClipsDirToOpen());
    }

    // ---- QoL Actions ----

    [ContentWarningSetting]
    public class ViewPointsGuideAction : ActionButtonSetting
    {
        protected override string DisplayName => "Monster & Action Points Guide";
        protected override SettingCategory Category => ModCategories.QoL;
        internal override string ButtonLabel => "VIEW";
        protected override string TooltipText =>
            "Opens an in-game guide listing the exact filming score and estimated views for every monster and player action (read live from the game's BigNumbers data).";
        protected override void Run() => PointsGuideOverlay.Open();
    }

    [ContentWarningSetting]
    public class ResetAllModSettingsAction : ActionButtonSetting
    {
        protected override string DisplayName => "Reset All Mod Settings to Default";
        protected override SettingCategory Category => ModCategories.QoL;
        internal override string ButtonLabel => "RESET";
        protected override string TooltipText =>
            "Restores every setting in CW Audio, Video and QoL (Audio, Camera, Graphics, QoL) back to its default value immediately.";
        protected override void Run() => NativeOptionsAudioVideoPlugin.Instance.ResetAllSettingsToDefaults();
    }
}
