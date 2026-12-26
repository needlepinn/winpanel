using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinPanel.Appearance;

/// <summary>
/// Puts Windows' acrylic or mica behind a borderless window, or makes its background clear.
/// The window must not use AllowsTransparency, and its handle must exist.
/// </summary>
public sealed class WindowMaterial
{
    private const int GWL_STYLE = -16;
    private const long WS_CAPTION = 0xC00000, WS_SYSMENU = 0x80000;
    private const int WM_NCCALCSIZE = 0x83, WM_NCACTIVATE = 0x86;
    private const int DarkMode = 20, Corners = 33, BorderColor = 34, BackdropType = 38; // DWMWINDOWATTRIBUTE

    private readonly IntPtr _hwnd;
    private bool _hasMaterial;

    public WindowMaterial(Window window)
    {
        _hwnd = new WindowInteropHelper(window).Handle;
        var source = HwndSource.FromHwnd(_hwnd)!;
        source.CompositionTarget.BackgroundColor = Colors.Transparent;
        source.AddHook(WndProc);
    }

    /// <param name="radius">Wanted corner radius. Windows only has square, small and large corners.</param>
    public void Set(PanelStyle style, double radius)
    {
        _hasMaterial = style.IsWindowsMaterial();

        // Windows only draws these materials behind windows that have a caption, so there is one.
        // WM_NCCALCSIZE below gives it no room.
        long current = GetWindowLongPtr(_hwnd, GWL_STYLE).ToInt64();
        long wanted = _hasMaterial ? (current | WS_CAPTION) & ~WS_SYSMENU : current & ~WS_CAPTION;
        SetWindowLongPtr(_hwnd, GWL_STYLE, new IntPtr(wanted));

        int frame = style == PanelStyle.Opaque ? 0 : -1;
        var margins = new MARGINS { Left = frame, Right = frame, Top = frame, Bottom = frame };
        DwmExtendFrameIntoClientArea(_hwnd, ref margins);

        const int none = 1, mica = 2, acrylic = 3, square = 1, large = 2, small = 3, noBorder = unchecked((int)0xFFFFFFFE);
        SetAttribute(DarkMode, PanelStyles.IsLight ? 0 : 1);
        SetAttribute(BackdropType, style switch
        {
            PanelStyle.Mica => mica,
            PanelStyle.Acrylic => acrylic,
            _ => none,
        });
        SetAttribute(Corners, radius switch { < 2 => square, < 6 => small, _ => large });
        if (radius < 2) SetAttribute(BorderColor, noBorder);

        const uint frameChanged = 0x20, noMoveSizeOrderOrFocus = 0x1 | 0x2 | 0x4 | 0x10;
        SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0, frameChanged | noMoveSizeOrderOrFocus);
        KeepMaterialAlive();
    }

    /// <summary>Call after showing the window. Windows turns the material gray on inactive windows.</summary>
    public void KeepMaterialAlive()
    {
        if (_hasMaterial) SendMessage(_hwnd, WM_NCACTIVATE, new IntPtr(1), IntPtr.Zero);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (!_hasMaterial) return IntPtr.Zero;
        switch (msg)
        {
            case WM_NCCALCSIZE when wParam != IntPtr.Zero:
                handled = true; // the content fills the whole window
                return IntPtr.Zero;
            case WM_NCACTIVATE:
                handled = true;
                return DefWindowProc(hwnd, msg, new IntPtr(1), new IntPtr(-1)); // always look active
        }
        return IntPtr.Zero;
    }

    private void SetAttribute(int attribute, int value) =>
        DwmSetWindowAttribute(_hwnd, attribute, ref value, sizeof(int));

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS margins);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
