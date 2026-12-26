using System.Windows.Media;

namespace WinPanel.Appearance;

/// <summary>Keeps colors readable, by the WCAG formula.</summary>
public static class Contrast
{
    public static readonly Color NearBlack = Color.FromRgb(0x1D, 0x1D, 0x1F), NearWhite = Color.FromRgb(0xF5, 0xF5, 0xF7);

    public static bool IsLight(Color color) => Luminance(color) > 0.18; // where black text starts to read better than white

    /// <summary>From 1, the same, to 21, black on white. Text needs 4.5.</summary>
    public static double Ratio(Color a, Color b)
    {
        double first = Luminance(a), second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    /// <param name="amount">0 gives the first color, 1 the second.</param>
    public static Color Mix(Color from, Color to, double amount)
    {
        return Color.FromRgb(Part(from.R, to.R), Part(from.G, to.G), Part(from.B, to.B));
        byte Part(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
    }

    /// <summary>Moves a color toward another one, just far enough to stand out from the background.</summary>
    public static Color Ensure(Color color, Color background, double ratio, Color toward)
    {
        for (double amount = 0; amount < 1; amount += 0.04)
        {
            var candidate = Mix(color, toward, amount);
            if (Ratio(candidate, background) >= ratio) return candidate;
        }
        return toward;
    }

    private static double Luminance(Color color)
    {
        return 0.2126 * Part(color.R) + 0.7152 * Part(color.G) + 0.0722 * Part(color.B);
        static double Part(byte value)
        {
            double part = value / 255.0;
            return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }
    }
}
