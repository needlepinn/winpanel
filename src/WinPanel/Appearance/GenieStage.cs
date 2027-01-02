using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Appearance;

/// <summary>A see-through window over a whole display, where windows flow into the dock. Clicks go through.</summary>
internal sealed class GenieStage : IDisposable
{
    private readonly HwndSource _source;
    private readonly Canvas _canvas = new();
    private readonly RECT _area;
    private int _users;

    /// <param name="area">The display, in pixels.</param>
    public GenieStage(RECT area)
    {
        const int popup = unchecked((int)0x80000000), topmost = 0x8, letClicksThrough = 0x20, layered = 0x80000;
        _area = area;
        _source = new HwndSource(new HwndSourceParameters("WinPanel genie")
        {
            WindowStyle = popup,
            ExtendedWindowStyle = topmost | letClicksThrough | layered | (int)WS_EX_TOOLWINDOW | (int)WS_EX_NOACTIVATE,
            PositionX = area.Left, PositionY = area.Top, Width = area.Right - area.Left, Height = area.Bottom - area.Top,
        });
        _source.AddHook(KeepLayered);
        SetWindowLongPtr(Handle, GWL_EXSTYLE, GetWindowLongPtr(Handle, GWL_EXSTYLE) | layered);
        _source.CompositionTarget!.BackgroundColor = Colors.Transparent;
        var frame = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 }; // lets what is behind it through
        DwmExtendFrameIntoClientArea(Handle, ref frame);
        const uint useAlpha = 2;
        SetLayeredWindowAttributes(Handle, 0, 255, useAlpha);
        const int transitionsDisabled = 3, corners = 33;
        SetAttribute(transitionsDisabled, 1);
        SetAttribute(corners, 1); // square
        Cloak(true);
        _source.RootVisual = _canvas;
        const uint show = 0x40;
        SetWindowPos(Handle, HWND_TOPMOST, area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top, SWP_NOACTIVATE | show);
    }

    // WPF takes this style away, and without it the stage would catch every click while a window flows. A dock below it would even think
    // that the pointer had left, and hide.
    private static IntPtr KeepLayered(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int styleChanging = 0x7C, layered = 0x80000;
        if (message != styleChanging || wParam.ToInt32() != GWL_EXSTYLE) return IntPtr.Zero;
        // The old style comes first, and then the new one.
        Marshal.WriteInt32(lParam, sizeof(int), Marshal.ReadInt32(lParam, sizeof(int)) | layered);
        handled = true;
        return IntPtr.Zero;
    }

    public IntPtr Handle => _source.Handle;
    public double Scale => _source.CompositionTarget!.TransformToDevice.M11;

    /// <summary>Shows the stage, right below the dock.</summary>
    public void Open(IntPtr dock)
    {
        _users++;
        Raise(dock);
        Cloak(false);
    }

    public void Raise(IntPtr dock)
    {
        const long topmost = 0x8;
        const uint keepPlace = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE;
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, keepPlace);
        // The dock goes behind fullscreen apps.
        if ((GetWindowLongPtr(dock, GWL_EXSTYLE).ToInt64() & topmost) != 0) SetWindowPos(Handle, dock, 0, 0, 0, 0, keepPlace);
    }

    /// <summary>Hides it when nothing else needs it.</summary>
    public void Close()
    {
        if (--_users == 0) Cloak(true);
    }

    public void Add(GenieFlow flow)
    {
        Canvas.SetLeft(flow, (flow.Area.X - _area.Left) / Scale);
        Canvas.SetTop(flow, (flow.Area.Y - _area.Top) / Scale);
        _canvas.Children.Add(flow);
    }

    public void Remove(GenieFlow flow) => _canvas.Children.Remove(flow);

    /// <param name="place">In pixels of the desktop.</param>
    public RECT ToStage(RECT place) =>
        new() { Left = place.Left - _area.Left, Top = place.Top - _area.Top, Right = place.Right - _area.Left, Bottom = place.Bottom - _area.Top };

    private void Cloak(bool isHidden)
    {
        const int cloak = 13;
        SetAttribute(cloak, isHidden ? 1 : 0);
    }

    private void SetAttribute(int attribute, int value) => DwmSetWindowAttribute(Handle, attribute, ref value, sizeof(int));

    public void Dispose() => _source.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint color, byte alpha, uint use);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref MARGINS margins);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
