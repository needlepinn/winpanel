using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinPanel.AppDock;

/// <summary>Loads large icons of apps and files. Slow, so call it on another thread.</summary>
public static class ShellIcon
{
    private const int Large = 192, Small = 48;

    /// <param name="address">A path, or an address such as shell:RecycleBinFolder.</param>
    public static BitmapSource? Load(string address)
    {
        var icon = Load(address, Large);
        // An app without a large icon gets its small one in the middle of an empty picture.
        return icon is not null && IsMostlyEmpty(icon) ? Load(address, Small) ?? icon : icon;
    }

    /// <param name="size">In pixels.</param>
    public static BitmapSource? Load(string address, int size)
    {
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            const int iconOnly = 0x4;
            Guid type = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(address, IntPtr.Zero, ref type, out var item);
            item.GetImage(new SIZE { Width = size, Height = size }, iconOnly, out bitmap);
            return Convert(bitmap);
        }
        catch (Exception e) when (e is COMException or IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null; // the app was just removed, or has no icon
        }
        finally { DeleteObject(bitmap); }
    }

    private static bool IsMostlyEmpty(BitmapSource icon)
    {
        int width = icon.PixelWidth, height = icon.PixelHeight, left = width, right = 0, top = height, bottom = 0;
        var pixels = new byte[width * height * 4];
        icon.CopyPixels(pixels, width * 4, 0);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] == 0) continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x));
                (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
            }
        }
        return Math.Max(right - left, bottom - top) < width * 0.35;
    }

    // WPF's own conversion drops the transparency.
    private static BitmapSource? Convert(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out var details) == 0) return null;
        int width = details.Width, height = Math.Abs(details.Height);
        var header = new BITMAPINFOHEADER
        {
            Size = Marshal.SizeOf<BITMAPINFOHEADER>(), Width = width, Height = -height, Planes = 1, BitCount = 32,
        };
        var pixels = new byte[width * height * 4];
        IntPtr screen = GetDC(IntPtr.Zero);
        try { if (GetDIBits(screen, bitmap, 0, (uint)height, pixels, ref header, 0) == 0) return null; }
        finally { ReleaseDC(IntPtr.Zero, screen); }

        var icon = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        icon.Freeze();
        return icon;
    }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid type, out IShellItemImageFactory item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObject(IntPtr item, int size, out BITMAP details);
    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] pixels, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
}
