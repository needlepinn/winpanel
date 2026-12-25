using System.Collections;
using System.Runtime.InteropServices;

namespace WinPanel.Services;

/// <summary>
/// Reads and sets the brightness of a built-in display through WMI. External monitors
/// don't offer this, so a desktop PC usually has no brightness here.
/// </summary>
public static class BrightnessService
{
    private static readonly object Gate = new();
    private static int? _wanted;
    private static bool _writing;

    /// <summary>Returns null when no active display lets Windows set its brightness.</summary>
    public static Task<double?> ReadAsync() => Task.Run(() =>
    {
        double? percent = null;
        ForEach("WmiMonitorBrightness", monitor =>
            percent ??= Convert.ToDouble(monitor.Properties_.Item("CurrentBrightness").Value));
        return percent;
    });

    /// <summary>Applies the latest value. While a slider moves, values in between are skipped.</summary>
    public static void Set(double percent)
    {
        lock (Gate)
        {
            _wanted = (int)Math.Clamp(Math.Round(percent), 0, 100);
            if (_writing) return;
            _writing = true;
        }
        Task.Run(WriteWanted);
    }

    private static void WriteWanted()
    {
        while (true)
        {
            int value;
            lock (Gate)
            {
                if (_wanted is not { } wanted)
                {
                    _writing = false;
                    return;
                }
                value = wanted;
                _wanted = null;
            }
            ForEach("WmiMonitorBrightnessMethods", monitor =>
            {
                dynamic input = monitor.Methods_.Item("WmiSetBrightness").InParameters.SpawnInstance_();
                input.Properties_.Item("Timeout").Value = 0;
                input.Properties_.Item("Brightness").Value = value;
                monitor.ExecMethod_("WmiSetBrightness", input);
            });
        }
    }

    private static void ForEach(string className, Action<dynamic> action)
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
            dynamic service = locator.ConnectServer(".", @"root\wmi");
            foreach (dynamic monitor in (IEnumerable)service.ExecQuery($"SELECT * FROM {className} WHERE Active = TRUE"))
                action(monitor);
        }
        catch (COMException)
        {
            // WMI reports "not supported" this way when no display has a brightness control.
        }
    }
}
