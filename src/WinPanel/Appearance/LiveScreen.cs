using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WinPanel.Appearance;

/// <summary>
/// Keeps a picture of a part of a display up to date, for as long as it lives. The picture only changes when that part
/// does, so a still screen costs nothing. It stays in memory only.
/// </summary>
public sealed class LiveScreen : IDisposable
{
    private const int ShortestFrame = 15, RetryAfter = 1000; // in milliseconds

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly ManualResetEventSlim _stop = new();
    private readonly AutoResetEvent _isDrawn = new(false);
    private readonly WriteableBitmap _picture;
    private readonly Int32Rect _area;
    private bool _isShown;

    /// <summary>Raised once, when the picture has something in it.</summary>
    public event Action<ImageSource>? Ready;

    /// <summary>Raised if it can't work on this display.</summary>
    public event Action? Failed;

    /// <param name="area">In pixels, on the whole desktop. Leave the window that shows it out of pictures first.</param>
    public LiveScreen(string monitor, Int32Rect area)
    {
        _area = area;
        _picture = new WriteableBitmap(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null);
        new Thread(() => Run(monitor)) { IsBackground = true, Name = "Live screen" }.Start();
    }

    private void Run(string monitor)
    {
        while (!_stop.IsSet)
        {
            try
            {
                using var screen = new ScreenCopy(monitor, _area);
                Follow(screen);
            }
            catch (COMException) { _stop.Wait(RetryAfter); } // locked, a permission prompt, or another resolution
            catch (UnauthorizedAccessException) { _stop.Wait(RetryAfter); }
            catch (Exception e) when (e is NotSupportedException or NotImplementedException or InvalidCastException)
            {
                _dispatcher.BeginInvoke(() => { if (!_stop.IsSet) Failed?.Invoke(); });
                return;
            }
        }
    }

    private void Follow(ScreenCopy screen)
    {
        byte[] shown = new byte[screen.Stride * _area.Height], next = new byte[shown.Length];
        bool isFirst = true;
        var time = new Stopwatch();
        while (!_stop.IsSet)
        {
            time.Restart();
            // Drawing the dock also counts as a change of the display, so the pixels decide.
            if (!screen.Read(next, milliseconds: 100) || (!isFirst && next.AsSpan().SequenceEqual(shown))) continue;
            isFirst = false;
            (shown, next) = (next, shown);
            var pixels = shown;
            _dispatcher.BeginInvoke(DispatcherPriority.Render, () => Draw(pixels, screen.Stride));
            // Waiting keeps frames from piling up when the panel is busy.
            while (!_isDrawn.WaitOne(100) && !_stop.IsSet) { }
            int rest = ShortestFrame - (int)time.ElapsedMilliseconds;
            if (rest > 0) _stop.Wait(rest);
        }
    }

    private void Draw(byte[] pixels, int stride)
    {
        if (!_stop.IsSet)
        {
            _picture.WritePixels(new Int32Rect(0, 0, _area.Width, _area.Height), pixels, stride, 0);
            if (!_isShown) Ready?.Invoke(_picture);
            _isShown = true;
        }
        _isDrawn.Set();
    }

    public void Dispose() => _stop.Set();
}
