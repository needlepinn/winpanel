using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinPanel.Overview;

/// <summary>An app from the Start menu. The icon arrives a little later.</summary>
public sealed class InstalledApp(string id, string name) : INotifyPropertyChanged
{
    private ImageSource? _icon;

    public string Id { get; } = id;
    public string Name { get; } = name;

    public ImageSource? Icon
    {
        get => _icon;
        internal set
        {
            _icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Lists everything in shell:AppsFolder, which has both classic and Store apps.</summary>
public sealed class AppCatalog
{
    private bool _isReading;

    public IReadOnlyList<InstalledApp> Apps { get; private set; } = [];

    /// <summary>Raised on the thread that called <see cref="RefreshAsync"/>, when the list is different.</summary>
    public event Action? Changed;

    public async Task RefreshAsync()
    {
        if (_isReading) return;
        _isReading = true;
        try
        {
            var known = Apps.ToDictionary(app => app.Id);
            var found = await Task.Run(() => Read(known));
            if (!found.Select(app => (app.Id, app.Name)).SequenceEqual(Apps.Select(app => (app.Id, app.Name))))
            {
                Apps = found;
                Changed?.Invoke();
            }
            await Task.Run(() =>
            {
                foreach (var app in found.Where(app => app.Icon is null)) app.Icon = LoadIcon(app.Id);
            });
        }
        catch (COMException) { } // Explorer is restarting; the next time will work
        finally { _isReading = false; }
    }

    private static List<InstalledApp> Read(Dictionary<string, InstalledApp> known)
    {
        var apps = new Dictionary<string, InstalledApp>();
        Guid folderId = new("1E87508D-89C2-42F0-8A7E-645A0F50CA58"), itemType = typeof(IShellItem).GUID;
        Guid listItems = new("94F60519-2850-4924-AA5A-D15E84868039"), listType = typeof(IEnumShellItems).GUID;
        SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref itemType, out var folder);
        folder.BindToHandler(IntPtr.Zero, ref listItems, ref listType, out object list);
        while (((IEnumShellItems)list).Next(1, out var item, out uint count) == 0 && count == 1)
        {
            const uint displayName = 0, idInFolder = 0x80018001;
            item.GetDisplayName(idInFolder, out string id);
            item.GetDisplayName(displayName, out string name);
            if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue; // a web link, not an app
            apps[id] = known.TryGetValue(id, out var same) && same.Name == name ? same : new InstalledApp(id, name);
        }
        return apps.Values.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static BitmapSource? LoadIcon(string id)
    {
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            const int size = 64, iconOnly = 0x4;
            Guid type = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName($@"shell:AppsFolder\{id}", IntPtr.Zero, ref type, out var item);
            item.GetImage(new SIZE { Width = size, Height = size }, iconOnly, out bitmap);
            return Convert(bitmap);
        }
        catch (Exception e) when (e is COMException or System.IO.IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null; // the app was just removed, or has no icon
        }
        finally { DeleteObject(bitmap); }
    }

    // WPF's own conversion drops the transparency.
    private static BitmapSource? Convert(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out var details) == 0) return null;
        int width = details.Width, height = Math.Abs(details.Height);
        var header = new BITMAPINFOHEADER
        {
            Size = Marshal.SizeOf<BITMAPINFOHEADER>(), Width = width, Height = -height, Planes = 1, BitCount = 32,
        };
        var pixels = new byte[width * height * 4];
        IntPtr screen = GetDC(IntPtr.Zero);
        try { if (GetDIBits(screen, bitmap, 0, (uint)height, pixels, ref header, 0) == 0) return null; }
        finally { ReleaseDC(IntPtr.Zero, screen); }

        var icon = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        icon.Freeze();
        return icon;
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid type,
            [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }

    [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint wanted, out IShellItem item, out uint count);
    }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetKnownFolderItem(ref Guid folder, uint flags, IntPtr token, ref Guid type, out IShellItem item);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid type, out IShellItemImageFactory item);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObject(IntPtr item, int size, out BITMAP details);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] pixels, ref BITMAPINFOHEADER info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
}
