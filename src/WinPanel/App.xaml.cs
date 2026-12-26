using System.Windows;
using WinPanel.Docking;
using WinPanel.Services;

namespace WinPanel;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private PanelServices? _services;
    private PanelWindow? _bar;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(true, @"Local\WinPanel.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _services = new PanelServices(new SettingsStore());
        _services.QuitRequested += Shutdown;
        _bar = new PanelWindow(_services, Monitors.List().First(m => m.IsMain).Name);
        _bar.Show();
    }

    // Also runs when Windows signs out. Closing the bar gives its strip of the screen back.
    protected override void OnExit(ExitEventArgs e)
    {
        _bar?.Close();
        _services?.Dispose();
        base.OnExit(e);
    }
}
