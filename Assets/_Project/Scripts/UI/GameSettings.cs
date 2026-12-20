using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Project1v1.UI
{
    /// <summary>
    /// Alle Einstellungen des Spielers (Ton, Grafik, Steuerung, Name).
    /// Werden mit PlayerPrefs auf dem eigenen PC gespeichert und beim Spielstart automatisch geladen.
    /// Andere Skripte lesen einfach z. B. GameSettings.EffectsVolume.
    /// </summary>
    public static class GameSettings
    {
        private const string Prefix = "Project1v1.Settings.";

        // ---------- Standardwerte ----------
        public const float DefaultMasterVolume = 0.8f;
        public const float DefaultEffectsVolume = 1f;
        public const float DefaultSensitivity = 0.12f;
        public const float DefaultFov = 90f;
        public const float MinSensitivity = 0.02f, MaxSensitivity = 0.6f;
        public const float MinFov = 70f, MaxFov = 115f;
        public const int MaxNameLength = 14;

        public static readonly int[] FpsLimits = { 30, 60, 120, 144, 165, 240, 0 }; // 0 = unbegrenzt

        // ---------- Ton ----------
        public static float MasterVolume = DefaultMasterVolume;
        /// <summary>Lautstärke für Schüsse, Treffer, Klicks (0..1). Wird mit der Gesamtlautstärke multipliziert.</summary>
        public static float EffectsVolume = DefaultEffectsVolume;

        // ---------- Grafik ----------
        public static int QualityLevel = -1;          // -1 = Projekt-Standard
        public static bool Shadows = true;
        public static int AntiAliasing = 1;           // 0 = aus, 1 = FXAA, 2 = SMAA
        public static bool PostProcessing = true;
        public static bool VSync = true;
        public static int FpsLimitIndex = 6;          // unbegrenzt
        public static bool ShowFps;

        // ---------- Anzeige ----------
        public static int ResolutionWidth;            // 0 = aktuelle Auflösung behalten
        public static int ResolutionHeight;
        public static FullScreenMode WindowMode = FullScreenMode.FullScreenWindow;

        // ---------- Steuerung ----------
        public static float MouseSensitivity = DefaultSensitivity;
        public static float FieldOfView = DefaultFov;

        // ---------- Spieler ----------
        public static string PlayerName = "Spieler";

        /// <summary>Wird ausgelöst, wenn sich eine Einstellung ändert.</summary>
        public static event Action Changed;

        private static bool s_Loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            Load();
            ApplyAudio();
            ApplyGraphics();
            ApplyDisplay();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyCamera(Camera.main);

        public static void EnsureLoaded()
        {
            if (!s_Loaded) Load();
        }

        // ================= Laden / Speichern =================

        public static void Load()
        {
            s_Loaded = true;
            MasterVolume = PlayerPrefs.GetFloat(Prefix + "MasterVolume", DefaultMasterVolume);
            EffectsVolume = PlayerPrefs.GetFloat(Prefix + "EffectsVolume", DefaultEffectsVolume);

            QualityLevel = PlayerPrefs.GetInt(Prefix + "Quality", -1);
            Shadows = PlayerPrefs.GetInt(Prefix + "Shadows", 1) == 1;
            AntiAliasing = PlayerPrefs.GetInt(Prefix + "AntiAliasing", 1);
            PostProcessing = PlayerPrefs.GetInt(Prefix + "PostProcessing", 1) == 1;
            VSync = PlayerPrefs.GetInt(Prefix + "VSync", 1) == 1;
            FpsLimitIndex = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "FpsLimit", FpsLimits.Length - 1), 0, FpsLimits.Length - 1);
            ShowFps = PlayerPrefs.GetInt(Prefix + "ShowFps", 0) == 1;

            ResolutionWidth = PlayerPrefs.GetInt(Prefix + "ResWidth", 0);
            ResolutionHeight = PlayerPrefs.GetInt(Prefix + "ResHeight", 0);
            WindowMode = (FullScreenMode)PlayerPrefs.GetInt(Prefix + "WindowMode", (int)FullScreenMode.FullScreenWindow);

            MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Sensitivity", DefaultSensitivity), MinSensitivity, MaxSensitivity);
            FieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Fov", DefaultFov), MinFov, MaxFov);

            PlayerName = CleanName(PlayerPrefs.GetString(Prefix + "PlayerName", "Spieler"));
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "MasterVolume", MasterVolume);
            PlayerPrefs.SetFloat(Prefix + "EffectsVolume", EffectsVolume);

            PlayerPrefs.SetInt(Prefix + "Quality", QualityLevel);
            PlayerPrefs.SetInt(Prefix + "Shadows", Shadows ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "AntiAliasing", AntiAliasing);
            PlayerPrefs.SetInt(Prefix + "PostProcessing", PostProcessing ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "VSync", VSync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "FpsLimit", FpsLimitIndex);
            PlayerPrefs.SetInt(Prefix + "ShowFps", ShowFps ? 1 : 0);

            PlayerPrefs.SetInt(Prefix + "ResWidth", ResolutionWidth);
            PlayerPrefs.SetInt(Prefix + "ResHeight", ResolutionHeight);
            PlayerPrefs.SetInt(Prefix + "WindowMode", (int)WindowMode);

            PlayerPrefs.SetFloat(Prefix + "Sensitivity", MouseSensitivity);
            PlayerPrefs.SetFloat(Prefix + "Fov", FieldOfView);

            PlayerPrefs.SetString(Prefix + "PlayerName", PlayerName);
            PlayerPrefs.Save();
        }

        /// <summary>Alles auf Standard zurücksetzen (Name bleibt).</summary>
        public static void ResetToDefaults()
        {
            MasterVolume = DefaultMasterVolume;
            EffectsVolume = DefaultEffectsVolume;
            QualityLevel = -1;
            Shadows = true;
            AntiAliasing = 1;
            PostProcessing = true;
            VSync = true;
            FpsLimitIndex = FpsLimits.Length - 1;
            ShowFps = false;
            MouseSensitivity = DefaultSensitivity;
            FieldOfView = DefaultFov;
            ApplyAudio();
            ApplyGraphics();
            NotifyChanged();
        }

        public static void NotifyChanged() => Changed?.Invoke();

        // ================= Anwenden =================

        public static void ApplyAudio()
        {
            AudioListener.volume = Mathf.Clamp01(MasterVolume);
        }

        public static void ApplyGraphics()
        {
            if (QualityLevel >= 0 && QualityLevel < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != QualityLevel)
                QualitySettings.SetQualityLevel(QualityLevel, true);

            QualitySettings.vSyncCount = VSync ? 1 : 0;
            int limit = FpsLimits[Mathf.Clamp(FpsLimitIndex, 0, FpsLimits.Length - 1)];
            Application.targetFrameRate = VSync || limit <= 0 ? -1 : limit;
            ApplyCamera(Camera.main);
        }

        /// <summary>Schatten, Kantenglättung und Post-Processing gelten pro Kamera (URP).</summary>
        public static void ApplyCamera(Camera cam)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) return;
            data.renderShadows = Shadows;
            data.renderPostProcessing = PostProcessing;
            data.antialiasing = AntiAliasing == 2 ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                              : AntiAliasing == 1 ? AntialiasingMode.FastApproximateAntialiasing
                              : AntialiasingMode.None;
        }

        public static void ApplyDisplay()
        {
#if !UNITY_EDITOR
            int w = ResolutionWidth > 0 ? ResolutionWidth : Screen.currentResolution.width;
            int h = ResolutionHeight > 0 ? ResolutionHeight : Screen.currentResolution.height;
            if (WindowMode == FullScreenMode.FullScreenWindow && ResolutionWidth <= 0)
            {
                w = Display.main.systemWidth;
                h = Display.main.systemHeight;
            }
            Screen.SetResolution(w, h, WindowMode);
#endif
        }

        // ================= Hilfen =================

        /// <summary>Alle Auflösungen des Monitors, ohne doppelte, größte zuerst.</summary>
        public static List<Vector2Int> AvailableResolutions()
        {
            var list = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var v = new Vector2Int(r.width, r.height);
                if (!list.Contains(v)) list.Add(v);
            }
            if (list.Count == 0) list.Add(new Vector2Int(Screen.width, Screen.height));
            list.Sort((a, b) => (b.x * b.y).CompareTo(a.x * a.y));
            return list;
        }

        public static string QualityName(int level)
        {
            var names = QualitySettings.names;
            if (level < 0 || level >= names.Length) return "Standard";
            switch (names[level])
            {
                case "Mobile": return "Niedrig";
                case "PC": return "Hoch";
                default: return names[level];
            }
        }

        public static string CleanName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Spieler";
            name = name.Trim().Replace("\n", "").Replace("\r", "").Replace("\t", " ");
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            return name;
        }
    }
}
