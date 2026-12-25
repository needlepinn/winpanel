using WinPanel.Services;

namespace WinPanel;

/// <summary>Picks glyphs from Segoe Fluent Icons, which ships with Windows 11.</summary>
public static class StatusIcons
{
    public static string Network(NetworkKind kind) => kind switch
    {
        NetworkKind.Wifi => "\uE701",
        NetworkKind.Ethernet => "\uE839",
        NetworkKind.Other => "\uE774",
        _ => "\uF384",
    };

    public static string Volume(VolumeStatus? volume) => volume switch
    {
        null or { IsMuted: true } => "\uE74F",
        { Percent: 0 } => "\uE992",
        { Percent: < 34 } => "\uE993",
        { Percent: < 67 } => "\uE994",
        _ => "\uE995",
    };

    public static string Battery(BatteryStatus battery)
    {
        int step = Math.Clamp((int)Math.Round(battery.Percent / 10.0), 0, 10);
        int glyph = battery.IsPluggedIn
            ? step switch { 10 => 0xEA93, 9 => 0xE83E, _ => 0xE85A + step }
            : step == 10 ? 0xE83F : 0xE850 + step;
        return char.ConvertFromUtf32(glyph);
    }
}
