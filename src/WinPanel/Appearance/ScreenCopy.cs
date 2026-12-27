using System.Runtime.InteropServices;
using System.Windows;

namespace WinPanel.Appearance;

/// <summary>
/// Reads parts of a display each time something on them changes, through Windows' desktop duplication. The graphics card
/// keeps the rest, so this costs far less than taking pictures. Use it on one thread only. Windows allows an app one of
/// these for each display.
/// </summary>
internal sealed class ScreenCopy : IDisposable
{
    private const int DeviceChildMethods = 7, Bgra = 87;

    private readonly IntPtr _device, _context, _output;
    private readonly OUTPUT _screen;
    private readonly CopyRegion _copyRegion;
    private readonly Map _map;
    private readonly Unmap _unmap;
    private readonly List<Part> _parts = [];
    private IntPtr _duplication, _changes;
    private int _changesSize;
    private bool _isNew;

    /// <summary>An area to read.</summary>
    public sealed class Part
    {
        internal IntPtr Copy;
        internal BOX Box;
        internal Int32Rect Area;
    }

    /// <param name="monitor">Such as \\.\DISPLAY1.</param>
    /// <exception cref="COMException">Windows doesn't allow it now, such as while the PC is locked.</exception>
    /// <exception cref="NotSupportedException">It can't work for this display.</exception>
    public ScreenCopy(string monitor)
    {
        IntPtr adapter = IntPtr.Zero, output = IntPtr.Zero;
        try
        {
            (adapter, output, _screen) = Find(monitor);
            const int unrotated = 1;
            if (_screen.Rotation > unrotated) throw new NotSupportedException("The display is rotated.");
            const int unknownDriver = 0, bgraSupport = 0x20, sdkVersion = 7;
            Check(D3D11CreateDevice(adapter, unknownDriver, IntPtr.Zero, bgraSupport, IntPtr.Zero, 0, sdkVersion, out _device, out _, out _context));
            var id = new Guid("00cddea8-939b-4b83-a340-a685226666cc"); // IDXGIOutput1
            Check(Marshal.QueryInterface(output, in id, out _output));
            _map = Method<Map>(_context, DeviceChildMethods + 7);
            _unmap = Method<Unmap>(_context, DeviceChildMethods + 8);
            _copyRegion = Method<CopyRegion>(_context, DeviceChildMethods + 39);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            Release(output);
            Release(adapter);
        }
    }

    /// <summary>Starts to read an area. Call <see cref="Restart"/> after adding the last one.</summary>
    /// <param name="area">In pixels, on the whole desktop.</param>
    public Part Add(Int32Rect area)
    {
        var box = new BOX
        {
            Left = area.X - _screen.Left, Top = area.Y - _screen.Top, Front = 0,
            Right = area.X - _screen.Left + area.Width, Bottom = area.Y - _screen.Top + area.Height, Back = 1,
        };
        if (box.Left < 0 || box.Top < 0 || box.Right > _screen.Right - _screen.Left || box.Bottom > _screen.Bottom - _screen.Top)
            throw new NotSupportedException("The area reaches past the display.");
        var wanted = new TEXTURE
        {
            Width = area.Width, Height = area.Height, MipLevels = 1, ArraySize = 1, Format = Bgra, SampleCount = 1,
            Usage = 3, CpuAccess = 0x20000, // for reading by the processor
        };
        Check(Method<CreateTexture>(_device, 5)(_device, ref wanted, IntPtr.Zero, out IntPtr copy));
        var part = new Part { Area = area, Box = box, Copy = copy };
        _parts.Add(part);
        return part;
    }

    public void Remove(Part part)
    {
        if (_parts.Remove(part)) Release(part.Copy);
    }

    /// <summary>Makes Windows show the whole display again, instead of only what changes from now on.</summary>
    public void Restart()
    {
        Release(_duplication);
        _duplication = IntPtr.Zero;
        Check(Method<DuplicateOutput>(_output, 22)(_output, _device, out _duplication));
        _isNew = true;
    }

    /// <summary>Waits for something to change on the display. Returns the parts where it did.</summary>
    /// <exception cref="COMException">Windows ended the access, for example because the resolution changed.</exception>
    public IReadOnlyList<Part> Wait(int milliseconds)
    {
        const int timeout = unchecked((int)0x887A0027);
        int result = Method<AcquireNextFrame>(_duplication, 8)(_duplication, milliseconds, out var frame, out IntPtr resource);
        if (result == timeout) return [];
        Check(result);
        IntPtr screen = IntPtr.Zero;
        try
        {
            if (frame.LastPresentTime == 0) return []; // only the pointer moved
            var changed = _isNew ? _parts.ToList() : FindChanged(frame.MetadataSize);
            _isNew = false;
            if (changed.Count == 0) return changed;
            var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
            Check(Marshal.QueryInterface(resource, in id, out screen));
            foreach (var part in changed) _copyRegion(_context, part.Copy, 0, 0, 0, 0, screen, 0, ref part.Box);
            return changed;
        }
        finally
        {
            Release(screen);
            Release(resource);
            Method<Simple>(_duplication, 14)(_duplication);
        }
    }

    // Windows lists what it drew again, and what only moved.
    private List<Part> FindChanged(int size)
    {
        if (size == 0) return _parts.ToList();
        if (size > _changesSize)
        {
            Marshal.FreeHGlobal(_changes);
            _changes = Marshal.AllocHGlobal(size);
            _changesSize = size;
        }
        var changed = new HashSet<Part>();
        const int drawnSize = 16, movedSize = 24, movedStart = 8;
        Check(Method<GetChanges>(_duplication, 9)(_duplication, _changesSize, _changes, out int length));
        Look(length, drawnSize, 0);
        Check(Method<GetChanges>(_duplication, 10)(_duplication, _changesSize, _changes, out length));
        Look(length, movedSize, movedStart);
        return changed.ToList();

        void Look(int end, int step, int start)
        {
            for (int at = start; at < end; at += step)
            {
                int left = Marshal.ReadInt32(_changes, at), top = Marshal.ReadInt32(_changes, at + 4),
                    right = Marshal.ReadInt32(_changes, at + 8), bottom = Marshal.ReadInt32(_changes, at + 12);
                foreach (var part in _parts)
                    if (left < part.Box.Right && right > part.Box.Left && top < part.Box.Bottom && bottom > part.Box.Top) changed.Add(part);
            }
        }
    }

    /// <param name="pixels">Gets the area, as blue, green, red and an unused byte for each pixel.</param>
    public void Read(Part part, byte[] pixels)
    {
        const int read = 1;
        int stride = part.Area.Width * 4;
        Check(_map(_context, part.Copy, 0, read, 0, out var data));
        for (int y = 0; y < part.Area.Height; y++) Marshal.Copy(data.Pixels + y * data.RowPitch, pixels, y * stride, stride);
        _unmap(_context, part.Copy, 0);
    }
    private static (IntPtr Adapter, IntPtr Output, OUTPUT Details) Find(string monitor)
    {
        var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        Check(CreateDXGIFactory1(in id, out IntPtr factory));
        try
        {
            for (int i = 0; Method<GetItem>(factory, 12)(factory, i, out IntPtr adapter) == 0; i++)
            {
                for (int k = 0; Method<GetItem>(adapter, 7)(adapter, k, out IntPtr output) == 0; k++)
                {
                    if (Method<GetOutput>(output, 7)(output, out var details) == 0 && details.Name == monitor) return (adapter, output, details);
                    Release(output);
                }
                Release(adapter);
            }
        }
        finally { Release(factory); }
        throw new NotSupportedException("No graphics card has this display.");
    }

    public void Dispose()
    {
        foreach (var part in _parts) Release(part.Copy);
        _parts.Clear();
        Release(_duplication);
        Release(_output);
        Marshal.FreeHGlobal(_changes);
        Release(_context);
        Release(_device);
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result, new IntPtr(-1));

    private static void Release(IntPtr item)
    {
        if (item != IntPtr.Zero) Marshal.Release(item);
    }

    /// <param name="index">Place in the list of methods of the COM interface.</param>
    private static T Method<T>(IntPtr item, int index) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(item), index * IntPtr.Size));

    private delegate int Simple(IntPtr self);
    private delegate int GetItem(IntPtr self, int index, out IntPtr item);
    private delegate int GetOutput(IntPtr self, out OUTPUT details);
    private delegate int DuplicateOutput(IntPtr self, IntPtr device, out IntPtr duplication);
    private delegate int AcquireNextFrame(IntPtr self, int milliseconds, out FRAME frame, out IntPtr resource);
    private delegate int GetChanges(IntPtr self, int size, IntPtr changes, out int length);
    private delegate int CreateTexture(IntPtr self, ref TEXTURE wanted, IntPtr data, out IntPtr texture);
    private delegate void CopyRegion(IntPtr self, IntPtr target, int targetPart, int x, int y, int z, IntPtr source, int sourcePart, ref BOX box);
    private delegate int Map(IntPtr self, IntPtr item, int part, int kind, int flags, out MAPPED data);
    private delegate void Unmap(IntPtr self, IntPtr item, int part);

    [StructLayout(LayoutKind.Sequential)]
    internal struct BOX { public int Left, Top, Front, Right, Bottom, Back; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MAPPED { public IntPtr Pixels; public int RowPitch, DepthPitch; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TEXTURE { public int Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, Bind, CpuAccess, Misc; }

    [StructLayout(LayoutKind.Sequential)]
    private struct FRAME
    {
        public long LastPresentTime, LastMouseUpdateTime;
        public int AccumulatedFrames, RectsCoalesced, ProtectedContentMaskedOut, PointerX, PointerY, IsPointerVisible, MetadataSize, PointerShapeSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OUTPUT
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public int Left, Top, Right, Bottom, IsAttached, Rotation;
        public IntPtr Monitor;
    }

    [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(in Guid id, out IntPtr factory);
    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, int flags, IntPtr levels, int levelCount,
        int sdkVersion, out IntPtr device, out int level, out IntPtr context);
}
