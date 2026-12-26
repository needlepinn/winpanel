using System.Windows;
using WinPanel.Services;

namespace WinPanel;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private PanelServices? _services;
    private PanelBars? _bars;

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
        _bars = new PanelBars(_services);
    }

    // Also runs when Windows signs out.
    protected override void OnExit(ExitEventArgs e)
    {
        _bars?.Dispose();
        _services?.Dispose();
        base.OnExit(e);
    }
}
