using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinPanel.Appearance;

/// <summary>Takes the pictures that liquid glass shows. They stay in memory only.</summary>
public static class ScreenPicture
{
    /// <summary>Leaves a window out of pictures of the screen, or puts it back.</summary>
    public static void Hide(Window window, bool hide = true)
    {
        SetHidden(window, hide);
        if (hide) DwmFlush();
    }

    public static void WaitForScreen() => DwmFlush();

    /// <param name="area">In pixels.</param>
    public static BitmapSource Take(Int32Rect area)
    {
        IntPtr screen = GetDC(IntPtr.Zero), memory = CreateCompatibleDC(screen);
        IntPtr bitmap = CreateCompatibleBitmap(screen, area.Width, area.Height), previous = SelectObject(memory, bitmap);
        try
        {
            const int copy = 0x00CC0020;
            BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, copy);
            SelectObject(memory, previous);
            var picture = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero,
                Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr32, null, 0);
            picture.Freeze();
            return picture;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private static void SetHidden(Window window, bool hide)
    {
        const uint normal = 0, excludeFromCapture = 0x11;
        SetWindowDisplayAffinity(new WindowInteropHelper(window).Handle, hide ? excludeFromCapture : normal);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height,
        IntPtr source, int sourceX, int sourceY, int operation);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);
}
