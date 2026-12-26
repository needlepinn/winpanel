using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using WinPanel.Appearance;
using WinPanel.Crashes;
using WinPanel.Search;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The window behind "Panel Settings". The sliders and switches are in SettingsWindow.Options.cs.</summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsStore _settings;
    private readonly SearchService _search;
    private readonly WindowsKeys _keys;
    private readonly CrashLog _log;
    private bool _showingStartup;
    private ThemeMode? _shownMode;
    private static int _lastPage; // opens again where it was left

    public SettingsWindow(SettingsStore settings, SearchService search, WindowsKeys keys, CrashLog log)
    {
        _settings = settings;
        _search = search;
        _keys = keys;
        _log = log;
        InitializeComponent();
        Themes.Reload(); // files may have changed
        ShowStartup();
        ShowLogo();
        ShowStyle();
        ShowOptions();
        ShowFonts();
        ShowExtensions();
        ShowAbout();
        Activated += (_, _) => ShowExtensions(); // back from the folder, perhaps with new ones
        Tabs.SelectedIndex = _lastPage;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _saveSoon.Tick += (_, _) => SaveNow();
        SourceInitialized += (_, _) => FollowTheme(); // WPF ignores a change of mode before this
        _settings.Changed += FollowTheme;
        _settings.Adjusted += FollowTheme;
        _settings.Changed += ShowSwitches;
        Closed += (_, _) =>
        {
            _settings.Changed -= FollowTheme;
            _settings.Adjusted -= FollowTheme;
            _settings.Changed -= ShowSwitches;
            _lastPage = Tabs.SelectedIndex;
            if (_saveSoon.IsEnabled) SaveNow();
        };
    }

    public void ShowDockPage() => Tabs.SelectedItem = DockPage;

    // Light or dark like the panel. The rest of the look is Windows' own, so that it always works to repair a theme.
    private void FollowTheme()
    {
        ShowPreview();
        var mode = PanelStyles.IsLight ? ThemeMode.Light : ThemeMode.Dark;
        if (_shownMode == mode) return;
        _shownMode = mode;
        ThemeMode = mode;
        bool isLight = mode == ThemeMode.Light;
        Resources["SettingsText"] = new SolidColorBrush(isLight ? Contrast.NearBlack : Colors.White);
        Resources["CardFill"] = new SolidColorBrush(isLight ? Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));
        Resources["CardLine"] = new SolidColorBrush(isLight ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        ShowLogo();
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
        new(PanelStyle.Opaque, "Opaque", "A solid color."),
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
