using System.Windows;
using System.Windows.Controls;
using WinPanel.Notifications;
using WinPanel.Services;

namespace WinPanel.Flyouts;

/// <summary>Lists what is in the Windows notification center.</summary>
public partial class NotificationFlyout : UserControl
{
    private readonly FlyoutHost _host;
    private readonly NotificationCenter _center;

    public NotificationFlyout(FlyoutHost host, NotificationCenter center)
    {
        _host = host;
        _center = center;
        InitializeComponent();
        Rows.ItemsSource = center.Items;
        ShowState();
        Loaded += (_, _) =>
        {
            center.Changed += OnChanged;
            center.MarkAllSeen();
            center.Refresh();
        };
        Unloaded += (_, _) => center.Changed -= OnChanged;
    }

    private void OnChanged()
    {
        ShowState();
        if (_center.NewCount > 0) _center.MarkAllSeen(); // it arrived while the list is open
    }

    private void ShowState()
    {
        bool isEmpty = _center.Items.Count == 0;
        ClearButton.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
        Notice.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        NoticeText.Text = _center.IsAllowed ? "No notifications"
            : "Windows keeps notifications from desktop apps. Turn on notification access and \"Let desktop apps access your notifications\".";
        AllowButton.Visibility = _center.IsAllowed ? Visibility.Collapsed : Visibility.Visible;
    }

    private static PanelNotification ItemOf(object sender) => (PanelNotification)((FrameworkElement)sender).DataContext;

    // Windows doesn't say what a notification would open, so this opens its app and keeps it in the list.
    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender).AppLink is { } link) Run(() => WindowsSettings.OpenApp(link));
    }

    private void OnDismiss(object sender, RoutedEventArgs e) => _center.Dismiss(ItemOf(sender));
    private void OnClear(object sender, RoutedEventArgs e) => _center.Dismiss([.. _center.Items]);
    private void OnAllow(object sender, RoutedEventArgs e) => Run(() => WindowsSettings.Open("privacy-notifications"));
    private void OnSettings(object sender, RoutedEventArgs e) => Run(() => WindowsSettings.Open("notifications"));

    private void Run(Action action)
    {
        _host.Close();
        action();
    }
}
