using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinPanel.Appearance;
using WinPanel.Services;

namespace WinPanel.Overview;

/// <summary>Shows the open windows, the apps and the virtual desktops, with one search for all of them.</summary>
public partial class OverviewWindow : Window
{
    /// <param name="Source">The app or window. The app's icon can still arrive.</param>
    private sealed record Item(string Name, string? Detail, object Source, Action Open)
    {
        public ImageSource? Icon => (Source as OpenWindow)?.Icon;
    }

    private const double Caption = 44, Inset = 10, WidestTile = 560;

    private readonly PanelServices _services;
    private readonly Int32Rect _area;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private List<OpenWindow> _windows = [];
    private LiveThumbnails? _thumbnails;
    private WindowMaterial? _material;
    private bool _isClosing;
    private bool _showsApps;

    /// <param name="area">Where to show it, in pixels.</param>
    public OverviewWindow(PanelServices services, Int32Rect area)
    {
        _services = services;
        _area = area;
        InitializeComponent();
        _windows = OpenWindow.List();
        ShowDesktops();
        ShowPage();

        services.Apps.Changed += OnAppsChanged;
        _ = services.Apps.RefreshAsync(); // something may have been installed since the last time
        WindowList.SizeChanged += (_, _) => FitTiles();
        _watch.Tick += (_, _) => DropClosedWindows();
        _watch.Start();
        Deactivated += (_, _) => Dismiss();
        ContentRendered += (_, _) =>
        {
            _material?.KeepMaterialAlive();
            PlaceThumbnails();
        };
        PreviewKeyDown += OnKey;
        Loaded += (_, _) =>
        {
            FillArea(); // again, in case the monitor has another scale
            Search.Focus();
        };
    }

    public void Dismiss()
    {
        if (_isClosing) return;
        _isClosing = true;
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var style = _services.Settings.Current.Style.OrOpaque();
        // Windows can only draw its live pictures on a window with a material or a solid color.
        if (style == PanelStyle.LiquidGlass) style = PanelStyle.Acrylic;
        _material = new WindowMaterial(this);
        _material.Set(style, radius: 0);
        Root.Background = style == PanelStyle.Opaque
            ? (Brush)FindResource("BarBrush") : new SolidColorBrush(PanelStyles.Tint(60));
        _thumbnails = new LiveThumbnails(new WindowInteropHelper(this).Handle);
        FillArea();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _isClosing = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _watch.Stop();
        _services.Apps.Changed -= OnAppsChanged;
        _thumbnails?.Dispose();
        base.OnClosed(e);
    }

    private void FillArea()
    {
        const uint noZOrder = 0x4, noActivate = 0x10;
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, _area.X, _area.Y, _area.Width, _area.Height, noZOrder | noActivate);
    }

    private ListBox ActiveList => AppList.IsVisible ? AppList : WindowList;

    private void OnAppsChanged()
    {
        if (_showsApps || Search.Text.Length > 0) ShowPage();
    }

    private void OnPageClick(object sender, RoutedEventArgs e)
    {
        _showsApps = sender == AppsTab;
        Search.Clear();
        ShowPage();
        Search.Focus(); // typing always searches
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowPage();
    }

    private void ShowPage()
    {
        string typed = Search.Text.Trim();
        bool isSearch = typed.Length > 0, showsWindows = !isSearch && !_showsApps;
        WindowsTab.IsChecked = showsWindows; // a search covers both, so then neither is on
        AppsTab.IsChecked = !isSearch && _showsApps;
        WindowList.Visibility = showsWindows ? Visibility.Visible : Visibility.Hidden; // hidden keeps its size
        AppList.Visibility = showsWindows ? Visibility.Collapsed : Visibility.Visible;
        if (showsWindows)
        {
            WindowList.ItemsSource = _windows.Select(w => FromWindow(w, w.IsMinimized ? "Minimized" : null)).ToList();
            Message.Text = _windows.Count == 0 ? "No Open Windows on This Desktop" : "";
            FitTiles();
            return;
        }

        _thumbnails?.HideAll();
        var apps = SearchMatch.Filter(_services.Apps.Apps, app => app.Name, typed).Select(FromApp);
        AppList.ItemsSource = isSearch
            ? SearchMatch.Filter(_windows, w => w.Title, typed).Take(6).Select(w => FromWindow(w, "Open window"))
                .Concat(apps.Take(24)).ToList()
            : apps.ToList();
        // The first result is what Enter opens.
        if (isSearch) AppList.SelectedIndex = 0;
        if (AppList.Items.Count > 0) AppList.ScrollIntoView(AppList.Items[0]);
        Message.Text = AppList.Items.Count > 0 ? "" : isSearch ? $"No Results for “{typed}”" : "Finding Your Apps…";
    }

    private static Item FromWindow(OpenWindow window, string? detail) => new(window.Title, detail, window, window.Activate);

    private static Item FromApp(InstalledApp app) =>
        new(app.Name, null, app, () => WindowsSettings.OpenApp($@"shell:AppsFolder\{app.Id}"));

    private void Open(Item item)
    {
        try { item.Open(); }
        catch (Exception e) when (e is Win32Exception or COMException or System.IO.IOException)
        {
            AppList.ItemsSource = null;
            Message.Text = $"“{item.Name}” couldn't be opened. {e.Message}";
            return;
        }
        Dismiss();
    }

    // On release, as buttons do, and not for the close button inside.
    private void OnItemClick(object sender, MouseButtonEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ButtonBase or ScrollBar) return;
            if (node is not ListBoxItem { DataContext: Item item }) continue;
            Open(item);
            return;
        }
    }

    private void OnCloseWindow(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is Item { Source: OpenWindow window }) window.Close();
    }

    private void DropClosedWindows()
    {
        var gone = _windows.Where(w => !w.Exists).ToList();
        if (gone.Count == 0) return;
        foreach (var window in gone) _thumbnails?.Remove(window.Handle);
        _windows = _windows.Except(gone).ToList();
        if (WindowList.IsVisible) ShowPage();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var list = ActiveList;
        switch (e.Key)
        {
            case Key.Escape when Search.Text.Length > 0:
                Search.Clear();
                break;
            case Key.Escape:
                Dismiss();
                break;
            case Key.Enter when list.SelectedItem is Item item && Keyboard.FocusedElement is not ButtonBase:
                Open(item);
                break;
            case Key.Down when !IsOnButton():
                Select(list.SelectedIndex < 0 ? 0 : list.SelectedIndex + CountInRow(list));
                break;
            case Key.Up when !IsOnButton():
                Select(list.SelectedIndex - CountInRow(list));
                break;
            // With text in the field, these move the caret until it reaches the end.
            case Key.Right when !IsOnButton() && Search.CaretIndex == Search.Text.Length:
                Select(list.SelectedIndex + 1);
                break;
            case Key.Left when !IsOnButton() && list.SelectedIndex > 0:
                Select(list.SelectedIndex - 1);
                break;
            default:
                return;
        }
        e.Handled = true;

        static bool IsOnButton() => Keyboard.FocusedElement is ButtonBase;

        void Select(int index)
        {
            if (index < 0 || list.Items.Count == 0) return;
            list.SelectedIndex = Math.Min(index, list.Items.Count - 1);
            list.ScrollIntoView(list.SelectedItem);
        }
    }

    private static int CountInRow(ListBox list)
    {
        double? top = null;
        for (int i = 0; i < list.Items.Count; i++)
        {
            if (list.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem item) return Math.Max(i, 1);
            double y = item.TranslatePoint(default, list).Y;
            if (y > (top ??= y) + 1) return i;
        }
        return Math.Max(list.Items.Count, 1);
    }

    /// <summary>Picks the number of columns that makes the tiles largest.</summary>
    private void FitTiles()
    {
        double width = WindowList.ActualWidth, height = WindowList.ActualHeight;
        if (_windows.Count == 0 || width < 1 || height < 1) return;
        double best = 0;
        for (int columns = 1; columns <= _windows.Count; columns++)
        {
            int rows = (_windows.Count + columns - 1) / columns;
            double fits = Math.Min(width / columns, (height / rows - Caption) * 1.6);
            best = Math.Max(best, Math.Min(fits, WidestTile));
        }
        best = Math.Max(Math.Floor(best), 80);
        Resources["TileWidth"] = best;
        Resources["TileHeight"] = Math.Floor(best / 1.6 + Caption);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, PlaceThumbnails);
    }

    private void PlaceThumbnails()
    {
        if (_thumbnails is null || _isClosing || !WindowList.IsVisible) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        foreach (Item item in WindowList.Items)
        {
            if (item.Source is not OpenWindow { IsMinimized: false } window) continue;
            if (WindowList.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem tile || tile.ActualWidth == 0) continue;
            var corner = tile.TranslatePoint(new Point(Inset, Inset), this);
            var area = new Rect(corner, new Size(Math.Max(tile.ActualWidth - 2 * Inset, 1), Math.Max(tile.ActualHeight - Inset - Caption, 1)));
            area.Scale(scale, scale);
            _thumbnails.Place(window.Handle, area);
        }
    }

    private void ShowDesktops()
    {
        foreach (var desktop in _services.Desktops.GetDesktops())
        {
            var button = new RadioButton
            {
                Style = (Style)FindResource("PillToggle"),
                Content = desktop.Name,
                IsChecked = desktop.IsCurrent,
                MinWidth = 110,
                Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(4, 0, 4, 0),
                GroupName = "Desktop",
            };
            button.Click += async (_, _) =>
            {
                Dismiss();
                await _services.Desktops.SwitchToAsync(desktop.Id);
            };
            Desktops.Children.Add(button);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
