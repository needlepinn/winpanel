using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using WinPanel.Services;

namespace WinPanel.Crashes;

/// <summary>Asks whether to report that the panel didn't close normally last time.</summary>
public partial class CrashWindow : Window
{
    private readonly CrashReport _report;
    private readonly SettingsStore _settings;

    public CrashWindow(CrashReport report, SettingsStore settings)
    {
        _report = report;
        _settings = settings;
        InitializeComponent();
        Report.Text = report.Text;
        if (!report.HasCrash)
            Question.Text = "If you ended it yourself, such as in Task Manager, you can ignore this. " + Question.Text;
        Closed += (_, _) => SaveChoice();
    }

    private void OnReport(object sender, RoutedEventArgs e)
    {
        try
        {
            WindowsSettings.OpenLink(_report.Link);
            Close();
        }
        catch (Win32Exception) { ShowError("Your browser couldn't be opened. You can copy the report instead."); }
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_report.Text);
            CopyButton.Content = "Copied";
        }
        catch (COMException) { ShowError("Another app is using the clipboard. Try again."); }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void SaveChoice()
    {
        if (StopAsking.IsChecked != true) return;
        _settings.Current.AskAfterCrash = false;
        try { _settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it asks again
    }

    private void ShowError(string message)
    {
        Error.Text = message;
        Error.Visibility = Visibility.Visible;
    }
}
