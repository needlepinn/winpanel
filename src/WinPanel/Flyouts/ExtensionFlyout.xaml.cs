using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using WinPanel.Extensions;
using WinPanel.Services;

namespace WinPanel.Flyouts;

/// <summary>Shows the rows of an extension.</summary>
public partial class ExtensionFlyout : UserControl
{
    private readonly FlyoutHost _host;
    private readonly RunningExtension _extension;
    private IReadOnlyList<ExtensionItem>? _shown;

    public ExtensionFlyout(FlyoutHost host, RunningExtension extension)
    {
        _host = host;
        _extension = extension;
        InitializeComponent();
        DataContext = extension;
        Show();
        Loaded += (_, _) => _extension.PropertyChanged += OnChanged;
        Unloaded += (_, _) => _extension.PropertyChanged -= OnChanged;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => Show();

    private void Show()
    {
        Notice.Text = _extension.Error ?? (_extension.Items.Count == 0 ? "Nothing more to show." : "");
        Notice.Visibility = Notice.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_shown is not null && _shown.SequenceEqual(_extension.Items)) return; // keeps the keyboard focus
        _shown = _extension.Items;
        Rows.Children.Clear();
        foreach (var item in _shown) Rows.Children.Add(CreateRow(item));
    }

    private FrameworkElement CreateRow(ExtensionItem item)
    {
        if (!item.CanClick)
        {
            return new TextBlock { Text = item.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 7, 12, 7) };
        }
        var button = new Button
        {
            Style = (Style)FindResource(string.IsNullOrEmpty(item.Icon) ? "MenuButton" : "IconMenuButton"),
            Tag = item.Icon,
            Content = item.Text,
            ToolTip = item.Open,
        };
        button.Click += async (_, _) =>
        {
            _host.Close();
            if (item.Run is { Length: > 0 }) await _extension.RunAsync(item.Run);
            else if (item.Open is not null) WindowsSettings.OpenApp(item.Open);
        };
        return button;
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        RefreshButton.IsEnabled = false;
        await _extension.RunAsync();
        RefreshButton.IsEnabled = true;
    }
}
