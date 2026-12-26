using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinPanel.Appearance;

/// <summary>Small animations. They all jump to the end when animation effects are off in Windows.</summary>
public static class Motion
{
    public static bool IsOn => SystemParameters.ClientAreaAnimation;

    /// <summary>Fades an element in while this is true, for hover colors in templates.</summary>
    public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached(
        "Shown", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnShownChanged));

    public static bool GetShown(DependencyObject element) => (bool)element.GetValue(ShownProperty);
    public static void SetShown(DependencyObject element, bool value) => element.SetValue(ShownProperty, value);

    private static void OnShownChanged(DependencyObject element, DependencyPropertyChangedEventArgs e) =>
        To((UIElement)element, UIElement.OpacityProperty, e.NewValue is true ? 1 : 0, 140);

    /// <summary>Moves a number from its current value to a new one.</summary>
    public static void To(IAnimatable target, DependencyProperty property, double value, int milliseconds) =>
        target.BeginAnimation(property, new DoubleAnimation(value, Length(milliseconds)) { EasingFunction = Ease });

    public static void To(SolidColorBrush brush, Color color, int milliseconds) =>
        brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(color, Length(milliseconds)) { EasingFunction = Ease });

    /// <summary>Fades an element in, sliding it from the given distance.</summary>
    public static void Appear(UIElement element, double fromX = 0, double fromY = 0)
    {
        if (!IsOn) return;
        var move = new TranslateTransform(fromX, fromY);
        element.RenderTransform = move;
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Length(200)) { EasingFunction = Ease });
        To(move, TranslateTransform.XProperty, 0, 200);
        To(move, TranslateTransform.YProperty, 0, 200);
    }

    private static readonly CubicEase Ease = new() { EasingMode = EasingMode.EaseOut };

    private static TimeSpan Length(int milliseconds) => TimeSpan.FromMilliseconds(IsOn ? milliseconds : 0);
}
