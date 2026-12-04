using System.Windows;
using System.Windows.Media;

namespace NovaAFK
{
    internal class Theme
    {
        public string Id, Accent, Hover, Pressed, Ring;
        public Theme(string id, string accent, string hover, string pressed, string ring)
        { Id = id; Accent = accent; Hover = hover; Pressed = pressed; Ring = ring; }
    }

    /// <summary>Accentfarver. Alt i UI'et bruger {DynamicResource AccentBrush}, så skiftet sker med det samme.</summary>
    internal static class Themes
    {
        public static readonly Theme[] All =
        {
            new Theme("violet", "#7C6CFF", "#8E80FF", "#6B5BEE", "#38BDF8"),
            new Theme("ocean",  "#3B82F6", "#5594F7", "#2F70DD", "#2DD4BF"),
            new Theme("mint",   "#10B981", "#26C892", "#0C9F6E", "#84CC16"),
            new Theme("rose",   "#EC4899", "#F062A8", "#D63A86", "#FB923C"),
            new Theme("amber",  "#F59E0B", "#F7AD31", "#DB8B07", "#F472B6"),
        };

        public static Theme Get(string id)
        {
            foreach (var t in All) if (t.Id == id) return t;
            return All[0];
        }

        public static void Apply(string id)
        {
            var t = Get(id);
            var r = Application.Current.Resources;
            r["AccentBrush"] = Brush(t.Accent);
            r["AccentHoverBrush"] = Brush(t.Hover);
            r["AccentPressedBrush"] = Brush(t.Pressed);
            r["BlueBrush"] = Brush(t.Ring);
        }

        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }
}
