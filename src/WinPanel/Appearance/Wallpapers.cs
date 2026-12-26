using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Appearance;

/// <summary>
/// Keeps the wallpaper of each desktop ready for <see cref="DesktopSlide"/>, with the icons on it and without any windows.
/// Every picture is in a window outside of the screen, because Windows can show a live preview of a window right away.
/// </summary>
public sealed class Wallpapers : IDisposable
{
    private sealed record Backdrop(IntPtr Window, Int32Rect Area, string Hash);

    private readonly Dictionary<Guid, Backdrop> _backdrops = [];
    private readonly HashSet<IntPtr> _windows = [];

    /// <summary>The window with the wallpaper of a desktop, as large as all displays together. Zero if there is none yet.</summary>
    /// <param name="other">Tried when that desktop wasn't seen yet, and then any of them. Most people have the same wallpaper on all.</param>
    public IntPtr Find(Guid desktop, Guid other)
    {
        var area = AllDisplays();
        return new[] { _backdrops.GetValueOrDefault(desktop), _backdrops.GetValueOrDefault(other) }.Concat(_backdrops.Values)
            .FirstOrDefault(backdrop => backdrop?.Area == area)?.Window ?? IntPtr.Zero;
    }

    /// <summary>Takes the wallpaper that shows now.</summary>
    /// <param name="isStill">Checks that this desktop is still the current one.</param>
    public async Task RefreshAsync(Guid desktop, IReadOnlyCollection<Guid> all, Func<bool> isStill)
    {
        var area = AllDisplays();
        var (dc, bitmap, hash) = await Task.Run(() => Take(area));
        try
        {
            if (hash.Length == 0 || !isStill()) return;
            _backdrops[desktop] = _backdrops.Values.FirstOrDefault(known => known.Hash == hash && known.Area == area)
                ?? new Backdrop(CreateWindow(dc, area), area, hash);
        }
        finally
        {
            DeleteDC(dc);
            DeleteObject(bitmap);
        }
        foreach (var gone in _backdrops.Keys.Except(all).ToList()) _backdrops.Remove(gone);
        CloseUnused();
    }

    private void CloseUnused()
    {
        var used = _backdrops.Values.Select(backdrop => backdrop.Window).ToHashSet();
        foreach (var window in _windows.Except(used).ToList())
        {
            DestroyWindow(window);
            _windows.Remove(window);
        }
    }

    public void Clear()
    {
        _backdrops.Clear();
        CloseUnused();
    }

    public void Dispose() => Clear();

    private static Int32Rect AllDisplays()
    {
        const int left = 76, top = 77, width = 78, height = 79;
        return new Int32Rect(GetSystemMetrics(left), GetSystemMetrics(top), GetSystemMetrics(width), GetSystemMetrics(height));
    }

    private static (IntPtr Dc, IntPtr Bitmap, string Hash) Take(Int32Rect area)
    {
        const uint fullContent = 2;
        var header = new BITMAPINFOHEADER { Size = 40, Width = area.Width, Height = -area.Height, Planes = 1, BitCount = 32 };
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero), bitmap = CreateDIBSection(dc, ref header, 0, out IntPtr pixels, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero) return (dc, bitmap, "");
        SelectObject(dc, bitmap);
        if (!PrintWindow(GetShellWindow(), dc, fullContent)) return (dc, bitmap, "");
        GdiFlush();
        var bytes = new byte[area.Width * area.Height * 4];
        Marshal.Copy(pixels, bytes, 0, bytes.Length);
        return (dc, bitmap, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private IntPtr CreateWindow(IntPtr picture, Int32Rect area)
    {
        const uint layered = 0x80000, clickThrough = 0x20, popup = 0x80000000;
        const int opaque = 4, showWithoutActivating = 4;
        IntPtr window = CreateWindowEx(layered | clickThrough | (uint)WS_EX_TOOLWINDOW | (uint)WS_EX_NOACTIVATE, "Static", "", popup,
            0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        var outside = new POINT { X = area.X - area.Width - 100, Y = area.Y };
        var size = new POINT { X = area.Width, Y = area.Height };
        var start = new POINT();
        UpdateLayeredWindow(window, IntPtr.Zero, ref outside, ref size, picture, ref start, 0, IntPtr.Zero, opaque);
        ShowWindow(window, showWithoutActivating);
        _windows.Add(window);
        return window;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPixelsPerMeter, YPixelsPerMeter, ColorsUsed, ColorsImportant;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
    private static extern IntPtr CreateWindowEx(uint extended, string type, string title, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref POINT position, ref POINT size, IntPtr source,
        ref POINT start, uint color, IntPtr blend, int flags);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER header, uint usage, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
}
