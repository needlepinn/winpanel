using System.Runtime.InteropServices;

namespace WinPanel.Services;

public sealed record BatteryStatus(int Percent, bool IsPluggedIn);

public static class BatteryService
{
    /// <summary>Returns null on a PC without a battery.</summary>
    public static BatteryStatus? Read()
    {
        const byte noBattery = 128, unknown = 255;
        if (!GetSystemPowerStatus(out var s) || s.BatteryLifePercent > 100
            || s.BatteryFlag == unknown || (s.BatteryFlag & noBattery) != 0) return null;
        return new BatteryStatus(s.BatteryLifePercent, s.ACLineStatus == 1);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
}
