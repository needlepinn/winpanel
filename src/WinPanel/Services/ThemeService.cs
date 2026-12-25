using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WinPanel.Services;

/// <summary>Switches Windows and its apps between light and dark mode.</summary>
public static class ThemeService
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsDark
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
    }

    public static void SetDark(bool dark)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
        {
            int light = dark ? 0 : 1;
            key.SetValue("AppsUseLightTheme", light, RegistryValueKind.DWord);
            key.SetValue("SystemUsesLightTheme", light, RegistryValueKind.DWord);
        }

        // Tells running apps to repaint. It waits for each one, so keep it off the UI thread.
        Task.Run(() =>
        {
            const int broadcast = 0xFFFF, settingChange = 0x1A, abortIfHung = 0x2;
            SendMessageTimeout(new IntPtr(broadcast), settingChange, IntPtr.Zero, "ImmersiveColorSet",
                abortIfHung, 200, out _);
        });
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, int message, IntPtr wParam, string lParam,
        int flags, int timeout, out IntPtr result);
}
