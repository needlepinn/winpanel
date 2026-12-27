using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace WinPanel.Appearance;

/// <summary>Follows what is behind a window.</summary>
public sealed class LiveGlass(Window window, string monitor)
{
    private LiveScreen? _screen;
    private Int32Rect _area;
    private bool _canWork = true;

    public bool IsOn => _screen is not null;

    /// <summary>Raised with a picture that keeps changing by itself.</summary>
    public event Action<ImageSource>? Ready;

    /// <summary>Raised if it can't work on this display. It won't try again.</summary>
    public event Action? Failed;

    /// <param name="area">In pixels, on the whole desktop, or null to stop.</param>
    public void Follow(Int32Rect? area)
    {
        if (area is not { } wanted || !_canWork)
        {
            if (_screen is null) return;
            _screen.Dispose();
            _screen = null;
            return;
        }
        if (_screen is not null && _area == wanted) return;

        _screen?.Dispose();
        _area = wanted;
        var screen = _screen = new LiveScreen(new WindowInteropHelper(window).Handle, monitor, wanted);
        screen.Ready += picture => { if (_screen == screen) Ready?.Invoke(picture); };
        screen.Failed += () =>
        {
            if (_screen != screen) return;
            _canWork = false;
            Follow(null);
            Failed?.Invoke();
        };
    }
}
