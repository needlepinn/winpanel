using System.ComponentModel;
using System.Windows.Media;

namespace WinPanel.Search;

public enum SearchScope { All, Apps, Files, Settings }

/// <summary>Something that search found.</summary>
/// <param name="title">What it is called.</param>
/// <param name="verb">What opening it does, such as "open".</param>
/// <param name="run">Opens it.</param>
public sealed class SearchResult(string title, string verb, Action run) : INotifyPropertyChanged
{
    public const string TopHit = "Top Hit";

    private string? _header;
    private ImageSource? _icon;
    private bool _isIconWanted;

    public string Title { get; } = title;
    public string Verb { get; } = verb;
    public Action Run { get; } = run;
    public string? Detail { get; init; }

    /// <summary>What it is, such as "App". The section says so for the others, so only the top hit shows it.</summary>
    public string? Kind { get; init; }

    public string? Note => Detail ?? (Header == TopHit ? Kind : null);

    /// <summary>Names it in the list of what is opened most. Null for what isn't counted.</summary>
    public string? Id { get; init; }

    /// <summary>A character of the icon font, for results without a picture.</summary>
    public string? Glyph { get; init; }

    /// <summary>Loads the picture, once the result is on the screen.</summary>
    public Func<Task<ImageSource?>>? LoadIcon { get; init; }

    /// <summary>The file, for showing it in its folder.</summary>
    public string? Path { get; init; }

    /// <summary>What to ask first, or null to go ahead.</summary>
    public string? Question { get; init; }

    public bool IsRed { get; init; }

    /// <summary>The title above it, for the first one of a section.</summary>
    public string? Header
    {
        get => _header;
        set
        {
            if (_header == value) return;
            _header = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Header)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Note)));
        }
    }

    public string FullName => (Detail ?? Kind) is { Length: > 0 } note ? $"{Title}, {note}" : Title;

    public ImageSource? Icon
    {
        get
        {
            if (!_isIconWanted && LoadIcon is not null) _ = ReadIconAsync();
            return _icon;
        }
    }

    private async Task ReadIconAsync()
    {
        _isIconWanted = true;
        _icon = await LoadIcon!();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
