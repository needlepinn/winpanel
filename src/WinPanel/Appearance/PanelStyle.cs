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

    /// <summary>What the bar paints over the material. The dark tint keeps white text readable.</summary>
    public static Brush BarBrush(this PanelStyle style, PanelSettings settings) => style switch
    {
        PanelStyle.Acrylic => new SolidColorBrush(Tint(settings.AcrylicTint)),
        PanelStyle.Mica => new SolidColorBrush(Tint(settings.MicaTint)),
        PanelStyle.LiquidGlass => Brushes.Transparent, // the glass sheet has its own tint
        _ => (Brush)Application.Current.FindResource("BarBrush"),
    };

    /// <summary>The dark tint of every see-through style.</summary>
    public static Color Tint(double percent) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(percent, 0, 100) * 2.55), 0x13, 0x13, 0x16);
}
