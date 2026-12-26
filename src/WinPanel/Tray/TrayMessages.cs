using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinPanel.Tray;

public enum TrayAction { Add, Change, Remove, SetFocus, SetVersion }

/// <summary>What an app said about its icon. Null means that it didn't mention it.</summary>
public sealed record TrayMessage(TrayAction Action, IntPtr Window, uint Id, uint? Callback, uint Version,
    string? Tip, ImageSource? Image, bool? IsHidden);

/// <summary>Reads the data that Shell_NotifyIcon sends to the taskbar. Windows doesn't document it.</summary>
public static class TrayMessages
{
    private const int Signature = 0x34753423;

    public static TrayMessage? Read(IntPtr data, int size)
    {
        if (data == IntPtr.Zero || size < Marshal.SizeOf<TRAYDATA>()) return null;
        var sent = Marshal.PtrToStructure<TRAYDATA>(data);
        if (sent.Signature != Signature || sent.Action > (uint)TrayAction.SetVersion) return null;

        const uint hasCallback = 0x1, hasImage = 0x2, hasTip = 0x4, hasState = 0x8, hidden = 0x1;
        var icon = sent.Icon;
        bool Has(uint flag) => (icon.Flags & flag) != 0;
        return new TrayMessage((TrayAction)sent.Action, new IntPtr(icon.Window), icon.Id,
            Has(hasCallback) ? icon.Callback : null, icon.Version,
            Has(hasTip) ? icon.Tip : null,
            Has(hasImage) ? LoadImage(new IntPtr(icon.Image)) : null,
            Has(hasState) && (icon.StateMask & hidden) != 0 ? (icon.State & hidden) != 0 : null);
    }

    // Right away, because the app may delete the icon as soon as the message returns.
    private static ImageSource? LoadImage(IntPtr icon)
    {
        if (icon == IntPtr.Zero) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or ArgumentException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRAYDATA
    {
        public int Signature;
        public uint Action;
        public ICONDATA Icon;
    }

    // Handles are 32 bits wide here, in 64-bit apps too.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ICONDATA
    {
        public int Size, Window;
        public uint Id, Flags, Callback;
        public int Image;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public int BalloonImage;
    }
}
