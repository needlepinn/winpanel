using System.Diagnostics.Eventing.Reader;
using System.Globalization;

namespace WinPanel.Crashes;

/// <summary>
/// Looks in the Windows event log for a crash that the panel couldn't record itself, such as one in a graphics driver.
/// </summary>
internal static class WindowsRecords
{
    private const int AppCrash = 1000, AppHang = 1002, DotNetCrash = 1026;

    public static string? Find(PanelRun run)
    {
        string from = run.Started.ToString("o", CultureInfo.InvariantCulture);
        string to = (run.Ended ?? DateTime.UtcNow).AddMinutes(1).ToString("o", CultureInfo.InvariantCulture);
        string wanted = $"*[System[(EventID={AppCrash} or EventID={AppHang} or EventID={DotNetCrash}) and " +
            $"TimeCreated[@SystemTime>='{from}' and @SystemTime<='{to}']]]";
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, wanted) { ReverseDirection = true });
            string? crash = null;
            while (reader.ReadEvent() is { } record)
            {
                using var _ = record;
                string[] values = [.. record.Properties.Select(property => property.Value?.ToString() ?? "")];
                // Newest first: the details from .NET come just before the crash that they belong to, and don't name the process.
                if (crash is not null)
                {
                    if (record.Id == DotNetCrash && values is [var details, ..] && details.Contains("Application: WinPanel.exe"))
                        crash = $"{crash}\n{details.Trim()}";
                    break;
                }
                if (record.Id == AppCrash && values.Length > 8 && IsProcess(values[8], run))
                    crash = $"Windows recorded a crash in {values[3]}, code {values[6]}, at {values[7]}.";
                else if (record.Id == AppHang && values.Length > 2 && IsProcess(values[2], run))
                    return "Windows recorded that the panel stopped responding.";
            }
            return crash is null ? null : Private.Remove(crash);
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { return null; }
    }

    // Uses the values rather than the message, because Windows translates the message.
    // Windows writes the process id as a number or as hexadecimal text.
    private static bool IsProcess(string value, PanelRun run) =>
        value == run.Process.ToString() || value.Replace("0x", "").Equals(run.Process.ToString("x"), StringComparison.OrdinalIgnoreCase);
}
