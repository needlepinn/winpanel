using System.Runtime.InteropServices;
using System.Windows;

namespace WinPanel.Appearance;

/// <summary>
/// Reads a part of a display each time something on it changes, through Windows' desktop duplication. The graphics card
/// keeps the rest, so this costs far less than taking pictures. Use it on one thread only.
/// </summary>
internal sealed class ScreenCopy : IDisposable
{
    private const int DeviceChildMethods = 7, Bgra = 87;

    private readonly Int32Rect _area;
    private readonly IntPtr _device, _context, _duplication, _copy;
    private readonly AcquireNextFrame _acquire;
    private readonly Simple _release;
    private readonly CopyRegion _copyRegion;
    private readonly Map _map;
    private readonly Unmap _unmap;
    private readonly BOX _box;

    /// <param name="monitor">Such as \\.\DISPLAY1.</param>
    /// <param name="area">In pixels, on the whole desktop.</param>
    /// <exception cref="COMException">Windows doesn't allow it now, such as while the PC is locked.</exception>
    /// <exception cref="NotSupportedException">It can't work for this display.</exception>
    public ScreenCopy(string monitor, Int32Rect area)
    {
        _area = area;
        IntPtr adapter = IntPtr.Zero, output = IntPtr.Zero, output1 = IntPtr.Zero;
        try
        {
            (adapter, output, var screen) = Find(monitor);
            const int unrotated = 1;
            if (screen.Rotation > unrotated) throw new NotSupportedException("The display is rotated.");
            var place = new BOX
            {
                Left = area.X - screen.Left, Top = area.Y - screen.Top, Front = 0,
                Right = area.X - screen.Left + area.Width, Bottom = area.Y - screen.Top + area.Height, Back = 1,
            };
            if (place.Left < 0 || place.Top < 0 || place.Right > screen.Right - screen.Left || place.Bottom > screen.Bottom - screen.Top)
                throw new NotSupportedException("The area reaches past the display.");
            _box = place;

            const int unknownDriver = 0, bgraSupport = 0x20, sdkVersion = 7;
            Check(D3D11CreateDevice(adapter, unknownDriver, IntPtr.Zero, bgraSupport, IntPtr.Zero, 0, sdkVersion, out _device, out _, out _context));
            var wanted = new TEXTURE
            {
                Width = area.Width, Height = area.Height, MipLevels = 1, ArraySize = 1, Format = Bgra, SampleCount = 1,
                Usage = 3, CpuAccess = 0x20000, // for reading by the processor
            };
            Check(Method<CreateTexture>(_device, 5)(_device, ref wanted, IntPtr.Zero, out _copy));
            var id = new Guid("00cddea8-939b-4b83-a340-a685226666cc"); // IDXGIOutput1
            Check(Marshal.QueryInterface(output, in id, out output1));
            Check(Method<DuplicateOutput>(output1, 22)(output1, _device, out _duplication));

            _acquire = Method<AcquireNextFrame>(_duplication, 8);
            _release = Method<Simple>(_duplication, 14);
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
            Release(output1);
            Release(output);
            Release(adapter);
        }
    }

    public int Stride => _area.Width * 4;

    /// <summary>Waits for something to change on the display. Returns false if nothing did.</summary>
    /// <param name="pixels">Gets the area, as blue, green, red and an unused byte for each pixel.</param>
    /// <exception cref="COMException">Windows ended the access, for example because the resolution changed.</exception>
    public bool Read(byte[] pixels, int milliseconds)
    {
        const int timeout = unchecked((int)0x887A0027);
        int result = _acquire(_duplication, milliseconds, out var frame, out IntPtr resource);
        if (result == timeout) return false;
        Check(result);
        IntPtr screen = IntPtr.Zero;
        try
        {
            if (frame.LastPresentTime == 0) return false; // only the pointer moved
            var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
            Check(Marshal.QueryInterface(resource, in id, out screen));
            var box = _box;
            _copyRegion(_context, _copy, 0, 0, 0, 0, screen, 0, ref box);
        }
        finally
        {
            Release(screen);
            Release(resource);
            _release(_duplication);
        }

        const int read = 1;
        Check(_map(_context, _copy, 0, read, 0, out var data));
        for (int y = 0; y < _area.Height; y++) Marshal.Copy(data.Pixels + y * data.RowPitch, pixels, y * Stride, Stride);
        _unmap(_context, _copy, 0);
        return true;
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
        Release(_duplication);
        Release(_copy);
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
    private delegate int CreateTexture(IntPtr self, ref TEXTURE wanted, IntPtr data, out IntPtr texture);
    private delegate void CopyRegion(IntPtr self, IntPtr target, int targetPart, int x, int y, int z, IntPtr source, int sourcePart, ref BOX box);
    private delegate int Map(IntPtr self, IntPtr item, int part, int kind, int flags, out MAPPED data);
    private delegate void Unmap(IntPtr self, IntPtr item, int part);

    [StructLayout(LayoutKind.Sequential)]
    private struct BOX { public int Left, Top, Front, Right, Bottom, Back; }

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
