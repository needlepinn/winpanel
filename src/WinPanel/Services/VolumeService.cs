using System.Runtime.InteropServices;
using static WinPanel.Services.CoreAudio;

namespace WinPanel.Services;

public sealed record VolumeStatus(double Percent, bool IsMuted);

/// <summary>Reads and sets the default playback device's volume through Core Audio.</summary>
public static class VolumeService
{
    /// <summary>Returns null when there is no playback device.</summary>
    public static VolumeStatus? Read() => Use(v =>
    {
        Marshal.ThrowExceptionForHR(v.GetMasterVolumeLevelScalar(out float level));
        Marshal.ThrowExceptionForHR(v.GetMute(out bool muted));
        return new VolumeStatus(Math.Round(level * 100), muted);
    });

    public static void SetPercent(double percent) => Use(v =>
    {
        Marshal.ThrowExceptionForHR(
            v.SetMasterVolumeLevelScalar((float)Math.Clamp(percent / 100, 0, 1), IntPtr.Zero));
        return true;
    });

    public static void SetMuted(bool muted) => Use(v =>
    {
        int hr = v.SetMute(muted, IntPtr.Zero);
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        return true;
    });

    // Looks the device up every time, so switching headphones or speakers just works.
    private static T? Use<T>(Func<IAudioEndpointVolume, T> action)
    {
        object? device = null, volume = null;
        try
        {
            Marshal.ThrowExceptionForHR(
                CreateEnumerator().GetDefaultAudioEndpoint(0, 1, out var found));
            device = found;
            var iid = typeof(IAudioEndpointVolume).GUID;
            Marshal.ThrowExceptionForHR(found.Activate(ref iid, AnyContext, IntPtr.Zero, out volume));
            return action((IAudioEndpointVolume)volume);
        }
        catch (COMException)
        {
            return default;
        }
        finally
        {
            foreach (var o in new[] { volume, device })
                if (o is not null) Marshal.ReleaseComObject(o);
        }
    }

    // Every method up to the last one used must be declared, in this order.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float db, IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
