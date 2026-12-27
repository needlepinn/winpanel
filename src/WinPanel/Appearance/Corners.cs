using System.Windows;
using System.Windows.Controls;

namespace WinPanel.Appearance;

/// <summary>
/// Rounds a border by half its height at most. WPF squashes larger corners into ovals, which makes low buttons look stretched.
/// </summary>
public static class Corners
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached("Radius", typeof(CornerRadius),
        typeof(Corners), new PropertyMetadata(default(CornerRadius), OnRadiusChanged));

    public static CornerRadius GetRadius(DependencyObject border) => (CornerRadius)border.GetValue(RadiusProperty);

    public static void SetRadius(DependencyObject border, CornerRadius value) => border.SetValue(RadiusProperty, value);

    private static void OnRadiusChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not Border border) return;
        border.SizeChanged -= OnSizeChanged;
        border.SizeChanged += OnSizeChanged;
        Update(border);
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e) => Update((Border)sender);

    private static void Update(Border border)
    {
        double wanted = GetRadius(border).TopLeft;
        // Without a size there is nothing to see yet.
        double most = Math.Min(border.ActualWidth, border.ActualHeight) / 2;
        border.CornerRadius = new CornerRadius(most > 0 ? Math.Min(wanted, most) : wanted);
    }
}
