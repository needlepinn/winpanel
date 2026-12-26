using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using WinPanel.Appearance;

namespace WinPanel.AppDock;

public enum DockItemKind { Start, App, Divider, Bin }

/// <summary>An icon in a dock, or the line before the Recycle Bin. DockWindow decides where it goes.</summary>
internal sealed class DockItem : Button
{
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _move = new();
    private readonly Image _image = new();
    private readonly SolidColorBrush _markColor = new(Colors.Transparent);
    private bool? _isShownActive;

    public DockItemKind Kind { get; }
    public DockApp? App { get; }

    /// <summary>Shows that the app is running. It is wide and in the accent color for the active one.</summary>
    public Grid Mark { get; } = new() { Height = 4, Width = ActiveMark, IsHitTestVisible = false };
    private readonly Border _bar = new() { CornerRadius = new CornerRadius(2), Width = RunningMark, HorizontalAlignment = HorizontalAlignment.Center };
    private const double RunningMark = 4, ActiveMark = 14;

    /// <summary>From 0 to 1 as it joins the dock, and back as it leaves.</summary>
    public double Presence { get; set; }
    public bool IsLeaving { get; set; }

    /// <summary>How far it still is from its place.</summary>
    public double Offset { get; set; }

    /// <summary>When it started to bounce, or null.</summary>
    public TimeSpan? BounceStart { get; set; }
    public int Bounces { get; set; }

    // Where it is now.
    public double Center { get; set; }
    public double Scale { get; set; } = 1;

    public DockItem(DockItemKind kind, DockApp? app = null)
    {
        (Kind, App) = (kind, app);
        Focusable = false;
        Template = CreateTemplate();
        RenderTransformOrigin = new Point(0.5, 1);
        RenderTransform = new TransformGroup { Children = { _scale, _move } };
        _bar.Background = _markColor;
        Mark.Children.Add(_bar); // stays in the middle while it grows
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        Content = kind switch
        {
            DockItemKind.Start => CreateStartIcon(),
            DockItemKind.Divider => CreateLine(),
            _ => _image,
        };
        IsHitTestVisible = kind != DockItemKind.Divider;
        Update(null, false, false);
    }

    // The line means nothing to screen readers.
    protected override AutomationPeer? OnCreateAutomationPeer() => Kind == DockItemKind.Divider ? null : base.OnCreateAutomationPeer();

    public string Label => Kind switch
    {
        DockItemKind.Start => "Start",
        DockItemKind.Bin => "Recycle Bin",
        _ => App?.Name ?? "",
    };

    /// <param name="binIcon">Only for the Recycle Bin.</param>
    public void Update(ImageSource? binIcon, bool binHasItems, bool showsMark)
    {
        if (Kind == DockItemKind.Divider) return;
        _image.Source = Kind == DockItemKind.Bin ? binIcon : App?.Icon;
        string state = App is null ? Kind == DockItemKind.Bin ? binHasItems ? ", has items" : ", empty" : ""
            : App.IsActive ? ", active" : App.Windows.Count > 0 ? ", running" : "";
        if (AutomationProperties.GetName(this) != Label + state) AutomationProperties.SetName(this, Label + state);

        bool isActive = App is { IsActive: true }, isRunning = App is { Windows.Count: > 0 };
        bool isMarked = isRunning && showsMark;
        Mark.Visibility = isMarked || Mark.Opacity > 0 ? Visibility.Visible : Visibility.Collapsed;
        Motion.To(Mark, OpacityProperty, isMarked ? 1 : 0, 180);
        var color = ((SolidColorBrush)Application.Current.FindResource(isActive ? "AccentBrush" : "TextBrush")).Color;
        if (_isShownActive != isActive || _markColor.Color != color) Motion.To(_markColor, color, 180);
        if (_isShownActive != isActive) Motion.To(_bar, WidthProperty, isActive ? ActiveMark : RunningMark, 180);
        _isShownActive = isActive;
    }

    /// <param name="size">Width and height before it grows.</param>
    /// <param name="bottom">Where it stands in the dock's window.</param>
    /// <param name="lift">How far it is off the ground.</param>
    public void Place(double size, double bottom, double markTop, double lift)
    {
        if (Width != size) Width = Height = size;
        double scale = Scale * Presence;
        (_scale.ScaleX, _scale.ScaleY) = (scale, Kind == DockItemKind.Divider ? 1 : scale);
        (_move.X, _move.Y) = (Center - size / 2, bottom - size - lift);
        Opacity = Presence;
        Canvas.SetLeft(Mark, Center - ActiveMark / 2);
        Canvas.SetTop(Mark, markTop);
    }

    private static Border CreateStartIcon()
    {
        var logo = new Path { Data = (Geometry)Application.Current.FindResource("BuiltInLogo"), Stretch = Stretch.Uniform };
        logo.SetResourceReference(Shape.FillProperty, "TextBrush");
        var tile = new Border { CornerRadius = new CornerRadius(20), Child = logo, Padding = new Thickness(24) };
        tile.SetResourceReference(Border.BackgroundProperty, "HoverBrush");
        // Drawn large and scaled down, so that its corners grow with the dock.
        return new Border
        {
            Padding = new Thickness(0),
            Child = new Viewbox { Child = new Border { Width = 96, Height = 96, Padding = new Thickness(3), Child = tile } },
        };
    }

    private static Rectangle CreateLine()
    {
        var line = new Rectangle { Width = 1, Margin = new Thickness(0, 6, 0, 6) };
        line.SetResourceReference(Shape.FillProperty, "MutedTextBrush");
        line.Opacity = 0.5;
        return line;
    }

    // The nearly invisible background makes the corners of an icon clickable. It dims while it is pressed.
    private static ControlTemplate CreateTemplate()
    {
        var root = new FrameworkElementFactory(typeof(Grid));
        root.SetValue(Panel.BackgroundProperty, new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));
        root.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter), "Icon"));
        var pressed = new Trigger { Property = IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(OpacityProperty, 0.6, "Icon"));
        return new ControlTemplate(typeof(DockItem)) { VisualTree = root, Triggers = { pressed } };
    }
}
