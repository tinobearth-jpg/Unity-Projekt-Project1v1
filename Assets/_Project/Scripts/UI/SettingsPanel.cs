using System.Collections.Generic;
using UnityEngine;

namespace Project1v1.UI
{
    /// <summary>
    /// Einstellungsmenü mit Reitern (Ton, Grafik, Anzeige, Steuerung).
    /// Wird vom Hauptmenü und vom Pausemenü (ESC) benutzt. Änderungen gelten sofort und werden gespeichert.
    /// </summary>
    public class SettingsPanel
    {
        private enum Tab { Audio, Graphics, Display, Controls }
        private static readonly string[] TabNames = { "Ton", "Grafik", "Anzeige", "Steuerung" };
        private static readonly string[] AaNames = { "Aus", "FXAA (schnell)", "SMAA (schöner)" };
        private static readonly FullScreenMode[] WindowModes =
            { FullScreenMode.FullScreenWindow, FullScreenMode.ExclusiveFullScreen, FullScreenMode.Windowed };
        private static readonly string[] WindowModeNames = { "Vollbild (randlos)", "Exklusives Vollbild", "Fenster" };

        private Tab m_Tab = Tab.Audio;
        private List<Vector2Int> m_Resolutions;
        private int m_PendingResolution = -1;
        private int m_PendingWindowMode = -1;
        private Vector2 m_Scroll;

        /// <summary>Zeichnet das Panel. Gibt true zurück, wenn "Zurück" gedrückt wurde.</summary>
        public bool Draw(Rect area)
        {
            GameSettings.EnsureLoaded();
            bool back = false;

            GUILayout.BeginArea(area, MenuUI.Panel);
            GUILayout.Label("EINSTELLUNGEN", MenuUI.Heading);
            GUILayout.Space(MenuUI.S(14));

            // Reiter
            GUILayout.BeginHorizontal(GUILayout.Height(MenuUI.S(46)));
            for (int i = 0; i < TabNames.Length; i++)
            {
                var style = (int)m_Tab == i ? MenuUI.TabActive : MenuUI.Tab;
                if (GUILayout.Button(TabNames[i], style, GUILayout.Height(MenuUI.S(46)), GUILayout.ExpandWidth(true)))
                {
                    m_Tab = (Tab)i;
                    m_Scroll = Vector2.zero;
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(MenuUI.S(18));

            m_Scroll = GUILayout.BeginScrollView(m_Scroll, GUIStyle.none, GUIStyle.none, GUILayout.ExpandHeight(true));
            bool changed;
            switch (m_Tab)
            {
                case Tab.Audio: changed = DrawAudio(); break;
                case Tab.Graphics: changed = DrawGraphics(); break;
                case Tab.Display: changed = DrawDisplay(); break;
                default: changed = DrawControls(); break;
            }
            GUILayout.EndScrollView();

            if (changed)
            {
                GameSettings.Save();
                GameSettings.NotifyChanged();
            }

            GUILayout.Space(MenuUI.S(10));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Standard", MenuUI.Tab, GUILayout.Width(MenuUI.S(170)), GUILayout.Height(MenuUI.S(50))))
            {
                GameSettings.ResetToDefaults();
                GameSettings.Save();
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Zurück", MenuUI.AccentButton, GUILayout.Width(MenuUI.S(200)), GUILayout.Height(MenuUI.S(50))))
                back = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            if (back)
            {
                m_PendingResolution = -1;
                m_PendingWindowMode = -1;
                GameSettings.Save();
            }
            return back;
        }

        // ================= Reiter =================

        private bool DrawAudio()
        {
            float master = MenuUI.SliderRow("Gesamtlautstärke", GameSettings.MasterVolume, 0f, 1f, Percent(GameSettings.MasterVolume));
            float effects = MenuUI.SliderRow("Effekte (Schüsse, Treffer)", GameSettings.EffectsVolume, 0f, 1f, Percent(GameSettings.EffectsVolume));
            GUILayout.Space(MenuUI.S(8));
            GUILayout.Label("Tipp: 0 % = stumm. Die Effekte werden zusätzlich mit der Gesamtlautstärke verrechnet.", MenuUI.Small);

            master = Mathf.Round(master * 100f) / 100f;
            effects = Mathf.Round(effects * 100f) / 100f;
            if (Mathf.Approximately(master, GameSettings.MasterVolume) && Mathf.Approximately(effects, GameSettings.EffectsVolume))
                return false;
            GameSettings.MasterVolume = master;
            GameSettings.EffectsVolume = effects;
            GameSettings.ApplyAudio();
            return true;
        }

        private bool DrawGraphics()
        {
            bool changed = false;
            int levels = QualitySettings.names.Length;
            int current = GameSettings.QualityLevel >= 0 ? GameSettings.QualityLevel : QualitySettings.GetQualityLevel();
            int quality = MenuUI.SelectorRow("Grafikqualität", current, levels, GameSettings.QualityName(current));
            if (quality != current) { GameSettings.QualityLevel = quality; changed = true; }

            bool shadows = MenuUI.ToggleRow("Schatten", GameSettings.Shadows);
            if (shadows != GameSettings.Shadows) { GameSettings.Shadows = shadows; changed = true; }

            int aa = MenuUI.SelectorRow("Kantenglättung", GameSettings.AntiAliasing, AaNames.Length, AaNames[Mathf.Clamp(GameSettings.AntiAliasing, 0, 2)]);
            if (aa != GameSettings.AntiAliasing) { GameSettings.AntiAliasing = aa; changed = true; }

            bool post = MenuUI.ToggleRow("Effekte (Post-Processing)", GameSettings.PostProcessing);
            if (post != GameSettings.PostProcessing) { GameSettings.PostProcessing = post; changed = true; }

            bool vsync = MenuUI.ToggleRow("VSync", GameSettings.VSync);
            if (vsync != GameSettings.VSync) { GameSettings.VSync = vsync; changed = true; }

            if (!GameSettings.VSync)
            {
                int n = GameSettings.FpsLimits.Length;
                int limit = GameSettings.FpsLimits[GameSettings.FpsLimitIndex];
                int idx = MenuUI.SelectorRow("FPS-Limit", GameSettings.FpsLimitIndex, n, limit <= 0 ? "Unbegrenzt" : limit + " FPS");
                if (idx != GameSettings.FpsLimitIndex) { GameSettings.FpsLimitIndex = idx; changed = true; }
            }

            bool fps = MenuUI.ToggleRow("FPS anzeigen", GameSettings.ShowFps);
            if (fps != GameSettings.ShowFps) { GameSettings.ShowFps = fps; changed = true; }

            GUILayout.Space(MenuUI.S(8));
            GUILayout.Label("„Niedrig“ ist für schwächere PCs. Weniger Schatten und Effekte = mehr FPS.", MenuUI.Small);

            if (changed) GameSettings.ApplyGraphics();
            return changed;
        }

        private bool DrawDisplay()
        {
            if (m_Resolutions == null) m_Resolutions = GameSettings.AvailableResolutions();

            int savedRes = FindResolution(GameSettings.ResolutionWidth, GameSettings.ResolutionHeight);
            if (m_PendingResolution < 0) m_PendingResolution = savedRes;
            int savedMode = System.Array.IndexOf(WindowModes, GameSettings.WindowMode);
            if (savedMode < 0) savedMode = 0;
            if (m_PendingWindowMode < 0) m_PendingWindowMode = savedMode;

            var res = m_Resolutions[Mathf.Clamp(m_PendingResolution, 0, m_Resolutions.Count - 1)];
            m_PendingResolution = MenuUI.SelectorRow("Auflösung", m_PendingResolution, m_Resolutions.Count, res.x + " × " + res.y);
            m_PendingWindowMode = MenuUI.SelectorRow("Anzeigemodus", m_PendingWindowMode, WindowModes.Length, WindowModeNames[m_PendingWindowMode]);

            bool dirty = m_PendingResolution != savedRes || m_PendingWindowMode != savedMode;
            GUILayout.Space(MenuUI.S(12));
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUI.enabled = dirty;
            bool apply = GUILayout.Button("Übernehmen", MenuUI.AccentButton, GUILayout.Width(MenuUI.S(220)), GUILayout.Height(MenuUI.S(48)));
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(MenuUI.S(8));
#if UNITY_EDITOR
            GUILayout.Label("Im Unity-Editor ändert sich die Fenstergröße nicht. Im fertigen Spiel (Build) schon.", MenuUI.Small);
#else
            GUILayout.Label("Aktuell: " + Screen.width + " × " + Screen.height, MenuUI.Small);
#endif

            if (!apply) return false;
            var chosen = m_Resolutions[Mathf.Clamp(m_PendingResolution, 0, m_Resolutions.Count - 1)];
            GameSettings.ResolutionWidth = chosen.x;
            GameSettings.ResolutionHeight = chosen.y;
            GameSettings.WindowMode = WindowModes[m_PendingWindowMode];
            GameSettings.ApplyDisplay();
            return true;
        }

        private bool DrawControls()
        {
            float sens = MenuUI.SliderRow("Mausempfindlichkeit", GameSettings.MouseSensitivity,
                GameSettings.MinSensitivity, GameSettings.MaxSensitivity, (GameSettings.MouseSensitivity * 10f).ToString("0.00"));
            float fov = MenuUI.SliderRow("Sichtfeld (FOV)", GameSettings.FieldOfView,
                GameSettings.MinFov, GameSettings.MaxFov, Mathf.RoundToInt(GameSettings.FieldOfView) + "°");

            GUILayout.Space(MenuUI.S(8));
            GUILayout.Label("Standard: Empfindlichkeit 1,20 und Sichtfeld 90°. Im Zielfernrohr wird die Maus automatisch langsamer.", MenuUI.Small);

            sens = Mathf.Round(sens * 1000f) / 1000f;
            fov = Mathf.Round(fov);
            if (Mathf.Approximately(sens, GameSettings.MouseSensitivity) && Mathf.Approximately(fov, GameSettings.FieldOfView))
                return false;
            GameSettings.MouseSensitivity = sens;
            GameSettings.FieldOfView = fov;
            return true;
        }

        // ================= Hilfen =================

        private int FindResolution(int w, int h)
        {
            if (w <= 0 || h <= 0) { w = Screen.currentResolution.width; h = Screen.currentResolution.height; }
            int best = 0;
            for (int i = 0; i < m_Resolutions.Count; i++)
                if (m_Resolutions[i].x == w && m_Resolutions[i].y == h) return i;
            return best;
        }

        private static string Percent(float v) => Mathf.RoundToInt(v * 100f) + " %";
    }
}
