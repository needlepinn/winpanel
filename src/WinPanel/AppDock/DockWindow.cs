using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using WinPanel.Appearance;
using WinPanel.Docking;
using WinPanel.Flyouts;
using WinPanel.Services;

namespace WinPanel.AppDock;

/// <summary>
/// A dock at the bottom of a monitor. Its window is as wide as the monitor and reaches higher than the dock, so that
/// icons can grow. The empty parts are see-through, also for clicks.
/// </summary>
public sealed class DockWindow : Window
{
    private const double SpaceAbove = 4, LineWidth = 9, LabelRoom = 48;
    private const double DragStart = 6, BounceSeconds = 0.62;

    private readonly PanelServices _services;
    private readonly SettingsStore _settings;
    private readonly DockService _service;
    private readonly string _monitor;
    private readonly FlyoutHost _flyouts;
    private readonly Canvas _stage = new();
    private readonly TranslateTransform _slide = new();
    private readonly Border _platter = new();
    private readonly Border _label;
    private readonly TextBlock _labelText = new();
    private readonly DispatcherTimer _hideSoon = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _edgeWatch = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly DispatcherTimer _glassTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<DockItem> _items = [];
    private readonly DockItem _start = new(DockItemKind.Start), _line = new(DockItemKind.Divider), _bin = new(DockItemKind.Bin);

    private EdgeBar? _appBar;
    private GlassSheet? _glass;
    private Rect _glassPicture;
    private readonly LiveGlass _live;
    private double _zoom;
    private int _slides, _waited;
    private double _pointer;
    private bool _isPointerOver, _isRevealed = true, _isAway, _isSliding, _isMoving, _hasAppeared;
    private DockItem? _hovered, _pressed, _dragged;
    private Point _pressedAt, _dragAt;
    private TimeSpan _lastFrame, _toldGenie;

    /// <param name="monitor">Name of the monitor to dock to.</param>
    public DockWindow(PanelServices services, string monitor)
    {
        (_services, _settings, _service, _monitor) = (services, services.Settings, services.Dock, monitor);
        Title = "WinPanel dock";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = Height = 100; // docking sets the real size
        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(FontFamilyProperty, "TextFont");
        AutomationProperties.SetName(this, "Dock");
        _flyouts = new FlyoutHost(this, _settings.Current);

        _labelText.FontSize = 13;
        _label = new Border
        {
            Child = _labelText,
            IsHitTestVisible = false,
            Opacity = 0,
        };
        _label.SetResourceReference(StyleProperty, "TipBox");
        _stage.RenderTransform = _slide;
        _stage.Children.Add(_platter);
        _stage.Children.Add(_label);
        Panel.SetZIndex(_label, 2);
        Content = _stage;

        _stage.PreviewMouseMove += OnPointerMove; // a pressed button keeps the other event to itself
        _stage.MouseLeave += (_, _) => OnPointerLeave();
        _edgeWatch.Tick += (_, _) => WatchEdge();
        _hideSoon.Tick += (_, _) => HideNow();
        _glassTimer.Tick += (_, _) => RefreshGlass();
        _live = new LiveGlass(this, _monitor);
        _live.Failed += RefreshGlass;
        _live.Ready += picture =>
        {
            _glassPicture = FindGlassArea().Place;
            _glass?.Show(picture, _glassPicture);
            Move();
        };
        PreviewMouseLeftButtonDown += OnPress;
        PreviewMouseLeftButtonUp += OnRelease;
        // The button also loses it, to the drag that starts.
        LostMouseCapture += (_, _) => { if (_dragged is not null && Mouse.Captured != _stage) EndDrag(false); };
        MouseRightButtonUp += OnRightClick;
        MouseDown += OnMiddleClick;
        SizeChanged += (_, _) =>
        {
            Move();
            UpdateLive();
            RefreshGlassSoon();
        };

        _service.Changed += UpdateItems;
        _service.AttentionWanted += OnAttention;
        _settings.Changed += OnSettingsChanged;
        _settings.Adjusted += OnSettingsAdjusted;
        _services.Desktops.Changed += OnDesktopsChanged;
        _services.BarPressed += OnBarPressed;
        _flyouts.Closed += HideLater;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        UpdateItems();
    }

    // The sizes, in WPF units.
    private double Gap => Math.Clamp(_settings.Current.DockItemMargin, 0, 40);
    private double EdgeGap => Math.Clamp(_settings.Current.DockMargin, 0, 60);
    private double Inset => Math.Clamp(_settings.Current.DockPadding, 0, 40);

    // The marks need some room below the icons, even without padding.
    private double PaddingBottom => _settings.Current.DockShowMarks ? Math.Max(Inset, 4) + 5 : Inset;

    private double Size
    {
        get
        {
            double wanted = Math.Clamp(_settings.Current.DockIconSize, 24, 96);
            int count = Math.Max(_items.Count(item => item.Kind != DockItemKind.Divider), 1);
            double room = (ActualWidth > 200 ? ActualWidth : 1000) - 2 * (EdgeGap + Inset) - LineWidth;
            // Too many apps make it smaller, so that it fits while icons grow.
            return Math.Max(16, Math.Min(wanted, room / (count + DockLayout.Reach * Growth) - Gap));
        }
    }

    private double StripHeight => Math.Clamp(_settings.Current.DockIconSize, 24, 96) + Inset + PaddingBottom + EdgeGap + SpaceAbove;
    private double Growth => Motion.IsOn ? Math.Clamp(_settings.Current.DockMagnification, 100, 200) / 100 - 1 : 0;
    private double Overflow => Math.Clamp(_settings.Current.DockIconSize, 24, 96) * Math.Max(Growth, 0.5) + LabelRoom;
    private bool AutoHide => _settings.Current.DockAutoHide;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _appBar = new EdgeBar(this, _monitor, _services.Fullscreen, StripHeight, atBottom: true, Overflow, reservesSpace: !AutoHide);
        _appBar.FullscreenChanged += _ =>
        {
            _flyouts.Close();
            RefreshGlassSoon();
            UpdateLive();
        };
        UpdateStyle();
        if (AutoHide)
        {
            (_isRevealed, _isAway, _slide.Y) = (false, true, SlideWay);
            UpdateLive();
            _edgeWatch.Start();
        }
        Move();
    }

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= OnFrame;
        _hideSoon.Stop();
        _edgeWatch.Stop();
        _glassTimer.Stop();
        _live.Follow(null);
        _service.Changed -= UpdateItems;
        _service.AttentionWanted -= OnAttention;
        _service.Genie.SetDock(_monitor, null);
        _settings.Changed -= OnSettingsChanged;
        _settings.Adjusted -= OnSettingsAdjusted;
        _services.Desktops.Changed -= OnDesktopsChanged;
        _services.BarPressed -= OnBarPressed;
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemChanged;
        _flyouts.Close();
        _appBar?.Dispose();
        base.OnClosed(e);
    }

    private void OnBarPressed(Window bar)
    {
        if (bar != this) _flyouts.Close();
    }

    private void OnDesktopsChanged() => Dispatcher.BeginInvoke(RefreshGlassSoon); // each can have its own wallpaper

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop) Dispatcher.BeginInvoke(RefreshGlassSoon);
    }

    private void OnSystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) UpdateStyle();
    }

    private void OnSettingsChanged()
    {
        double height = StripHeight;
        _appBar?.Resize(height, Overflow, !AutoHide);
        OnSettingsAdjusted();
        UpdateItems();
        if (AutoHide) HideLater();
        else Reveal();
    }

    private void OnSettingsAdjusted()
    {
        UpdateStyle();
        foreach (var item in _items) item.Update(_service.BinIcon, _service.BinHasItems, _settings.Current.DockShowMarks);
        Move();
    }

    // ---- What is in it

    private void UpdateItems()
    {
        if (_service.Apps.Count == 0 && !_hasAppeared) return; // still reading the list of apps
        var wanted = new List<DockItem>();
        if (_settings.Current.DockShowStart) wanted.Add(_start);
        foreach (var app in _service.Apps)
            wanted.Add(_items.Find(item => item.App == app) ?? new DockItem(DockItemKind.App, app));
        if (_settings.Current.DockShowBin) wanted.AddRange([_line, _bin]);

        var before = Places();
        // One that leaves shrinks where it was.
        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            if (wanted.Contains(item)) continue;
            item.IsLeaving = true;
            item.IsHitTestVisible = false;
            int after = i == 0 ? -1 : wanted.IndexOf(_items[i - 1]);
            wanted.Insert(after + 1, item);
        }
        foreach (var item in wanted)
        {
            if (!item.IsLeaving || IsWanted(item))
            {
                item.IsLeaving = false;
                item.IsHitTestVisible = item.Kind != DockItemKind.Divider;
            }
            if (!_stage.Children.Contains(item))
            {
                item.Click += OnClick;
                _stage.Children.Add(item);
                _stage.Children.Add(item.Mark);
                if (!_hasAppeared || !Motion.IsOn) item.Presence = 1;
            }
            item.Update(_service.BinIcon, _service.BinHasItems, _settings.Current.DockShowMarks);
            // The app has opened, so it can stop after this bounce.
            if (item is { BounceStart: not null, Bounces: > 1, App.Windows.Count: > 0 }) item.Bounces = 1;
        }
        _items.Clear();
        _items.AddRange(wanted);
        _hasAppeared = true;

        var now = Places();
        foreach (var (item, place) in now)
            if (item != _dragged && before.TryGetValue(item, out double old) && Motion.IsOn) item.Offset += old - place;
        Move();

        bool IsWanted(DockItem item) => item.Kind switch
        {
            DockItemKind.Start => _settings.Current.DockShowStart,
            DockItemKind.App => _service.Apps.Contains(item.App!),
            _ => _settings.Current.DockShowBin,
        };
    }

    private double WidthOf(DockItem item) => (item.Kind == DockItemKind.Divider ? LineWidth + Gap : Size + Gap) * item.Presence;

    /// <summary>Where the items are while none of them grows.</summary>
    private Dictionary<DockItem, double> Places()
    {
        var places = new Dictionary<DockItem, double>();
        var centers = DockLayout.Arrange(_items.Select(WidthOf).ToList(), [], ActualWidth / 2, Size + Gap, null, 0).Centers;
        for (int i = 0; i < centers.Length; i++) places[_items[i]] = centers[i];
        return places;
    }

    // ---- Movement

    /// <summary>Draws the dock, and keeps drawing until everything is in its place.</summary>
    private void Move()
    {
        if (_isMoving) return;
        _isMoving = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return; // WPF can raise it twice for a frame
        double seconds = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : Math.Min((now - _lastFrame).TotalSeconds, 0.05);
        _lastFrame = now;

        bool isMoving = false;
        bool zooms = !_isSliding && _isPointerOver && _dragged is null && !_flyouts.IsOpen;
        _zoom = Step(_zoom, zooms ? 1 : 0, 0.055);
        foreach (var item in _items)
        {
            item.Presence = Step(item.Presence, item.IsLeaving ? 0 : 1, 0.07);
            item.Offset = Step(item.Offset, 0, 0.07);
        }
        foreach (var gone in _items.Where(item => item is { IsLeaving: true, Presence: 0 }).ToList())
        {
            _items.Remove(gone);
            _stage.Children.Remove(gone);
            _stage.Children.Remove(gone.Mark);
            gone.Click -= OnClick;
        }

        double size = Size, height = ActualHeight;
        double platterBottom = height - EdgeGap, bottom = platterBottom - PaddingBottom;
        var (centers, scales, left, right) = DockLayout.Arrange(_items.Select(WidthOf).ToList(),
            _items.Select(item => item.Kind != DockItemKind.Divider).ToList(), ActualWidth / 2, size + Gap, _pointer, Growth * _zoom);
        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            (item.Center, item.Scale) = (centers[i] + item.Offset, scales[i]);
            double lift = Bounce(item, now, size);
            if (item == _dragged)
            {
                item.Center = _dragAt.X;
                lift = Math.Max(bottom - size / 2 - _dragAt.Y, 0);
            }
            item.Place(size, bottom, bottom + 4, lift);
            isMoving |= item.BounceStart is not null;
        }

        double side = Inset - Gap / 2; // half of the margin of the first and last item is in there already
        PlacePlatter(new Rect(left - side, bottom - size - Inset, Math.Max(right - left + 2 * side, 0), size + Inset + PaddingBottom));
        PlaceLabel(bottom - size);
        _stage.Visibility = _isAway || _items.Count == 0 ? Visibility.Hidden : Visibility.Visible;

        bool goesOn = isMoving || _dragged is not null;
        if (!goesOn || now - _toldGenie > TimeSpan.FromMilliseconds(150)) // an icon can bounce for a while
        {
            _toldGenie = now;
            TellGenie();
        }
        if (goesOn) return;
        CompositionTarget.Rendering -= OnFrame;
        _isMoving = false;

        double Step(double value, double target, double time)
        {
            double next = Motion.IsOn ? target + (value - target) * Math.Exp(-seconds / time) : target;
            if (Math.Abs(next - target) < 0.004) return target;
            isMoving = true;
            return next;
        }
    }

    /// <summary>Tells where the icons are, for the windows that go there.</summary>
    private void TellGenie()
    {
        if (_appBar is null || ActualHeight < StripHeight || Monitors.Find(_monitor) is not { } monitor) return;
        var icons = new Dictionary<IntPtr, Rect>();
        double size = Size, bottom = ActualHeight - EdgeGap - PaddingBottom;
        foreach (var item in _items.Where(item => item is { App: not null, IsLeaving: false }))
        {
            double half = size * item.Scale / 2;
            var place = new Rect(PointToScreen(new Point(item.Center - half, bottom - 2 * half)), PointToScreen(new Point(item.Center + half, bottom)));
            foreach (IntPtr window in item.App!.Windows) icons[window] = place;
        }
        _service.Genie.SetDock(_monitor, new GenieDock(new WindowInteropHelper(this).Handle, monitor.Area, !_isRevealed, icons));
    }

    private static double Bounce(DockItem item, TimeSpan now, double size)
    {
        if (item.BounceStart is not { } start) return 0;
        if (start == TimeSpan.Zero) item.BounceStart = start = now;
        double done = (now - start).TotalSeconds / BounceSeconds;
        if (done >= 1)
        {
            item.Bounces--;
            item.BounceStart = item.Bounces > 0 ? now : null;
            return 0;
        }
        return 4 * done * (1 - done) * size * 0.45;
    }

    private void StartBounce(DockItem item, int times)
    {
        if (!Motion.IsOn || !_settings.Current.DockBounces || item.BounceStart is not null) return;
        (item.Bounces, item.BounceStart) = (times, TimeSpan.Zero);
        Move();
    }

    private void PlacePlatter(Rect area)
    {
        (_platter.Width, _platter.Height) = (area.Width, area.Height);
        Canvas.SetLeft(_platter, area.X);
        Canvas.SetTop(_platter, area.Y);
        double radius = Math.Clamp(_settings.Current.DockRoundness, 0, area.Height / 2);
        _platter.CornerRadius = new CornerRadius(radius);
        if (_glass is null) return;
        _glass.Radius = radius;
        _glass.Place(new Rect(_glassPicture.X - area.X, _glassPicture.Y - area.Y, _glassPicture.Width, _glassPicture.Height));
    }

    private void PlaceLabel(double iconTop)
    {
        bool isShown = _settings.Current.DockShowNames && _hovered is not null && _isPointerOver && _dragged is null && !_flyouts.IsOpen && _isRevealed && !_isSliding;
        _label.Opacity = isShown ? 1 : 0;
        if (!isShown) return;
        if (_labelText.Text != _hovered!.Label) _labelText.Text = _hovered.Label;
        _label.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = _label.DesiredSize.Width;
        Canvas.SetLeft(_label, Math.Round(Math.Clamp(_hovered.Center - width / 2, 4, Math.Max(ActualWidth - width - 4, 4))));
        Canvas.SetTop(_label, Math.Round(iconTop - Size * (_hovered.Scale - 1) - _label.DesiredSize.Height - 10));
    }

    // ---- Look

    private void UpdateStyle()
    {
        var style = _settings.Current.Style.OrOpaque();
        if (style == PanelStyle.Opaque)
        {
            if (_glass is not null || _platter.Effect is null)
            {
                _live.Follow(null);
                _glass = null;
                _platter.Child = null;
                _platter.BorderThickness = new Thickness(1);
                _platter.SetResourceReference(Border.BackgroundProperty, "BarBrush");
                _platter.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                _platter.Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.35 };
            }
            return;
        }

        // Windows only draws its own materials behind a whole window, and this one is mostly empty. So acrylic and mica
        // use the picture that liquid glass uses, without its edges.
        var current = _settings.Current;
        var (look, blur) = style.GlassLook(current, current.Glass.PopupBlur);
        if (_glass is null)
        {
            _glass = new GlassSheet(0);
            _platter.Background = Brushes.Transparent;
            _platter.BorderThickness = default;
            _platter.Effect = null;
            _platter.Child = _glass;
            RefreshGlass();
            RefreshGlassSoon(); // windows may still be moving out from under the dock
        }
        _glass.Adjust(look, blur);
        UpdateLive();
    }

    // Only while someone can see it. The glass keeps the last picture.
    private void UpdateLive()
    {
        bool isWanted = _glass is not null && _settings.Current.RealTimeBlur && _isRevealed && !_isSliding
            && _appBar is { IsBehindFullscreen: false } && ActualHeight >= StripHeight;
        _live.Follow(isWanted ? FindGlassArea().Area : null);
    }
    /// <summary>What the glass can show: in pixels of the desktop, and where that is in this window.</summary>
    private (Int32Rect Area, Rect Place) FindGlassArea()
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX, top = ActualHeight - StripHeight;
        Point corner = PointToScreen(new Point(0, top));
        int x = (int)Math.Round(corner.X), y = (int)Math.Round(corner.Y);
        // Rounding must not reach past the display.
        int bottom = (int)Math.Round(PointToScreen(new Point(0, ActualHeight)).Y);
        return (new Int32Rect(x, y, (int)Math.Round(ActualWidth * scale), bottom - y), new Rect(0, top, ActualWidth, StripHeight));
    }

    /// <summary>Waits a moment, because wallpapers fade in and windows take time to move.</summary>
    private void RefreshGlassSoon()
    {
        _glassTimer.Stop();
        if (_glass is not null) _glassTimer.Start();
    }

    private void RefreshGlass()
    {
        _glassTimer.Stop();
        if (_glass is null || _live.IsOn || _appBar is null or { IsBehindFullscreen: true } || ActualHeight < StripHeight) return;
        (var area, _glassPicture) = FindGlassArea();
        ScreenPicture.Hide(this);
        try { _glass.Show(ScreenPicture.Take(area), _glassPicture); }
        finally { ScreenPicture.Hide(this, false); }
        Move();
    }

    // ---- Hiding

    private void Reveal()
    {
        _edgeWatch.Stop();
        _hideSoon.Stop();
        if (_isRevealed) return;
        RefreshGlass(); // of what is there now
        _isRevealed = true;
        Slide();
        HideLater(); // in case the pointer never reaches the dock
    }

    private void HideLater()
    {
        if (!AutoHide || !_isRevealed) return;
        _hideSoon.Stop();
        _hideSoon.Start();
    }

    private void HideNow()
    {
        _hideSoon.Stop();
        if (!AutoHide || _isPointerOver || _flyouts.IsOpen || _dragged is not null) return;
        // The pointer can rest on the edge of the screen, just below the dock.
        if (GetCursorPos(out var at) && PointFromScreen(new Point(at.X, at.Y)) is var point
            && point.X >= 0 && point.X <= ActualWidth && point.Y >= ActualHeight - Math.Max(EdgeGap, 2) && point.Y <= ActualHeight)
        {
            _hideSoon.Start();
            return;
        }
        _isRevealed = false;
        _waited = 0;
        _edgeWatch.Start();
        Slide();
    }

    // Asking where the pointer is works even if another window covers the edge.
    private void WatchEdge()
    {
        const int patience = 2; // passing by isn't enough
        bool isAtEdge = GetCursorPos(out var at) && GetWindowRect(new WindowInteropHelper(this).Handle, out var area)
            && at.X >= area.Left && at.X < area.Right && at.Y == area.Bottom - 1;
        _waited = isAtEdge ? _waited + 1 : 0;
        if (_waited < patience) return;
        if (_appBar is { IsBehindFullscreen: true }) _services.Fullscreen.CheckSoon(); // perhaps it just ended
        else Reveal();
    }

    private double SlideWay => StripHeight + 16; // with its shadow

    private void Slide()
    {
        int slide = ++_slides; // turning around makes the one before it end too
        _isAway = false;
        _isSliding = true; // icons that grow as the dock slides past the pointer would make it jerk
        UpdateLive(); // the slide moves one picture
        Move();
        if (!Motion.IsOn)
        {
            _slide.BeginAnimation(TranslateTransform.YProperty, null);
            _slide.Y = _isRevealed ? 0 : SlideWay;
            End();
            return;
        }
        // Drawing the dock again for every step, with its glass and icons, would make it stutter.
        _stage.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);
        var animation = new DoubleAnimation(_isRevealed ? 0 : SlideWay, TimeSpan.FromMilliseconds(_isRevealed ? 280 : 320))
        {
            EasingFunction = new CubicEase { EasingMode = _isRevealed ? EasingMode.EaseOut : EasingMode.EaseInOut },
        };
        animation.Completed += (_, _) => { if (slide == _slides) End(); };
        // After the first picture is ready, so that the slide doesn't start with a jump.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (slide == _slides) _slide.BeginAnimation(TranslateTransform.YProperty, animation);
        });

        void End()
        {
            _stage.CacheMode = null;
            _isAway = !_isRevealed;
            _isSliding = false;
            UpdateLive();
            Move();
        }
    }

    // ---- Pointer

    private void OnPointerMove(object sender, MouseEventArgs e)
    {
        var at = e.GetPosition(this);
        if (_pressed is { App: not null } && _dragged is null && e.LeftButton == MouseButtonState.Pressed
            && (at - _pressedAt).Length > DragStart)
        {
            _dragged = _pressed;
            Panel.SetZIndex(_dragged, 1);
            _stage.CaptureMouse(); // also takes the press away from the button
        }
        if (_dragged is not null)
        {
            Drag(at);
            return;
        }
        _isPointerOver = true;
        _hideSoon.Stop();
        _pointer = at.X;
        _hovered = _items.Where(item => item.Kind != DockItemKind.Divider && !item.IsLeaving)
            .FirstOrDefault(item => Math.Abs(item.Center - at.X) <= (Size + Gap) * item.Scale / 2);
        Move();
    }

    private void OnPointerLeave()
    {
        _isPointerOver = false;
        _hovered = null;
        HideLater();
        Move();
    }

    private static DockItem? ItemAt(object? source)
    {
        for (var node = source as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
            if (node is DockItem item) return item;
        return null;
    }

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        _services.PressBar(this);
        _flyouts.Close();
        _pressed = ItemAt(e.OriginalSource);
        _pressedAt = e.GetPosition(this);
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        _pressed = null;
        if (_dragged is null) return;
        EndDrag(true);
        e.Handled = true;
    }

    private void Drag(Point at)
    {
        _dragAt = at;
        int from = _items.IndexOf(_dragged!);
        // The apps change places while the dragged one passes them.
        var places = Places();
        int to = _items.FindIndex(item => item.App is not null && Math.Abs(places[item] - at.X) < (Size + Gap) / 2);
        if (to >= 0 && to != from)
        {
            _items.RemoveAt(from);
            _items.Insert(to, _dragged!);
            var now = Places();
            foreach (var item in _items.Where(item => item != _dragged)) item.Offset += places[item] - now[item];
        }
        _dragged!.Opacity = IsPulledOut ? 0.5 : 1;
        Move();
    }

    private bool IsPulledOut => _dragAt.Y < ActualHeight - StripHeight - Size * 0.6;

    private void EndDrag(bool isDone)
    {
        var item = _dragged!;
        bool isPulledOut = IsPulledOut;
        _dragged = _pressed = null;
        Panel.SetZIndex(item, 0);
        _stage.ReleaseMouseCapture();
        item.Offset = _dragAt.X - Places()[item];
        _isPointerOver = _stage.IsMouseOver;
        if (isDone && isPulledOut) _service.SetPinned(item.App!, false);
        else if (isDone) _service.Move(item.App!, _items.Where(i => i.App is not null && !i.IsLeaving).ToList().IndexOf(item));
        else UpdateItems();
        HideLater();
        Move();
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        var item = (DockItem)sender;
        switch (item.Kind)
        {
            case DockItemKind.Start: WindowsKeys.PressStart(); break;
            case DockItemKind.Bin: RecycleBin.Open(); break;
            case DockItemKind.App: OnAppClick(item, item.App!); break;
        }
    }

    private void OnAppClick(DockItem item, DockApp app)
    {
        _service.Refresh(); // the desktop may have changed just now

        IntPtr front = _service.FindFront(app.Windows);
        if (app.Windows.Count == 0)
        {
            StartBounce(item, 8);
            _service.Open(app);
        }
        else if (!app.Windows.Contains(front))
        {
            _service.Activate(app.Windows.FirstOrDefault(window => !AppWindows.IsMinimized(window), app.Windows[0]));
        }
        else if (app.Windows.Count == 1) AppWindows.Minimize(front);
        else ShowMenu(item.Center, () => DockMenu.ForWindows(_flyouts, app, _service));
    }

    private void OnMiddleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || ItemAt(e.OriginalSource) is not { App: { } app } item) return;
        StartBounce(item, 1);
        _service.Open(app);
    }

    private void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_dragged is not null) return;
        var item = ItemAt(e.OriginalSource);
        if (item?.Kind == DockItemKind.Start) item = null;
        ShowMenu(item?.Center ?? e.GetPosition(this).X, item switch
        {
            { App: { } app } => () => DockMenu.ForApp(_flyouts, app, _service),
            { Kind: DockItemKind.Bin } => () => DockMenu.ForBin(_flyouts, _service.BinHasItems),
            _ => () => DockMenu.ForDock(_flyouts, _settings, _services.OpenDockSettings),
        });
    }

    private void ShowMenu(double x, Func<FrameworkElement> create)
    {
        _services.PressBar(this);
        _flyouts.ShowAbove(x, ActualHeight - StripHeight - 4, create);
        Move();
    }

    private void OnAttention(DockApp app)
    {
        if (_items.Find(item => item.App == app) is not { } item) return;
        if (AutoHide) Reveal();
        StartBounce(item, 3);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT at);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT area);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }
}
