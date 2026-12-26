using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace WinPanel.Appearance;

/// <summary>Grows and shrinks smoothly when the height of its content changes.</summary>
public sealed class SmoothHeight : Decorator
{
    private static readonly DependencyProperty ShownHeightProperty = DependencyProperty.Register(
        "ShownHeight", typeof(double), typeof(SmoothHeight),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private double _target = -1;

    /// <summary>Turn it off to change the height in one step.</summary>
    public bool IsSmooth { get; set; } = true;

    public SmoothHeight() => ClipToBounds = true;

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is null) return default;
        Child.Measure(new Size(constraint.Width, double.PositiveInfinity));
        Size wanted = Child.DesiredSize;
        if (!IsLoaded || !Motion.IsOn || !IsSmooth)
        {
            _target = -1;
            return wanted;
        }

        if (_target < 0) SetValue(ShownHeightProperty, ActualHeight);
        if (wanted.Height != _target)
        {
            _target = wanted.Height;
            // Not during layout, which the animation changes.
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () => Motion.To(this, ShownHeightProperty, _target, 200));
        }
        return new Size(wanted.Width, (double)GetValue(ShownHeightProperty));
    }

    protected override Size ArrangeOverride(Size size)
    {
        Child?.Arrange(new Rect(0, 0, size.Width, Math.Max(size.Height, Child.DesiredSize.Height)));
        return size;
    }
}
