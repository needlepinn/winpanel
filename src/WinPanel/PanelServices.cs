using System.ComponentModel;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using WinPanel.Appearance;
using WinPanel.AppDock;
using WinPanel.Crashes;
using WinPanel.Docking;
using WinPanel.Extensions;
using WinPanel.Media;
using WinPanel.Notifications;
using WinPanel.Search;
using WinPanel.Services;
using WinPanel.Switcher;
using WinPanel.Tray;

namespace WinPanel;

/// <summary>What the bars on all monitors share.</summary>
public sealed class PanelServices : IDisposable
{
    private readonly TaskbarHider _taskbar;
    public FullscreenWatcher Fullscreen { get; } = new();
    private SettingsWindow? _settingsWindow;

    public SettingsStore Settings { get; }
    public CrashLog Log { get; }
    public VirtualDesktopService Desktops { get; } = new();
    public NotificationCenter Notifications { get; } = new();
    public MediaService Media { get; } = new();
    public TrayService Tray { get; } = new();
    public ExtensionService Extensions { get; } = new();
    public DockService Dock { get; }
    public SearchService Search { get; }
    public AppSwitcher Switcher { get; }
    public WindowsKeys Keys { get; } = new();

    public event Action? QuitRequested;

    /// <summary>Raised with the bar or dock that was pressed, so that the others can close their popups.</summary>
    public event Action<Window>? BarPressed;

    // Listens before any bar does, so the resources are ready when the bars update.
    public PanelServices(SettingsStore settings, CrashLog log)
    {
        Settings = settings;
        Log = log;
        var apps = new AppDirectory();
        Dock = new DockService(settings, apps);
        Search = new SearchService(settings, Keys, OpenSettings, Dock.Activate);
        Switcher = new AppSwitcher(settings, Keys.Switcher, apps, Notifications, Dock.Activate);
        Keys.Pressed += number => Application.Current?.Dispatcher.BeginInvoke(() => ShowDesktop(number));
        _taskbar = new TaskbarHider(Path.Combine(settings.Folder, "taskbar-state"));
        ApplySettings();
        settings.Changed += ApplySettings;
        settings.Adjusted += ApplySettings;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        _ = DeviceStatus.ReadAsync(); // ready before the status flyout first opens
    }

    public void PressBar(Window bar) => BarPressed?.Invoke(bar);

    public void Quit() => QuitRequested?.Invoke();

    public void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(Settings, Search, Keys, Log);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        _settingsWindow.Activate();
    }

    public void OpenDockSettings()
    {
        OpenSettings();
        _settingsWindow!.ShowDockPage();
    }

    private void ApplySettings()
    {
        PanelResources.Apply(Settings.Current);
        Notifications.IsRunning = Settings.Current.ShowNotifications;
        Media.IsRunning = Settings.Current.ShowMedia;
        Tray.IsRunning = Settings.Current.ShowTrayIcons;
        Extensions.Run(Settings.Current.Extensions);
        if (Settings.Current.HasNoTaskbar) _taskbar.IsHidden = true; // before the dock appears
        else Application.Current.Dispatcher.BeginInvoke(ShowTaskbar); // after the dock has closed
        Dock.IsRunning = Settings.Current.HasDock;
        Dock.Genie.Speed = Settings.Current.DockGenieSpeed / 100;
        Dock.Genie.IsRunning = Settings.Current is { HasDock: true, DockGenie: true };
        Search.ApplySettings();
        Switcher.IsRunning = Settings.Current.HasSwitcher;
        Keys.Take(numbers: Settings.Current.SwitchDesktopsWithNumbers, space: Search.UsesWinSpace, start: !Settings.Current.WindowsKeyOpensStart,
            switcher: Settings.Current.HasSwitcher);
        Desktops.IsAnimated = Settings.Current.AnimateDesktops;
    }

    private void ShowDesktop(int number)
    {
        var desktops = Desktops.GetDesktops();
        if (number <= desktops.Count) _ = Desktops.SwitchToAsync(desktops[number - 1].Id);
    }

    private void ShowTaskbar()
    {
        if (!Settings.Current.HasNoTaskbar) _taskbar.IsHidden = false;
    }

    // Windows switched between light and dark.
    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && Settings.Current.Theme == Themes.MatchWindows)
            Application.Current.Dispatcher.BeginInvoke(Settings.ShowAdjustment);
    }

    private void OnSystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) ApplySettings();
    }

    public void Dispose()
    {
        SystemParameters.StaticPropertyChanged -= OnSystemChanged;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        Keys.Dispose();
        Switcher.Dispose();
        _taskbar.Dispose();
        _settingsWindow?.Close();
        Desktops.Dispose();
        Notifications.Dispose();
        Media.Dispose();
        Tray.Dispose();
        Extensions.Dispose();
        Dock.Dispose();
        Search.Dispose();
        Fullscreen.Dispose();
    }
}
