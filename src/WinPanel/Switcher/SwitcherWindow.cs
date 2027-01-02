using System.Windows;
using System.Windows.Controls;
using WinPanel.Docking;
using WinPanel.Services;

namespace WinPanel.Switcher;

/// <summary>The row of icons in the middle of a display.</summary>
internal sealed class SwitcherWindow : SwitcherPanel
{
    private const double RoomBeside = 40, NameSize = 13;

    private readonly SwitcherLayout _layout;
    private readonly List<SwitcherItem> _items;
    private readonly TextBlock _name = new() { TextTrimming = TextTrimming.CharacterEllipsis };

    public SwitcherWindow(IReadOnlyList<SwitcherEntry> entries, PanelSettings settings, MonitorDetails monitor)
        : base("WinPanel app switcher", settings, monitor)
    {
        _name.FontSize = NameSize * Math.Clamp(settings.PopupSize, 50, 200) / 100;
        double room = (Area.Right - Area.Left) / Scale - 2 * RoomBeside;
        _layout = SwitcherLayout.Fit(entries.Count, Math.Clamp(settings.SwitcherIconSize, 32, 160), room, _name.FontSize * 1.4);
        _items = [.. entries.Select(entry => new SwitcherItem(entry, _layout))];

        var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(_layout.Side, _layout.Edge, _layout.Side, 0), VerticalAlignment = VerticalAlignment.Top };
        foreach (var item in _items) icons.Children.Add(item);
        var names = new Canvas { Height = _layout.Edge, VerticalAlignment = VerticalAlignment.Bottom, Children = { _name } };
        ShowCard(_layout.Width, _layout.Height, new Grid { Children = { icons, names } });
    }

    public override Int32Rect Place
    {
        get
        {
            int width = (int)Math.Round(_layout.Width * Scale), height = (int)Math.Round(_layout.Height * Scale);
            return new Int32Rect((Area.Left + Area.Right - width) / 2, (Area.Top + Area.Bottom - height) / 2, width, height);
        }
    }

    protected override int Find(Point place)
    {
        double x = place.X - _layout.Side, y = place.Y - _layout.Edge;
        int index = (int)Math.Floor(x / _layout.Tile);
        return y >= 0 && y < _layout.Tile && index >= 0 && index < _items.Count ? index : -1;
    }

    /// <summary>The middle of an icon, in WPF units from the left of the card.</summary>
    public double Middle(int index) => _layout.Side + (index + 0.5) * _layout.Tile;

    public void Choose(int index)
    {
        for (int i = 0; i < _items.Count; i++) _items[i].IsChosen = i == index;
        var entry = _items[index].Entry;
        const double space = 12;
        _name.Text = entry.Name;
        _name.MaxWidth = _layout.Width - 2 * space;
        _name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _name.DesiredSize;
        Canvas.SetLeft(_name, Math.Clamp(Middle(index) - size.Width / 2, space, Math.Max(_layout.Width - space - size.Width, space)));
        Canvas.SetTop(_name, (_layout.Edge - size.Height) / 2);

        string badge = entry.Badge switch { 0 => "", 1 => ", 1 new notification", _ => $", {entry.Badge} new notifications" };
        Announce(entry.Name + badge);
    }

    public void ShowIcons()
    {
        foreach (var item in _items) item.ShowIcon();
    }
}
