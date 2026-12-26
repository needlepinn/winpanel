using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinPanel.Services;

namespace WinPanel.Flyouts;

/// <summary>Lists the ways to use a second screen, like Windows + P.</summary>
public partial class DisplayPage : UserControl
{
    /// <param name="Used">Drawing of the screens that show the desktop.</param>
    /// <param name="Unused">Outline of the others.</param>
    private sealed record Choice(DisplayMode Mode, Geometry Used, Geometry Unused, bool IsCurrent, bool CanUse)
    {
        public string Name => DisplayService.NameOf(Mode);
        public string State => IsCurrent ? "Current" : "";
        public Visibility CheckVisibility => IsCurrent ? Visibility.Visible : Visibility.Collapsed;
    }

    private static readonly Geometry
        Left = Screen(1, 3.5), Right = Screen(15, 3.5), Front = Screen(11, 6), Back = Screen(5, 1), Both = Join(Left, Right);

    private readonly Action _closeFlyout;

    public event Action? BackRequested;

    public DisplayPage(Action closeFlyout)
    {
        _closeFlyout = closeFlyout;
        InitializeComponent();
        Show(DeviceStatus.Last.Display, _ => true);
        Loaded += (_, _) =>
        {
            BackButton.Focus();
            Refresh();
        };
    }

    private async void Refresh()
    {
        var (current, usable) = await Task.Run(() =>
            (DisplayService.Read(), Enum.GetValues<DisplayMode>().Where(DisplayService.CanUse).ToHashSet()));
        Show(current, usable.Contains);
        if (usable.Count < 4) ShowNote("Connect a second screen to use the other modes.");
    }

    private void Show(DisplayMode? current, Func<DisplayMode, bool> canUse) => Rows.ItemsSource = new[]
    {
        (DisplayMode.PcScreenOnly, Left, Right),
        (DisplayMode.Duplicate, Front, Back),
        (DisplayMode.Extend, Both, Geometry.Empty),
        (DisplayMode.SecondScreenOnly, Right, Left),
    }.Select(c => new Choice(c.Item1, c.Item2, c.Item3, c.Item1 == current, c.Item1 == current || canUse(c.Item1))).ToList();

    private void ShowNote(string text)
    {
        Note.Text = text;
        Note.Visibility = Visibility.Visible;
    }

    private async void OnChoose(object sender, RoutedEventArgs e)
    {
        var choice = (Choice)((FrameworkElement)sender).DataContext;
        if (choice.IsCurrent) return;
        Rows.IsEnabled = false;
        bool changed = await Task.Run(() => DisplayService.Set(choice.Mode));
        Rows.IsEnabled = true;
        // The bar can move to another screen, and the flyout would stay behind.
        if (changed) _closeFlyout();
        else ShowNote("Windows couldn't switch to this mode.");
    }

    private void OnBack(object sender, RoutedEventArgs e) => BackRequested?.Invoke();

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        _closeFlyout();
        WindowsSettings.Open("display");
    }

    private static Geometry Screen(double x, double y)
    {
        var screen = new RectangleGeometry(new Rect(x, y, 12, 9), 1.5, 1.5);
        screen.Freeze();
        return screen;
    }

    private static Geometry Join(params Geometry[] parts)
    {
        var group = new GeometryGroup { Children = [.. parts] };
        group.Freeze();
        return group;
    }
}
