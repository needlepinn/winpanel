using System.Runtime.InteropServices;

namespace WinPanel.Services;

/// <summary>What Windows officially tells about desktops, unlike the interfaces that switch them.</summary>
[ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IVirtualDesktopManager
{
    [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window, out int isOn);
    [PreserveSig] int GetWindowDesktopId(IntPtr window, out Guid desktop);
    [PreserveSig] int MoveWindowToDesktop(IntPtr window, ref Guid desktop);
}

[ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
internal class VirtualDesktopManager;
