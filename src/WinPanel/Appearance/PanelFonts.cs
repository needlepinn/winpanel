using System.Windows.Media;

namespace WinPanel.Appearance;

public static class PanelFonts
{
    private const string Default = "Segoe UI Variable Text, Segoe UI";

    /// <param name="name">An installed font, or null for the Windows 11 font.</param>
    public static FontFamily Get(string? name) =>
        new(string.IsNullOrWhiteSpace(name) ? Default : $"{name}, {Default}");

    public static IEnumerable<string> Installed() =>
        Fonts.SystemFontFamilies.Select(font => font.Source).Order(StringComparer.CurrentCultureIgnoreCase);
}
