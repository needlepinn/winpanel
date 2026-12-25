using System.Windows;
using WinPanel.Services;

namespace WinPanel;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(true, @"Local\WinPanel.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }
        MainWindow = new PanelWindow(new SettingsStore());
        MainWindow.Closed += (_, _) => Shutdown();
        MainWindow.Show();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (!e.Cancel) MainWindow?.Close();
    }
}
