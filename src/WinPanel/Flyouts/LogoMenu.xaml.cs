using System.Windows;
using System.Windows.Controls;
using WinPanel.Appearance;
using WinPanel.Services;

namespace WinPanel.Flyouts;

/// <summary>The Apple-style menu under the logo.</summary>
public partial class LogoMenu : UserControl
{
    private readonly FlyoutHost _host;
    private readonly Action _openSettings;
    private Action? _confirmed;

    public LogoMenu(FlyoutHost host, Action openSettings)
    {
        _host = host;
        _openSettings = openSettings;
        InitializeComponent();
    }

    private void Run(Action action)
    {
        _host.Close();
        action();
    }

    private void OnAbout(object sender, RoutedEventArgs e) => Run(WindowsSettings.OpenAbout);
    private void OnTaskManager(object sender, RoutedEventArgs e) => Run(WindowsSettings.OpenTaskManager);
    private void OnWindowsSettings(object sender, RoutedEventArgs e) => Run(() => WindowsSettings.Open(""));
    private void OnPanelSettings(object sender, RoutedEventArgs e) => Run(_openSettings);
    private void OnLock(object sender, RoutedEventArgs e) => Run(PowerService.Lock);
    private void OnSleep(object sender, RoutedEventArgs e) => Run(PowerService.Sleep);
    private void OnRestart(object sender, RoutedEventArgs e) => Ask("Restart this PC?", "Restart", PowerService.Restart);
    private void OnShutDown(object sender, RoutedEventArgs e) => Ask("Shut down this PC?", "Shut Down", PowerService.ShutDown);

    private void Ask(string title, string verb, Action action)
    {
        _confirmed = action;
        ConfirmTitle.Text = title;
        ConfirmButton.Content = verb;
        Actions.Visibility = Visibility.Collapsed;
        Confirm.Visibility = Visibility.Visible;
        Motion.Appear(Confirm, fromX: 24);
        CancelButton.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        _confirmed = null;
        Confirm.Visibility = Visibility.Collapsed;
        Actions.Visibility = Visibility.Visible;
        Motion.Appear(Actions, fromX: -24);
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (_confirmed is { } action) Run(action);
    }
}
