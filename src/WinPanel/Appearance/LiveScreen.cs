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
    private readonly LiveDisplay _display;
    private readonly WriteableBitmap _picture;
    private bool _isShown;
    private volatile bool _isStopped;

    // Only the thread of the display uses these.
    internal ScreenCopy.Part? Part;
    internal byte[] Shown = [], Next = [];

    internal Int32Rect Area { get; }
    internal bool IsStopped => _isStopped;

    /// <summary>Raised once, when the picture has something in it.</summary>
    public event Action<ImageSource>? Ready;

    /// <summary>Raised if it can't work on this display.</summary>
    public event Action? Failed;

    /// <param name="area">In pixels, on the whole desktop. Leave the window that shows it out of pictures first.</param>
    public LiveScreen(string monitor, Int32Rect area)
    {
        Area = area;
        _picture = new WriteableBitmap(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null);
        _display = LiveDisplay.Of(monitor);
        _display.Add(this);
    }

    internal void Draw(byte[] pixels)
    {
        if (_isStopped) return;
        _picture.WritePixels(new Int32Rect(0, 0, Area.Width, Area.Height), pixels, Area.Width * 4, 0);
        if (!_isShown) Ready?.Invoke(_picture);
        _isShown = true;
    }

    internal void Fail()
    {
        if (!_isStopped) Failed?.Invoke();
    }

    public void Dispose()
    {
        _isStopped = true;
        _display.Remove(this);
    }
}

/// <summary>Reads a display for every <see cref="LiveScreen"/> on it, on a thread of its own that sleeps when there are none.</summary>
internal sealed class LiveDisplay
{
    private const int ShortestFrame = 15, RetryAfter = 1000; // in milliseconds

    private static readonly Dictionary<string, LiveDisplay> All = [];

    private readonly string _monitor;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly ManualResetEventSlim _isNeeded = new();
    private readonly AutoResetEvent _isDrawn = new(false);
    private readonly List<LiveScreen> _screens = []; // locked

    private LiveDisplay(string monitor) => _monitor = monitor;

    public static LiveDisplay Of(string monitor)
    {
        if (All.TryGetValue(monitor, out var display)) return display;
        display = All[monitor] = new LiveDisplay(monitor);
        new Thread(display.Run) { IsBackground = true, Name = "Live screen" }.Start();
        return display;
    }

    public void Add(LiveScreen screen)
    {
        lock (_screens) _screens.Add(screen);
        _isNeeded.Set();
    }

    public void Remove(LiveScreen screen)
    {
        lock (_screens) _screens.Remove(screen);
    }

    private void Run()
    {
        while (true)
        {
            _isNeeded.Wait();
            try
            {
                using var copy = new ScreenCopy(_monitor);
                Follow(copy);
            }
            // Locked, a permission prompt, or another resolution.
            catch (Exception e) when (e is COMException or UnauthorizedAccessException or ArgumentException) { Thread.Sleep(RetryAfter); }
            catch (Exception e) when (e is NotSupportedException or NotImplementedException or InvalidCastException)
            {
                foreach (var screen in Current()) Fail(screen);
            }
        }
    }

    private List<LiveScreen> Current()
    {
        lock (_screens)
        {
            if (_screens.Count == 0) _isNeeded.Reset();
            return _screens.ToList();
        }
    }

    private void Fail(LiveScreen screen)
    {
        Remove(screen);
        _dispatcher.BeginInvoke(screen.Fail);
    }

    private void Follow(ScreenCopy copy)
    {
        var followed = new Dictionary<ScreenCopy.Part, LiveScreen>();
        var time = new Stopwatch();
        while (true)
        {
            time.Restart();
            var screens = Current();
            if (screens.Count == 0) return;
            foreach (var (part, _) in followed.Where(pair => !screens.Contains(pair.Value)).ToList())
            {
                copy.Remove(part);
                followed.Remove(part);
            }
            var added = screens.Except(followed.Values).ToList();
            foreach (var screen in added)
            {
                try { followed.Add(screen.Part = copy.Add(screen.Area), screen); }
                catch (NotSupportedException) { Fail(screen); }
                screen.Shown = screen.Next = [];
            }
            if (added.Count > 0) copy.Restart();
            if (followed.Count == 0) continue;

            var changed = new List<(LiveScreen Screen, byte[] Pixels)>();
            foreach (var part in copy.Wait(milliseconds: 100))
            {
                var screen = followed[part];
                bool isFirst = screen.Shown.Length == 0;
                int size = screen.Area.Width * screen.Area.Height * 4;
                if (screen.Next.Length != size) screen.Next = new byte[size];
                copy.Read(part, screen.Next);
                // Drawing the panel also counts as a change of the display, so the pixels decide.
                if (!isFirst && screen.Next.AsSpan().SequenceEqual(screen.Shown)) continue;
                (screen.Shown, screen.Next) = (screen.Next, screen.Shown);
                changed.Add((screen, screen.Shown));
            }
            if (changed.Count == 0) continue;

            _dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                foreach (var (screen, pixels) in changed) screen.Draw(pixels);
                _isDrawn.Set();
            });
            _isDrawn.WaitOne(); // keeps frames from piling up when the panel is busy
            int rest = ShortestFrame - (int)time.ElapsedMilliseconds;
            if (rest > 0) Thread.Sleep(rest);
        }
    }
}
