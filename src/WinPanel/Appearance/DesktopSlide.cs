using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinPanel.AppDock;
using WinPanel.Docking;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Appearance;

/// <summary>
/// Slides from one desktop to another, on every display. Windows only does that for the desktop beside
/// the current one, so this covers the screen with a picture of the old desktop while Windows switches,
/// and then moves a picture of the new one in. The bar, the dock and the taskbar stay where they are.
/// The pictures stay in memory only, until the slide ends.
/// </summary>
public sealed class DesktopSlide
{
    private const int Milliseconds = 320;

    private List<Cover> _covers = [];

    /// <summary>Makes the first slide start as fast as the others.</summary>
    public void Warm()
    {
        Prepare();
        End();
    }

    private void Prepare()
    {
        var areas = Monitors.List().Select(monitor => WithoutTaskbar(monitor.Area)).ToList();
        if (!areas.SequenceEqual(_covers.Select(cover => cover.Area)))
        {
            Close();
            _covers = areas.Select(area => new Cover(area)).ToList();
        }
        var pictures = ScreenPicture.TakeBehindPanel(areas);
        for (int i = 0; i < _covers.Count; i++) _covers[i].Prepare(pictures[i]);
    }

    /// <summary>Covers the screen with a picture of itself.</summary>
    public async Task CoverAsync()
    {
        Prepare();
        await NextFrameAsync(); // draws them
        await NextFrameAsync();
        ScreenPicture.WaitForScreen();
        IntPtr lowest = FindLowestBar();
        foreach (var cover in _covers) cover.Reveal(lowest);
    }

    /// <summary>Moves the desktop that is there now in.</summary>
    /// <param name="stop">Ends the slide early.</param>
    public async Task SlideAsync(bool toRight, Task stop)
    {
        var pictures = ScreenPicture.TakeBehindPanel(_covers.Select(cover => cover.Area));
        var slides = _covers.Select((cover, i) => cover.SlideAsync(pictures[i], toRight)).ToList();
        await Task.WhenAny(Task.WhenAll(slides), stop, Task.Delay(Milliseconds * 3));
        ScreenPicture.WaitForScreen(); // shows the last step
    }

    /// <summary>Uncovers the screen.</summary>
    public void End()
    {
        foreach (var cover in _covers) cover.Clear();
    }

    public void Close()
    {
        foreach (var cover in _covers) cover.Close();
        _covers = [];
    }

    private static Task NextFrameAsync()
    {
        var done = new TaskCompletionSource();
        CompositionTarget.Rendering += OnRendering;
        return done.Task;

        void OnRendering(object? sender, EventArgs e)
        {
            CompositionTarget.Rendering -= OnRendering;
            done.TrySetResult();
        }
    }

    // The taskbar is see-through, and would show the slide behind it.
    private static Int32Rect WithoutTaskbar(RECT area)
    {
        foreach (IntPtr window in FindBars(taskbars: true))
        {
            GetWindowRect(window, out var bar);
            bool isAtBottom = bar.Left < area.Right && bar.Right > area.Left && bar.Top > (area.Top + area.Bottom) / 2 && bar.Top < area.Bottom;
            if (isAtBottom) area.Bottom = bar.Top;
        }
        return new Int32Rect(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);
    }

    private static IntPtr FindLowestBar() => FindBars(taskbars: false).LastOrDefault();

    /// <summary>The bars that stay in front of other windows, from the highest to the lowest.</summary>
    private static List<IntPtr> FindBars(bool taskbars)
    {
        const long topmost = 0x8;
        var own = Application.Current.Windows.OfType<Window>().Where(window => window is PanelWindow or DockWindow)
            .Select(window => new WindowInteropHelper(window).Handle).ToHashSet();
        var found = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || (GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64() & topmost) == 0) return true;
            var name = new StringBuilder(32);
            GetClassName(window, name, name.Capacity);
            if (name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" || (!taskbars && own.Contains(window))) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>The window over one display.</summary>
    private sealed class Cover : Window
    {
        private readonly Image _old = new() { Stretch = Stretch.Fill }, _new = new() { Stretch = Stretch.Fill };
        private readonly TranslateTransform _move = new();
        private readonly IntPtr _handle;

        public Int32Rect Area { get; }

        public Cover(Int32Rect area)
        {
            Area = area;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = ShowActivated = false;
            Topmost = true;
            Background = Brushes.Black;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Content = new Canvas { Children = { _old, _new }, RenderTransform = _move };

            _handle = new WindowInteropHelper(this).EnsureHandle();
            long style = GetWindowLongPtr(_handle, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr(_handle, GWL_EXSTYLE, new IntPtr(style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)); // tool windows are on every desktop
            const int transitionsDisabled = 3, corners = 33, square = 1;
            Set(transitionsDisabled, 1);
            Set(corners, square);
            IsCloaked = true;
            ScreenPicture.Hide(this); // so that pictures show the desktop behind it
        }

        public void Prepare(ImageSource picture)
        {
            _move.BeginAnimation(TranslateTransform.XProperty, null);
            _old.Source = picture;
            _new.Source = null;
            Show();
            // Twice, because Windows resizes it when it moves to a display with another scale.
            Place(HWND_TOPMOST);
            Place(HWND_TOPMOST);
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            _old.Width = _new.Width = Area.Width / scale;
            _old.Height = _new.Height = Area.Height / scale;
        }

        /// <param name="above">The window that stays in front of this one.</param>
        public void Reveal(IntPtr above)
        {
            if (above != IntPtr.Zero) Place(above);
            IsCloaked = false;
        }

        public Task SlideAsync(ImageSource picture, bool toRight)
        {
            var done = new TaskCompletionSource();
            _new.Source = picture;
            Canvas.SetLeft(_new, toRight ? _new.Width : -_new.Width);
            var slide = new DoubleAnimation(toRight ? -_new.Width : _new.Width, TimeSpan.FromMilliseconds(Milliseconds))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            slide.Completed += (_, _) => done.TrySetResult();
            _move.BeginAnimation(TranslateTransform.XProperty, slide);
            return done.Task;
        }

        public void Clear()
        {
            IsCloaked = true;
            Hide();
            _old.Source = _new.Source = null;
        }

        private bool IsCloaked { set => Set(13, value ? 1 : 0); }

        private void Set(int attribute, int value) => DwmSetWindowAttribute(_handle, attribute, ref value, sizeof(int));

        private void Place(IntPtr after) => SetWindowPos(_handle, after, Area.X, Area.Y, Area.Width, Area.Height, SWP_NOACTIVATE);
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT area);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
