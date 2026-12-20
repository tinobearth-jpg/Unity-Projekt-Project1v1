using UnityEngine;

namespace Project1v1.UI
{
    /// <summary>
    /// Aussehen des Menüs (Farben, Schriften, Knöpfe, Regler) für OnGUI.
    /// Alles wird im Code erzeugt, damit wir keine Bilder brauchen.
    /// Größen sind für 1080p gedacht und werden mit der Bildschirmhöhe skaliert (S()).
    /// </summary>
    public static class MenuUI
    {
        public static readonly Color Accent = new Color(1f, 0.56f, 0.12f);
        public static readonly Color AccentDark = new Color(0.78f, 0.38f, 0.05f);
        public static readonly Color PanelColor = new Color(0.055f, 0.065f, 0.09f, 0.92f);
        public static readonly Color ButtonColor = new Color(0.14f, 0.16f, 0.21f, 1f);
        public static readonly Color ButtonHover = new Color(0.21f, 0.24f, 0.31f, 1f);
        public static readonly Color TextColor = new Color(0.93f, 0.94f, 0.96f);
        public static readonly Color MutedText = new Color(0.62f, 0.66f, 0.73f);
        public static readonly Color ErrorText = new Color(1f, 0.45f, 0.4f);
        public static readonly Color GoodText = new Color(0.45f, 0.9f, 0.55f);

        public static float Scale { get; private set; } = 1f;

        public static GUIStyle Title, Subtitle, Heading, Label, Muted, Small, Value, Status;
        public static GUIStyle Button, BigButton, AccentButton, Tab, TabActive, Arrow;
        public static GUIStyle Panel, Field, SliderBar, SliderThumb, ToggleOn, ToggleOff;

        private static Texture2D s_White, s_Panel, s_Button, s_ButtonHover, s_Accent, s_AccentDark, s_Field, s_FieldFocus;
        private static Texture2D s_SliderBar, s_Gradient;
        private static float s_BuiltScale = -1f;

        public static Texture2D White => s_White;

        /// <summary>Zu Beginn jedes OnGUI aufrufen.</summary>
        public static void Begin()
        {
            Scale = Mathf.Clamp(Screen.height / 1080f, 0.55f, 3f);
            if (s_White == null || Title == null || Mathf.Abs(Scale - s_BuiltScale) > 0.001f) Build();
        }

        public static float S(float v) => v * Scale;
        private static int F(float size) => Mathf.Max(8, Mathf.RoundToInt(size * Scale));

        // ================= Zeichnen =================

        public static void FillRect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, s_White);
            GUI.color = old;
        }

        /// <summary>Dunkler Verlauf von links (für das Hauptmenü über der Map).</summary>
        public static void LeftGradient(float alpha)
        {
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), s_Gradient);
            GUI.color = old;
        }

        public static void Dim(float alpha) => FillRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.025f, 0.035f, alpha));

        // ================= Bausteine (GUILayout) =================

        public static bool ButtonRow(string text, GUIStyle style = null, float height = 54f)
        {
            return GUILayout.Button(text, style ?? Button, GUILayout.Height(S(height)), GUILayout.ExpandWidth(true));
        }

        public static float SliderRow(string label, float value, float min, float max, string valueText, float labelWidth = 250f)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(S(42)));
            GUILayout.Label(label, Label, GUILayout.Width(S(labelWidth)), GUILayout.Height(S(42)));
            GUILayout.BeginVertical();
            GUILayout.Space(S(11));
            value = GUILayout.HorizontalSlider(value, min, max, SliderBar, SliderThumb, GUILayout.ExpandWidth(true), GUILayout.Height(S(20)));
            GUILayout.EndVertical();
            GUILayout.Label(valueText, Value, GUILayout.Width(S(84)), GUILayout.Height(S(42)));
            GUILayout.EndHorizontal();
            return value;
        }

        public static bool ToggleRow(string label, bool value, float labelWidth = 250f)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(S(42)));
            GUILayout.Label(label, Label, GUILayout.Width(S(labelWidth)), GUILayout.Height(S(42)));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(value ? "AN" : "AUS", value ? ToggleOn : ToggleOff, GUILayout.Width(S(110)), GUILayout.Height(S(36))))
                value = !value;
            GUILayout.EndHorizontal();
            return value;
        }

        /// <summary>Auswahl mit Pfeilen:  &lt;  Wert  &gt;. Gibt den neuen Index zurück.</summary>
        public static int SelectorRow(string label, int index, int count, string valueText, float labelWidth = 250f)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(S(42)));
            GUILayout.Label(label, Label, GUILayout.Width(S(labelWidth)), GUILayout.Height(S(42)));
            if (GUILayout.Button("<", Arrow, GUILayout.Width(S(42)), GUILayout.Height(S(36))) && count > 0)
                index = (index - 1 + count) % count;
            GUILayout.Label(valueText, Value, GUILayout.ExpandWidth(true), GUILayout.Height(S(42)));
            if (GUILayout.Button(">", Arrow, GUILayout.Width(S(42)), GUILayout.Height(S(36))) && count > 0)
                index = (index + 1) % count;
            GUILayout.EndHorizontal();
            return index;
        }

        public static string FieldRow(string label, string value, int maxLength, float labelWidth = 0f)
        {
            if (labelWidth > 0f)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(label, Label, GUILayout.Width(S(labelWidth)), GUILayout.Height(S(46)));
            }
            else
            {
                GUILayout.Label(label, Muted);
            }
            value = GUILayout.TextField(value ?? "", maxLength, Field, GUILayout.Height(S(46)), GUILayout.ExpandWidth(true));
            if (labelWidth > 0f) GUILayout.EndHorizontal();
            return value;
        }

        // ================= Stile erzeugen =================

        private static void Build()
        {
            s_BuiltScale = Scale;
            if (s_White == null)
            {
                s_White = Solid(Color.white);
                s_Panel = Solid(PanelColor);
                s_Button = Solid(ButtonColor);
                s_ButtonHover = Solid(ButtonHover);
                s_Accent = Solid(Accent);
                s_AccentDark = Solid(AccentDark);
                s_Field = Solid(new Color(0.09f, 0.1f, 0.135f, 1f));
                s_FieldFocus = Solid(new Color(0.12f, 0.135f, 0.18f, 1f));
                s_SliderBar = MakeSliderBar();
                s_Gradient = MakeGradient();
            }

            var font = GUI.skin.label.font;

            Title = Text(64, FontStyle.Bold, TextColor);
            Subtitle = Text(22, FontStyle.Normal, Accent);
            Heading = Text(32, FontStyle.Bold, TextColor);
            Label = Text(21, FontStyle.Normal, TextColor);
            Label.alignment = TextAnchor.MiddleLeft;
            Muted = Text(18, FontStyle.Normal, MutedText);
            Small = Text(15, FontStyle.Normal, MutedText);
            Value = Text(20, FontStyle.Bold, TextColor);
            Value.alignment = TextAnchor.MiddleCenter;
            Status = Text(19, FontStyle.Normal, TextColor);

            Button = new GUIStyle(GUI.skin.button)
            {
                font = font,
                fontSize = F(22),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(F(24), F(16), F(6), F(6)),
                margin = new RectOffset(0, 0, F(5), F(5)),
                border = new RectOffset(0, 0, 0, 0),
                richText = true,
            };
            SetBackgrounds(Button, s_Button, s_ButtonHover, s_Accent, TextColor, Color.white, new Color(0.1f, 0.06f, 0.02f));

            BigButton = new GUIStyle(Button) { fontSize = F(26) };
            SetBackgrounds(BigButton, s_Button, s_ButtonHover, s_Accent, TextColor, Color.white, new Color(0.1f, 0.06f, 0.02f));

            AccentButton = new GUIStyle(Button) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(F(12), F(12), F(6), F(6)) };
            SetBackgrounds(AccentButton, s_Accent, s_AccentDark, s_AccentDark, new Color(0.08f, 0.05f, 0.02f), new Color(0.08f, 0.05f, 0.02f), Color.white);

            Tab = new GUIStyle(Button) { alignment = TextAnchor.MiddleCenter, fontSize = F(20), padding = new RectOffset(F(8), F(8), F(4), F(4)), margin = new RectOffset(0, F(6), 0, 0) };
            SetBackgrounds(Tab, s_Button, s_ButtonHover, s_Accent, MutedText, TextColor, new Color(0.08f, 0.05f, 0.02f));
            TabActive = new GUIStyle(Tab);
            SetBackgrounds(TabActive, s_Accent, s_Accent, s_AccentDark, new Color(0.08f, 0.05f, 0.02f), new Color(0.08f, 0.05f, 0.02f), Color.white);

            Arrow = new GUIStyle(Button) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, F(2)), margin = new RectOffset(0, 0, F(3), F(3)), fontSize = F(22) };
            SetBackgrounds(Arrow, s_Button, s_ButtonHover, s_Accent, TextColor, Color.white, new Color(0.08f, 0.05f, 0.02f));

            ToggleOn = new GUIStyle(Arrow) { fontSize = F(18) };
            SetBackgrounds(ToggleOn, s_Accent, s_AccentDark, s_AccentDark, new Color(0.08f, 0.05f, 0.02f), new Color(0.08f, 0.05f, 0.02f), Color.white);
            ToggleOff = new GUIStyle(Arrow) { fontSize = F(18) };
            SetBackgrounds(ToggleOff, s_Button, s_ButtonHover, s_Accent, MutedText, TextColor, Color.white);

            Panel = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(F(40), F(40), F(36), F(36)),
                border = new RectOffset(0, 0, 0, 0),
            };
            Panel.normal.background = s_Panel;

            Field = new GUIStyle(GUI.skin.textField)
            {
                font = font,
                fontSize = F(22),
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(F(16), F(16), F(6), F(6)),
                margin = new RectOffset(0, 0, F(4), F(8)),
                border = new RectOffset(0, 0, 0, 0),
            };
            Field.normal.background = s_Field;
            Field.hover.background = s_FieldFocus;
            Field.focused.background = s_FieldFocus;
            Field.normal.textColor = Field.hover.textColor = Field.focused.textColor = TextColor;

            SliderBar = new GUIStyle(GUI.skin.horizontalSlider)
            {
                border = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(F(8), F(8), 0, 0),
                fixedHeight = S(20),
            };
            SliderBar.normal.background = s_SliderBar;
            SliderBar.hover.background = s_SliderBar;
            SliderBar.active.background = s_SliderBar;
            SliderBar.focused.background = s_SliderBar;

            SliderThumb = new GUIStyle(GUI.skin.horizontalSliderThumb)
            {
                border = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                fixedWidth = S(16),
                fixedHeight = S(20),
            };
            SliderThumb.normal.background = s_Accent;
            SliderThumb.hover.background = s_Accent;
            SliderThumb.active.background = s_AccentDark;
            SliderThumb.focused.background = s_Accent;
        }

        private static GUIStyle Text(float size, FontStyle style, Color color)
        {
            var s = new GUIStyle(GUI.skin.label) { fontSize = F(size), fontStyle = style, richText = true, wordWrap = true };
            s.normal.textColor = color;
            s.hover.textColor = color;
            return s;
        }

        private static void SetBackgrounds(GUIStyle s, Texture2D normal, Texture2D hover, Texture2D active, Color text, Color hoverText, Color activeText)
        {
            s.normal.background = normal; s.normal.textColor = text;
            s.hover.background = hover; s.hover.textColor = hoverText;
            s.active.background = active; s.active.textColor = activeText;
            s.focused.background = normal; s.focused.textColor = text;
            s.onNormal = s.normal; s.onHover = s.hover; s.onActive = s.active; s.onFocused = s.focused;
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        // Schmale Leiste in der Mitte einer 20 px hohen Fläche (Regler-Hintergrund).
        private static Texture2D MakeSliderBar()
        {
            const int h = 20;
            var t = new Texture2D(1, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                t.SetPixel(0, y, y >= 8 && y < 12 ? new Color(0.3f, 0.33f, 0.4f, 1f) : new Color(0f, 0f, 0f, 0f));
            t.Apply();
            return t;
        }

        // Von links dunkel nach rechts durchsichtig.
        private static Texture2D MakeGradient()
        {
            const int w = 256;
            var t = new Texture2D(w, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < w; x++)
            {
                float k = x / (float)(w - 1);
                float a = Mathf.Lerp(0.95f, 0.15f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - 0.15f) / 0.6f)));
                t.SetPixel(x, 0, new Color(0.02f, 0.025f, 0.04f, a));
            }
            t.Apply();
            return t;
        }
    }
}
