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
        resources["TextFont"] = PanelFonts.Get(settings.FontFamily);
        resources["MenuIconVisibility"] = settings.ShowMenuIcons ? Visibility.Visible : Visibility.Collapsed;

        double round = Math.Clamp(settings.ButtonRoundness, 0, 100) / 100;
        resources["ButtonCorner"] = new CornerRadius(8 * round);
        resources["RowCorner"] = new CornerRadius(12 * round);
        resources["PillCorner"] = new CornerRadius(22 * round);

        // What shows through is often bright, so gray text would be hard to read there.
        bool isSeeThrough = settings.Style.OrOpaque() is PanelStyle.Acrylic or PanelStyle.LiquidGlass;
        resources["MutedTextBrush"] = Solid(isSeeThrough ? Color.FromRgb(0xE8, 0xE8, 0xED) : Color.FromRgb(0xA9, 0xA9, 0xB2));
        resources["RedTextBrush"] = Solid(isSeeThrough ? Color.FromRgb(0xFF, 0xB4, 0xAD) : Color.FromRgb(0xFF, 0x8A, 0x80));
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
