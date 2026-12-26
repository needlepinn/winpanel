using System.Runtime.InteropServices;

namespace WinPanel.Tray;

/// <summary>
/// Passes SHAppBarMessage requests on to the real taskbar. Windows puts their data in memory that only the process
/// they were sent to can open, so it takes a copy for the taskbar, and copies the answer back.
/// </summary>
internal static class AppBarRelay
{
    // The request on 64-bit Windows: APPBARDATA (40 bytes), the message, and the handle of the shared memory.
    private const int RequestSize = 64, HandleOffset = 48, SharedSize = 40;

    /// <param name="request">The data of the WM_COPYDATA message.</param>
    /// <param name="send">Sends a request to the taskbar.</param>
    public static IntPtr Send(IntPtr request, int size, IntPtr taskbar, Func<IntPtr, IntPtr> send)
    {
        IntPtr shared = size == RequestSize ? Marshal.ReadIntPtr(request, HandleOffset) : IntPtr.Zero;
        if (shared == IntPtr.Zero) return send(request); // this one has no answer to share

        uint own = (uint)Environment.ProcessId;
        GetWindowThreadProcessId(taskbar, out uint explorer);
        IntPtr data = SHLockShared(shared, own);
        if (data == IntPtr.Zero) return send(request);

        IntPtr copy = SHAllocShared(data, SharedSize, explorer);
        IntPtr changed = Marshal.AllocHGlobal(size);
        try
        {
            if (copy == IntPtr.Zero) return IntPtr.Zero;
            var bytes = new byte[size];
            Marshal.Copy(request, bytes, 0, size);
            Marshal.Copy(bytes, 0, changed, size);
            Marshal.WriteIntPtr(changed, HandleOffset, copy);
            IntPtr result = send(changed);

            IntPtr answer = SHLockShared(copy, explorer);
            if (answer != IntPtr.Zero)
            {
                Marshal.Copy(answer, bytes, 0, SharedSize);
                Marshal.Copy(bytes, 0, data, SharedSize);
                SHUnlockShared(answer);
            }
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(changed);
            if (copy != IntPtr.Zero) SHFreeShared(copy, explorer);
            SHUnlockShared(data);
        }
    }

    [DllImport("shlwapi.dll")] private static extern IntPtr SHAllocShared(IntPtr data, int size, uint process);
    [DllImport("shlwapi.dll")] private static extern IntPtr SHLockShared(IntPtr handle, uint process);
    [DllImport("shlwapi.dll")] private static extern bool SHUnlockShared(IntPtr data);
    [DllImport("shlwapi.dll")] private static extern bool SHFreeShared(IntPtr handle, uint process);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
