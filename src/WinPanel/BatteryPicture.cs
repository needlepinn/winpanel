using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WinPanel.Appearance;
using WinPanel.Services;

namespace WinPanel;

/// <summary>
/// Draws the battery with its charge inside: red when low, green with a bolt when plugged in, and otherwise in the
/// color of the text. All proportions are relative to the height of the body.
/// </summary>
public sealed class BatteryPicture : FrameworkElement
{
    private const int Low = 20;
    private const double BodyWidth = 2, Corner = 0.23, TipWidth = 0.12, TipHeight = 0.45, BoltRight = 2.29;
    private const double SmallestFill = 0.12; // a sliver would vanish in the rounded corner
    private const double SmallestWithNumber = 9, LetterSpacing = 0.04, DigitHeight = 0.7;

    private static readonly Color Red = Color.FromRgb(0xDB, 0x4A, 0x4A), Pink = Color.FromRgb(0xFF, 0x7D, 0x7D),
        Green = Color.FromRgb(0x20, 0xCB, 0x50);
    private static readonly Point[] Bolt =
        [new(2.07, 0.07), new(2.024, 0.378), new(2.253, 0.39), new(1.906, 0.853), new(1.954, 0.55), new(1.728, 0.535)];
    private static readonly Typeface NumberFont =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    public static readonly DependencyProperty StatusProperty = Register<BatteryStatus?>(nameof(Status), null, true);
    public static readonly DependencyProperty ShowNumberProperty = Register(nameof(ShowNumber), true);
    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), 14.0, true);
    public static readonly DependencyProperty ForegroundProperty = Register<Brush>(nameof(Foreground), Brushes.White);

    public BatteryStatus? Status { get => (BatteryStatus?)GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public bool ShowNumber { get => (bool)GetValue(ShowNumberProperty); set => SetValue(ShowNumberProperty, value); }

    /// <summary>The height of the body.</summary>
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    private static DependencyProperty Register<T>(string name, T value, bool affectsSize = false) =>
        DependencyProperty.Register(name, typeof(T), typeof(BatteryPicture), new FrameworkPropertyMetadata(value,
            FrameworkPropertyMetadataOptions.AffectsRender | (affectsSize ? FrameworkPropertyMetadataOptions.AffectsMeasure : 0)));

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
    private double Body => Math.Max(1, Math.Round(Size * Dpi)) / Dpi; // whole pixels keep the edges sharp

    protected override Size MeasureOverride(Size available) =>
        new(Math.Ceiling(Body * (Status?.IsPluggedIn == true ? BoltRight : BodyWidth + TipWidth) * Dpi) / Dpi, Body);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (Status is not { } status) return;
        double height = Body, width = height * BodyWidth;
        var text = (Foreground as SolidColorBrush)?.Color ?? Colors.White;
        bool isOnDark = Contrast.IsLight(text);
        var (fill, empty, number) = Colorize(status, text, isOnDark);

        var body = new RectangleGeometry(new Rect(0, 0, width, height), height * Corner, height * Corner);
        Geometry shape;
        if (status.IsPluggedIn)
        {
            var bolt = CreateBolt(height);
            // The gap around the bolt lets the bar show through.
            var gap = bolt.GetWidenedPathGeometry(RoundPen(Math.Max(2.4 / Dpi, height * 0.14)));
            shape = new CombinedGeometry(GeometryCombineMode.Exclude, body, new CombinedGeometry(GeometryCombineMode.Union, bolt, gap));
            var boltBrush = new SolidColorBrush(text);
            drawing.DrawGeometry(boltBrush, RoundPen(height * 0.04, boltBrush), bolt);
        }
        else
        {
            double tip = Math.Round(height * TipHeight * Dpi / 2) * 2 / Dpi, radius = height * 0.1;
            // Starts inside the body, so that only its right corners are round.
            var end = new RectangleGeometry(new Rect(width - radius, (height - tip) / 2, height * TipWidth + radius, tip), radius, radius);
            shape = new CombinedGeometry(GeometryCombineMode.Union, body, end);
        }

        double level = status.Percent >= 100 ? BodyWidth + TipWidth : BodyWidth * Math.Max(status.Percent / 100.0, SmallestFill);
        var filled = new Rect(0, 0, Math.Round(height * level * Dpi) / Dpi, height);
        drawing.DrawGeometry(empty, null, shape);
        drawing.PushClip(new RectangleGeometry(filled));
        drawing.DrawGeometry(fill, null, shape);
        drawing.Pop();
        if (ShowNumber && height >= SmallestWithNumber) DrawNumber(drawing, status, height, number);
    }

    private static (Brush Fill, Brush Empty, Brush Number) Colorize(BatteryStatus status, Color text, bool isOnDark)
    {
        if (status.IsPluggedIn) return (new SolidColorBrush(Green), Faded(Green, 0.7), Brushes.Black);
        if (status.Percent <= Low) return (new SolidColorBrush(Red), Faded(Pink, 0.35), new SolidColorBrush(text));
        // Dark enough for a white number on the faded part as well.
        var color = isOnDark ? text : Contrast.Ensure(text, Colors.White, 9, Colors.Black);
        return (new SolidColorBrush(color), Faded(color, 0.75), isOnDark ? Brushes.Black : Brushes.White);
    }

    private static SolidColorBrush Faded(Color color, double opacity) => new(color) { Opacity = opacity };

    private void DrawNumber(DrawingContext drawing, BatteryStatus status, double height, Brush brush)
    {
        double size = Math.Round(height * 0.78 * Dpi) / Dpi;
        double spacing = height * LetterSpacing;
        // FormattedText has no letter spacing, so every digit is drawn on its own.
        var digits = status.Percent.ToString(CultureInfo.InvariantCulture).Select(digit => new FormattedText(digit.ToString(),
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NumberFont, size, brush, null, TextFormattingMode.Ideal, Dpi)).ToList(); // the other mode only spaces by whole pixels
        var ink = Rect.Empty;
        double end = 0;
        foreach (var digit in digits)
        {
            ink.Union(digit.BuildGeometry(new Point(end, 0)).Bounds);
            end += digit.WidthIncludingTrailingWhitespace + spacing;
        }

        // The bolt takes the right side, so the number moves over.
        double space = height * (status.IsPluggedIn ? 1.62 : BodyWidth);
        double x = (space - ink.Width) / 2 - ink.X, y = (height - size * DigitHeight) / 2 - (digits[0].Baseline - size * DigitHeight);
        foreach (var digit in digits)
        {
            drawing.DrawText(digit, new Point(x, Math.Round(y * Dpi) / Dpi));
            x += digit.WidthIncludingTrailingWhitespace + spacing;
        }
    }
    private static StreamGeometry CreateBolt(double scale)
    {
        var points = Bolt.Select(point => new Point(point.X * scale, point.Y * scale)).ToArray();
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], true, true);
            context.PolyLineTo(points[1..], true, true);
        }
        geometry.Freeze();
        return geometry;
    }

    private static Pen RoundPen(double thickness, Brush? brush = null) => new(brush ?? Brushes.Black, thickness) { LineJoin = PenLineJoin.Round };
}
