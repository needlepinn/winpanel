using System.IO;
using System.Text.Json;

namespace WinPanel.Extensions;

/// <summary>A row in an extension's popup.</summary>
/// <param name="Open">A web address or folder to open.</param>
/// <param name="Run">Arguments to run the extension with again.</param>
public sealed record ExtensionItem(string? Text, string? Icon, string? Open, string[]? Run)
{
    public bool CanClick => Run is { Length: > 0 } || CanOpen(Open);

    // The text can come from the internet, so a link must not be able to start a program.
    private static bool CanOpen(string? link) => link is not null
        && ((Uri.TryCreate(link, UriKind.Absolute, out var address) && address.Scheme is "http" or "https") || Directory.Exists(link));
}

/// <summary>What an extension writes: JSON with what to show.</summary>
public sealed record ExtensionOutput(string? Text, string? Icon, string? Tooltip, ExtensionItem[]? Items)
{
    private const int MaxItems = 50, MaxText = 300;

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true };

    public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && string.IsNullOrWhiteSpace(Icon);

    /// <exception cref="JsonException"/>
    public static ExtensionOutput Parse(string json)
    {
        var output = JsonSerializer.Deserialize<ExtensionOutput>(json.TrimStart('\uFEFF'), Options) ?? throw new JsonException();
        var items = (output.Items ?? []).Where(item => !string.IsNullOrWhiteSpace(item?.Text)).Take(MaxItems)
            .Select(item => item with { Text = Clean(item.Text), Icon = Clean(item.Icon) }).ToArray();
        return new(Clean(output.Text), Clean(output.Icon), Clean(output.Tooltip), items);
    }

    // On one line, and not endless.
    private static string? Clean(string? text)
    {
        if (text is null) return null;
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length <= MaxText ? text : text[..MaxText] + "…";
    }
}
