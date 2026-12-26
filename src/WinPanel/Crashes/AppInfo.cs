using System.Reflection;

namespace WinPanel.Crashes;

public static class AppInfo
{
    /// <summary>Such as "0.3.0 (build 43f2c46)".</summary>
    public static string Version { get; } = ReadVersion();

    public static string Platform { get; } = $"Windows build {Environment.OSVersion.Version.Build}, .NET {Environment.Version}";

    private static string ReadVersion()
    {
        // The version, then a plus and the commit that it was built from.
        string full = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var parts = full.Split('+');
        return parts is [var version, { Length: >= 7 } commit] ? $"{version} (build {commit[..7]})" : parts[0];
    }
}
