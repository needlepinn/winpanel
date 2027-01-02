using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;
using WinPanel.Services;

namespace WinPanel.AppDock;

/// <summary>An app in the dock.</summary>
/// <param name="key">Its address in shell:AppsFolder, or the path of a program that isn't in the Start menu.</param>
public sealed class DockApp(string key, string name)
{
    public string Key { get; } = key;
    public string Name { get; } = name;
    public ImageSource? Icon { get; internal set; }
    public bool IsPinned { get; internal set; }

    /// <summary>True while one of its windows has the focus.</summary>
    public bool IsActive { get; internal set; }

    /// <summary>The one used last comes first.</summary>
    public IReadOnlyList<IntPtr> Windows { get; internal set; } = [];

    internal string Address => Path.IsPathRooted(Key) ? Key : $@"shell:AppsFolder\{Key}";
}

/// <summary>Knows which apps are pinned to the dock and which are running, for the docks on all monitors.</summary>
public sealed class DockService(SettingsStore settings) : IDisposable
{
    private readonly Dictionary<string, DockApp> _known = [];
    private readonly Dictionary<IntPtr, (string Key, long FoundAt)> _owners = [];
    private readonly DispatcherTimer _slow = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Dictionary<string, List<string>> _names = [];
    private WindowWatcher? _watcher;
    private AppCatalog? _catalog;
    private long _catalogReadAt;
    private IntPtr _front;
    private bool _isReading;

    internal Genie Genie { get; } = new();

    public IReadOnlyList<DockApp> Apps { get; private set; } = [];
    public ImageSource? BinIcon { get; private set; }
    public bool BinHasItems { get; private set; }

    /// <summary>Raised when the apps, their windows or an icon changed.</summary>
    public event Action? Changed;

    public event Action<DockApp>? AttentionWanted;

    public bool IsRunning
    {
        set
        {
            if (value == _watcher is not null) return;
            if (value) Start();
            else Stop();
        }
    }

    private void Start()
    {
        _watcher = new WindowWatcher();
        _watcher.Changed += Refresh;
        _watcher.AttentionWanted += OnAttention;
        _slow.Tick += OnSlowTick;
        _slow.Start();
        _ = ReadBinAsync();
        _ = ReadCatalogAsync();
    }

    private void Stop()
    {
        _slow.Stop();
        _slow.Tick -= OnSlowTick;
        _watcher?.Dispose();
        _watcher = null;
        _owners.Clear();
    }

    public void Dispose()
    {
        Genie.Dispose();
        Stop();
    }

    /// <summary>Brings a window to the front. If it is minimized, it can flow out of the dock.</summary>
    public void Activate(IntPtr window) => Genie.Activate(window);

    // Nothing tells when the bin fills, and some apps name their window only after it opened.
    private void OnSlowTick(object? sender, EventArgs e)
    {
        Refresh();
        _ = ReadBinAsync();
    }

    private async Task ReadBinAsync()
    {
        bool hasItems = await Task.Run(RecycleBin.HasItems);
        if (hasItems == BinHasItems && BinIcon is not null) return;
        BinHasItems = hasItems;
        BinIcon = await Task.Run(() => ShellIcon.Load(RecycleBin.Address)) ?? BinIcon;
        Changed?.Invoke();
    }

    private async Task ReadCatalogAsync()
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
        Refresh();
    }

    /// <summary>Looks which windows are on the current desktop. Usually Windows tells when that changes, but a moment later.</summary>
    public void Refresh()
    {
        if (_watcher is null) return;
        if (_catalog is null)
        {
            _ = ReadCatalogAsync();
            return;
        }
        if (settings.Current.DockApps is null) PinFirstApps();

        var windows = AppWindows.List();
        foreach (IntPtr gone in _owners.Keys.Except(windows).ToList()) _owners.Remove(gone);
        var running = windows.GroupBy(FindOwner).Where(group => group.Key.Length > 0)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<IntPtr>)group.ToList());

        IntPtr front = _front = FindFront(windows);
        var pinned = settings.Current.DockApps!;
        // Running apps keep their place while others come and go.
        var order = pinned.Concat(Apps.Select(app => app.Key).Where(running.ContainsKey)).Concat(running.Keys.Reverse()).Distinct();
        var apps = new List<DockApp>();
        bool isDifferent = false;
        foreach (string key in order)
        {
            if (GetApp(key) is not { } app) continue; // pinned, but not installed anymore
            var its = running.GetValueOrDefault(key) ?? [];
            bool isPinned = pinned.Contains(key), isActive = its.Contains(front);
            isDifferent |= app.IsPinned != isPinned || app.IsActive != isActive || !app.Windows.SequenceEqual(its);
            (app.IsPinned, app.IsActive, app.Windows) = (isPinned, isActive, its);
            apps.Add(app);
        }
        if (!isDifferent && apps.SequenceEqual(Apps)) return;
        Apps = apps;
        Changed?.Invoke();
    }

    /// <summary>The window that people are using.</summary>
    /// <param name="windows">The ones it can be.</param>
    public IntPtr FindFront(IReadOnlyCollection<IntPtr> windows)
    {
        IntPtr front = AppWindows.Foreground();
        if (AppWindows.IsMinimized(front)) return IntPtr.Zero; // it keeps the focus when nothing else takes it
        if (windows.Contains(front) || AppWindows.IsDesktop(front)) return front;
        IntPtr owner = AppWindows.Owner(front); // a dialog
        if (windows.Contains(owner)) return owner;
        // Menus, Start and Alt+Tab have the focus only for a moment, so the app before them still counts.
        return _front != IntPtr.Zero && !AppWindows.IsMinimized(_front) ? _front : IntPtr.Zero;
    }

    private DockApp? GetApp(string key)
    {
        if (_known.TryGetValue(key, out var known)) return known;
        string? name = _catalog!.Find(key)?.Name ?? (File.Exists(key) ? Names(key).First() : null);
        if (name is null) return null;
        var app = _known[key] = new DockApp(key, name);
        _ = LoadIconAsync(app);
        return app;
    }

    private async Task LoadIconAsync(DockApp app)
    {
        app.Icon = await Task.Run(() => ShellIcon.Load(app.Address));
        Changed?.Invoke();
    }

    private string FindOwner(IntPtr window)
    {
        const int settled = 5000; // some apps say who they are only after their window opened
        long now = Environment.TickCount64;
        if (_owners.TryGetValue(window, out var known) && now - known.FoundAt > settled) return known.Key;

        var (program, storeId) = AppWindows.Program(window);
        var app = _catalog!.FindOwner(AppWindows.AppId(window) ?? storeId, program, program is null ? [] : Names(program));
        if (app is null && now - _catalogReadAt > 60_000) _ = ReadCatalogAsync(); // perhaps it was just installed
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

    /// <summary>Starts with the apps that are pinned to the taskbar. Windows only tells about classic ones.</summary>
    private void PinFirstApps()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        var names = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.lnk").Select(Path.GetFileNameWithoutExtension) : [];
        var pinned = names.Select(name => _catalog!.FindByName(name!)?.Id).OfType<string>().ToList();
        if (_catalog!.Find(AppCatalog.Explorer) is { } files) pinned.Insert(0, files.Id);
        Pin(pinned.Distinct());
    }

    private void Pin(IEnumerable<string> keys)
    {
        settings.Current.DockApps = keys.ToList();
        try { settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still counts until the panel quits
    }

    public void SetPinned(DockApp app, bool isPinned)
    {
        var others = settings.Current.DockApps!.Where(key => key != app.Key);
        // In the order they have in the dock.
        Pin(isPinned ? Apps.Where(a => a.IsPinned || a == app).Select(a => a.Key) : others);
        Refresh();
    }

    /// <summary>Moves an app to where it was dropped, which pins it if a pinned app follows.</summary>
    public void Move(DockApp app, int index)
    {
        var apps = Apps.Where(a => a != app).ToList();
        apps.Insert(Math.Clamp(index, 0, apps.Count), app);
        bool pins = app.IsPinned || apps.Skip(apps.IndexOf(app) + 1).Any(a => a.IsPinned);
        Apps = apps;
        Pin(apps.Where(a => a.IsPinned || (a == app && pins)).Select(a => a.Key));
        Refresh();
        Changed?.Invoke();
    }

    /// <summary>
    /// Opens the app with a new window on the current desktop, even if it has one on another desktop.
    /// Apps that allow only one instance decide for themselves, and most show the window they have.
    /// </summary>
    public void Open(DockApp app)
    {
        var installed = _catalog?.Find(app.Key);
        try
        {
            // Its address would show a window that is already open.
            if (app.Key == AppCatalog.Explorer)
                WindowsSettings.OpenProgram(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
            else if (installed is { Program: { } program } && CanAskForNewWindow(installed))
                WindowsSettings.OpenProgram(program, $"{installed.Arguments} --new-window".Trim());
            else WindowsSettings.OpenApp(app.Address);
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException) { } // Windows has told, or the user said no
    }

    /// <summary>True for browsers and editors that otherwise may show a window they already have.</summary>
    private static bool CanAskForNewWindow(InstalledApp app) =>
        File.Exists(app.Program) && !app.Arguments.Contains("--app", StringComparison.OrdinalIgnoreCase) // a web app
        && Path.GetFileNameWithoutExtension(app.Program).ToLowerInvariant() is ("chrome" or "msedge" or "brave" or "vivaldi" or "opera"
            or "chromium" or "code" or "code - insiders" or "vscodium" or "cursor" or "windsurf");

    private void OnAttention(IntPtr window)
    {
        if (_owners.TryGetValue(window, out var owner) && Apps.FirstOrDefault(app => app.Key == owner.Key) is { IsActive: false } app)
            AttentionWanted?.Invoke(app);
    }
}
