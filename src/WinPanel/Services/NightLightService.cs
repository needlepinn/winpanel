using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace WinPanel.Services;

/// <summary>
/// Turns the Windows night light on and off. Windows has no public API for it, so this edits the value
/// where Windows keeps its state. A Windows update can change that format. This only writes when the
/// value looks exactly as expected.
/// </summary>
public static class NightLightService
{
    private const string Key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\"
        + @"default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

    // Start, time of the change in Unix seconds, middle, length of the body, body, end.
    private const int TimeLength = 5;
    private static readonly byte[] Start = [0x43, 0x42, 0x01, 0x00, 0x0A, 0x02, 0x01, 0x00, 0x2A, 0x06];
    private static readonly byte[] Middle = [0x2A, 0x2B, 0x0E];
    private static readonly byte[] End = [0, 0, 0];

    // The body: start, "on" mark, "changed by hand" mark, time of the change as a file time, zero.
    private static readonly byte[] BodyStart = [0x43, 0x42, 0x01, 0x00];
    private static readonly byte[] OnMark = [0x10, 0x00];
    private static readonly byte[] ByHandMark = [0xD0, 0x0A, 0x02];
    private static readonly byte[] BodyTime = [0xC6, 0x14];

    /// <summary>Returns null when Windows has no night light state, or keeps it in a form this doesn't know.</summary>
    public static bool? Read() => ReadValue() is { } value ? IsOn(value) : null;

    public static void Set(bool on)
    {
        if (ReadValue() is not { } value || Change(value, on, DateTimeOffset.UtcNow) is not { } changed) return;
        try { Registry.SetValue(Key, "Data", changed, RegistryValueKind.Binary); }
        catch (Exception e) when (IsExpected(e)) { Debug.WriteLine($"Night light: {e.Message}"); }
    }

    private static byte[]? ReadValue()
    {
        try { return Registry.GetValue(Key, "Data", null) as byte[]; }
        catch (Exception e) when (IsExpected(e))
        {
            Debug.WriteLine($"Night light: {e.Message}");
            return null;
        }
    }

    private static bool? IsOn(byte[] value)
    {
        int middle = Start.Length + TimeLength, length = middle + Middle.Length, body = length + 1;
        if (value.Length < body + BodyStart.Length || !Has(value, 0, Start) || !Has(value, middle, Middle)
            || value.Length != body + value[length] + End.Length || !Has(value, body, BodyStart)) return null;

        int next = body + BodyStart.Length;
        bool isOn = Has(value, next, OnMark);
        if (isOn) next += OnMark.Length;
        if (Has(value, next, ByHandMark)) next += ByHandMark.Length;
        return Has(value, next, BodyTime) ? isOn : null;
    }

    private static byte[]? Change(byte[] value, bool on, DateTimeOffset now)
    {
        if (IsOn(value) is null) return null;
        // Windows ignores a change that isn't newer than the last one.
        long time = Math.Max(now.ToUnixTimeSeconds(), ReadNumber(value, Start.Length) + 2);
        byte[] body = [.. BodyStart, .. on ? OnMark : [], .. ByHandMark, .. BodyTime, .. WriteNumber(now.ToFileTime()), 0];
        return [.. Start, .. WriteNumber(time), .. Middle, (byte)body.Length, .. body, .. End];
    }

    private static bool Has(byte[] value, int at, byte[] part) => value.AsSpan(Math.Min(at, value.Length)).StartsWith(part);

    // Numbers are stored 7 bits at a time, lowest first. The high bit says that more follows.
    private static long ReadNumber(byte[] value, int at)
    {
        long number = 0;
        for (int shift = 0; shift < 63; shift += 7, at++)
        {
            number |= (long)(value[at] & 0x7F) << shift;
            if (value[at] < 0x80) break;
        }
        return number;
    }

    private static byte[] WriteNumber(long number)
    {
        var bytes = new List<byte>();
        for (; number >= 0x80; number >>= 7) bytes.Add((byte)(number & 0x7F | 0x80));
        bytes.Add((byte)number);
        return [.. bytes];
    }

    private static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or SecurityException;
}
