using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using WinPanel.Services;

namespace WinPanel.Appearance;

[JsonConverter(typeof(JsonStringEnumConverter<PanelStyle>))]
public enum PanelStyle { Opaque, Acrylic, Mica, LiquidGlass }

public static class PanelStyles
{
    /// <summary>Returns the style to draw: opaque when Windows' transparency effects are off.</summary>
    public static PanelStyle OrOpaque(this PanelStyle style)
    {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        bool allowed = Registry.GetValue(key, "EnableTransparency", 1) is not 0 && !SystemParameters.HighContrast;
        return allowed ? style : PanelStyle.Opaque;
    }

    /// <summary>True for the materials that Windows draws behind the window itself.</summary>
    public static bool IsWindowsMaterial(this PanelStyle style) => style is PanelStyle.Acrylic or PanelStyle.Mica;

    /// <summary>True for the styles that draw a picture of what is behind them. Windows' own mica only shows the wallpaper.</summary>
    public static bool UsesGlass(this PanelStyle style, PanelSettings settings) =>
        style == PanelStyle.LiquidGlass || (style == PanelStyle.Mica && settings.RealTimeBlur);

    /// <summary>How that picture looks. Acrylic and mica do without the edges of liquid glass.</summary>
    /// <param name="blur">The blur of liquid glass.</param>
    public static (GlassSettings Look, double Blur) GlassLook(this PanelStyle style, PanelSettings settings, double blur)
    {
        return style switch
        {
            PanelStyle.Acrylic => (Plain(settings.AcrylicTint, 125), 40),
            PanelStyle.Mica => (Plain(Math.Max(settings.MicaTint, 60), 100), GlassSheet.MaxBlur),
            _ => (settings.Glass, blur),
        };

        static GlassSettings Plain(double tint, double color) =>
            new() { EdgeBend = 0, EdgeWidth = 1, EdgeLight = 30, Color = color, Darkness = tint };
    }

    private static Color Background => ((SolidColorBrush)Application.Current.FindResource("BarBrush")).Color;

    public static bool IsLight => Contrast.IsLight(Background);

    /// <summary>What the bar paints over the material. The tint keeps the text readable.</summary>
    public static Brush BarBrush(this PanelStyle style, PanelSettings settings) => style switch
    {
        PanelStyle.Acrylic => new SolidColorBrush(Tint(settings.AcrylicTint)),
        PanelStyle.Mica => new SolidColorBrush(Tint(settings.MicaTint)),
        PanelStyle.LiquidGlass => Brushes.Transparent, // the glass sheet has its own tint
        _ => (Brush)Application.Current.FindResource("BarBrush"),
    };

    /// <summary>The tint of every see-through style, in the color of the theme.</summary>
    public static Color Tint(double percent)
    {
        var color = Background;
        // Dark text needs a brighter background than most of what is behind the panel.
        percent = Math.Clamp(percent, Contrast.IsLight(color) ? 70 : 0, 100);
        color.A = (byte)Math.Round(percent * 2.55);
        return color;
    }
}
