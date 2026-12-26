namespace WinPanel.AppDock;

/// <summary>Where the icons go, and how large they get near the pointer.</summary>
internal static class DockLayout
{
    public const double Reach = 2.6; // in icons, to each side

    /// <param name="widths">Room for each item before it grows, including the gap.</param>
    /// <param name="canGrow">False for lines.</param>
    /// <param name="middle">The middle of the dock.</param>
    /// <param name="pointer">Null while no icon grows.</param>
    /// <param name="growth">How much larger the icon under the pointer gets, such as 0.5 for half as large again.</param>
    public static (double[] Centers, double[] Scales, double Left, double Right) Arrange(
        IReadOnlyList<double> widths, IReadOnlyList<bool> canGrow, double middle, double pitch, double? pointer, double growth)
    {
        int count = widths.Count;
        var centers = new double[count];
        var scales = new double[count];
        double total = widths.Sum(), start = middle - total / 2, left = start;
        for (int i = 0; i < count; i++)
        {
            centers[i] = left + widths[i] / 2;
            scales[i] = 1;
            left += widths[i];
        }
        if (pointer is not { } at || growth <= 0 || total <= 0) return (centers, scales, start, start + total);

        at = Math.Clamp(at, start, start + total);
        double before = start, grownBefore = 0, grown = 0, underPointer = 0;
        for (int i = 0; i < count; i++)
        {
            double distance = Math.Abs(centers[i] - at) / (Reach * pitch);
            if (canGrow[i] && distance < 1) scales[i] = 1 + growth * Math.Pow(Math.Cos(distance * Math.PI / 2), 2);
            double width = widths[i] * scales[i];
            // The spot under the pointer stays under it, so the dock grows to both sides.
            if (at >= before && widths[i] > 0) underPointer = grownBefore + Math.Min((at - before) / widths[i], 1) * width;
            before += widths[i];
            grownBefore += width;
            grown = grownBefore;
        }
        left = start = at - underPointer;
        for (int i = 0; i < count; i++)
        {
            double width = widths[i] * scales[i];
            centers[i] = left + width / 2;
            left += width;
        }
        return (centers, scales, start, start + grown);
    }
}
