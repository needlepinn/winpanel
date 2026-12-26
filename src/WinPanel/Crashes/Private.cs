using System.Text.RegularExpressions;

namespace WinPanel.Crashes;

/// <summary>Keeps personal details out of the log and the reports, which are public once someone submits them.</summary>
internal static partial class Private
{
    public static string Remove(string text)
    {
        text = SourceFile().Replace(text, " in $1:line");
        text = Address().Replace(text, "(address)");
        text = FilePath().Replace(text, "(path)");
        text = RemoveName(text, Environment.UserName, "(user)");
        return RemoveName(text, Environment.MachineName, "(PC)");
    }

    // Very short names would also match parts of the code's own names.
    private static string RemoveName(string text, string name, string instead) =>
        name.Length < 3 ? text : Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", instead, RegexOptions.IgnoreCase);

    /// <summary>In a stack trace: keeps the name of the file and the line.</summary>
    [GeneratedRegex(@" in [A-Za-z]:\\[^\r\n]*?([^\\\r\n]+):line")] private static partial Regex SourceFile();

    [GeneratedRegex(@"\b[a-z][a-z0-9+.-]*://[^\s""'<>]+", RegexOptions.IgnoreCase)] private static partial Regex Address();

    /// <summary>Paths can have spaces, so this takes everything up to a quote or the end of the line.</summary>
    [GeneratedRegex(@"(\b[A-Za-z]:\\|\\\\)[^\r\n""'<>|]*")] private static partial Regex FilePath();
}
