using System.Text;
using System.Text.RegularExpressions;

namespace WinPanel.Crashes;

/// <summary>What someone can send after the panel didn't close normally. They see all of it first.</summary>
public sealed partial class CrashReport
{
    private const string NewIssue = "https://github.com/needlepinn/winpanel/issues/new";
    private const int MaxLink = 2000; // Windows doesn't open much longer ones

    public string Title { get; }
    public string Text { get; private set; }

    /// <summary>False if the panel just disappeared, for example because someone ended it in Task Manager.</summary>
    public bool HasCrash { get; }

    /// <summary>It ended so soon that it could happen again before anyone can read the question.</summary>
    public bool WasAtStart { get; }

    /// <summary>Opens a new issue on GitHub with the report filled in. Nothing is sent before the person submits it.</summary>
    public Uri Link => new($"{NewIssue}?title={Escape(Title)}&body={Escape(Text)}");

    public CrashReport(PanelRun run)
    {
        string? details = run.Crash ?? WindowsRecords.Find(run);
        HasCrash = details is not null;
        WasAtStart = run.Ended - run.Started < TimeSpan.FromSeconds(15);
        Title = HasCrash ? $"Crash: {Summarize(details!)}" : "WinPanel closed without a crash record";

        var lines = Shorten(details ?? DescribeExit(run.ExitCode));
        Text = Compose(run, lines);
        while (Link.OriginalString.Length > MaxLink && lines.Count > 1)
        {
            lines.RemoveAt(lines.Count - 1);
            Text = Compose(run, [.. lines, "(shortened)"]);
        }
    }

    private static string Compose(PanelRun run, IEnumerable<string> details)
    {
        var text = new StringBuilder("What were you doing when it closed?\n\n\n\n---\n");
        text.Append($"WinPanel {run.Version}\n{AppInfo.Platform}\n");
        if (run.Features is not null) text.Append(run.Features).Append('\n');
        if (run.Ended - run.Started is { } time) text.Append($"Ran for {DescribeTime(time)}\n");
        return text.Append("```\n").AppendJoin('\n', details).Append("\n```\n").ToString();
    }

    private static string DescribeTime(TimeSpan time) => time.TotalMinutes < 1 ? $"{time.TotalSeconds:0} seconds"
        : time.TotalHours < 1 ? $"{time.TotalMinutes:0} minutes" : $"{time.TotalHours:0.0} hours";

    private static string DescribeExit(int? code) => code is { } known
        ? $"No crash was recorded. Exit code {known} (0x{known:X8})."
        : "No crash was recorded.";

    /// <summary>Such as "NullReferenceException in MediaService.Describe".</summary>
    private static string Summarize(string details)
    {
        string error = ErrorName().Match(details) is { Success: true } name ? name.Groups[1].Value : "recorded by Windows";
        return OwnMethod().Match(details) is { Success: true } method ? $"{error} in {method.Groups[1].Value}" : error;
    }

    /// <summary>Keeps where it went wrong and the panel's own code, and only counts the rest of .NET.</summary>
    private static List<string> Shorten(string details)
    {
        var lines = new List<string>();
        int frames = 0, skipped = 0;
        foreach (string line in details.Split('\n').Select(line => line.TrimEnd()))
        {
            bool isFrame = line.StartsWith("   at ");
            if (line.Length == 0 || line.StartsWith("--- End of stack trace")) continue;
            if (isFrame && ++frames > 3 && !line.StartsWith("   at WinPanel."))
            {
                skipped++;
                continue;
            }
            AddSkipped();
            lines.Add(isFrame ? line.Trim() : line);
        }
        AddSkipped();
        return lines;

        void AddSkipped()
        {
            if (skipped > 0) lines.Add($"({skipped} more in .NET)");
            skipped = 0;
        }
    }

    // A plus is a space here, and a third as long as %20.
    private static string Escape(string text) => Uri.EscapeDataString(text).Replace("%20", "+");

    [GeneratedRegex(@"\b(?:\w+\.)*(\w+Exception)\b")] private static partial Regex ErrorName();
    [GeneratedRegex(@"^   at WinPanel\.(?:\w+\.)*?(\w+\.[\w<>.]+)[(\[]", RegexOptions.Multiline)] private static partial Regex OwnMethod();
}
