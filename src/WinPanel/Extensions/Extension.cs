using System.IO;
using System.Text.Json;

namespace WinPanel.Extensions;

/// <summary>A folder with an extension.json in it.</summary>
/// <param name="Id">Name of the folder.</param>
/// <param name="Interval">Time between runs.</param>
public sealed record Extension(string Id, string Folder, string Name, string Description, string Command,
    IReadOnlyList<string> Arguments, TimeSpan Interval)
{
    public string CommandLine => string.Join(' ', Arguments.Prepend(Command));
}

/// <summary>Finds the extensions in %APPDATA%\WinPanel\Extensions. Finding one doesn't run it.</summary>
public static class ExtensionFolder
{
    private sealed record Manifest(string? Name, string? Description, string? Command, string[]? Arguments, double? Interval);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
    };

    public static string Path { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinPanel", "Extensions");

    public static IReadOnlyList<Extension> Find()
    {
        try
        {
            if (!Directory.Exists(Path)) return [];
            return Directory.EnumerateDirectories(Path).Order().Select(Read).OfType<Extension>().ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Makes the folder, with the examples that come with the panel when there is nothing in it.</summary>
    public static void Prepare()
    {
        Directory.CreateDirectory(Path);
        string examples = System.IO.Path.Combine(AppContext.BaseDirectory, "Extensions");
        if (Directory.EnumerateFileSystemEntries(Path).Any() || !Directory.Exists(examples)) return;
        foreach (string source in Directory.EnumerateDirectories(examples))
        {
            string target = Directory.CreateDirectory(System.IO.Path.Combine(Path, System.IO.Path.GetFileName(source))).FullName;
            foreach (string file in Directory.EnumerateFiles(source))
                File.Copy(file, System.IO.Path.Combine(target, System.IO.Path.GetFileName(file)));
        }
    }

    private static Extension? Read(string folder)
    {
        try
        {
            string file = System.IO.Path.Combine(folder, "extension.json");
            if (!File.Exists(file)) return null;
            var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(file), Options);
            if (string.IsNullOrWhiteSpace(manifest?.Command)) return null;
            string id = System.IO.Path.GetFileName(folder);
            double seconds = manifest.Interval is { } interval && double.IsFinite(interval) ? interval : 60;
            return new Extension(id, folder, string.IsNullOrWhiteSpace(manifest.Name) ? id : manifest.Name.Trim(),
                manifest.Description?.Trim() ?? "", manifest.Command.Trim(), manifest.Arguments ?? [],
                TimeSpan.FromSeconds(Math.Clamp(seconds, 5, 86400)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null; // leave out what can't be read
        }
    }
}
