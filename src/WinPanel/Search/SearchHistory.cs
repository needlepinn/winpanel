using System.IO;
using System.Text.Json;

namespace WinPanel.Search;

/// <summary>
/// Counts how often apps, settings and actions are opened from search, so that favorites come first.
/// It never keeps what was typed, or any files.
/// </summary>
public sealed class SearchHistory(string path)
{
    private const int Enough = 20;
    private Dictionary<string, int>? _counts;

    private Dictionary<string, int> Counts => _counts ??= Load();

    public bool IsEmpty => Counts.Count == 0;

    /// <summary>From 0 to 1.</summary>
    public double Weight(string? id) => id is null ? 0 : Math.Min(Counts.GetValueOrDefault(id), Enough) / (double)Enough;

    public void Count(string id)
    {
        Counts[id] = Counts.GetValueOrDefault(id) + 1;
        try { File.WriteAllText(path, JsonSerializer.Serialize(Counts)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still counts until the panel quits
    }

    public void Clear()
    {
        Counts.Clear();
        File.Delete(path);
    }

    private Dictionary<string, int> Load()
    {
        try { if (File.Exists(path)) return JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(path)) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return [];
    }
}
