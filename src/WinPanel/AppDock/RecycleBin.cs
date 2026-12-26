using System.Runtime.InteropServices;
using WinPanel.Services;

namespace WinPanel.AppDock;

public static class RecycleBin
{
    public const string Address = "shell:RecycleBinFolder";

    public static bool HasItems()
    {
        var info = new QUERYINFO { Size = Marshal.SizeOf<QUERYINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 && info.Count > 0;
    }

    public static void Open() => WindowsSettings.OpenApp(Address);

    /// <summary>Windows asks before it deletes anything.</summary>
    public static Task EmptyAsync()
    {
        // Its dialog needs a thread with a message loop of its own, so that the dock keeps working.
        var done = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            SHEmptyRecycleBin(IntPtr.Zero, null, 0);
            done.SetResult();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QUERYINFO { public int Size; public long Bytes, Count; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
    private static extern int SHQueryRecycleBin(string? drive, ref QUERYINFO info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")]
    private static extern int SHEmptyRecycleBin(IntPtr owner, string? drive, uint flags);
}
