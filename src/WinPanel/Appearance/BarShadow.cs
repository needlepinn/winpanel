using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Appearance;

/// <summary>A soft shadow below a bar, on the windows behind it. Clicks go through.</summary>
public sealed class BarShadow : Window
{
    private readonly Border _shade = new() { Opacity = 0 };
    private readonly IntPtr _bar;
    private readonly HwndSource _barSource;
    private double _size, _strength;
    private bool _isPlacing;

    /// <param name="bar">Its handle must exist.</param>
    public BarShadow(Window bar)
    {
        _bar = new WindowInteropHelper(bar).Handle;
        _barSource = HwndSource.FromHwnd(_bar)!;
        (WindowStyle, ResizeMode, AllowsTransparency) = (WindowStyle.None, ResizeMode.NoResize, true);
        (ShowInTaskbar, ShowActivated, Topmost, Focusable) = (false, false, true, false);
        (Background, Content) = (Brushes.Transparent, _shade);
        // Fades out slowly at the end, like a real shadow.
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (int i = 0; i <= 8; i++)
        {
            double left = 1 - i / 8.0;
            fade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(255 * left * left), 0, 0, 0), i / 8.0));
        }
        _shade.Background = fade;
        _barSource.AddHook(WatchBar);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        const long letClicksThrough = 0x20;
        IntPtr handle = new WindowInteropHelper(this).Handle;
        SetWindowLongPtr(handle, GWL_EXSTYLE, new IntPtr(GetWindowLongPtr(handle, GWL_EXSTYLE).ToInt64()
            | letClicksThrough | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
    }

    /// <param name="strength">How dark it is next to the bar, in percent. 0 means no shadow.</param>
    /// <param name="size">How far it reaches.</param>
    public void Update(double strength, double size)
    {
        strength = Math.Clamp(strength, 0, 100) / 100;
        size = Math.Clamp(size, 1, 100);
        bool isNew = strength > 0 && !IsVisible;
        if (isNew) Show();
        if (isNew || size != _size)
        {
            _size = size;
            Place();
        }
        if (strength == _strength) return;
        _strength = strength;
        Motion.To(_shade, OpacityProperty, strength, 160);
    }

    private IntPtr WatchBar(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WM_WINDOWPOSCHANGED || _isPlacing || !IsVisible) return IntPtr.Zero;
        _isPlacing = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            _isPlacing = false;
            Place();
        });
        return IntPtr.Zero;
    }

    private void Place()
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || !GetWindowRect(_bar, out var bar)) return;
        double scale = VisualTreeHelper.GetDpi(_barSource.RootVisual).DpiScaleY;
        // Right below the bar in the stack too, so popups stay in front of it.
        SetWindowPos(handle, _bar, bar.Left, bar.Bottom, bar.Right - bar.Left, (int)Math.Round(_size * scale), SWP_NOACTIVATE);
    }

    protected override void OnClosed(EventArgs e)
    {
        _barSource.RemoveHook(WatchBar);
        base.OnClosed(e);
    }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT area);
}
