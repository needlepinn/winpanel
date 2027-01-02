using System.Windows;

namespace WinPanel.Switcher;

/// <summary>Where the window previews go on their card, in WPF units. They go in rows, and get smaller when there are many.</summary>
/// <param name="Cells">The square behind each preview and its title.</param>
/// <param name="Pictures">The preview itself.</param>
/// <param name="Rows">Which row each one is in.</param>
internal sealed record PreviewLayout(IReadOnlyList<Rect> Cells, IReadOnlyList<Rect> Pictures, IReadOnlyList<int> Rows, double Width, double Height)
{
    public const double Inset = 10; // from a picture to the edge of its cell

    private const double Side = 12, Tallest = 190, Lowest = 60, Step = 10, Widest = 2, Narrowest = 110; // the widest is compared to the height

    /// <param name="sizes">How large the windows are. A preview is never larger than its window.</param>
    /// <param name="titleHeight">Height of the title below a preview.</param>
    public static PreviewLayout Fit(IReadOnlyList<Size> sizes, Size room, double titleHeight)
    {
        double height = Tallest;
        while (true)
        {
            var layout = Arrange(sizes, room.Width, titleHeight, height);
            if (layout.Height <= room.Height) return layout;
            if (height <= Lowest) return layout.Cells.Count > 1 ? Fit([.. sizes.Take(layout.Cells.Count - 1)], room, titleHeight) : layout;
            height -= Step;
        }
    }

    private static PreviewLayout Arrange(IReadOnlyList<Size> sizes, double room, double titleHeight, double height)
    {
        var pictures = sizes.Select(size => Shrink(size, height)).ToList();
        var widths = pictures.Select(size => Math.Max(size.Width, Narrowest) + 2 * Inset).ToList();
        double cellHeight = height + titleHeight + 2 * Inset;

        // Shorter rows, as long as that takes no extra one, so that the last row isn't left with a single window.
        var rows = Wrap(widths, room - 2 * Side);
        for (double limit = room - 2 * Side - Step; rows.Count > 1 && limit >= widths.Max() && Wrap(widths, limit) is var shorter && shorter.Count == rows.Count; limit -= Step)
            rows = shorter;

        double inside = rows.Max(row => row.Sum(i => widths[i]));
        var cells = new List<Rect>();
        var places = new List<Rect>();
        for (int row = 0; row < rows.Count; row++)
        {
            double x = Side + (inside - rows[row].Sum(i => widths[i])) / 2, y = Side + row * cellHeight;
            foreach (int i in rows[row])
            {
                cells.Add(new Rect(x, y, widths[i], cellHeight));
                places.Add(new Rect(x + (widths[i] - pictures[i].Width) / 2, y + Inset + (height - pictures[i].Height) / 2, pictures[i].Width, pictures[i].Height));
                x += widths[i];
            }
        }
        return new(cells, places, [.. rows.SelectMany((row, number) => row.Select(_ => number))], inside + 2 * Side, rows.Count * cellHeight + 2 * Side);
    }

    private static List<List<int>> Wrap(List<double> widths, double room)
    {
        var rows = new List<List<int>> { new() };
        double used = 0;
        for (int i = 0; i < widths.Count; i++)
        {
            if (rows[^1].Count > 0 && used + widths[i] > room)
            {
                rows.Add([]);
                used = 0;
            }
            rows[^1].Add(i);
            used += widths[i];
        }
        return rows;
    }

    private static Size Shrink(Size window, double height)
    {
        double scale = Math.Min(1, Math.Min(height / window.Height, height * Widest / window.Width));
        return new Size(Math.Max(Math.Round(window.Width * scale), 1), Math.Max(Math.Round(window.Height * scale), 1));
    }
}
