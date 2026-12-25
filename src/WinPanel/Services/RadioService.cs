using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinPanel.Services;

/// <summary>Values match Windows.Devices.Radios.RadioKind.</summary>
public enum RadioKind { Other = 0, WiFi = 1, MobileBroadband = 2, Bluetooth = 3, FM = 4 }

/// <summary>
/// Turns the PC's radios on and off through the public Windows.Devices.Radios API.
/// It calls the Windows Runtime directly, by method position, because the usual C# wrapper
/// is an extra SDK package. The positions are part of the API's fixed binary contract.
/// </summary>
public static class RadioService
{
    private const int On = 1, Off = 2;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    // The radios that airplane mode turned off, so leaving it doesn't turn on any others.
    private static RadioKind[]? _offForAirplaneMode;

    /// <summary>Says for each kind of radio in this PC whether it is on. Empty when they can't be read.</summary>
    public static Task<IReadOnlyDictionary<RadioKind, bool>> ReadAsync() => Task.Run(Read);

    /// <summary>Turns one kind of radio on or off. Windows can refuse, so read the state again after.</summary>
    public static Task SetAsync(RadioKind kind, bool on) => Task.Run(() => Set([kind], on));

    /// <summary>
    /// Turns every radio off, or turns the ones that were on back on. Windows has no public API
    /// for its own airplane mode, so the taskbar's airplane icon does not follow this.
    /// </summary>
    public static Task SetAirplaneModeAsync(bool on) => Task.Run(() =>
    {
        var radios = Read();
        if (on)
        {
            _offForAirplaneMode = [.. radios.Where(r => r.Value).Select(r => r.Key)];
            Set(_offForAirplaneMode, false);
        }
        else
        {
            Set(_offForAirplaneMode is { Length: > 0 } previous ? previous : [.. radios.Keys], true);
            _offForAirplaneMode = null;
        }
    });

    private static IReadOnlyDictionary<RadioKind, bool> Read()
    {
        var states = new Dictionary<RadioKind, bool>();
        ForEachRadio((kind, radio) =>
        {
            Check(Method<GetInt>(radio, 9)(radio, out int state));
            states[kind] = state == On || states.GetValueOrDefault(kind);
        });
        return states;
    }

    private static void Set(RadioKind[] kinds, bool on) => ForEachRadio((kind, radio) =>
    {
        if (!kinds.Contains(kind)) return;
        Check(Method<SetState>(radio, 6)(radio, on ? On : Off, out IntPtr operation));
        Use(operation, () => Wait(operation));
    });

    private static void ForEachRadio(Action<RadioKind, IntPtr> action)
    {
        try
        {
            const string className = "Windows.Devices.Radios.Radio";
            var staticsId = new Guid("5FB6A12E-67CB-46AE-AAE9-65919F86EFF4"); // IRadioStatics
            Check(WindowsCreateString(className, className.Length, out IntPtr name));
            IntPtr statics;
            try { Check(RoGetActivationFactory(name, ref staticsId, out statics)); }
            finally { WindowsDeleteString(name); }

            Use(statics, () =>
            {
                Check(Method<GetPointer>(statics, 6)(statics, out IntPtr operation)); // GetRadiosAsync
                Use(operation, () =>
                {
                    Wait(operation);
                    Check(Method<GetPointer>(operation, 8)(operation, out IntPtr radios));
                    Use(radios, () => ForEachIn(radios, action));
                });
            });
        }
        catch (Exception e) when (IsRadioError(e))
        {
            Debug.WriteLine($"Radios: {e.Message}");
        }
    }

    private static void ForEachIn(IntPtr radios, Action<RadioKind, IntPtr> action)
    {
        Check(Method<GetInt>(radios, 7)(radios, out int count));
        for (int i = 0; i < count; i++)
        {
            Check(Method<GetAt>(radios, 6)(radios, i, out IntPtr radio));
            Use(radio, () =>
            {
                try
                {
                    Check(Method<GetInt>(radio, 11)(radio, out int kind));
                    action((RadioKind)kind, radio);
                }
                catch (Exception e) when (IsRadioError(e))
                {
                    // One radio that fails must not stop the others.
                    Debug.WriteLine($"Radio: {e.Message}");
                }
            });
        }
    }

    private static bool IsRadioError(Exception e) => e is COMException or TimeoutException
        or UnauthorizedAccessException or InvalidCastException or NotImplementedException;
    private static void Wait(IntPtr operation)
    {
        const int started = 0, completed = 1;
        var asyncInfoId = new Guid("00000036-0000-0000-C000-000000000046"); // IAsyncInfo
        Check(Marshal.QueryInterface(operation, in asyncInfoId, out IntPtr info));
        Use(info, () =>
        {
            var clock = Stopwatch.StartNew();
            while (true)
            {
                Check(Method<GetInt>(info, 7)(info, out int status));
                if (status == completed) return;
                if (status != started)
                {
                    Check(Method<GetInt>(info, 8)(info, out int error));
                    Check(error);
                    throw new COMException("The radio request was cancelled.");
                }
                if (clock.Elapsed > Timeout) throw new TimeoutException("The radio did not answer.");
                Thread.Sleep(10);
            }
        });
    }

    private static void Use(IntPtr pointer, Action action)
    {
        try { action(); }
        finally { Marshal.Release(pointer); }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    private static T Method<T>(IntPtr instance, int position) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(
            Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), position * IntPtr.Size));

    private delegate int GetInt(IntPtr self, out int value);
    private delegate int GetPointer(IntPtr self, out IntPtr value);
    private delegate int GetAt(IntPtr self, int index, out IntPtr value);
    private delegate int SetState(IntPtr self, int state, out IntPtr operation);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string text, int length, out IntPtr result);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr text);

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr className, ref Guid iid, out IntPtr factory);
}
