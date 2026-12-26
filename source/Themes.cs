// Starlit Observatory - color themes.
// Window.xaml names its colours by key ("Panel", "TextDim"...); this file gives each key a value for
// each theme. To add a theme, add a palette with the same keys and a button in Window.xaml.

using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace Observatory
{
    public enum ThemeChoice { System, Light, Dark, Nebula, Glass, Void }

    public sealed class Palette
    {
        public bool IsDark, Oled;
        public Starlight Look = Starlight.Plain();
        public string Font;
        public string Caption;          // title bar colour
        public string CaptionText;
        public string[,] Colors;        // key, "#RRGGBB" or "#from>#to" for a left-to-right blend
    }

    public static class Themes
    {
        private const string SystemFont = "Segoe UI Variable Text, Segoe UI";

        public static readonly Palette Light = new Palette
        {
            IsDark = false, Font = SystemFont, Caption = "#F3F3F3", CaptionText = "#1B1B1B",
            Colors = new string[,]
            {
                { "Bg", "#F3F3F3" }, { "Panel", "#FFFFFF" }, { "Edge", "#DDDDDD" }, 
                { "Text", "#1B1B1B" }, { "TextDim", "#5A5A5A" }, { "Heading", "#0F5CA8" },
                { "Hover", "#F0F0F0" }, { "Selection", "#CDE3F8" }, { "SelText", "#1B1B1B" }, { "SelDim", "#3F4B57" },
                { "Button", "#F9F9F9" }, { "ButtonEdge", "#C4C4C4" }, { "Glow", "#000000" }, { "Grip", "#8A8A8A" },
                { "Accent", "#0F6CBD" }, { "AccentEdge", "#0F5CA8" }, { "OnAccent", "#FFFFFF" }, { "Focus", "#0F6CBD" },
                { "Thumb", "#C2C2C2" }, { "ThumbHover", "#9A9A9A" }, { "ThumbDrag", "#7A7A7A" },
                { "TipBack", "#FFFFFF" }, { "TipEdge", "#C4C4C4" },
                { "TopLine", "#0F6CBD" }, { "HeadingLine", "#DDDDDD" },
                { "Header", "#FFFFFF" }, { "Plot", "#0F6CBD" }, { "BarFill", "#0F6CBD>#58A6E8" }, { "NetDown", "#0F6CBD" }, { "NetUp", "#A85400" }, { "PlotFill", "#CDE3F8" }, { "Older", "#8FB8DE" }, { "WarnBack", "#FDF0D8" },
                { "Bad", "#B3202A" }, { "Note", "#855400" }
            }
        };

        public static readonly Palette Dark = new Palette
        {
            IsDark = true, Font = SystemFont, Caption = "#1F1F1F", CaptionText = "#F2F2F2",
            Colors = new string[,]
            {
                { "Bg", "#1F1F1F" }, { "Panel", "#2A2A2A" }, { "Edge", "#3B3B3B" }, 
                { "Text", "#F2F2F2" }, { "TextDim", "#B5B5B5" }, { "Heading", "#7DB8F0" },
                { "Hover", "#353535" }, { "Selection", "#1D4E7E" }, { "SelText", "#FFFFFF" }, { "SelDim", "#C9DCEE" },
                { "Button", "#363636" }, { "ButtonEdge", "#4C4C4C" }, { "Glow", "#FFFFFF" }, { "Grip", "#858585" },
                { "Accent", "#1F6FBF" }, { "AccentEdge", "#4A94DE" }, { "OnAccent", "#FFFFFF" }, { "Focus", "#6CB2F2" },
                { "Thumb", "#555555" }, { "ThumbHover", "#6F6F6F" }, { "ThumbDrag", "#8C8C8C" },
                { "TipBack", "#2F2F2F" }, { "TipEdge", "#565656" },
                { "TopLine", "#1F6FBF" }, { "HeadingLine", "#454545" },
                { "Header", "#2A2A2A" }, { "Plot", "#6CB2F2" }, { "BarFill", "#2F7FD0>#8CCBFF" }, { "NetDown", "#6CB2F2" }, { "NetUp", "#EBA768" }, { "PlotFill", "#234A6E" }, { "Older", "#3F6E9A" }, { "WarnBack", "#3A2E17" },
                { "Bad", "#FF9096" }, { "Note", "#EFC56E" }
            }
        };

        public static readonly Palette Nebula = new Palette
        {
            IsDark = true, Font = "Lato, Segoe UI", Caption = "#080811", CaptionText = "#E0E3F5",
            Look = Starlight.Night("#3885FF", "#C9C4FF", "#C757F2", "#5B4BE0", "#6E5CC8", "#24233F", "#733C3594", true),
            Colors = new string[,]
            {
                { "Bg", "#080811" }, { "Panel", "#121121" }, { "Edge", "#24233F" }, 
                { "Text", "#E0E3F5" }, { "TextDim", "#8C91B8" }, { "Heading", "#AD94FF" },
                { "Hover", "#1C1B32" }, { "Selection", "#3C3594" }, { "SelText", "#F5F6FF" }, { "SelDim", "#C2CCFF" },
                { "Button", "#1C1B32" }, { "ButtonEdge", "#29294D" }, { "Glow", "#FFFFFF" }, { "Grip", "#6B70A0" },
                { "Accent", "#6659FF" }, { "AccentEdge", "#8C8CFF" }, { "OnAccent", "#FFFFFF" }, { "Focus", "#8C8CFF" },
                { "Thumb", "#29294D" }, { "ThumbHover", "#3C3594" }, { "ThumbDrag", "#6659FF" },
                { "TipBack", "#121121" }, { "TipEdge", "#3C3594" },
                { "TopLine", "#3885FF>#C757F2" }, { "HeadingLine", "#3885FF>#6E3C93" },
                { "Header", "#121121" }, { "Plot", "#9A80FF" }, { "BarFill", "#3885FF>#C757F2" }, { "NetDown", "#5C9CFF" }, { "NetUp", "#D070F5" }, { "PlotFill", "#2B2560" }, { "Older", "#5A4BB0" }, { "WarnBack", "#2E1230" },
                { "Bad", "#F2598C" }, { "Note", "#FF8CCB" }
            }
        };

        // For OLED screens: true black, which those switch off, and nothing but grays, so the red, green and blue parts of the screen wear evenly. Only warnings have a color.
        public static readonly Palette Void = new Palette
        {
            IsDark = true, Oled = true, Font = "Lato, Segoe UI", Caption = "#000000", CaptionText = "#C8C8C8",
            Look = Starlight.Night("#6A6A6A", "#C8C8C8", "#ACACAC", null, "#6A6A6A", "#262626", "#262626", false),
            Colors = new string[,]
            {
                { "Bg", "#000000" }, { "Panel", "#000000" }, { "Edge", "#262626" }, { "Text", "#C8C8C8" }, { "TextDim", "#8C8C8C" }, { "Heading", "#AFAFAF" },
                { "Hover", "#141414" }, { "Selection", "#2E2E2E" }, { "SelText", "#E2E2E2" }, { "SelDim", "#B0B0B0" }, { "Button", "#0D0D0D" }, { "ButtonEdge", "#363636" }, { "Glow", "#FFFFFF" }, { "Grip", "#666666" },
                { "Accent", "#4C4C4C" }, { "AccentEdge", "#7C7C7C" }, { "OnAccent", "#F0F0F0" }, { "Focus", "#A8A8A8" }, { "Thumb", "#303030" }, { "ThumbHover", "#4A4A4A" }, { "ThumbDrag", "#636363" },
                { "TipBack", "#0D0D0D" }, { "TipEdge", "#404040" }, { "TopLine", "#444444" }, { "HeadingLine", "#262626" }, { "Header", "#000000" },
                { "Plot", "#ACACAC" }, { "BarFill", "#555555>#ACACAC" }, { "NetDown", "#C8C8C8" }, { "NetUp", "#7F7F7F" }, { "PlotFill", "#1F1F1F" }, { "Older", "#565656" }, { "WarnBack", "#1C1206" }, { "Bad", "#E07F86" }, { "Note", "#D29A5C" }
            }
        };

        // Bg is what the window has behind it while it is in use; Themes.GlassAtRest takes over when it isn't,
        // because Windows turns its own glass plain gray for windows in the background.
        public const string GlassAtRest = "#162149";
        public static readonly Palette Glass = new Palette
        {
            IsDark = true, Font = "Lato, Segoe UI", Caption = "#101833", CaptionText = "#F4F7FF",
            Look = Starlight.Night("#6FC3FF", "#F0E8FF", "#E3B4FF", "#5B4BE0", "#B0AEDCFF", "#38FFFFFF", "#803F7FE0", true),
            Colors = new string[,]
            {
                { "Bg", "#A0101A3C" }, { "Panel", "#17FFFFFF" }, { "Edge", "#2EFFFFFF" }, { "Text", "#F4F7FF" }, { "TextDim", "#C8D0E6" }, { "Heading", "#AEDCFF" },
                { "Hover", "#1FFFFFFF" }, { "Selection", "#663F7FE0" }, { "SelText", "#FFFFFF" }, { "SelDim", "#DCE6FA" }, { "Button", "#24FFFFFF" }, { "ButtonEdge", "#4DFFFFFF" }, { "Glow", "#FFFFFF" }, { "Grip", "#A6FFFFFF" },
                { "Accent", "#2C6FD1" }, { "AccentEdge", "#7FB4FF" }, { "OnAccent", "#FFFFFF" }, { "Focus", "#AEDCFF" }, { "Thumb", "#55FFFFFF" }, { "ThumbHover", "#77FFFFFF" }, { "ThumbDrag", "#99FFFFFF" },
                { "TipBack", "#1B2750" }, { "TipEdge", "#5C79B8" }, { "TopLine", "#8FD3FF>#E3B4FF" }, { "HeadingLine", "#66FFFFFF>#1FFFFFFF" },
                { "Header", "#17FFFFFF" }, { "Plot", "#7FCCFF" }, { "BarFill", "#6FC3FF>#E3B4FF" }, { "NetDown", "#8FD3FF" }, { "NetUp", "#E3B4FF" }, { "PlotFill", "#4D4C8FE0" }, { "Older", "#8C5D8FD0" }, { "WarnBack", "#80703A8C" }, { "Bad", "#FFB0B8" }, { "Note", "#F5B5F0" }
            }
        };

        // Windows' own light or dark setting for apps. Light when it has never been set, as Windows does.
        public static bool WindowsUsesDark()
        {
            try
            {
                object value = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                return value is int && (int)value == 0;
            }
            catch { return false; }
        }

        public static Palette Resolve(ThemeChoice choice, bool windowsUsesDark)
        {
            if (choice == ThemeChoice.Light) return Light;
            if (choice == ThemeChoice.Dark) return Dark;
            if (choice == ThemeChoice.Nebula) return Nebula;
            if (choice == ThemeChoice.Glass) return Glass;
            if (choice == ThemeChoice.Void) return Void;
            return windowsUsesDark ? Dark : Light;
        }

        public static Color ParseColor(string text)
        {
            uint value = Convert.ToUInt32(text.Substring(1), 16);
            return Color.FromArgb(text.Length > 7 ? (byte)(value >> 24) : (byte)255, (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        }

        public static Brush MakeBrush(string text)
        {
            Brush brush;
            int split = text.IndexOf('>');
            if (split < 0)
                brush = new SolidColorBrush(ParseColor(text));
            else
                brush = new LinearGradientBrush(ParseColor(text.Substring(0, split)), ParseColor(text.Substring(split + 1)), new Point(0, 0), new Point(1, 0));
            brush.Freeze();
            return brush;
        }

        // Puts a palette into effect. Everything in the window that names a key changes at once.
        public static void Apply(Palette palette, ResourceDictionary target)
        {
            ResourceDictionary set = new ResourceDictionary();
            for (int i = 0; i < palette.Colors.GetLength(0); i++)
                set[palette.Colors[i, 0]] = MakeBrush(palette.Colors[i, 1]);
            set["UiFont"] = new FontFamily(palette.Font);
            // the night sky look needs a little more room under the title, for the horizon
            bool night = palette.Look.On; set["Look"] = palette.Look; set["HeaderPad"] = new Thickness(22, 12, 22, night ? 26 : 12); set["HeaderBack"] = night ? Brushes.Transparent : set["Header"]; if (night) { set["Shine"] = palette.Look.Glow; set["PagesInk"] = palette.Look.Line; set["TabTint"] = palette.Look.Tab; } set["TopLineHeight"] = night ? 0.0 : 3.0; set["PagesPad"] = new Thickness(22, night ? 2 : 14, 22, 0);
            // as one set: swapped one by one, every color would redraw both windows
            if (target.MergedDictionaries.Count == 0) target.MergedDictionaries.Add(set); else target.MergedDictionaries[0] = set;
        }

        // ---- remembering the choice

        public static ThemeChoice LoadChoice() { string name = Settings.Get("theme", ""); foreach (ThemeChoice choice in Enum.GetValues(typeof(ThemeChoice))) if (string.Equals(choice.ToString(), name, StringComparison.OrdinalIgnoreCase)) return choice; return ThemeChoice.System; }
        public static void SaveChoice(ThemeChoice choice) { Settings.Set("theme", choice.ToString()); }
    }
}
