using UnityEngine;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Agrupa cambios rapidos (ej. arrastrar un slider) y los aplica una sola vez cuando el valor
    /// se estabiliza. Tambien difiere el guardado del .cfg para no escribir disco en cada tick.
    /// Sin asignaciones por frame.
    /// </summary>
    internal static class Deferred
    {
        private const float Delay = 0.4f;

        private static float _deadline = -1f;
        private static bool _graphics;
        private static bool _cfgDirty;
        private static MaxFramerateSetting? _fps;

        /// <summary>True mientras se ejecuta el ApplyValue original diferido.</summary>
        internal static bool FlushingFps;

        public static void RequestGraphics() { _graphics = true; _cfgDirty = true; Bump(); }
        public static void RequestFps(MaxFramerateSetting s) { _fps = s; Bump(); }
        public static void MarkConfigDirty() { _cfgDirty = true; Bump(); }

        private static void Bump() => _deadline = Time.unscaledTime + Delay;

        public static void Tick()
        {
            if (_deadline < 0f || Time.unscaledTime < _deadline)
                return;
            _deadline = -1f;
            Flush();
        }

        public static void Flush()
        {
            if (_graphics)
            {
                _graphics = false;
                GraphicsManager.Apply();
            }

            if (_fps != null)
            {
                MaxFramerateSetting s = _fps;
                _fps = null;
                FlushingFps = true;
                try { s.ApplyValue(); }
                catch (System.Exception ex) { NativeOptionsAudioVideoPlugin.Log.LogWarning($"FPS diferido: {ex.Message}"); }
                finally { FlushingFps = false; }
            }

            if (_cfgDirty)
            {
                _cfgDirty = false;
                NativeOptionsAudioVideoPlugin.Instance.SaveConfigNow();
            }
        }
    }
}
