using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using WinPanel.AppDock;
using WinPanel.Docking;
using WinPanel.Services;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Appearance;

/// <summary>
/// Slides from one desktop to another, on every display. Windows only does that for the desktop beside the current one.
/// This covers the screen with live previews of the windows on both desktops, like the ones in Alt+Tab, and moves those
/// while Windows switches behind them. It takes no pictures of windows, so it starts right away.
/// The bar, the dock and the taskbar stay where they are.
/// </summary>
public sealed class DesktopSlide : IDisposable
{
    private const double Milliseconds = 320;

    private readonly record struct Preview(IntPtr Handle, RECT Place, RECT Source, int Side, int Width);

    private readonly List<(IntPtr Window, RECT Area)> _covers = [];
    private readonly List<Preview> _previews = [];
    private volatile bool _isStopped;
    private Task _motion = Task.CompletedTask;

    /// <summary>Covers the screen and starts to move. Returns false when it can't.</summary>
    public bool Start(Guid from, Guid to, bool toRight, Wallpapers wallpapers)
    {
        IntPtr oldWallpaper = wallpapers.Find(from, to), newWallpaper = wallpapers.Find(to, from);
        if (oldWallpaper == IntPtr.Zero || newWallpaper == IntPtr.Zero) return false;

        var areas = Monitors.List().Select(monitor => WithoutTaskbar(monitor.Area)).ToList();
        while (_covers.Count < areas.Count) _covers.Add((CreateCover(), default));
        var windows = FindWindows(from, to);
        int left = SystemMetric(76), top = SystemMetric(77);
        int side = toRight ? 1 : -1;
        IntPtr lowestBar = FindBars(taskbars: false).LastOrDefault();
        for (int i = 0; i < areas.Count; i++)
        {
            var (cover, area) = (_covers[i].Window, areas[i]);
            _covers[i] = (cover, area);
            Cloak(cover, true);
            const uint show = 0x40;
            Place(HWND_TOPMOST);
            if (lowestBar != IntPtr.Zero) Place(lowestBar);

            var whole = new RECT { Right = area.Right - area.Left, Bottom = area.Bottom - area.Top };
            var part = new RECT { Left = area.Left - left, Top = area.Top - top, Right = area.Right - left, Bottom = area.Bottom - top };
            Add(oldWallpaper, whole, part, 0);
            Add(newWallpaper, whole, part, side);
            foreach (var (window, frame, desktop) in windows)
            {
                if (frame.Left >= area.Right || frame.Right <= area.Left || frame.Top >= area.Bottom || frame.Bottom <= area.Top) continue;
                Add(window, new RECT { Left = frame.Left - area.Left, Top = frame.Top - area.Top, Right = frame.Right - area.Left, Bottom = frame.Bottom - area.Top },
                    default, desktop == to ? side : 0);
            }

            void Place(IntPtr after) => SetWindowPos(cover, after, area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top, SWP_NOACTIVATE | show);

            void Add(IntPtr window, RECT place, RECT source, int position)
            {
                if (DwmRegisterThumbnail(cover, window, out IntPtr handle) == 0)
                    _previews.Add(new Preview(handle, place, source, position * whole.Right, whole.Right));
            }
        }
        Move(0, isFirst: true);
        for (int i = 0; i < areas.Count; i++) Cloak(_covers[i].Window, false);
        ScreenPicture.WaitForScreen(); // before the desktop behind it changes

        _isStopped = false;
        _motion = Task.Factory.StartNew(() => Run(-side), TaskCreationOptions.LongRunning);
        return true;
    }

    /// <summary>Waits until the slide ends, or until it is no longer wanted.</summary>
    public Task FinishAsync(Task stop) => Task.WhenAny(_motion, stop);

    /// <summary>Uncovers the screen.</summary>
    public async Task EndAsync()
    {
        _isStopped = true;
        await _motion;
        foreach (var (window, _) in _covers) Hide(window);
        foreach (var preview in _previews) DwmUnregisterThumbnail(preview.Handle);
        _previews.Clear();
    }

    // On its own thread, so that nothing else can make it stutter.
    private void Run(int direction)
    {
        const double longestStep = 18;
        var time = Stopwatch.StartNew();
        double last = 0, played = 0;
        while (played < Milliseconds && !_isStopped)
        {
            if (DwmFlush() != 0) Thread.Sleep(10); // waits for the next frame
            // Windows draws nothing for a moment while it switches. The slide then waits instead of skipping ahead,
            // and it starts gently so that this hardly shows.
            double now = time.Elapsed.TotalMilliseconds;
            played = Math.Min(Milliseconds, played + Math.Min(now - last, longestStep));
            last = now;
            double moved = 1 - Math.Pow(1 - Math.Pow(played / Milliseconds, 1.5), 3);
            Move(direction * moved);
        }
        DwmFlush();
    }

    /// <param name="progress">From 0 to 1 or -1, in widths of the display.</param>
    private void Move(double progress, bool isFirst = false)
    {
        const uint place = 0x1, source = 0x2, opacity = 0x4, visible = 0x8, onlyClient = 0x10;
        foreach (var preview in _previews)
        {
            int x = preview.Side + (int)Math.Round(progress * preview.Width);
            var properties = new THUMBNAIL
            {
                Flags = place | (isFirst ? opacity | visible | onlyClient | (preview.Source.Right > 0 ? source : 0) : 0),
                Place = new RECT { Left = preview.Place.Left + x, Top = preview.Place.Top, Right = preview.Place.Right + x, Bottom = preview.Place.Bottom },
                Source = preview.Source, Opacity = 255, IsVisible = 1,
            };
            DwmUpdateThumbnailProperties(preview.Handle, ref properties);
        }
    }

    /// <summary>The windows on both desktops, from the lowest to the highest.</summary>
    private static List<(IntPtr Window, RECT Frame, Guid Desktop)> FindWindows(Guid from, Guid to)
    {
        var manager = (IVirtualDesktopManager)new VirtualDesktopManager();
        var found = new List<(IntPtr, RECT, Guid)>();
        EnumWindows((window, _) =>
        {
            const int frameBounds = 9, cloaked = 14, cloakedByShell = 2;
            const uint rootOwner = 3;
            if (!IsWindowVisible(window) || IsIconic(window)) return true;
            if (manager.GetWindowDesktopId(window, out Guid desktop) != 0
                && manager.GetWindowDesktopId(GetAncestor(window, rootOwner), out desktop) != 0) return true;
            if (desktop != from && desktop != to) return true;
            // Windows hides the ones on other desktops, and also Store apps that are asleep.
            DwmGetWindowAttribute(window, cloaked, out int reason, sizeof(int));
            if (reason != (desktop == from ? 0 : cloakedByShell) || IsAsleep(window)) return true;
            if (DwmGetWindowAttribute(window, frameBounds, out RECT frame, Marshal.SizeOf<RECT>()) == 0) found.Add((window, frame, desktop));
            return true;
        }, IntPtr.Zero);
        found.Reverse();
        return found;
    }

    private static bool IsAsleep(IntPtr window)
    {
        const string content = "Windows.UI.Core.CoreWindow";
        string type = ClassName(window);
        return type == content || (type == "ApplicationFrameWindow" && FindWindowEx(window, IntPtr.Zero, content, null) == IntPtr.Zero);
    }

    private static string ClassName(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    // The taskbar is see-through, and would show the slide behind it.
    private static RECT WithoutTaskbar(RECT area)
    {
        foreach (IntPtr window in FindBars(taskbars: true))
        {
            GetWindowRect(window, out var bar);
            bool isAtBottom = bar.Left < area.Right && bar.Right > area.Left && bar.Top > (area.Top + area.Bottom) / 2 && bar.Top < area.Bottom;
            if (isAtBottom) area.Bottom = bar.Top;
        }
        return area;
    }

    /// <summary>The bars that stay in front of other windows, from the highest to the lowest.</summary>
    private static List<IntPtr> FindBars(bool taskbars)
    {
        const long topmost = 0x8;
        var own = Application.Current.Windows.OfType<Window>().Where(window => window is PanelWindow or DockWindow or BarShadow)
            .Select(window => new WindowInteropHelper(window).Handle).ToHashSet();
        var found = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || (GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64() & topmost) == 0) return true;
            if (ClassName(window) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" || (!taskbars && own.Contains(window))) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static IntPtr CreateCover()
    {
        const uint topmost = 0x8, popup = 0x80000000, black = 0x4;
        const int transitionsDisabled = 3, corners = 33;
        const uint excludeFromCapture = 0x11;
        // Tool windows are on every desktop.
        IntPtr window = CreateWindowEx(topmost | (uint)WS_EX_TOOLWINDOW | (uint)WS_EX_NOACTIVATE, "Static", "", popup | black,
            0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        int on = 1; // also means square corners
        DwmSetWindowAttribute(window, transitionsDisabled, ref on, sizeof(int));
        DwmSetWindowAttribute(window, corners, ref on, sizeof(int));
        SetWindowDisplayAffinity(window, excludeFromCapture); // liquid glass takes pictures of what is behind it
        return window;
    }

    private static void Hide(IntPtr window)
    {
        const int hide = 0;
        Cloak(window, true);
        ShowWindow(window, hide);
    }

    private static void Cloak(IntPtr window, bool isHidden)
    {
        const int cloak = 13;
        int value = isHidden ? 1 : 0;
        DwmSetWindowAttribute(window, cloak, ref value, sizeof(int));
    }

    public void Dispose()
    {
        _isStopped = true;
        foreach (var (window, _) in _covers) DestroyWindow(window);
        _covers.Clear();
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct THUMBNAIL
    {
        public uint Flags;
        public RECT Place, Source;
        public byte Opacity;
        public int IsVisible, IsOnlyClient;
    }

    [DllImport("user32.dll", EntryPoint = "GetSystemMetrics")] private static extern int SystemMetric(int index);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT area);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint kind);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowExW")]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
    private static extern IntPtr CreateWindowEx(uint extended, string type, string title, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out RECT value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr target, IntPtr source, out IntPtr preview);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr preview);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr preview, ref THUMBNAIL properties);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
}
