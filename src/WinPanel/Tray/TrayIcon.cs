using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WinPanel.Tray;

public enum TrayClick { Left, Double, Right }

/// <summary>An icon that an app put in the notification area.</summary>
public sealed class TrayIcon(IntPtr window, uint id) : INotifyPropertyChanged
{
    public IntPtr Window { get; } = window;
    public uint Id { get; } = id;
    public string Tip { get; private set; } = "";
    public TrayImage? Image { get; private set; }
    public bool IsHidden { get; private set; }
    public uint CallbackMessage { get; set; }
    public uint Version { get; set; }

    /// <summary>What to call it. Some apps give no text.</summary>
    public string Name => Tip.Length > 0 ? Tip : "Unnamed icon";

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(string? tip, TrayImage? image, bool? isHidden)
    {
        Tip = tip ?? Tip;
        Image = image ?? Image;
        IsHidden = isHidden ?? IsHidden;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>Tells the app about a click, the way the taskbar does.</summary>
    public void Send(TrayClick click)
    {
        const int leftDown = 0x201, leftUp = 0x202, leftDouble = 0x203, rightDown = 0x204, rightUp = 0x205;
        const int contextMenu = 0x7B, select = 0x400;

        // Lets the app bring its window or menu to the front.
        AllowSetForegroundWindow(Process);
        bool isNewer = Version >= 3;
        int[] messages = click switch
        {
            TrayClick.Left => isNewer ? [leftDown, leftUp, select] : [leftDown, leftUp],
            TrayClick.Double => [leftDouble, leftUp],
            _ => isNewer ? [rightDown, rightUp, contextMenu] : [rightDown, rightUp],
        };
        GetCursorPos(out var point);
        foreach (int message in messages)
        {
            // Version 4 moved the id to make room for the position.
            var (first, second) = Version >= 4
                ? (Pack(point.X, point.Y), Pack(message, (int)Id))
                : (new IntPtr(Id), new IntPtr(message));
            PostMessage(Window, CallbackMessage, first, second);
        }
    }

    /// <summary>The process that the icon belongs to.</summary>
    public uint Process
    {
        get
        {
            GetWindowThreadProcessId(Window, out uint process);
            return process;
        }
    }

    public bool Exists => IsWindow(Window);

    private static IntPtr Pack(int low, int high) => new((high << 16) | (low & 0xFFFF));

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint process);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint process);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
}
