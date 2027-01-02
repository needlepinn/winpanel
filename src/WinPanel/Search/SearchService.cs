using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using WinPanel.AppDock;
using WinPanel.Services;

namespace WinPanel.Search;

/// <summary>Finds apps, windows, settings, actions, files and answers for the search window.</summary>
public sealed partial class SearchService : IDisposable
{
    public const string DefaultEngine = "Google";

    public static readonly IReadOnlyDictionary<string, string> Engines = new Dictionary<string, string>
    {
        [DefaultEngine] = "https://www.google.com/search?q=",
        ["Bing"] = "https://www.bing.com/search?q=",
        ["DuckDuckGo"] = "https://duckduckgo.com/?q=",
        ["Brave"] = "https://search.brave.com/search?q=",
    };

    private const int AppIcon = 64, MostIcons = 500;

    private readonly SettingsStore _settings;
    private readonly GlobalShortcut _shortcut = new();
    private readonly WindowsKeys _keys;
    private readonly Action<IntPtr> _showWindow;
    private readonly Dictionary<string, ImageSource?> _icons = [];
    private readonly List<(SearchResult Result, string Words)> _actions;
    private IReadOnlyList<InstalledApp> _apps = [];
    private long _appsReadAt;
    private bool _isReading;

    public SearchService(SettingsStore settings, WindowsKeys keys, Action openPanelSettings, Action<IntPtr> showWindow)
    {
        _showWindow = showWindow;
        _settings = settings;
        _keys = keys;
        History = new SearchHistory(Path.Combine(settings.Folder, "search-history.json"));
        _shortcut.Pressed += () => Requested?.Invoke();
        _actions =
        [
            Act("Lock Screen", "\uE72E", PowerService.Lock, "sign out leave"),
            Act("Sleep", "\uE708", PowerService.Sleep, "suspend"),
            Act("Restart", "\uE72C", PowerService.Restart, "reboot", "Restart this PC?"),
            Act("Shut Down", "\uE7E8", PowerService.ShutDown, "power off turn off", "Shut down this PC?"),
            Act("Task Manager", "\uE9D9", WindowsSettings.OpenTaskManager, "processes cpu memory end task"),
            Act("Panel Settings", "\uE771", openPanelSettings, "winpanel preferences options dock bar"),
            Act("Recycle Bin", "\uE74D", RecycleBin.Open, "trash deleted"),
        ];

        static (SearchResult, string) Act(string name, string glyph, Action run, string words, string? question = null) =>
            (new SearchResult(name, "run", run) { Id = $"action:{name}", Kind = "Action", Glyph = glyph, Question = question, IsRed = question is not null }, words);
    }

    public SearchHistory History { get; }

    /// <summary>Raised when someone presses the shortcut.</summary>
    public event Action? Requested;

    /// <summary>Raised when the list of apps is there, or different.</summary>
    public event Action? AppsChanged;

    /// <summary>True when Windows needs its own shortcut to be taken over.</summary>
    public bool UsesWinSpace => _settings.Current is { HasSearch: true, SearchShortcut: GlobalShortcut.WinSpace };

    public bool IsShortcutTaken => (UsesWinSpace && _keys.IsBlocked) || _shortcut.IsTaken;

    public void ApplySettings()
    {
        var current = _settings.Current;
        _shortcut.Set(current.HasSearch ? current.SearchShortcut : null);
        if (current.HasSearch && _apps.Count == 0) _ = ReadAppsAsync();
    }

    /// <summary>Something may have been installed since the last time.</summary>
    public async Task ReadAppsAsync()
    {
        if (_isReading || (_apps.Count > 0 && Environment.TickCount64 - _appsReadAt < 30_000)) return;
        _isReading = true;
        try
        {
            var apps = await Task.Run(() => AppCatalog.Read().Apps
                .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
            _appsReadAt = Environment.TickCount64;
            if (apps.SequenceEqual(_apps)) return;
            _apps = apps;
            AppsChanged?.Invoke();
        }
        catch (Exception e) when (e is COMException or IOException) { } // Explorer is restarting
        finally { _isReading = false; }
    }

    /// <summary>Everything but files, which take longer.</summary>
    public List<SearchResult> Find(string typed, SearchScope scope)
    {
        typed = typed.Trim();
        var current = _settings.Current;
        bool isAll = scope == SearchScope.All;
        if (isAll && typed.Length == 0) return [];

        var found = new List<SearchResult>();
        if (isAll && current.SearchAnswers) Add("Answer", Answers(typed), 1);
        if (scope == SearchScope.Files) return found;

        var apps = isAll || scope == SearchScope.Apps ? Sort(_apps.Select(app => (FromApp(app), AppScore(app, typed)))) : [];
        var windows = isAll && current.SearchWindows ? Sort(OpenWindows().Select(w => (w, Score(w.Title, "", typed) + 1.5))) : [];
        var settings = current.SearchSettings && scope != SearchScope.Apps
            ? Sort(SettingsPages.All.Select(page => (FromPage(page), Score(page.Name, page.Words, typed) + 0.5))) : [];
        var actions = current.SearchActions && scope != SearchScope.Apps
            ? Sort(_actions.Select(action => (action.Result, Score(action.Result.Title, action.Words, typed) + 0.5))) : [];
        foreach (var (action, _) in _actions) action.Header = null; // the same ones appear each time

        if (typed.Length > 0 && found.Count == 0)
        {
            var best = apps.Concat(windows).Concat(settings).Concat(actions).Where(item => item.Score < 3.6)
                .OrderBy(item => item.Score).FirstOrDefault();
            if (best.Result is not null) Add(SearchResult.TopHit, [best.Result], 1);
        }
        Add("Apps", Results(apps), isAll ? 5 : int.MaxValue);
        Add("Open Windows", Results(windows), 4);
        Add("Actions", Results(actions), isAll ? 3 : int.MaxValue);
        Add("Windows Settings", Results(settings), isAll ? 4 : int.MaxValue);
        return found;

        List<(SearchResult Result, double Score)> Sort(IEnumerable<(SearchResult Result, double? Score)> items) =>
        [
            .. from item in items
               where item.Score is not null
               let score = item.Score.GetValueOrDefault() - (typed.Length > 0 ? 2 * History.Weight(item.Result.Id) : 0)
               orderby score, typed.Length > 0 ? item.Result.Title.Length : 0
               select (item.Result, score),
        ];

        static IEnumerable<SearchResult> Results(List<(SearchResult Result, double)> items) => items.Select(item => item.Result);

        void Add(string header, IEnumerable<SearchResult> items, int most) => AddSection(found, header, items, most);
    }

    public static void AddSection(List<SearchResult> list, string header, IEnumerable<SearchResult> items, int most)
    {
        var added = items.Except(list).Take(most).ToList();
        if (added.Count == 0) return;
        added[0].Header = header;
        list.AddRange(added);
    }

    public bool CanFindFiles(string typed, SearchScope scope) =>
        _settings.Current.SearchFiles && scope is SearchScope.All or SearchScope.Files && typed.Trim().Length > 1;

    /// <returns>The best ones first, or null when Windows Search is off.</returns>
    public async Task<List<SearchResult>?> FindFilesAsync(string typed)
    {
        var paths = await Task.Run(() => FileIndex.Find(typed));
        return paths is null ? null : SortFiles(paths.Select(FromFile), typed);
    }

    public static List<SearchResult> SortFiles(IEnumerable<SearchResult> files, string typed) =>
        [.. files.OrderBy(file => SearchMatch.Rank(file.Title, typed) ?? 5)];

    /// <summary>What to open in the browser. Nothing goes to the web before that.</summary>
    public List<SearchResult> FindWeb(string typed)
    {
        typed = typed.Trim();
        var found = new List<SearchResult>();
        if (typed.Length == 0 || !_settings.Current.SearchWeb) return found;
        if (Website().IsMatch(typed) && Uri.TryCreate(typed.Contains("://") ? typed : $"https://{typed}", UriKind.Absolute, out var site))
            found.Add(new SearchResult(typed, "open", () => WindowsSettings.OpenLink(site)) { Detail = "Website", Glyph = "\uE774" });

        string engine = Engines.ContainsKey(_settings.Current.SearchEngine) ? _settings.Current.SearchEngine : DefaultEngine;
        var search = new Uri(Engines[engine] + Uri.EscapeDataString(typed));
        found.Add(new SearchResult($"Search for “{typed}”", "search", () => WindowsSettings.OpenLink(search)) { Detail = engine, Glyph = "\uE721" });
        found[0].Header = "Web";
        return found;
    }

    private static IEnumerable<SearchResult> Answers(string typed)
    {
        if (UnitConverter.Convert(typed) is { } converted)
        {
            string value = Calculator.Format(converted.Value, groups: true, digits: 7);
            yield return Answer($"{value} {converted.Unit}", converted.From, Calculator.Format(converted.Value, groups: false, digits: 7));
        }
        else if (Calculator.Evaluate(typed) is { } sum)
        {
            yield return Answer(Calculator.Format(sum, groups: true), typed.TrimEnd('=', ' '), Calculator.Format(sum, groups: false));
        }

        static SearchResult Answer(string title, string question, string copied) =>
            new(title, "copy", () => Clipboard.SetText(copied)) { Detail = question, Glyph = "\uE8EF" };
    }

    private static double? Score(string name, string words, string typed)
    {
        double? score = SearchMatch.Rank(name, typed);
        if (score is null or > 1 && words.Length > 0 && typed.Length > 2 && SearchMatch.Rank(words, typed) is <= 2) score = 1.5;
        return score;
    }

    private static double? AppScore(InstalledApp app, string typed)
    {
        double? score = Score(app.Name, "", typed);
        // By the name of its program, such as "cmd" for Command Prompt.
        if (score is null && typed.Length > 1 && app.Program is { } program
            && Path.GetFileName(program).StartsWith(typed, StringComparison.OrdinalIgnoreCase)) score = 2;
        return app.Name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase) && typed.Length > 0 ? score + 3 : score;
    }

    private SearchResult FromApp(InstalledApp app)
    {
        string address = Path.IsPathRooted(app.Id) ? app.Id : $@"shell:AppsFolder\{app.Id}";
        return new SearchResult(app.Name, "open", () => WindowsSettings.OpenApp(address))
        {
            Id = app.Id, Kind = "App", LoadIcon = () => LoadIconAsync(address),
        };
    }

    private SearchResult FromFile(string path)
    {
        string name = Path.GetFileName(path.TrimEnd('\\'));
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string folder = Path.GetDirectoryName(path) ?? path;
        // "Documents\Letters" says more than the whole path.
        string detail = folder.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase) ? folder[(home.Length + 1)..] : folder;
        return new SearchResult(name.Length > 0 ? name : path, "open", () => WindowsSettings.OpenApp(path))
        {
            Detail = detail, Path = path, LoadIcon = () => LoadIconAsync(path),
        };
    }

    private static SearchResult FromPage(SettingsPage page) =>
        new(page.Name, "open", () => WindowsSettings.Open(page.Page)) { Id = $"settings:{page.Page}", Kind = "Windows Settings", Glyph = page.Glyph };

    private IEnumerable<SearchResult> OpenWindows() => AppWindows.List().Select(window =>
        new SearchResult(AppWindows.Title(window), "switch to it", () => _showWindow(window))
        {
            Kind = "Open window",
            LoadIcon = async () => AppWindows.Program(window).Path is { } program ? await LoadIconAsync(program) : null,
        });

    private async Task<ImageSource?> LoadIconAsync(string address)
    {
        if (_icons.TryGetValue(address, out var known)) return known;
        var icon = await Task.Run(() => ShellIcon.Load(address, AppIcon));
        if (_icons.Count >= MostIcons) _icons.Clear();
        return _icons[address] = icon;
    }

    public void Dispose() => _shortcut.Dispose();

    // With a dot some file names look like one too, so only the endings that people type.
    [GeneratedRegex(@"^(https?://\S+|([\w-]+\.)+(com|org|net|io|dev|app|co|ai|gov|edu|info|me|tv|id|uk|de|fr|nl|eu|jp|au|ca|us)(/\S*)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex Website();
}
