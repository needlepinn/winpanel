using System.Runtime.InteropServices;
using System.Windows;

namespace WinPanel.Overview;

/// <summary>Has Windows draw live pictures of other windows on top of one of ours.</summary>
public sealed class LiveThumbnails(IntPtr target) : IDisposable
{
    private readonly Dictionary<IntPtr, IntPtr> _thumbnails = [];

    /// <summary>Draws a window as large as fits in the middle of an area, given in pixels.</summary>
    public void Place(IntPtr window, Rect area)
    {
        if (!_thumbnails.TryGetValue(window, out IntPtr thumbnail))
        {
            if (DwmRegisterThumbnail(target, window, out thumbnail) != 0) return;
            _thumbnails.Add(window, thumbnail);
        }
        if (DwmQueryThumbnailSourceSize(thumbnail, out var size) != 0 || size.Width == 0 || size.Height == 0) return;

        double scale = Math.Min(1, Math.Min(area.Width / size.Width, area.Height / size.Height));
        double width = size.Width * scale, height = size.Height * scale;
        double left = area.X + (area.Width - width) / 2, top = area.Y + (area.Height - height) / 2;
        Update(thumbnail, true, new RECT
        {
            Left = (int)left, Top = (int)top, Right = (int)(left + width), Bottom = (int)(top + height),
        });
    }

    public void HideAll()
    {
        foreach (IntPtr thumbnail in _thumbnails.Values) Update(thumbnail, false, default);
    }

    public void Remove(IntPtr window)
    {
        if (_thumbnails.Remove(window, out IntPtr thumbnail)) DwmUnregisterThumbnail(thumbnail);
    }

    public void Dispose()
    {
        foreach (IntPtr thumbnail in _thumbnails.Values) DwmUnregisterThumbnail(thumbnail);
        _thumbnails.Clear();
    }

    private static void Update(IntPtr thumbnail, bool visible, RECT area)
    {
        const int hasArea = 0x1, hasVisible = 0x8;
        var look = new THUMBNAIL_PROPERTIES { Flags = visible ? hasArea | hasVisible : hasVisible, Area = area, Visible = visible };
        DwmUpdateThumbnailProperties(thumbnail, ref look);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct THUMBNAIL_PROPERTIES
    {
        public int Flags;
        public RECT Area, Source;
        public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool Visible;
        [MarshalAs(UnmanagedType.Bool)] public bool ContentOnly;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr target, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out SIZE size);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref THUMBNAIL_PROPERTIES look);
}
