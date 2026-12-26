using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace WinPanel.Tray;

/// <summary>
/// The picture of a tray icon, in every size there is. Apps only send the size that the taskbar needs, often 16 pixels.
/// Most load it from a file though, and Windows remembers which, so the other sizes can come from there.
/// </summary>
public sealed class TrayImage
{
    private const int LargestSize = 96; // more than any popup needs

    private static readonly Dictionary<(string File, ushort Id, string Name), IReadOnlyList<BitmapSource>> Loaded = [];

    private readonly BitmapSource _sent;
    private readonly IntPtr _window;
    private readonly string _file, _name;
    private readonly ushort _id;
    private IReadOnlyList<BitmapSource>? _sizes;

    private TrayImage(BitmapSource sent, IntPtr window, ICONINFO source)
    {
        _sent = sent;
        _window = window;
        _file = source.File ?? "";
        _name = source.Name ?? "";
        _id = source.Id;
    }

    /// <summary>Copies an icon. Call it right away, because the app may delete the icon.</summary>
    public static TrayImage? Copy(IntPtr icon, IntPtr window)
    {
        if (icon == IntPtr.Zero || ToBitmap(icon) is not { } sent) return null;
        var source = new ICONINFO { Size = Marshal.SizeOf<ICONINFO>() };
        if (GetIconInfoEx(icon, ref source))
        {
            DeleteObject(source.Mask);
            DeleteObject(source.Color);
        }
        return new TrayImage(sent, window, source);
    }

    /// <summary>From small to large. Reads the file the first time, so use it on the UI thread only.</summary>
    public IReadOnlyList<BitmapSource> Sizes => _sizes ??= LoadSizes();

    private IReadOnlyList<BitmapSource> LoadSizes()
    {
        if (_file.Length == 0 || (_id == 0 && _name.Length == 0)) return [_sent]; // the app drew it itself
        var key = (_file, _id, _name);
        if (!Loaded.TryGetValue(key, out var sizes))
        {
            if (Loaded.Count > 200) Loaded.Clear(); // some apps animate their icon
            Loaded[key] = sizes = FindFile() is { } file ? ReadFile(file) : [];
        }
        return sizes.Count > 0 ? sizes : [_sent];
    }

    private string? FindFile()
    {
        if (File.Exists(_file)) return _file;
        // Windows cuts off long paths. Usually it is the app's own program.
        GetWindowThreadProcessId(_window, out uint id);
        const uint queryLimitedInformation = 0x1000;
        IntPtr process = OpenProcess(queryLimitedInformation, false, id);
        if (process == IntPtr.Zero) return null;
        try
        {
            var path = new StringBuilder(1024);
            int length = path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref length)
                && path.ToString().StartsWith(_file, StringComparison.OrdinalIgnoreCase) ? path.ToString() : null;
        }
        finally { CloseHandle(process); }
    }

    private List<BitmapSource> ReadFile(string file)
    {
        const uint asDataFile = 0x2, asImageResource = 0x20; // runs none of its code
        const int iconType = 3, groupType = 14;
        var sizes = new List<BitmapSource>();
        IntPtr module = LoadLibraryEx(file, IntPtr.Zero, asDataFile | asImageResource);
        if (module == IntPtr.Zero) return sizes;
        try
        {
            IntPtr found = _id != 0 ? FindResource(module, new IntPtr(_id), new IntPtr(groupType))
                : FindResource(module, _name, new IntPtr(groupType));
            byte[] group = ReadResource(module, found);
            foreach (var (size, id) in ReadGroup(group))
            {
                byte[] data = ReadResource(module, FindResource(module, new IntPtr(id), new IntPtr(iconType)));
                if (data.Length == 0) continue;
                IntPtr icon = CreateIconFromResourceEx(data, data.Length, true, 0x30000, size, size, 0);
                if (icon == IntPtr.Zero) continue;
                try
                {
                    if (ToBitmap(icon) is { } bitmap) sizes.Add(bitmap);
                }
                finally { DestroyIcon(icon); }
            }
        }
        finally { FreeLibrary(module); }
        return sizes;
    }

    /// <summary>The version of each size with the most colors.</summary>
    private static IEnumerable<(int Size, ushort Id)> ReadGroup(byte[] group)
    {
        const int header = 6, entry = 14;
        if (group.Length < header) return [];
        int count = Math.Min(BitConverter.ToUInt16(group, 4), (group.Length - header) / entry);
        return Enumerable.Range(0, count).Select(i => header + i * entry)
            .Select(at => (Size: group[at] == 0 ? 256 : group[at], Bits: BitConverter.ToUInt16(group, at + 6), Id: BitConverter.ToUInt16(group, at + 12)))
            .Where(icon => icon.Size <= LargestSize)
            .GroupBy(icon => icon.Size).Select(same => same.MaxBy(icon => icon.Bits))
            .OrderBy(icon => icon.Size).Select(icon => ((int)icon.Size, icon.Id)).ToList();
    }

    private static byte[] ReadResource(IntPtr module, IntPtr resource)
    {
        if (resource == IntPtr.Zero) return [];
        IntPtr data = LockResource(LoadResource(module, resource));
        var bytes = new byte[data == IntPtr.Zero ? 0 : SizeofResource(module, resource)];
        if (bytes.Length > 0) Marshal.Copy(data, bytes, 0, bytes.Length);
        return bytes;
    }

    private static BitmapSource? ToBitmap(IntPtr icon)
    {
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or ArgumentException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ICONINFO
    {
        public int Size;
        public bool IsIcon;
        public int X, Y;
        public IntPtr Mask, Color;
        public ushort Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }

    [DllImport("user32.dll", EntryPoint = "GetIconInfoExW", CharSet = CharSet.Unicode)]
    private static extern bool GetIconInfoEx(IntPtr icon, ref ICONINFO info);
    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconFromResourceEx(byte[] data, int size, bool isIcon, int version, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint process);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr bitmap);
    [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll", EntryPoint = "FindResourceW")]
    private static extern IntPtr FindResource(IntPtr module, IntPtr id, IntPtr type);
    [DllImport("kernel32.dll", EntryPoint = "FindResourceW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindResource(IntPtr module, string name, IntPtr type);
    [DllImport("kernel32.dll")] private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")] private static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32.dll")] private static extern int SizeofResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int length);
}
