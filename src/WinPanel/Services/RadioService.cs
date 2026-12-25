using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Devices.Radios;

namespace WinPanel.Services;

/// <summary>Turns the PC's radios on and off through the public Windows.Devices.Radios API.</summary>
public static class RadioService
{
    // The radios that airplane mode turned off, so leaving it doesn't turn on any others.
    private static RadioKind[]? _offForAirplaneMode;

    /// <summary>Says for each kind of radio in this PC whether it is on. Empty when they can't be read.</summary>
    public static async Task<IReadOnlyDictionary<RadioKind, bool>> ReadAsync() =>
        (await GetRadiosAsync()).GroupBy(r => r.Kind)
            .ToDictionary(kind => kind.Key, kind => kind.Any(r => r.State == RadioState.On));

    /// <summary>Turns one kind of radio on or off. Windows can refuse, so read the state again after.</summary>
    public static Task SetAsync(RadioKind kind, bool on) => SetAsync([kind], on);

    /// <summary>
    /// Turns every radio off, or turns the ones that were on back on. Windows has no public API
    /// for its own airplane mode, so the taskbar's airplane icon does not follow this.
    /// </summary>
    public static async Task SetAirplaneModeAsync(bool on)
    {
        var radios = await ReadAsync();
        if (on)
        {
            _offForAirplaneMode = [.. radios.Where(r => r.Value).Select(r => r.Key)];
            await SetAsync(_offForAirplaneMode, false);
        }
        else
        {
            await SetAsync(_offForAirplaneMode is { Length: > 0 } previous ? previous : [.. radios.Keys], true);
            _offForAirplaneMode = null;
        }
    }

    private static async Task SetAsync(RadioKind[] kinds, bool on)
    {
        foreach (var radio in (await GetRadiosAsync()).Where(r => kinds.Contains(r.Kind)))
        {
            try { await radio.SetStateAsync(on ? RadioState.On : RadioState.Off); }
            catch (Exception e) when (IsRadioError(e))
            {
                // One radio that fails must not stop the others.
                Debug.WriteLine($"Radio {radio.Kind}: {e.Message}");
            }
        }
    }

    private static async Task<IReadOnlyList<Radio>> GetRadiosAsync()
    {
        try { return await Radio.GetRadiosAsync(); }
        catch (Exception e) when (IsRadioError(e))
        {
            Debug.WriteLine($"Radios: {e.Message}");
            return [];
        }
    }

    private static bool IsRadioError(Exception e) =>
        e is COMException or UnauthorizedAccessException or InvalidOperationException;
}
