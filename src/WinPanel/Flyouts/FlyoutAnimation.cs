using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinPanel.Appearance;

namespace WinPanel.Flyouts;

/// <summary>
/// Fades and grows flyouts as they open, and the reverse as they close. Windows animates windows with
/// a caption by itself, which acrylic and mica ones have. The see-through windows of the other styles
/// get nothing from it.
/// </summary>
public static class FlyoutAnimation
{
    private const double SmallScale = 0.94, Lift = -10;

    /// <summary>Call before showing the window.</summary>
    /// <param name="upward">True for a flyout above what opened it.</param>
    public static void PlayOpen(Window window, FrameworkElement card, bool upward = false)
    {
        if (!Motion.IsOn) return; // turned off in Windows' accessibility settings

        var scale = new ScaleTransform(SmallScale, SmallScale);
        var move = new TranslateTransform(0, upward ? -Lift : Lift);
        card.RenderTransformOrigin = new Point(0.5, upward ? 1 : 0);
        card.RenderTransform = new TransformGroup { Children = { scale, move } };
        card.Opacity = 0;

        // The first frame is slow to draw, and would use up most of the animation.
        window.ContentRendered += (_, _) => Play(card, opacity: 1, size: 1, y: 0, milliseconds: 200, EasingMode.EaseOut);
    }

    /// <summary>Closes the window once the animation ends.</summary>
    public static void PlayClose(Window window, FrameworkElement card)
    {
        if (card.RenderTransform is not TransformGroup)
        {
            window.Close();
            return;
        }
        window.IsHitTestVisible = false;
        Play(card, opacity: 0, SmallScale, card.RenderTransformOrigin.Y == 0 ? Lift : -Lift, milliseconds: 130, EasingMode.EaseIn, window.Close);
    }

    // Each animation starts at the current value, so closing halfway through opening doesn't jump.
    private static void Play(FrameworkElement card, double opacity, double size, double y, int milliseconds,
        EasingMode easing, Action? done = null)
    {
        var parts = ((TransformGroup)card.RenderTransform).Children;
        var fade = To(opacity);
        if (done is not null) fade.Completed += (_, _) => done();
        parts[0].BeginAnimation(ScaleTransform.ScaleXProperty, To(size));
        parts[0].BeginAnimation(ScaleTransform.ScaleYProperty, To(size));
        parts[1].BeginAnimation(TranslateTransform.YProperty, To(y));
        card.BeginAnimation(UIElement.OpacityProperty, fade);

        DoubleAnimation To(double value) => new(value, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = easing },
        };
    }
}
