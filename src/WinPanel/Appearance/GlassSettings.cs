namespace WinPanel.Appearance;

/// <summary>How liquid glass looks. Sizes are in WPF units, the rest in percent.</summary>
public sealed class GlassSettings
{
    public double BarBlur { get; set; } = 12;
    public double PopupBlur { get; set; } = 12;

    /// <summary>How strongly the edges bend what is behind them.</summary>
    public double EdgeBend { get; set; } = 30;

    /// <summary>How far the bending reaches in from the edges.</summary>
    public double EdgeWidth { get; set; } = 20;

    public double EdgeLight { get; set; } = 100;
    public double Color { get; set; } = 130;
    public double Darkness { get; set; } = 30;

    /// <summary>Of the bar, in percent.</summary>
    public double Shadow { get; set; }
}
