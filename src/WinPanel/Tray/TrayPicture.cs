using System.Windows;
using System.Windows.Media;

namespace WinPanel.Tray;

/// <summary>
/// Draws a tray icon on whole pixels, from the size that fits best. A small icon stays small, because stretching
/// it by a few pixels makes it blurry.
/// </summary>
public sealed class TrayPicture : FrameworkElement
{
    public static readonly DependencyProperty ImageProperty = DependencyProperty.Register(nameof(Image), typeof(TrayImage),
        typeof(TrayPicture), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public TrayImage? Image
    {
        get => (TrayImage?)GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (Image is not { Sizes: { Count: > 0 } sizes } || Window.GetWindow(this)?.Content is not Visual root || !root.IsAncestorOf(this)) return;

        // The popup size scales this element. The opening animation does so too, but only on the root.
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var toRoot = TransformToAncestor(root);
        Point corner = toRoot.Transform(default), opposite = toRoot.Transform(new Point(ActualWidth, ActualHeight));
        double scale = (opposite.X - corner.X) / ActualWidth * dpi;
        int wanted = (int)Math.Round(ActualWidth * scale);
        if (wanted <= 0) return;

        var best = sizes.FirstOrDefault(size => size.PixelWidth >= wanted) ?? sizes[^1];
        int pixels = best.PixelWidth >= wanted ? wanted : best.PixelWidth * (wanted / best.PixelWidth);
        RenderOptions.SetBitmapScalingMode(this,
            pixels > best.PixelWidth ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);

        double x = Snap(corner.X * dpi), y = Snap(corner.Y * dpi);
        drawing.DrawImage(best, new Rect(x / scale, y / scale, pixels / scale, pixels / scale));

        // From the corner of this element to the whole pixel where the icon starts.
        double Snap(double start) => Math.Round(start + (ActualWidth * scale - pixels) / 2) - start;
    }
}
