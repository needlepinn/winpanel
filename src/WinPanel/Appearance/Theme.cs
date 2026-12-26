using System.IO;
using System.Text.Json;
using System.Windows.Media;
using WinPanel.Services;

namespace WinPanel.Appearance;

/// <param name="Background">Of the bar, and the tint of the see-through styles.</param>
/// <param name="Card">Of popups.</param>
/// <param name="AccentFill">Behind white text. Null works it out from the accent.</param>
public sealed record Theme(string Name, Color Background, Color Card, Color Text, Color Accent, Color? AccentFill = null);

/// <summary>The built-in themes, and those in %APPDATA%\WinPanel\Themes.</summary>
public static class Themes
{
    public const string MatchWindows = "Match Windows", Default = "Dark";

    private static readonly Theme[] BuiltIn =
    [
        Create("Dark", "#131316", "#29292E", "#F5F5F7", "#3584E4") with { AccentFill = Parse("#1C6BD0") },
        Create("Light", "#F2F2F5", "#FFFFFF", "#1D1D1F", "#1C6BD0"),
        Create("Nord", "#2E3440", "#3B4252", "#ECEFF4", "#88C0D0"),
        Create("Catppuccin Mocha", "#1E1E2E", "#313244", "#CDD6F4", "#89B4FA"),
        Create("Solarized Light", "#EEE8D5", "#FDF6E3", "#586E75", "#268BD2"),
    ];

    /// <summary>Replace the theme's own accent.</summary>
    public static readonly IReadOnlyDictionary<string, Color> Accents = new Dictionary<string, Color>
    {
        ["Blue"] = Parse("#3584E4"), ["Teal"] = Parse("#2190A4"), ["Green"] = Parse("#3A944A"),
        ["Yellow"] = Parse("#C88800"), ["Orange"] = Parse("#ED5B00"), ["Red"] = Parse("#E62D42"),
        ["Pink"] = Parse("#D56199"), ["Purple"] = Parse("#9141AC"), ["Slate"] = Parse("#6F8396"),
    };

    private static List<Theme>? _all;

    public static string Folder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinPanel", "Themes");

    public static IReadOnlyList<Theme> All => _all ??= Load();

    /// <summary>Reads the folder again.</summary>
    public static void Reload() => _all = null;

    public static Theme Current(PanelSettings settings)
    {
        string name = settings.Theme == MatchWindows ? ThemeService.IsDark ? "Dark" : "Light" : settings.Theme;
        var theme = All.FirstOrDefault(t => t.Name == name) ?? BuiltIn[0]; // its file may be gone
        return settings.Accent is not null && Accents.TryGetValue(settings.Accent, out var accent)
            ? theme with { Accent = accent, AccentFill = null } : theme;
    }

    /// <summary>Makes the folder, with an example to start from when there is nothing in it.</summary>
    public static void PrepareFolder()
    {
        Directory.CreateDirectory(Folder);
        if (Directory.EnumerateFiles(Folder, "*.json").Any()) return;
        File.WriteAllText(Path.Combine(Folder, "Ocean.json"), """
            {
              "name": "Ocean",
              "background": "#0B1D2A",
              "card": "#12293A",
              "text": "#EAF4FA",
              "accent": "#2FA8CC"
            }
            """);
    }

    private static List<Theme> Load()
    {
        var themes = BuiltIn.ToList();
        try
        {
            if (!Directory.Exists(Folder)) return themes;
            foreach (string file in Directory.EnumerateFiles(Folder, "*.json").Order())
                if (Read(file) is { } theme && themes.All(t => t.Name != theme.Name)) themes.Add(theme);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return themes;
    }

    private sealed record ThemeFile(string? Name, string? Background, string? Card, string? Text, string? Accent);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private static Theme? Read(string path)
    {
        try
        {
            var file = JsonSerializer.Deserialize<ThemeFile>(File.ReadAllText(path), Options);
            if (file is not { Background: { } background, Card: { } card, Text: { } text, Accent: { } accent }) return null;
            string name = string.IsNullOrWhiteSpace(file.Name) ? Path.GetFileNameWithoutExtension(path) : file.Name.Trim();
            return name == MatchWindows ? null : Create(name, background, card, text, accent);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or NotSupportedException)
        {
            return null; // leave out what can't be read
        }
    }

    private static Theme Create(string name, string background, string card, string text, string accent) =>
        new(name, Parse(background), Parse(card), Parse(text), Parse(accent));

    private static Color Parse(string text)
    {
        var color = (Color)ColorConverter.ConvertFromString(text);
        return Color.FromRgb(color.R, color.G, color.B);
    }
}
