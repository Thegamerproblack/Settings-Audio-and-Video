using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Deteccion suave (soft-compatibility) de otros mods instalados en BepInEx.
    /// Se evalua una sola vez cuando ya terminaron de cargar todos los plugins para evitar
    /// conflictos visuales o duplicados en modpacks grandes, sin romper nada si no estan presentes.
    /// </summary>
    internal static class ModCompat
    {
        private static bool _scanned;

        public static bool HasExternalVideoProgress { get; private set; }
        public static bool HasExternalScoreHud { get; private set; }
        public static bool HasExternalFlashlightSlot { get; private set; }
        public static bool HasExternalThirdPerson { get; private set; }

        public static string? ExternalVideoProgressName { get; private set; }
        public static string? ExternalScoreHudName { get; private set; }
        public static string? ExternalFlashlightSlotName { get; private set; }
        public static string? ExternalThirdPersonName { get; private set; }

        public static void EnsureScanned()
        {
            if (_scanned)
                return;
            _scanned = true;

            try
            {
                Dictionary<string, PluginInfo>? plugins = Chainloader.PluginInfos;
                if (plugins == null || plugins.Count == 0)
                    return;

                foreach (var kv in plugins)
                {
                    string guid = kv.Key ?? string.Empty;
                    if (string.Equals(guid, NativeOptionsAudioVideoPlugin.PluginGuid, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string name = kv.Value?.Metadata?.Name ?? guid;
                    string combined = guid + " " + name;

                    if (!HasExternalVideoProgress && MatchesAny(combined, "videoprogress", "extractprogress", "video_progress"))
                    {
                        HasExternalVideoProgress = true;
                        ExternalVideoProgressName = name;
                    }

                    if (!HasExternalScoreHud && MatchesAny(combined, "truescore", "true_score", "quotascore", "realscore"))
                    {
                        HasExternalScoreHud = true;
                        ExternalScoreHudName = name;
                    }

                    if (!HasExternalFlashlightSlot && MatchesAny(combined, "flashlightslot", "shoulderlight", "shoulderflashlight", "flashlight_slot"))
                    {
                        HasExternalFlashlightSlot = true;
                        ExternalFlashlightSlotName = name;
                    }

                    if (!HasExternalThirdPerson && MatchesAny(combined, "thirdperson", "third_person"))
                    {
                        HasExternalThirdPerson = true;
                        ExternalThirdPersonName = name;
                    }
                }

                if (HasExternalVideoProgress)
                    NativeOptionsAudioVideoPlugin.Log.LogInfo($"[ModCompat] Detectado '{ExternalVideoProgressName}': cediendo barra de extraccion para evitar superposicion.");
                if (HasExternalScoreHud)
                    NativeOptionsAudioVideoPlugin.Log.LogInfo($"[ModCompat] Detectado '{ExternalScoreHudName}': cediendo texto de Score en HUD para evitar conflictos.");
                if (HasExternalFlashlightSlot)
                    NativeOptionsAudioVideoPlugin.Log.LogInfo($"[ModCompat] Detectado '{ExternalFlashlightSlotName}': conviviendo en modo compatible (podes desactivar Shoulder Flashlight si preferis el otro mod).");
                if (HasExternalThirdPerson)
                    NativeOptionsAudioVideoPlugin.Log.LogInfo($"[ModCompat] Detectado '{ExternalThirdPersonName}': conviviendo en modo compatible (podes desactivar Third Person en QoL si preferis el otro mod).");
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"[ModCompat] Error escaneando plugins: {ex.Message}");
            }
        }

        private static bool MatchesAny(string haystack, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
