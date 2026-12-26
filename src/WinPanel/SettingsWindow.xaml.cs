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
    private static int _lastPage; // opens again where it was left

    public SettingsWindow(SettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();
        ShowStartup();
        ShowLogo();
        ShowStyle();
        ShowOptions();
        ShowFonts();
        Tabs.SelectedIndex = _lastPage;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _saveSoon.Tick += (_, _) => SaveNow();
        Closed += (_, _) => 
        {
            _lastPage = Tabs.SelectedIndex;
            if (_saveSoon.IsEnabled) SaveNow();
        };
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

    private sealed record StyleOption(PanelStyle Style, string Name, string About);

    private static readonly StyleOption[] StyleOptionList =
    [
        new(PanelStyle.Opaque, "Opaque", "A solid dark color."),
        new(PanelStyle.Acrylic, "Acrylic", "Frosted, and shows what is behind it. Windows fixes how strong the blur is."),
        new(PanelStyle.Mica, "Mica", "Solid, with a tint from your wallpaper."),
        new(PanelStyle.LiquidGlass, "Liquid glass", "Blurred, with edges that bend light. You can adjust all of it."),
    ];

    private void ShowStyle()
    {
        StyleChoice.ItemsSource = StyleOptionList;
        StyleChoice.SelectedItem = StyleOptionList.First(option => option.Style == _settings.Current.Style);
        TransparencyHint.Visibility = PanelStyle.Mica.OrOpaque() == PanelStyle.Opaque
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnStyleChosen(object sender, SelectionChangedEventArgs e)
    {
        if (StyleChoice.SelectedItem is not StyleOption option) return;
        StyleRow.Tag = option.About;
        if (option.Style == _settings.Current.Style) return;
        _settings.Current.Style = option.Style;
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
        ErrorBar.Visibility = Visibility.Collapsed;
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ShowError($"The setting couldn't be saved: {e.Message}");
        }
    }

    private void ShowError(string message)
    {
        Error.Text = message;
        ErrorBar.Visibility = Visibility.Visible;
    }
}
