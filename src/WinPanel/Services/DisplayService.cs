using System.Runtime.InteropServices;

namespace WinPanel.Services;

/// <summary>How Windows uses the screens. The values are those of the Windows display API.</summary>
public enum DisplayMode { PcScreenOnly = 1, Duplicate = 2, Extend = 4, SecondScreenOnly = 8 }

/// <summary>Reads and changes the same setting as Windows + P.</summary>
public static class DisplayService
{
    private const uint CurrentSetup = 4, Validate = 0x40, Apply = 0x80;

    public static string NameOf(DisplayMode mode) => mode switch
    {
        DisplayMode.PcScreenOnly => "PC Screen Only",
        DisplayMode.Duplicate => "Duplicate",
        DisplayMode.Extend => "Extend",
        _ => "Second Screen Only",
    };

    /// <summary>Returns null when Windows can't say.</summary>
    public static DisplayMode? Read()
    {
        const int pathSize = 72, modeSize = 64;
        if (GetDisplayConfigBufferSizes(CurrentSetup, out uint paths, out uint modes) != 0) return null;
        return QueryDisplayConfig(CurrentSetup, ref paths, new byte[paths * pathSize], ref modes, new byte[modes * modeSize],
            out int current) == 0 && Enum.IsDefined((DisplayMode)current) ? (DisplayMode)current : null;
    }

    /// <summary>Says whether the connected screens allow a mode, without changing anything.</summary>
    public static bool CanUse(DisplayMode mode) => SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, Validate | (uint)mode) == 0;

    /// <summary>Returns false when Windows refused. This takes a moment, so don't call it on the UI thread.</summary>
    public static bool Set(DisplayMode mode) => SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, Apply | (uint)mode) == 0;

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] byte[] paths,
        ref uint modeCount, [Out] byte[] modes, out int current);

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(uint pathCount, IntPtr paths, uint modeCount, IntPtr modes, uint flags);
}
