using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace WinPanel.Appearance;

/// <summary>
/// A picture of a window on its way into an icon below it. First its sides bend towards the icon while its lower edge goes there.
/// Then the rest follows through the funnel.
/// </summary>
internal sealed class GenieFlow : FrameworkElement
{
    private readonly GenieEffect _effect = new();
    private readonly Rect _frame, _goal;
    private readonly double _radius;

    /// <param name="frame">The window. Everything here is in pixels of the display.</param>
    /// <param name="goal">Where it goes. The funnel ends at the middle of it.</param>
    /// <param name="radius">Of the corners of the window.</param>
    /// <param name="scale">Pixels in a WPF unit.</param>
    public GenieFlow(ImageSource picture, Rect frame, Rect goal, double radius, double scale)
    {
        (_frame, _radius) = (frame, radius);
        double end = Math.Max(goal.Y + goal.Height / 2, frame.Y + 1);
        _goal = new Rect(goal.X, end, goal.Width, 0);
        // Whole pixels, or it would be blurred.
        var area = Rect.Union(frame, _goal);
        area = new Rect(new Point(Math.Floor(area.Left) - 1, Math.Floor(area.Top) - 1), new Point(Math.Ceiling(area.Right) + 1, Math.Ceiling(area.Bottom) + 1));
        Area = area;
        (Width, Height) = (area.Width / scale, area.Height / scale);
        Effect = _effect;
        _effect.SetValue(GenieEffect.PictureProperty, new ImageBrush(picture));
        _effect.SetValue(GenieEffect.SizeProperty, new Point(area.Width, area.Height));
        _effect.SetValue(GenieEffect.FrameProperty, new Point4D(frame.X - area.X, frame.Y - area.Y, frame.Width, frame.Height));
        _effect.SetValue(GenieEffect.GoalProperty, new Point4D(_goal.X - area.X, _goal.Y - area.Y, _goal.Width, 0));
        Progress = 0;
    }

    /// <summary>What this draws on.</summary>
    public Rect Area { get; }

    /// <summary>From 0, where the window is, to 1, in the icon.</summary>
    public double Progress
    {
        set
        {
            double bend = Ease(value / 0.5);
            double bottom = Mix(_frame.Bottom, _goal.Y, Ease(value / 0.55));
            double top = Mix(_frame.Top, _goal.Y, Math.Pow(Math.Clamp((value - 0.25) / 0.75, 0, 1), 2));
            _effect.SetValue(GenieEffect.FlowProperty, new Point4D(bend, top - Area.Y, bottom - Area.Y, _radius));
        }
    }

    public static bool IsSupported => RenderCapability.Tier >> 16 == 2 && RenderCapability.IsPixelShaderVersionSupported(3, 0);

    protected override void OnRender(DrawingContext drawing) => drawing.DrawRectangle(Brushes.Black, null, new Rect(RenderSize)); // the effect replaces it

    private static double Mix(double from, double to, double part) => from + (to - from) * part;

    private static double Ease(double part)
    {
        part = Math.Clamp(part, 0, 1);
        return part * part * (3 - 2 * part);
    }

    private sealed class GenieEffect : ShaderEffect
    {
        public static readonly DependencyProperty PictureProperty = RegisterPixelShaderSamplerProperty("Picture", typeof(GenieEffect), 0);
        public static readonly DependencyProperty SizeProperty = Constant("Size", new Point(1, 1), 0);
        public static readonly DependencyProperty FrameProperty = Constant("Frame", new Point4D(), 1);
        public static readonly DependencyProperty GoalProperty = Constant("Goal", new Point4D(), 2);
        public static readonly DependencyProperty FlowProperty = Constant("Flow", new Point4D(), 3);

        public GenieEffect()
        {
            PixelShader = new PixelShader { UriSource = new Uri("pack://application:,,,/WinPanel;component/Appearance/Genie.ps") };
            foreach (var property in new[] { PictureProperty, SizeProperty, FrameProperty, GoalProperty, FlowProperty }) UpdateShaderValue(property);
        }

        private static DependencyProperty Constant(string name, object value, int register) =>
            DependencyProperty.Register(name, value.GetType(), typeof(GenieEffect), new UIPropertyMetadata(value, PixelShaderConstantCallback(register)));
    }
}
