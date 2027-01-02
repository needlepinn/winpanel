using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinPanel.AppDock;

namespace WinPanel.Switcher;

/// <summary>What an icon in the app switcher stands for.</summary>
/// <param name="Windows">The one used last comes first. That one comes to the front, unless someone chooses another.</param>
/// <param name="Badge">How many new notifications the app has.</param>
internal sealed record SwitcherEntry(DockApp App, string Name, IReadOnlyList<IntPtr> Windows, int Badge);

/// <summary>An icon in the app switcher, with a darker square behind it when it is the chosen one.</summary>
internal sealed class SwitcherItem : Grid
{
    private readonly Border _square = new() { Visibility = Visibility.Hidden };
    private readonly Image _image = new();

    public SwitcherEntry Entry { get; }

    public SwitcherItem(SwitcherEntry entry, SwitcherLayout layout)
    {
        Entry = entry;
        Width = Height = layout.Tile;
        Background = Brushes.Transparent; // so that the pointer finds all of it
        _square.SetResourceReference(Border.BackgroundProperty, "SunkenBrush");
        _square.SetResourceReference(Border.CornerRadiusProperty, "RowCorner");
        _image.Width = _image.Height = layout.Icon;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        Children.Add(_square);
        Children.Add(_image);
        if (entry.Badge > 0) Children.Add(CreateBadge(entry.Badge, layout));
        ShowIcon();
    }

    public bool IsChosen { set => _square.Visibility = value ? Visibility.Visible : Visibility.Hidden; }

    public void ShowIcon() => _image.Source = Entry.App.Icon;

    private static Border CreateBadge(int count, SwitcherLayout layout)
    {
        double size = Math.Max(Math.Round(layout.Icon * 0.36), 16);
        var badge = new Border
        {
            MinWidth = size, Height = size, CornerRadius = new CornerRadius(size / 2), Padding = new Thickness(size * 0.22, 0, size * 0.22, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, layout.Tile * 0.04, layout.Tile * 0.04, 0),
            Child = new TextBlock
            {
                Text = count > 99 ? "99+" : count.ToString(), FontSize = size * 0.54, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        badge.SetResourceReference(Border.BackgroundProperty, "BadgeBrush");
        return badge;
    }
}
