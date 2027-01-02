using System.Windows;
using System.Windows.Media;
using WinPanel.Services;

namespace WinPanel.Appearance;

/// <summary>Turns the settings into the resources that the styles in App.xaml use, for every bar and popup.</summary>
public static class PanelResources
{
    public static double BarHeight(PanelSettings settings) => Math.Clamp(settings.BarHeight, 20, 100);

    /// <summary>The tallest that something on the bar can be.</summary>
    public static double LargestItem(PanelSettings settings) => BarHeight(settings) - 6;

    public static void Apply(PanelSettings settings)
    {
        var resources = Application.Current.Resources;
        resources["BarFontSize"] = Math.Clamp(settings.FontSize, 6, LargestItem(settings));
        resources["BarIconSize"] = Math.Clamp(settings.IconSize, 4, LargestItem(settings));
        resources["TextFont"] = PanelFonts.Get(settings.FontFamily);
        resources["MenuIconVisibility"] = settings.ShowMenuIcons ? Visibility.Visible : Visibility.Collapsed;

        double round = Math.Clamp(settings.ButtonRoundness, 0, 100) / 100;
        resources["ButtonCorner"] = new CornerRadius(8 * round);
        resources["RowCorner"] = new CornerRadius(12 * round);
        resources["PillCorner"] = new CornerRadius(22 * round);

        ApplyColors(Themes.Current(settings), settings.Style.OrOpaque() is PanelStyle.Acrylic or PanelStyle.LiquidGlass);
    }

    /// <summary>Works out every color from the few in the theme, and corrects those that would be hard to read.</summary>
    private static void ApplyColors(Theme theme, bool isSeeThrough)
    {
        bool isLight = Contrast.IsLight(theme.Background);
        var (back, front) = isLight ? (Colors.White, Colors.Black) : (Colors.Black, Colors.White);
        var text = Contrast.Ensure(theme.Text, theme.Background, 4.6, front);
        text = Contrast.Ensure(text, theme.Card, 4.6, front);
        // Only does something when no text color would be enough.
        var bar = Contrast.Ensure(theme.Background, text, 4.6, back);
        var card = Contrast.Ensure(theme.Card, text, 4.6, back);

        // Light glass over something black is the worst place for dark text. PanelStyles.Tint covers at least 70% of it.
        var behind = isLight && isSeeThrough ? Contrast.Mix(Colors.Black, bar, 0.7) : card;
        text = Contrast.Ensure(text, behind, 4.6, front);

        Set("BarBrush", bar);
        Set("CardBrush", card);
        Set("TextBrush", text);
        // What shows through varies a lot, so gray text would be hard to read there.
        Set("MutedTextBrush", isSeeThrough ? Contrast.Ensure(Contrast.Mix(text, card, 0.07), behind, 4.5, text) : Contrast.Ensure(Contrast.Mix(text, card, 0.37), card, 4.5, text));
        Set("CardBorderBrush", text, 0.13);
        Set("HoverBrush", text, isLight ? 0.10 : 0.15);
        Set("PressedBrush", text, isLight ? 0.17 : 0.22);
        Set("PillHoverBrush", text, 0.08);
        Set("SunkenBrush", Colors.Black, isLight ? 0.12 : 0.4);
        Set("BadgeBrush", Color.FromRgb(0xD9, 0x2D, 0x20)); // 4.8:1 with white
        Set("AccentBrush", Contrast.Ensure(theme.Accent, card, 3, text));
        Set("AccentFillBrush", theme.AccentFill ?? Contrast.Ensure(theme.Accent, Colors.White, 4.6, Colors.Black));
        if (isLight)
        {
            Set("RedTextBrush", isSeeThrough ? Color.FromRgb(0x8C, 0x10, 0x10) : Readable(Color.FromRgb(0xB0, 0x1C, 0x1C)));
            Set("RedHoverBrush", Color.FromRgb(0xE0, 0x40, 0x40), 0.16);
        }
        else
        {
            Set("RedTextBrush", isSeeThrough ? Color.FromRgb(0xFF, 0xB4, 0xAD) : Readable(Color.FromRgb(0xFF, 0x8A, 0x80)));
            Set("RedHoverBrush", Color.FromRgb(0x8C, 0x1D, 0x24), 0.55);
        }

        Color Readable(Color color) => Contrast.Ensure(color, card, 4.6, front);
    }

    // Replacing a brush redraws everything that uses it, so leave the same ones alone.
    private static void Set(string key, Color color, double opacity = 1)
    {
        color.A = (byte)Math.Round(opacity * 255);
        var resources = Application.Current.Resources;
        if (resources[key] is SolidColorBrush { IsFrozen: true } old && old.Color == color) return;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }
}
