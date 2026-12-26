using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinPanel.Tray;

namespace WinPanel.Flyouts;

/// <summary>Shows the icons that apps keep next to the taskbar clock. Clicks go to the apps.</summary>
public partial class TrayFlyout : UserControl
{
    private readonly TrayService _tray;

    public TrayFlyout(TrayService tray)
    {
        _tray = tray;
        InitializeComponent();
        Icons.ItemsSource = tray.Icons;
    }

    // The popup closes by itself when the app opens a window or menu. Until then, it may be the first of two clicks.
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

    private void Send(object sender, TrayClick click) => _tray.Click((TrayIcon)((FrameworkElement)sender).DataContext, click);
}
