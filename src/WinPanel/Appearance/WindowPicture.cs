using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Appearance;

/// <summary>
/// Takes a picture of a window, also of one that is minimized or behind others. Windows keeps what a minimized window last showed,
/// for previews such as the ones in Alt+Tab. This puts such a preview in a window that nobody sees, and copies that one.
/// The picture stays in memory only.
/// </summary>
internal sealed class WindowPicture : IDisposable
{
    private readonly IntPtr _host;

    public WindowPicture()
    {
        const uint popup = 0x80000000, black = 0x4;
        const int cloak = 13, transitionsDisabled = 3;
        _host = CreateWindowEx((uint)(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE), "Static", "", popup | black, 0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        int on = 1;
        DwmSetWindowAttribute(_host, cloak, ref on, sizeof(int));
        DwmSetWindowAttribute(_host, transitionsDisabled, ref on, sizeof(int));
    }

    /// <returns>Null if Windows has nothing to show.</returns>
    public BitmapSource? Take(IntPtr window)
    {
        using var preview = WindowPreview.Create(_host, window);
        if (preview is not { Width: > 0, Height: > 0 }) return null;
        const uint show = 0x40, hide = 0x80;
        SetWindowPos(_host, HWND_BOTTOM, 0, 0, preview.Width, preview.Height, SWP_NOACTIVATE | show);
        preview.Show(new RECT { Right = preview.Width, Bottom = preview.Height });
        ScreenPicture.WaitForScreen(); // Windows only adds the preview with its next frame
        try { return Copy(preview.Width, preview.Height); }
        finally { SetWindowPos(_host, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | hide); }
    }

    private BitmapSource? Copy(int width, int height)
    {
        IntPtr memory = CreateCompatibleDC(IntPtr.Zero);
        var details = new BITMAPINFO { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
        IntPtr bitmap = CreateDIBSection(memory, ref details, 0, out IntPtr pixels, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero)
        {
            DeleteDC(memory);
            return null;
        }
        IntPtr previous = SelectObject(memory, bitmap);
        try
        {
            const uint everything = 2; // also what the graphics card drew
            if (!PrintWindow(_host, memory, everything)) return null;
            var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * height * 4, width * 4);
            picture.Freeze();
            return picture;
        }
        finally
        {
            SelectObject(memory, previous);
            DeleteObject(bitmap);
            DeleteDC(memory);
        }
    }

    public void Dispose() => DestroyWindow(_host);

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, ResolutionX, ResolutionY, Colors, ImportantColors, Palette;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
    private static extern IntPtr CreateWindowEx(uint extended, string type, string title, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO details, uint colors, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

/// <summary>A live preview of a window inside another window, like the ones in Alt+Tab.</summary>
internal sealed class WindowPreview : IDisposable
{
    private readonly IntPtr _handle;

    public int Width { get; }
    public int Height { get; }

    private WindowPreview(IntPtr handle)
    {
        _handle = handle;
        if (DwmQueryThumbnailSourceSize(handle, out var size) == 0) (Width, Height) = (size.Width, size.Height);
    }

    /// <param name="target">A window of this app.</param>
    public static WindowPreview? Create(IntPtr target, IntPtr window) =>
        DwmRegisterThumbnail(target, window, out IntPtr handle) == 0 ? new WindowPreview(handle) : null;

    /// <summary>How large a preview of a window is in pixels, or nothing if Windows can't show it.</summary>
    /// <param name="target">A window of this app.</param>
    public static (int Width, int Height) SizeOf(IntPtr target, IntPtr window)
    {
        using var preview = Create(target, window);
        return preview is null ? default : (preview.Width, preview.Height);
    }

    /// <param name="place">In pixels of the window that shows it.</param>
    public void Show(RECT place)
    {
        const uint hasPlace = 0x1, hasOpacity = 0x4, hasVisible = 0x8;
        var properties = new THUMBNAIL { Flags = hasPlace | hasOpacity | hasVisible, Place = place, Opacity = 255, IsVisible = 1 };
        DwmUpdateThumbnailProperties(_handle, ref properties);
    }

    public void Dispose() => DwmUnregisterThumbnail(_handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct THUMBNAIL
    {
        public uint Flags;
        public RECT Place, Source;
        public byte Opacity;
        public int IsVisible, IsOnlyClient;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr target, IntPtr source, out IntPtr preview);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr preview);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr preview, out SIZE size);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr preview, ref THUMBNAIL properties);
}
