using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace WinPanel.Appearance;

/// <summary>
/// Reads the screen without some windows, through Windows' magnifier. Unlike hiding those windows from pictures of the screen, this
/// keeps them in screenshots and recordings. Windows allows it on one thread of an app, so every display shares this one.
/// </summary>
internal static class ScreenReader
{
    private const int MostSizes = 6;

    private static readonly Lazy<Dispatcher> Thread = new(Start);
    private static readonly Dictionary<(int Width, int Height), (IntPtr Host, IntPtr Lens)> Lenses = [];
    private static readonly HashSet<IntPtr> LeftOut = []; // locked
    private static readonly ImageCallback OnImage = Receive; // kept here, because Windows only has a pointer to it
    private static Action<IntPtr, int>? _receiver;

    /// <summary>Leaves a window out of what this reads, or puts it back.</summary>
    public static void LeaveOut(IntPtr window, bool leaveOut = true)
    {
        lock (LeftOut)
        {
            if (leaveOut) LeftOut.Add(window);
            else LeftOut.Remove(window);
        }
    }

    /// <param name="area">In pixels, on the whole desktop.</param>
    /// <param name="receive">Gets the first pixel and the bytes from one row to the next, only valid during the call. Each pixel is
    /// blue, green, red and an unused byte.</param>
    /// <returns>False if Windows didn't allow it.</returns>
    public static bool Read(Int32Rect area, Action<IntPtr, int> receive) => Thread.Value.Invoke(() =>
    {
        bool isReceived = false;
        _receiver = (pixels, stride) =>
        {
            receive(pixels, stride);
            isReceived = true;
        };
        IntPtr lens = FindLens(area.Width, area.Height);
        IntPtr[] leftOut;
        lock (LeftOut) leftOut = [.. LeftOut];
        const int exclude = 0;
        MagSetWindowFilterList(lens, exclude, leftOut.Length, leftOut);
        MagSetWindowSource(lens, new RECT { Left = area.X, Top = area.Y, Right = area.X + area.Width, Bottom = area.Y + area.Height });
        _receiver = null;
        return isReceived;
    });

    // Windows sends messages to every window, and waits for the answers, so the thread has to handle them.
    private static Dispatcher Start()
    {
        using var isReady = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        var thread = new Thread(() =>
        {
            MagInitialize();
            dispatcher = Dispatcher.CurrentDispatcher;
            isReady.Set();
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Screen reader" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        isReady.Wait();
        return dispatcher!;
    }

    // A lens of the same size as the area shows it without scaling. Nobody sees these windows.
    private static IntPtr FindLens(int width, int height)
    {
        if (Lenses.TryGetValue((width, height), out var found)) return found.Lens;
        if (Lenses.Count == MostSizes)
        {
            foreach (var (old, _) in Lenses.Values) DestroyWindow(old);
            Lenses.Clear();
        }
        const uint layered = 0x80000, toolWindow = 0x80, noActivate = 0x8000000, popup = 0x80000000, child = 0x40000000, visible = 0x10000000;
        IntPtr module = GetModuleHandle(null);
        IntPtr host = CreateWindowEx(layered | toolWindow | noActivate, "STATIC", "WinPanel screen reader", popup, 0, 0, width, height,
            IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
        const uint useAlpha = 2;
        SetLayeredWindowAttributes(host, 0, 255, useAlpha);
        IntPtr lens = CreateWindowEx(0, "Magnifier", "", child | visible, 0, 0, width, height, host, IntPtr.Zero, module, IntPtr.Zero);
        MagSetImageScalingCallback(lens, OnImage);
        Lenses[(width, height)] = (host, lens);
        return lens;
    }

    private static bool Receive(IntPtr window, IntPtr source, IMAGE sourceImage, IntPtr target, IMAGE targetImage, RECT whole, RECT visible, IntPtr changed)
    {
        _receiver?.Invoke(source + (int)sourceImage.Offset, (int)sourceImage.Stride);
        return true;
    }

    private delegate bool ImageCallback(IntPtr window, IntPtr source, IMAGE sourceImage, IntPtr target, IMAGE targetImage, RECT whole, RECT visible, IntPtr changed);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct IMAGE { public uint Width, Height; public Guid Format; public uint Stride, Offset; public UIntPtr Size; }

    [DllImport("Magnification.dll")] private static extern bool MagInitialize();
    [DllImport("Magnification.dll")] private static extern bool MagSetImageScalingCallback(IntPtr lens, ImageCallback callback);
    [DllImport("Magnification.dll")] private static extern bool MagSetWindowFilterList(IntPtr lens, int mode, int count, IntPtr[] windows);
    [DllImport("Magnification.dll")] private static extern bool MagSetWindowSource(IntPtr lens, RECT area);
    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint extended, string kind, string name, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint color, byte alpha, uint use);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
