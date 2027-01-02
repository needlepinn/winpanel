namespace WinPanel.Switcher;

/// <summary>The sizes in the app switcher, in WPF units.</summary>
/// <param name="Icon">Width and height of an icon.</param>
/// <param name="Tile">The same for the square behind it. The squares touch each other.</param>
/// <param name="Side">From the squares to the left and right edges.</param>
/// <param name="Edge">From the squares to the top and bottom edges. The name is in the lower one.</param>
internal sealed record SwitcherLayout(double Icon, double Tile, double Side, double Edge, int Count)
{
    private const double TileSize = 1.32, SideSize = 0.2, EdgeSize = 0.26; // compared to the icon

    public double Width => Count * Tile + 2 * Side;
    public double Height => Tile + 2 * Edge;

    /// <param name="wanted">How large icons should be. They get smaller when they don't fit in the room.</param>
    /// <param name="nameHeight">Height of the name below the icons.</param>
    public static SwitcherLayout Fit(int count, double wanted, double room, double nameHeight)
    {
        double icon = Math.Floor(Math.Min(wanted, room / (count * TileSize + 2 * SideSize)));
        return new(icon, Math.Floor(icon * TileSize), Math.Round(icon * SideSize), Math.Round(Math.Max(icon * EdgeSize, nameHeight + 10)), count);
    }
}
