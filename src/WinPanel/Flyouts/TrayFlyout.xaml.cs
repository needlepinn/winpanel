using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinPanel.Tray;

namespace WinPanel.Flyouts;

/// <summary>Shows the icons that apps keep next to the taskbar clock. Clicks go to the apps.</summary>
public partial class TrayFlyout : UserControl, IStaysOpen
{
    private readonly TrayService _tray;
    private readonly HashSet<uint> _menuProcesses = [];
    private long _menuAskedAt;

    public TrayFlyout(TrayService tray)
    {
        _tray = tray;
        InitializeComponent();
        Icons.ItemsSource = tray.Icons;
    }

    // The popup closes by itself when the app opens a window. Until then, it may be the first of two clicks.
    private void OnClick(object sender, RoutedEventArgs e) => Send(sender, TrayClick.Left);

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) Send(sender, TrayClick.Double);
    }

    // Also raised by the menu key.
    private void OnContextMenu(object sender, ContextMenuEventArgs e)
    {
        Send(sender, TrayClick.Right);
        e.Handled = true;
    }

    private void Send(object sender, TrayClick click)
    {
        var icon = (TrayIcon)((FrameworkElement)sender).DataContext;
        _menuProcesses.Clear();
        if (click != TrayClick.Right)
        {
            _tray.Click(icon, click);
            return;
        }
        _menuProcesses.Add(icon.Process);
        _menuAskedAt = Environment.TickCount64;
        _tray.Click(icon, click, Area());
    }

    private Int32Rect? Area()
    {
        if (Window.GetWindow(this)?.Content is not FrameworkElement card) return null;
        Point from = card.PointToScreen(default), to = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
        return new Int32Rect((int)from.X, (int)from.Y, (int)(to.X - from.X), (int)(to.Y - from.Y));
    }

    /// <summary>Stays while the menu of an icon has the focus.</summary>
    public bool StaysOpenFor(IntPtr window)
    {
        if (_menuProcesses.Count == 0) return false;
        // Explorer has tray icons too, but these are the desktop and the taskbar.
        if (WindowPlacer.ClassName(window) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        if (IsWindowVisible(window) && WindowPlacer.IsOrdinary(window)) return false; // the menu opened a window

        GetWindowThreadProcessId(window, out uint process);
        // Some apps leave their menu to another process. What takes the focus right after the click is that menu.
        if (Environment.TickCount64 - _menuAskedAt < 700) _menuProcesses.Add(process);
        return _menuProcesses.Contains(process);
    }

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
