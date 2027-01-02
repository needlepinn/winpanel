using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using WinPanel.AppDock;
using WinPanel.Appearance;
using WinPanel.Docking;
using WinPanel.Services;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Switcher;

/// <summary>Live previews of the windows of an app, below its icon in the app switcher.</summary>
internal sealed class PreviewsWindow : SwitcherPanel
{
    private const double Gap = 10, RoomBeside = 12, TitleSize = 12;

    private readonly IReadOnlyList<IntPtr> _windows;
    private readonly PreviewLayout _layout;
    private readonly List<Border> _cells = [];
    private readonly List<string> _titles = [];
    private readonly List<WindowPreview> _previews = [];
    private readonly Int32Rect _place;

    public int Count => _layout.Cells.Count;

    public PreviewsWindow(SwitcherEntry entry, SwitcherWindow switcher, int index, PanelSettings settings, MonitorDetails monitor)
        : base("WinPanel window previews", settings, monitor)
    {
        _windows = entry.Windows;
        var above = switcher.Place;
        double gap = Gap * Scale, beside = RoomBeside * Scale, top = above.Y + above.Height + gap;
        double titleSize = TitleSize * Math.Clamp(settings.PopupSize, 50, 200) / 100, titleHeight = Math.Round(titleSize * 1.4) + 6;
        var room = new Size((Area.Right - Area.Left - 2 * beside) / Scale, Math.Max(Area.Bottom - beside - top, 1) / Scale);

        IntPtr host = new WindowInteropHelper(switcher).Handle;
        var sizes = _windows.Select(window => WindowPreview.SizeOf(host, window)).ToList();
        _layout = PreviewLayout.Fit([.. sizes.Select(size => size is { Width: > 0, Height: > 0 } ? new Size(size.Width / Scale, size.Height / Scale) : new Size(240, 180))], room, titleHeight);

        var content = new Canvas();
        for (int i = 0; i < Count; i++)
        {
            string title = AppWindows.Title(_windows[i]);
            _titles.Add(title.Length > 0 ? title : entry.Name);
            _cells.Add(CreateCell(_layout.Cells[i], _titles[i], titleSize, titleHeight));
            content.Children.Add(_cells[i]);
            if (sizes[i].Width <= 0 || sizes[i].Height <= 0) content.Children.Add(CreateIcon(entry.App.Icon, _layout.Pictures[i]));
        }
        ShowCard(_layout.Width, _layout.Height, content);

        int width = (int)Math.Round(_layout.Width * Scale), height = (int)Math.Round(_layout.Height * Scale);
        double left = above.X + switcher.Middle(index) * Scale - width / 2.0;
        left = Math.Clamp(left, Area.Left + beside, Math.Max(Area.Right - beside - width, Area.Left + beside));
        _place = new Int32Rect((int)Math.Round(left), (int)Math.Round(top), width, height);
    }

    public override Int32Rect Place => _place;

    protected override int Find(Point place)
    {
        for (int i = 0; i < Count; i++)
            if (_layout.Cells[i].Contains(place)) return i;
        return -1;
    }

    /// <summary>Marks a window, or none with -1.</summary>
    public void Choose(int index)
    {
        for (int i = 0; i < Count; i++)
        {
            // A darker square alone is hard to see around a dark window.
            _cells[i].Background = i == index ? (Brush)FindResource("SunkenBrush") : null;
            _cells[i].BorderBrush = i == index ? (Brush)FindResource("TextBrush") : null;
        }
        if (index >= 0) Announce(_titles[index]);
    }

    /// <summary>The window above or below another one, or -1.</summary>
    public int FindBeside(int index, int rows)
    {
        double middle = Middle(index);
        return Enumerable.Range(0, Count).Where(i => _layout.Rows[i] == _layout.Rows[index] + rows)
            .OrderBy(i => Math.Abs(Middle(i) - middle)).FirstOrDefault(-1);

        double Middle(int i) => _layout.Cells[i].X + _layout.Cells[i].Width / 2;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr host = new WindowInteropHelper(this).Handle;
        for (int i = 0; i < Count; i++)
        {
            if (WindowPreview.Create(host, _windows[i]) is not { } preview) continue;
            _previews.Add(preview);
            var place = _layout.Pictures[i];
            int left = Pixels(place.X + ShadowMargin), top = Pixels(place.Y + ShadowMargin);
            preview.Show(new RECT { Left = left, Top = top, Right = left + Pixels(place.Width), Bottom = top + Pixels(place.Height) });
        }

        int Pixels(double units) => (int)Math.Round(units * Scale);
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (var preview in _previews) preview.Dispose();
        base.OnClosed(e);
    }

    private static Border CreateCell(Rect place, string title, double titleSize, double titleHeight)
    {
        var text = new TextBlock
        {
            Text = title, FontSize = titleSize, TextTrimming = TextTrimming.CharacterEllipsis, Height = titleHeight - 6,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(PreviewLayout.Inset, 0, PreviewLayout.Inset, 6),
        };
        var cell = new Border { Width = place.Width, Height = place.Height, Child = text, BorderThickness = new Thickness(2) };
        cell.SetResourceReference(Border.CornerRadiusProperty, "RowCorner");
        Canvas.SetLeft(cell, place.X);
        Canvas.SetTop(cell, place.Y);
        return cell;
    }

    // Windows has no picture of some windows.
    private static Border CreateIcon(ImageSource? icon, Rect place)
    {
        double size = Math.Min(48, place.Height / 2);
        var box = new Border { Width = place.Width, Height = place.Height, Child = new Image { Source = icon, Width = size, Height = size } };
        box.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        Canvas.SetLeft(box, place.X);
        Canvas.SetTop(box, place.Y);
        return box;
    }
}
