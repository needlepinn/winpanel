using System.Windows;
using System.Windows.Controls.Primitives;

namespace WinPanel.Appearance;

/// <summary>Puts a tooltip in the middle below what it names, or above it where there is no room.</summary>
public static class TipPlacement
{
    private const double Gap = 6;

    public static CustomPopupPlacementCallback NextToTarget { get; } = (tip, target, _) =>
    {
        double left = Math.Round((target.Width - tip.Width) / 2);
        return
        [
            new(new Point(left, target.Height + Gap), PopupPrimaryAxis.Horizontal),
            new(new Point(left, -tip.Height - Gap), PopupPrimaryAxis.Horizontal),
        ];
    };
}
