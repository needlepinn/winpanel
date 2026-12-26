using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace WinPanel.Appearance;

/// <summary>
/// A sheet of glass that blurs and bends a picture of what is behind it.
/// Windows has no such material, so this draws its own.
/// </summary>
public sealed class GlassSheet : Border
{
    public const double MaxBlur = 60, MaxEdgeWidth = 40;

    private double _radius;
    private readonly Rectangle _picture = new() { Margin = new Thickness(-MaxBlur) };
    private readonly BlurEffect _blur = new();
    private readonly GlassEffect _glass = new();

    /// <param name="radius">Radius of the corners.</param>
    public GlassSheet(double radius)
    {
        Radius = radius;
        Effect = _glass;
        Child = new Grid { ClipToBounds = true, Children = { _picture } };
    }

    public double Radius
    {
        set
        {
            _glass.Radius = _radius = value;
            RoundCorners();
        }
    }

    /// <summary>Keeps the picture in place while the sheet moves or changes size.</summary>
    /// <param name="placement">Where the picture goes, relative to the sheet.</param>
    public void Place(Rect placement)
    {
        placement.Offset(MaxBlur, MaxBlur);
        if (_picture.Fill is ImageBrush brush && brush.Viewport != placement) brush.Viewport = placement;
    }

    /// <param name="placement">Where the picture goes, relative to the sheet.</param>
    public void Show(ImageSource picture, Rect placement)
    {
        placement.Offset(MaxBlur, MaxBlur);
        _picture.Fill = new ImageBrush(picture)
        {
            // Fixed to the top left, so the picture stays put when the sheet grows.
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = placement,
            Stretch = Stretch.Fill,
            TileMode = TileMode.FlipXY, // the blur reaches past the picture; mirroring hides that
        };
    }

    public void Adjust(GlassSettings look, double blur)
    {
        _blur.Radius = Math.Clamp(blur, 0, MaxBlur);
        _picture.Effect = _blur.Radius > 0 ? _blur : null;
        _glass.Look = new Point4D(
            Math.Clamp(look.EdgeWidth, 1, MaxEdgeWidth),
            Math.Max(look.EdgeBend, 0),
            Math.Max(look.Color, 0) / 100,
            Math.Max(look.EdgeLight, 0) / 100);
        _glass.Tint = PanelStyles.Tint(look.Darkness);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        _glass.Size = new Point(ActualWidth, ActualHeight);
        RoundCorners();
    }

    // The effect rounds the corners too. This is for PCs that can't run it.
    private void RoundCorners() => Clip = new RectangleGeometry(new Rect(RenderSize), _radius, _radius);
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
        public static readonly DependencyProperty LookProperty = Constant("Look", new Point4D(), 3);

        public GlassEffect()
        {
            PixelShader = Shader;
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(SizeProperty);
            UpdateShaderValue(RadiusProperty);
            UpdateShaderValue(TintProperty);
            UpdateShaderValue(LookProperty);
        }

        public Point Size { set => SetValue(SizeProperty, value); }
        public double Radius { set => SetValue(RadiusProperty, value); }
        public Color Tint { set => SetValue(TintProperty, value); }
        public Point4D Look { set => SetValue(LookProperty, value); }

        private static DependencyProperty Constant(string name, object value, int register) =>
            DependencyProperty.Register(name, value.GetType(), typeof(GlassEffect),
                new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
    }
}
