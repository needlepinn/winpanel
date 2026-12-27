using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using WinPanel.Appearance;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Docking;

/// <summary>
/// Docks a window to the top or bottom edge of a monitor as a Windows AppBar, so
/// maximized windows leave room for it. Drops behind fullscreen apps on that monitor.
/// </summary>
public sealed class EdgeBar : IDisposable
{
    private readonly Window _window;
    private readonly string _monitor;
    private readonly FullscreenWatcher _fullscreen;
    private readonly int _edge;
    private double _height;
    private double _overflow;
    private bool _reservesSpace = true;
    private readonly HwndSource _source;
    private readonly IntPtr _hwnd;
    private readonly int _callbackMessage;
    private readonly int _taskbarCreatedMessage;
    private bool _registered;
    private bool _positioning;
    private IntPtr _snippingTool;

    /// <param name="window">A borderless window whose handle already exists.</param>
    /// <param name="monitor">Name of the monitor.</param>
    /// <param name="fullscreen">Tells when to make room for a fullscreen app.</param>
    /// <param name="height">Height to reserve, in device-independent units.</param>
    /// <param name="overflow">How far a bar at the bottom reaches over other windows.</param>
    public EdgeBar(Window window, string monitor, FullscreenWatcher fullscreen, double height, bool atBottom = false, double overflow = 0, bool reservesSpace = true)
    {
        _edge = atBottom ? ABE_BOTTOM : ABE_TOP;
        _overflow = overflow;
        _reservesSpace = reservesSpace;
        _window = window;
        _monitor = monitor;
        _height = height;
        _hwnd = new WindowInteropHelper(window).Handle;
        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException("Create the bar after the window handle exists.");

        _source = HwndSource.FromHwnd(_hwnd)!;
        _callbackMessage = RegisterWindowMessage("WinPanel.AppBarCallback");
        _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

        // Keep the bar out of Alt+Tab and never let it take focus from the active app.
        long style = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));

        _source.AddHook(WndProc);
        Register();
        _fullscreen = fullscreen;
        _fullscreen.Changed += CheckFullscreen;
        CheckFullscreen();
    }

    /// <summary>In device-independent units. Changing it moves other windows, so don't do it for every step of a slider.</summary>
    public double Height
    {
        set
        {
            if (_height == value) return;
            _height = value;
            Reposition();
        }
    }

    public void Resize(double height, double overflow, bool reservesSpace)
    {
        if (_height == height && _overflow == overflow && _reservesSpace == reservesSpace) return;
        bool mustRelease = _reservesSpace && !reservesSpace;
        (_height, _overflow, _reservesSpace) = (height, overflow, reservesSpace);
        if (!mustRelease || !_registered)
        {
            Reposition();
            return;
        }
        // There is no way to give up only the space.
        var data = NewData();
        SHAppBarMessage(ABM_REMOVE, ref data);
        Register();
    }

    public bool IsBehindFullscreen { get; private set; }

    /// <summary>Raised with true when a fullscreen app covers the bar, false when it ends.</summary>
    public event Action<bool>? FullscreenChanged;

    private APPBARDATA NewData() => new()
    {
        cbSize = Marshal.SizeOf<APPBARDATA>(),
        hWnd = _hwnd,
        uCallbackMessage = _callbackMessage,
        uEdge = _edge,
    };

    private void Register()
    {
        var data = NewData();
        _registered = SHAppBarMessage(ABM_NEW, ref data) != UIntPtr.Zero;
        Reposition();
    }

    private void Reposition()
    {
        if (_positioning) return;
        _positioning = true;
        try
        {
            if (Monitors.Find(_monitor) is not { } monitor) return; // just unplugged
            if (GetDpiForMonitor(monitor.Handle, 0, out _, out uint dpi) != 0) dpi = 96;
            int height = (int)Math.Round(_height * dpi / 96.0);

            var data = NewData();
            data.rc = monitor.Area;
            FitHeight();
            if (_registered)
            {
                SHAppBarMessage(ABM_QUERYPOS, ref data); // moves it off the taskbar
                FitHeight();
                if (_reservesSpace) SHAppBarMessage(ABM_SETPOS, ref data);
            }
            if (_edge == ABE_BOTTOM) data.rc.Top -= (int)Math.Round(_overflow * dpi / 96.0);

            SetWindowPos(_hwnd, Below,
                data.rc.Left, data.rc.Top, data.rc.Right - data.rc.Left, data.rc.Bottom - data.rc.Top,
                SWP_NOACTIVATE);

            void FitHeight()
            {
                if (_edge == ABE_TOP) data.rc.Bottom = data.rc.Top + height;
                else data.rc.Top = data.rc.Bottom - height;
            }
        }
        finally { _positioning = false; }
    }

    // Defer: Windows is still settling the monitor layout while these messages arrive.
    private void RepositionSoon() =>
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (_registered) Reposition();
        }));

    private void CheckFullscreen()
    {
        var monitor = Monitors.Find(_monitor);
        bool entering = monitor is not null && FullscreenWatcher.IsCovered(monitor.Handle);
        IntPtr snippingTool = monitor is null ? IntPtr.Zero : FullscreenWatcher.FindSnippingTool(monitor.Handle);
        bool isFullscreenChanged = IsBehindFullscreen != entering;
        if (!isFullscreenChanged && _snippingTool == snippingTool) return;

        if (_snippingTool != snippingTool)
        {
            ScreenReader.LeaveOut(_snippingTool, false);
            _snippingTool = snippingTool;
            if (snippingTool != IntPtr.Zero)
            {
                ScreenReader.LeaveOut(snippingTool); // it shows the panel again
                FullscreenWatcher.HandFocusTo(snippingTool);
            }
        }
        IsBehindFullscreen = entering;
        SetWindowPos(_hwnd, Below, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        if (isFullscreenChanged) FullscreenChanged?.Invoke(entering);
    }

    // Right below the Snipping Tool, the bar and its popups stay in the picture without covering the tool.
    private IntPtr Below => IsBehindFullscreen ? HWND_BOTTOM : _snippingTool != IntPtr.Zero ? _snippingTool : HWND_TOPMOST;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == _callbackMessage)
        {
            switch (wParam.ToInt32())
            {
                case ABN_POSCHANGED: RepositionSoon(); break;
                case ABN_FULLSCREENAPP: _fullscreen.CheckSoon(); break;
            }
            handled = true;
        }
        else if (msg == WM_MOUSEACTIVATE)
        {
            // WS_EX_NOACTIVATE alone doesn't stop this while an open flyout has the focus. The flyout would
            // lose it and close on mouse down, and then the click would open it again.
            handled = true;
            return new IntPtr(MA_NOACTIVATE);
        }
        else if (msg == _taskbarCreatedMessage)
        {
            // Explorer usually restarted and forgot every AppBar. Other bars can also send this while it still
            // knows this one, and then it would refuse to add it twice.
            var old = NewData();
            SHAppBarMessage(ABM_REMOVE, ref old);
            Register();
        }
        else if (_registered && !_positioning)
        {
            var data = NewData();
            switch (msg)
            {
                case WM_ACTIVATE: SHAppBarMessage(ABM_ACTIVATE, ref data); break;
                case WM_WINDOWPOSCHANGED: SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref data); break;
                case WM_DISPLAYCHANGE:
                case WM_DPICHANGED: RepositionSoon(); break;
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>Gives the reserved strip back to Windows.</summary>
    public void Dispose()
    {
        _fullscreen.Changed -= CheckFullscreen;
        if (!_registered) return;
        _registered = false;
        var data = NewData();
        SHAppBarMessage(ABM_REMOVE, ref data);
        _source.RemoveHook(WndProc);
    }
}
