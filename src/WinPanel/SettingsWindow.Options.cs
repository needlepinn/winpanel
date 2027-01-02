using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinPanel.Appearance;
using WinPanel.Search;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The sliders and switches on each page, and the preview of liquid glass.</summary>
public partial class SettingsWindow
{
    private const string DefaultFont = "Windows 11 default", ThemeAccent = "From the theme";
    private const string TintNote = "How much of the theme's color covers the background. Light themes use at least 70%.";

    private sealed record Amount(string Name, double From, double To, string Unit,
        Func<PanelSettings, double> Get, Action<PanelSettings, double> Set, string? About = null);

    private static readonly Amount[] BarAmounts =
    [
        new("Bar height", 24, 64, " px", s => s.BarHeight, (s, v) => s.BarHeight = v, "Limits how big the logo, icons and text can get."),
        new("Logo size", 10, 48, " px", s => s.LogoSize, (s, v) => s.LogoSize = v),
        new("Icon size", 10, 32, " px", s => s.IconSize, (s, v) => s.IconSize = v),
        new("Icon spacing", 2, 30, " px", s => s.IconSpacing, (s, v) => s.IconSpacing = v),
        new("Desktop dots", 4, 16, " px", s => s.DesktopDotSize, (s, v) => s.DesktopDotSize = v),
    ];

    private static readonly Amount[] DockAmounts =
    [
        new("Icon size", 28, 80, " px", s => s.DockIconSize, (s, v) => s.DockIconSize = v, "Gets smaller by itself when there are too many apps."),
        new("Magnification", 100, 200, "%", s => s.DockMagnification, (s, v) => s.DockMagnification = v, "Size of the icon under the pointer. 100% turns it off."),
        new("Container margin", 0, 40, " px", s => s.DockMargin, (s, v) => s.DockMargin = v, "Space between the dock and the edge of the screen."),
        new("Items margin", 0, 32, " px", s => s.DockItemMargin, (s, v) => s.DockItemMargin = v, "Space between the icons."),
        new("Container padding", 0, 24, " px", s => s.DockPadding, (s, v) => s.DockPadding = v, "Space around the icons, inside the dock."),
        new("Corners", 0, 48, " px", s => s.DockRoundness, (s, v) => s.DockRoundness = v),
    ];

    private static readonly Amount[] GenieAmounts =
    [
        new("Speed", 25, 200, "%", s => s.DockGenieSpeed, (s, v) => s.DockGenieSpeed = v, "200% is twice as fast as normal."),
    ];

    private static readonly Amount[] SwitcherAmounts =
    [
        new("Icon size", 48, 128, " px", s => s.SwitcherIconSize, (s, v) => s.SwitcherIconSize = v, "Gets smaller by itself when there are too many apps."),
    ];

    private static readonly Amount[] TextAmounts =
    [
        new("Bar text size", 9, 28, " px", s => s.FontSize, (s, v) => s.FontSize = v, "Popup text follows the popup size."),
    ];

    private static readonly Amount[] PopupAmounts =
    [
        new("Size", 80, 150, "%", s => s.PopupSize, (s, v) => s.PopupSize = v, "Text, icons and buttons together."),
        new("Popup corners", 0, 32, " px", s => s.PopupRoundness, (s, v) => s.PopupRoundness = v, "Acrylic and mica only have a few steps."),
        new("Button corners", 0, 100, "%", s => s.ButtonRoundness, (s, v) => s.ButtonRoundness = v),
    ];

    private const string ShadowNote = "Below the bar. 0% turns it off. It also goes away while a window is maximized.";
    private static readonly Amount ShadowSize =
        new("Shadow size", 4, 40, " px", s => s.BarShadowSize, (s, v) => s.BarShadowSize = v, "The same for every style.");

    private static readonly Amount[] OpaqueAmounts =
        [new("Shadow", 0, 100, "%", s => s.OpaqueShadow, (s, v) => s.OpaqueShadow = v, ShadowNote), ShadowSize];

    private static readonly Amount[] AcrylicAmounts =
    [
        new("Tint", 0, 100, "%", s => s.AcrylicTint, (s, v) => s.AcrylicTint = v, TintNote),
        new("Shadow", 0, 100, "%", s => s.AcrylicShadow, (s, v) => s.AcrylicShadow = v, ShadowNote), ShadowSize,
    ];

    private static readonly Amount[] MicaAmounts =
    [
        new("Tint", 0, 100, "%", s => s.MicaTint, (s, v) => s.MicaTint = v, TintNote),
        new("Shadow", 0, 100, "%", s => s.MicaShadow, (s, v) => s.MicaShadow = v, ShadowNote), ShadowSize,
    ];

    private static readonly Amount[] GlassAmounts =
    [
        new("Bar blur", 0, GlassSheet.MaxBlur, " px", s => s.Glass.BarBlur, (s, v) => s.Glass.BarBlur = v),
        new("Popup blur", 0, GlassSheet.MaxBlur, " px", s => s.Glass.PopupBlur, (s, v) => s.Glass.PopupBlur = v),
        new("Edge bending", 0, 60, " px", s => s.Glass.EdgeBend, (s, v) => s.Glass.EdgeBend = v),
        new("Edge width", 1, GlassSheet.MaxEdgeWidth, " px", s => s.Glass.EdgeWidth, (s, v) => s.Glass.EdgeWidth = v),
        new("Edge light", 0, 200, "%", s => s.Glass.EdgeLight, (s, v) => s.Glass.EdgeLight = v),
        new("Color", 0, 200, "%", s => s.Glass.Color, (s, v) => s.Glass.Color = v),
        new("Tint", 0, 100, "%", s => s.Glass.Darkness, (s, v) => s.Glass.Darkness = v, TintNote),
        new("Shadow", 0, 100, "%", s => s.Glass.Shadow, (s, v) => s.Glass.Shadow = v, ShadowNote), ShadowSize,
    ];

    private readonly DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly List<Action> _switches = [];
    private GlassSheet? _previewGlass;

    private void ShowOptions()
    {
        ShowThemes();
        AddSwitch(PanelOptions, "Show on all displays", s => s.ShowOnAllMonitors, (s, on) => s.ShowOnAllMonitors = on,
            "Turn off to keep the panel on your main display.");
        AddSwitch(PanelOptions, "Hide Windows taskbar", s => s.HasNoTaskbar, HideTaskbar,
            "Always hidden while the dock is on, so turning this off also turns off the dock. It comes back when you quit the panel. A Windows update could break this.");
        AddSwitch(PanelOptions, "Slide between desktops", s => s.AnimateDesktops, (s, on) => s.AnimateDesktops = on,
            "When you switch with Win + number or the desktop dots. Turn off to switch right away. Also off when animation effects are off in Windows.");
        AddSwitch(GeneralOptions, "Date", s => s.ShowDate, (s, on) => s.ShowDate = on);
        AddSwitch(GeneralOptions, "Seconds", s => s.ShowSeconds, (s, on) => s.ShowSeconds = on);
        AddSearchIconSwitch(GeneralOptions, "Search icon");
        AddSwitch(GeneralOptions, "Notifications", s => s.ShowNotifications, (s, on) => s.ShowNotifications = on);
        AddSwitch(GeneralOptions, "Tray icons", s => s.ShowTrayIcons, (s, on) => s.ShowTrayIcons = on,
            "From apps that keep running. The taskbar keeps showing them too.");
        AddSwitch(GeneralOptions, "Media controls", s => s.ShowMedia, (s, on) => s.ShowMedia = on,
            "Appear while an app has something to play.");
        AddSwitch(GeneralOptions, "Battery percentage", s => s.ShowBatteryPercent, (s, on) => s.ShowBatteryPercent = on,
            "The number inside the battery icon.");
        AddSwitch(MenuOptions, "Icons", s => s.ShowMenuIcons, (s, on) => s.ShowMenuIcons = on,
            "Before each item in the logo menu and the right-click menu.");
        AddSwitch(DockOptions, "Show the dock", s => s.HasDock, (s, on) => s.ShowDock = on,
            "It takes the place of the Windows taskbar, which hides first.");
        AddSwitch(DockOptions, "Hide automatically", s => s.DockAutoHide, (s, on) => s.DockAutoHide = on,
            "Move the pointer to the bottom of the screen to see it.");
        AddSwitch(DockOptions, "Show on all displays", s => s.DockOnAllMonitors, (s, on) => s.DockOnAllMonitors = on);
        AddSwitch(DockOptions, "Start button", s => s.DockShowStart, (s, on) => s.DockShowStart = on);
        AddSwitch(DockOptions, "Recycle Bin", s => s.DockShowBin, (s, on) => s.DockShowBin = on);
        AddSwitch(DockOptions, "App names", s => s.DockShowNames, (s, on) => s.DockShowNames = on, "Shows the name above the icon under the pointer.");
        AddSwitch(DockOptions, "Marks for open apps", s => s.DockShowMarks, (s, on) => s.DockShowMarks = on);
        AddSwitch(DockOptions, "Bouncing icons", s => s.DockBounces, (s, on) => s.DockBounces = on, "While an app opens, or when it wants your attention.");
        AddSwitch(DockOptions, "Genie effect", s => s.DockGenie, (s, on) => s.DockGenie = on,
            "Windows flow into their icon when you minimize them, and back out when you open them from the dock.");
        AddSwitch(MaterialOptions, "Real-time blur", s => s.RealTimeBlur, (s, on) => s.RealTimeBlur = on,
            "The bar, popups and dock follow what moves behind them.");
        ShowSearchOptions();
        ShowSwitcherOptions();
        ShowKeymaps();
        ShowAmounts(BarOptions, "Sizes", BarAmounts);
        ShowAmounts(GenieOptions, "Genie effect", GenieAmounts);
        _switches.Add(ShowGenieOptions);
        ShowGenieOptions();
        ShowAmounts(DockSizes, "Size and spacing", DockAmounts);
        ShowAmounts(TextOptions, "Size", TextAmounts);
        ShowAmounts(PopupOptions, "Size and corners", PopupAmounts);
        ShowStyleOptions();
    }

    // The speed means nothing while the effect is off.
    private void ShowGenieOptions() => GenieOptions.Visibility = _settings.Current.DockGenie ? Visibility.Visible : Visibility.Collapsed;

    private static void HideTaskbar(PanelSettings settings, bool hide)
    {
        settings.HideTaskbar = hide;
        if (!hide && settings.HasDock) settings.ShowDock = null; // so that it comes back together with this switch
    }

    private void ShowSearchOptions()
    {
        AddSwitch(SearchOptions, "Search", s => s.HasSearch, (s, on) => s.HasSearch = on);
        const string about = "Works in every app. Press it again to close search.";
        HeaderedContentControl? row = null;
        row = AddChoice(SearchOptions, "Keyboard shortcut", GlobalShortcut.Names.ToList(), s => s.SearchShortcut, (s, name) => s.SearchShortcut = name);
        _switches.Add(ShowShortcut); // someone chose another one
        ShowShortcut();
        AddSearchIconSwitch(SearchOptions, "Search icon on the bar");

        AddSwitch(ResultOptions, "Files and folders", s => s.SearchFiles, (s, on) => s.SearchFiles = on,
            "By name, in the places that Windows Search indexes.");
        AddSwitch(ResultOptions, "Open windows", s => s.SearchWindows, (s, on) => s.SearchWindows = on);
        AddSwitch(ResultOptions, "Windows settings", s => s.SearchSettings, (s, on) => s.SearchSettings = on);
        AddSwitch(ResultOptions, "Actions", s => s.SearchActions, (s, on) => s.SearchActions = on, "Such as Lock Screen, Sleep and Restart.");
        AddSwitch(ResultOptions, "Calculator and units", s => s.SearchAnswers, (s, on) => s.SearchAnswers = on, "Try 15% of 80, or 10 km to miles.");
        AddSwitch(ResultOptions, "Web", s => s.SearchWeb, (s, on) => s.SearchWeb = on, "Opens your browser when you choose it. Nothing is sent while you type.");
        AddChoice(ResultOptions, "Search engine", SearchService.Engines.Keys.ToList(), s => s.SearchEngine, (s, name) => s.SearchEngine = name);

        var clear = new Button { Content = "Clear", IsEnabled = !_search.History.IsEmpty };
        clear.Click += (_, _) => Try(() =>
        {
            _search.History.Clear();
            clear.IsEnabled = false;
        });
        ResultOptions.Children.Add(CreateRow("What you open most", "Comes first. Search counts apps, settings and actions, and never keeps what you type.", clear));

        void ShowShortcut() => row!.Tag = _search.IsShortcutTaken
            ? "Another app already uses this shortcut. Choose a different one."
            : _settings.Current.SearchShortcut == GlobalShortcut.WinSpace
                ? about + " Windows normally switches the keyboard language with it. Alt + Shift can do that instead." : about;
    }

    private void ShowSwitcherOptions()
    {
        const string app = "App", window = "Window";
        AddSwitch(SwitcherOptions, "Replace Alt + Tab", s => s.HasSwitcher, (s, on) => s.HasSwitcher = on,
            "Turn off to get Windows' own switcher back. It also comes back while an app that runs as administrator is in front.");
        AddChoice(SwitcherOptions, "One icon for each", [app, window], s => s.SwitcherShowsWindows ? window : app,
            (s, choice) => s.SwitcherShowsWindows = choice == window, "Choose Window to switch between windows of the same app.");
        AddSwitch(SwitcherOptions, "Window previews", s => s.SwitcherShowsPreviews, (s, on) => s.SwitcherShowsPreviews = on,
            "Stay on an app for a moment to see its windows, and choose one of them.");
        AddSwitch(SwitcherOptions, "Badges", s => s.SwitcherShowsBadges, (s, on) => s.SwitcherShowsBadges = on,
            "How many new notifications an app has. They need Notifications, on the General page.");
        ShowAmounts(SwitcherSizes, "Size", SwitcherAmounts);
    }

    // On two pages, because people look for it with the other icons of the bar, and also with search.
    private void AddSearchIconSwitch(Panel panel, string name) =>
        AddSwitch(panel, name, s => s.ShowSearchButton, (s, on) => s.ShowSearchButton = on,
            "The keyboard shortcut works without it too.");

    private void ShowThemes()
    {
        ThemeOptions.Children.Clear();
        AddChoice(ThemeOptions, "Theme", [Themes.MatchWindows, .. Themes.All.Select(theme => theme.Name)],
            s => s.Theme, (s, name) => s.Theme = name, "Match Windows follows its light and dark mode.");
        AddChoice(ThemeOptions, "Accent color", [ThemeAccent, .. Themes.Accents.Keys],
            s => s.Accent ?? ThemeAccent, (s, name) => s.Accent = name == ThemeAccent ? null : name, "Marks what is on.");

        var open = new Button { Content = "Open Folder" };
        open.Click += (_, _) => Try(() =>
        {
            Themes.PrepareFolder();
            WindowsSettings.OpenApp(Themes.Folder);
        });
        ThemeOptions.Children.Add(CreateRow("Your own themes", "Each file has a few colors. Reopen this window to see new ones.", open));
    }

    private void ShowStyleOptions()
    {
        var style = _settings.Current.Style;
        ShowAmounts(StyleOptions, "Adjust", style switch
        {
            PanelStyle.Acrylic => AcrylicAmounts,
            PanelStyle.Mica => MicaAmounts,
            PanelStyle.LiquidGlass => GlassAmounts,
            _ => OpaqueAmounts,
        });
        GlassPreview.Visibility = style == PanelStyle.LiquidGlass ? Visibility.Visible : Visibility.Collapsed;
        ShowPreview();
    }

    private HeaderedContentControl CreateRow(string name, string? about, UIElement control)
    {
        AutomationProperties.SetName(control, name);
        return new HeaderedContentControl { Style = (Style)FindResource("Row"), Header = name, Tag = about, Content = control };
    }

    private void AddSwitch(Panel panel, string name, Func<PanelSettings, bool> get, Action<PanelSettings, bool> set,
        string? about = null)
    {
        var box = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = get(_settings.Current) };
        box.Checked += (_, _) => Change(true);
        box.Unchecked += (_, _) => Change(false);
        _switches.Add(() => box.IsChecked = get(_settings.Current));
        panel.Children.Add(CreateRow(name, about, box));

        void Change(bool on)
        {
            if (on == get(_settings.Current)) return;
            set(_settings.Current, on);
            Try(_settings.Save);
        }
    }

    // Some also change elsewhere, such as in the menu of the dock.
    private void ShowSwitches()
    {
        foreach (var show in _switches) show();
    }

    private HeaderedContentControl AddChoice(Panel panel, string name, IReadOnlyList<string> choices, Func<PanelSettings, string> get,
        Action<PanelSettings, string> set, string? about = null)
    {
        var box = new ComboBox { Width = 180, ItemsSource = choices, SelectedItem = get(_settings.Current) };
        box.PreviewMouseWheel += OnSelectBoxWheel;
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is not string choice || choice == get(_settings.Current)) return;
            set(_settings.Current, choice);
            Try(_settings.Save);
        };
        var row = CreateRow(name, about, box);
        panel.Children.Add(row);
        return row;
    }

    /// <summary>Fills a panel with a titled card of sliders, and a button that resets them.</summary>
    private void ShowAmounts(Panel panel, string title, Amount[] amounts)
    {
        panel.Children.Clear();
        if (amounts.Length == 0) return;

        var defaults = new PanelSettings();
        var sliders = new List<(Slider Slider, double Default)>();
        var reset = new Button { Content = "Reset", Padding = new Thickness(12, 4, 12, 4) };
        var rows = new StackPanel { Style = (Style)FindResource("Rows") };
        foreach (var amount in amounts)
        {
            var (row, slider) = CreateSlider(amount);
            slider.ValueChanged += (_, _) => ShowReset();
            sliders.Add((slider, amount.Get(defaults)));
            rows.Children.Add(row);
        }
        reset.Click += (_, _) =>
        {
            foreach (var (slider, value) in sliders) slider.Value = value;
        };
        ShowReset();

        var header = new DockPanel { Height = 32, Margin = new Thickness(0, 20, 0, 6) };
        DockPanel.SetDock(reset, Dock.Right);
        header.Children.Add(reset);
        header.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("GroupTitle") });
        panel.Children.Add(header);
        panel.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = rows });

        // Only there when there is something to reset. Hidden keeps its place.
        void ShowReset() => reset.Visibility =
            sliders.Any(s => s.Slider.Value != s.Default) ? Visibility.Visible : Visibility.Hidden;
    }

    private (HeaderedContentControl Row, Slider Slider) CreateSlider(Amount amount)
    {
        double value = amount.Get(_settings.Current);
        var number = new TextBlock
        {
            Text = $"{value:0}{amount.Unit}",
            Width = 52,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var slider = new Slider
        {
            Width = 210,
            Minimum = amount.From,
            Maximum = amount.To,
            Value = value,
            SmallChange = 1,
            LargeChange = 5,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            IsMoveToPointEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.ValueChanged += (_, e) =>
        {
            amount.Set(_settings.Current, e.NewValue);
            number.Text = $"{e.NewValue:0}{amount.Unit}";
            ShowPreview();
            _settings.ShowAdjustment();
            _saveSoon.Stop();
            _saveSoon.Start();
        };

        var control = new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, number } };
        var row = CreateRow(amount.Name, amount.About, control);
        AutomationProperties.SetName(slider, amount.Name);
        return (row, slider);
    }

    /// <summary>Scrolls the page. A closed select box would change its choice instead.</summary>
    private void OnSelectBoxWheel(object sender, MouseWheelEventArgs e)
    {
        var box = (ComboBox)sender;
        if (box.IsDropDownOpen) return;
        e.Handled = true;
        ((UIElement)box.Parent).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
    private void ShowFonts()
    {
        string? chosen = _settings.Current.FontFamily;
        FontChoice.Items.Add(DefaultFont);
        foreach (string name in PanelFonts.Installed()) FontChoice.Items.Add(name);
        FontChoice.SelectedItem = chosen ?? DefaultFont;
        FontSample.FontFamily = PanelFonts.Get(chosen);
    }

    private void OnFontChosen(object sender, SelectionChangedEventArgs e)
    {
        if (FontChoice.SelectedItem is not string choice) return;
        string? name = choice == DefaultFont ? null : choice;
        if (name == _settings.Current.FontFamily) return;
        _settings.Current.FontFamily = name;
        FontSample.FontFamily = PanelFonts.Get(name);
        Try(_settings.Save);
    }
    private void ShowPreview()
    {
        var current = _settings.Current;
        if (current.Style != PanelStyle.LiquidGlass) return;
        if (_previewGlass is null)
        {
            const double width = 520, height = 160, left = 90, top = 24;
            var sample = new BitmapImage(new Uri("pack://application:,,,/WinPanel;component/Appearance/PreviewBackground.jpg"));
            _previewGlass = new GlassSheet(current.PopupRoundness);
            _previewGlass.Show(sample, new Rect(-left, -top, width, height));
            GlassPreview.Background = new ImageBrush(sample) { Stretch = Stretch.Fill };
            var label = new TextBlock
            {
                Text = "Popup preview",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            GlassPreview.Child = new Grid
            {
                Width = width - 2 * left,
                Height = height - 2 * top,
                Margin = new Thickness(left, top, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Children = { _previewGlass, label },
            };
        }
        _previewGlass.Radius = current.PopupRoundness;
        _previewGlass.Adjust(current.Glass, current.Glass.PopupBlur);
    }

    private void SaveNow()
    {
        _saveSoon.Stop();
        Try(_settings.Save);
    }
}
