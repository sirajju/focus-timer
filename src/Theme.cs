using System;
using System.Drawing;

namespace FocusTimer
{
    // Colours of the timer window itself. Switched at runtime by the Theme setting.
    static class Pal
    {
        public static Color Bg, Surface, SurfaceHover, Border, Text, Muted, Dim, Track, Break, Paused;
        public static bool IsLight;
        public static readonly Color Danger = Color.FromArgb(226, 70, 84);
        public static Color CustomAccent = Color.FromArgb(139, 124, 246);

        public static readonly string[] ThemeNames = { "Dark", "Midnight", "Slate", "Light" };

        public static readonly Color[] Accents =
        {
            Color.FromArgb(139, 124, 246), // violet
            Color.FromArgb(76, 154, 255),  // blue
            Color.FromArgb(45, 212, 191),  // teal
            Color.FromArgb(244, 114, 182), // pink
            Color.FromArgb(251, 146, 60),  // orange
            Color.FromArgb(239, 68, 68),   // red
            Color.FromArgb(234, 179, 8),   // gold
            Color.FromArgb(132, 204, 22),  // lime
        };

        // Accent index that means "use CustomAccent".
        public static int CustomIndex { get { return Accents.Length; } }

        static Pal() { ApplyTheme(0); }

        public static void ApplyTheme(int theme)
        {
            IsLight = false;
            Break = Color.FromArgb(52, 211, 153);
            Paused = Color.FromArgb(251, 191, 36);
            switch (theme)
            {
                case 1: // Midnight: true black, great on OLED
                    Set(C(0, 0, 0), C(20, 20, 24), C(34, 34, 40), C(38, 38, 44), C(240, 240, 245), C(140, 140, 152), C(90, 90, 102), C(28, 28, 33));
                    break;
                case 2: // Slate: blue-grey
                    Set(C(27, 33, 45), C(39, 47, 63), C(52, 62, 82), C(58, 68, 88), C(230, 235, 245), C(148, 160, 182), C(102, 114, 136), C(40, 48, 64));
                    break;
                case 3: // Light
                    Set(C(248, 248, 251), C(236, 236, 242), C(224, 224, 232), C(212, 212, 222), C(26, 26, 34), C(98, 98, 114), C(140, 140, 156), C(226, 226, 234));
                    Break = Color.FromArgb(16, 170, 110);
                    Paused = Color.FromArgb(217, 119, 6);
                    IsLight = true;
                    break;
                default: // Dark
                    Set(C(23, 23, 29), C(36, 36, 46), C(50, 50, 63), C(54, 54, 68), C(238, 238, 244), C(150, 150, 167), C(104, 104, 122), C(40, 40, 51));
                    break;
            }
        }

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        // Each theme's own background, for the "theme default" swatch.
        public static readonly int[] ThemeBgs = { 0x17171D, 0x000000, 0x1B212D, 0xF8F8FB };

        // Curated backgrounds offered next to "theme default" (any other colour via +).
        public static readonly int[] BgPresets = { 0x16203A, 0x15261F, 0x2A1830, 0x2A211C, 0xF4EFE6, 0xE6EEF7 };

        // A custom background (RGB, or -1 to keep the theme's). Surfaces, borders and the track are
        // derived from it, and text switches between light and dark so it always stays readable.
        public static void ApplyBackground(int rgb)
        {
            if (rgb < 0) return;
            var bg = Color.FromArgb(255, Color.FromArgb(rgb & 0xFFFFFF));
            bool light = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0 > 0.55;
            var ink = light ? C(0, 0, 0) : C(255, 255, 255);
            var text = light ? C(26, 26, 34) : C(238, 238, 244);
            Set(bg, Mix(bg, ink, 0.07f), Mix(bg, ink, 0.13f), Mix(bg, ink, 0.17f),
                text, Mix(text, bg, 0.38f), Mix(text, bg, 0.58f), Mix(bg, ink, 0.11f));
            if (light != IsLight)
            {
                Break = light ? C(16, 170, 110) : C(52, 211, 153);
                Paused = light ? C(217, 119, 6) : C(251, 191, 36);
            }
            IsLight = light;
        }

        static void Set(Color bg, Color surface, Color hover, Color border, Color text, Color muted, Color dim, Color track)
        {
            Bg = bg; Surface = surface; SurfaceHover = hover; Border = border;
            Text = text; Muted = muted; Dim = dim; Track = track;
        }

        // Break colour setting: -1 = the theme's mint, otherwise an accent index (incl. custom).
        public static Color BreakColor(int i) { return i < 0 ? Break : Accent(i); }

        public static Color Accent(int i)
        {
            if (i == CustomIndex) return CustomAccent;
            if (i < 0 || i >= Accents.Length) i = 0;
            return Accents[i];
        }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        // Readable glyph colour on top of a filled colour.
        public static Color On(Color c)
        {
            double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
            return lum > 0.6 ? Color.FromArgb(20, 20, 26) : Color.White;
        }
    }

    // Fixed dark chrome for dialogs and menus, so a live theme preview never half-repaints them.
    static class Ui
    {
        public static readonly Color Bg = Color.FromArgb(23, 23, 29);
        public static readonly Color Surface = Color.FromArgb(36, 36, 46);
        public static readonly Color SurfaceHover = Color.FromArgb(50, 50, 63);
        public static readonly Color Border = Color.FromArgb(54, 54, 68);
        public static readonly Color Text = Color.FromArgb(238, 238, 244);
        public static readonly Color Muted = Color.FromArgb(150, 150, 167);
        public static readonly Color Dim = Color.FromArgb(104, 104, 122);
    }
}
