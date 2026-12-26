using System.Windows;
using Microsoft.Win32;
using WinPanel.Crashes;
using WinPanel.Services;

namespace WinPanel;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private CrashLog? _log;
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
        var settings = new SettingsStore();
        var lastRun = StartLog(settings);
        var report = lastRun is not null && settings.Current.AskAfterCrash ? new CrashReport(lastRun) : null;
        // The same could happen again right away, so ask before starting the panel.
        if (report is { WasAtStart: true }) new CrashWindow(report, settings).ShowDialog();

        _services = new PanelServices(settings, _log!);
        _services.QuitRequested += Shutdown;
        _bars = new PanelBars(_services);
        if (report is { WasAtStart: false }) new CrashWindow(report, settings).Show();
    }

    private PanelRun? StartLog(SettingsStore settings)
    {
        var log = _log = new CrashLog(settings.Folder);
        var lastRun = log.Begin(settings.Current.DescribeFeatures());
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception error) log.RecordCrash(error);
        };
        TaskScheduler.UnobservedTaskException += (_, e) => log.RecordBackgroundError(e.Exception);
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode != PowerModes.StatusChange) log.Write(e.Mode == PowerModes.Suspend ? "The PC goes to sleep." : "The PC woke up.");
        };
        SystemEvents.DisplaySettingsChanged += (_, _) => log.Write("The displays changed.");
        return lastRun;
    }

    // Windows may not wait for OnExit to finish.
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        _log?.End("Closed, because Windows is signing out.");
    }

    // Also runs when Windows signs out.
    protected override void OnExit(ExitEventArgs e)
    {
        _bars?.Dispose();
        _services?.Dispose();
        _log?.End("Closed.");
        base.OnExit(e);
    }
}
