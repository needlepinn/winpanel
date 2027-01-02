using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace WinPanel.AppDock;

/// <summary>Knows which app every window belongs to, for the docks and the app switcher.</summary>
public sealed class AppDirectory
{
    private readonly Dictionary<string, DockApp> _known = [];
    private readonly Dictionary<IntPtr, (string Key, long FoundAt)> _owners = [];
    private readonly Dictionary<string, List<string>> _names = [];
    private AppCatalog? _catalog;
    private long _catalogReadAt;
    private bool _isReading;

    /// <summary>False until the apps in the Start menu are known. Before that, apps only have the name of their program.</summary>
    public bool IsRead => _catalog is not null;

    /// <summary>Raised when the apps in the Start menu are there, or may be different.</summary>
    public event Action? AppsRead;

    public event Action? IconLoaded;

    public async Task ReadAsync()
    {
        if (_isReading) return;
        _isReading = true;
        try
        {
            _catalog = await Task.Run(AppCatalog.Read);
            _catalogReadAt = Environment.TickCount64;
            _owners.Clear();
        }
        catch (Exception e) when (e is COMException or IOException) { } // Explorer is restarting
        finally { _isReading = false; }
        AppsRead?.Invoke();
    }

    public InstalledApp? Find(string key) => _catalog?.Find(key);

    public InstalledApp? FindByName(string name) => _catalog?.FindByName(name);

    /// <param name="key">Its address in shell:AppsFolder, or the path of a program that isn't in the Start menu.</param>
    /// <returns>Null if it isn't installed anymore.</returns>
    public DockApp? Get(string key)
    {
        if (_known.TryGetValue(key, out var known)) return known;
        string? name = Find(key)?.Name ?? (File.Exists(key) ? Names(key).First() : null);
        if (name is null) return null;
        var app = _known[key] = new DockApp(key, name);
        _ = LoadIconAsync(app);
        return app;
    }

    /// <summary>Sorts windows by app. The apps, and the windows of each, keep the order they came in.</summary>
    /// <param name="windows">All there are. Others are forgotten.</param>
    public IEnumerable<IGrouping<string, IntPtr>> Group(IReadOnlyCollection<IntPtr> windows)
    {
        foreach (IntPtr gone in _owners.Keys.Except(windows).ToList()) _owners.Remove(gone);
        return windows.GroupBy(FindOwner).Where(group => group.Key.Length > 0);
    }

    /// <returns>The key of an app, if it was found before.</returns>
    public string? KnownOwner(IntPtr window) => _owners.TryGetValue(window, out var owner) ? owner.Key : null;

    private async Task LoadIconAsync(DockApp app)
    {
        app.Icon = await Task.Run(() => ShellIcon.Load(app.Address));
        IconLoaded?.Invoke();
    }

    private string FindOwner(IntPtr window)
    {
        const int settled = 5000; // some apps say who they are only after their window opened
        long now = Environment.TickCount64;
        if (_owners.TryGetValue(window, out var known) && now - known.FoundAt > settled) return known.Key;

        var (program, storeId) = AppWindows.Program(window);
        var app = _catalog?.FindOwner(AppWindows.AppId(window) ?? storeId, program, program is null ? [] : Names(program));
        if (app is null && now - _catalogReadAt > 60_000) _ = ReadAsync(); // perhaps it was just installed
        string key = app?.Id ?? program ?? "";
        _owners[window] = (key, known.FoundAt == 0 ? now : known.FoundAt);
        return key;
    }

    private List<string> Names(string program)
    {
        if (_names.TryGetValue(program, out var known)) return known;
        var names = _names[program] = [];
        try
        {
            var details = FileVersionInfo.GetVersionInfo(program);
            if (!string.IsNullOrWhiteSpace(details.FileDescription)) names.Add(details.FileDescription.Trim());
            if (!string.IsNullOrWhiteSpace(details.ProductName)) names.Add(details.ProductName.Trim());
        }
        catch (IOException) { }
        names.Add(Path.GetFileNameWithoutExtension(program));
        return names;
    }
}
