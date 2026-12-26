using System.ComponentModel;
using System.Windows;
using WinPanel.Appearance;
using WinPanel.Media;
using WinPanel.Notifications;
using WinPanel.Services;

namespace WinPanel;

/// <summary>What the bars on all monitors share.</summary>
public sealed class PanelServices : IDisposable
{
    private SettingsWindow? _settingsWindow;

    public SettingsStore Settings { get; }
    public VirtualDesktopService Desktops { get; } = new();
    public NotificationCenter Notifications { get; } = new();
    public MediaService Media { get; } = new();

    public event Action? QuitRequested;

    /// <summary>Raised with the bar that was pressed, so that the others can close their popups.</summary>
    public event Action<PanelWindow>? BarPressed;

    // Listens before any bar does, so the resources are ready when the bars update.
    public PanelServices(SettingsStore settings)
    {
        Settings = settings;
        ApplySettings();
        settings.Changed += ApplySettings;
        settings.Adjusted += ApplySettings;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        _ = DeviceStatus.ReadAsync(); // ready before the status flyout first opens
    }

    public void PressBar(PanelWindow bar) => BarPressed?.Invoke(bar);

    public void Quit() => QuitRequested?.Invoke();

    public void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(Settings);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        _settingsWindow.Activate();
    }

    private void ApplySettings()
    {
        PanelResources.Apply(Settings.Current);
        Notifications.IsRunning = Settings.Current.ShowNotifications;
        Media.IsRunning = Settings.Current.ShowMedia;
    }

    private void OnSystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) ApplySettings();
    }

    public void Dispose()
    {
        SystemParameters.StaticPropertyChanged -= OnSystemChanged;
        _settingsWindow?.Close();
        Desktops.Dispose();
        Notifications.Dispose();
        Media.Dispose();
    }
}
