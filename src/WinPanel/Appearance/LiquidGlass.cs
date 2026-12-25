using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WinPanel.Appearance;

/// <summary>
/// A sheet of glass that bends and blurs what is behind it. Windows has no such material, so
/// this takes one picture of the screen before the window opens and draws glass over that.
/// The picture stays in memory only, and doesn't follow changes behind the window.
/// </summary>
public static class LiquidGlass
{
    public const double Radius = 22;

    /// <param name="area">The part of the screen to show through, in pixels.</param>
    /// <param name="scale">Pixels per WPF unit there.</param>
    public static FrameworkElement Create(Int32Rect area, double scale)
    {
        var picture = Capture(area);
        var effect = new GlassEffect { Radius = Radius, Tint = Color.FromArgb(0x50, 0x16, 0x16, 0x1C) };
        var sheet = new Rectangle
        {
            // Rounded here too, for PCs that can't run the effect.
            RadiusX = Radius,
            RadiusY = Radius,
            Fill = new ImageBrush(picture)
            {
                // Fixed to the top left, so the picture stays put when the flyout grows.
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, area.Width / scale, area.Height / scale),
                Stretch = Stretch.Fill,
            },
            Effect = effect,
        };
        sheet.SizeChanged += (_, e) => effect.Size = new Point(e.NewSize.Width, e.NewSize.Height);
        return sheet;
    }

    /// <summary>Leaves a window out of the next picture.</summary>
    public static void HideFromCapture(Window window)
    {
        const uint excludeFromCapture = 0x11;
        SetWindowDisplayAffinity(new WindowInteropHelper(window).Handle, excludeFromCapture);
        DwmFlush();
    }

    private static BitmapSource Capture(Int32Rect area)
    {
        IntPtr screen = GetDC(IntPtr.Zero), memory = CreateCompatibleDC(screen);
        IntPtr bitmap = CreateCompatibleBitmap(screen, area.Width, area.Height), previous = SelectObject(memory, bitmap);
        try
        {
            const int copy = 0x00CC0020;
            BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, copy);
            SelectObject(memory, previous);
            var picture = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero,
                Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr32, null, 0);
            picture.Freeze();
            return picture;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private sealed class GlassEffect : ShaderEffect
    {
        private static readonly PixelShader Shader = new()
        {
            UriSource = new Uri("pack://application:,,,/WinPanel;component/Appearance/LiquidGlass.ps"),
        };

        public static readonly DependencyProperty InputProperty =
            RegisterPixelShaderSamplerProperty("Input", typeof(GlassEffect), 0);
        public static readonly DependencyProperty SizeProperty = Constant("Size", new Point(1, 1), 0);
        public static readonly DependencyProperty RadiusProperty = Constant("Radius", 0.0, 1);
        public static readonly DependencyProperty TintProperty = Constant("Tint", Colors.Transparent, 2);

        public GlassEffect()
        {
            PixelShader = Shader;
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(SizeProperty);
            UpdateShaderValue(RadiusProperty);
            UpdateShaderValue(TintProperty);
        }

        public Point Size { set => SetValue(SizeProperty, value); }
        public double Radius { set => SetValue(RadiusProperty, value); }
        public Color Tint { set => SetValue(TintProperty, value); }

        private static DependencyProperty Constant(string name, object value, int register) =>
            DependencyProperty.Register(name, value.GetType(), typeof(GlassEffect),
                new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height,
        IntPtr source, int sourceX, int sourceY, int operation);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);
}
