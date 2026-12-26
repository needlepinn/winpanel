using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WinPanel.Appearance;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The window behind "Panel Settings". The sliders and switches are in SettingsWindow.Options.cs.</summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsStore _settings;
    private bool _showingStartup;

    public SettingsWindow(SettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();
        ShowStartup();
        ShowLogo();
        ShowStyle();
        ShowOptions();
        ShowFonts();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _saveSoon.Tick += (_, _) => SaveNow();
        Closed += (_, _) => { if (_saveSoon.IsEnabled) SaveNow(); };
    }

    private void ShowLogo()
    {
        Preview.Source = LogoImage.Load(_settings.Current.LogoPath);
        ResetButton.IsEnabled = _settings.Current.LogoPath is not null;
    }

    private void OnChooseLogo(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a logo",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.ico",
        };
        if (dialog.ShowDialog(this) != true) return;
        if (LogoImage.TryLoad(dialog.FileName) is null)
        {
            ShowError("That file couldn't be read as an image. Try a PNG or JPG.");
            return;
        }
        SetLogo(dialog.FileName);
    }

    private void OnResetLogo(object sender, RoutedEventArgs e) => SetLogo(null);

    private void SetLogo(string? path)
    {
        _settings.Current.LogoPath = path;
        Try(_settings.Save);
        ShowLogo();
    }

    private void ShowStyle()
    {
        var chosen = _settings.Current.Style;
        foreach (RadioButton option in Styles.Children) option.IsChecked = (PanelStyle)option.Tag == chosen;
        TransparencyHint.Visibility = PanelStyle.Mica.OrOpaque() == PanelStyle.Opaque
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnStyleChecked(object sender, RoutedEventArgs e)
    {
        var style = (PanelStyle)((RadioButton)e.OriginalSource).Tag;
        if (style == _settings.Current.Style) return;
        _settings.Current.Style = style;
        Try(_settings.Save);
        ShowStyleOptions();
    }

    private void ShowStartup()
    {
        _showingStartup = true;
        Startup.IsChecked = StartupService.IsEnabled;
        _showingStartup = false;
    }

    // Checked and Unchecked also fire for screen readers, which Click does not.
    private void OnStartupChanged(object sender, RoutedEventArgs e)
    {
        if (_showingStartup) return;
        Try(() => StartupService.IsEnabled = Startup.IsChecked == true);
        ShowStartup();
    }

    private void Try(Action save)
    {
        Error.Visibility = Visibility.Collapsed;
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ShowError($"The setting couldn't be saved: {e.Message}");
        }
    }

    private void ShowError(string message)
    {
        Error.Text = message;
        Error.Visibility = Visibility.Visible;
    }
}
