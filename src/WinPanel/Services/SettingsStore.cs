using System.IO;
using System.Text.Json;
using WinPanel.Appearance;

namespace WinPanel.Services;

public sealed class PanelSettings
{
    /// <summary>Path of the logo image, or null for the built-in logo.</summary>
    public string? LogoPath { get; set; }

    public PanelStyle Style { get; set; }
}

/// <summary>Loads and saves settings in %APPDATA%\WinPanel\settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinPanel");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public PanelSettings Current { get; }

    public event Action? Changed;

    public SettingsStore() => Current = Load();

    private static PanelSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<PanelSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // An unreadable file should not stop the panel; defaults apply.
        }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Options));
        Changed?.Invoke();
    }
}
