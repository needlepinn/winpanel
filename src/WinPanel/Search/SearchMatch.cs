using System.Globalization;

namespace WinPanel.Search;

/// <summary>Decides how well a name fits what was typed.</summary>
public static class SearchMatch
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    private static readonly char[] Gaps = [' ', '-', '_', '.', '(', ')', '&', ',', '/'];

    /// <summary>Returns null for no match. Lower is better.</summary>
    public static int? Rank(string name, string typed)
    {
        typed = typed.Trim();
        if (typed.Length == 0) return 0;
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        if (compare.IsPrefix(name, typed, Loose)) return 0;

        string[] words = name.Split(Gaps, StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(word => compare.IsPrefix(word, typed, Loose))) return 1;

        // Every typed word starts some word of the name, as in "vis code".
        string[] parts = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.All(part => words.Any(word => compare.IsPrefix(word, part, Loose)))) return 2;

        string initials = string.Concat(words.Select(word => word[0]));
        if (typed.Length > 1 && compare.IsPrefix(initials, typed, Loose)) return 3;
        return typed.Length > 2 && compare.IndexOf(name, typed, Loose) >= 0 ? 4 : null;
    }

    /// <summary>What is left of a name after the typed start of it, or null if it starts with something else.</summary>
    public static string? Rest(string name, string typed) =>
        typed.Length > 0 && name.Length > typed.Length && name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)
            ? name[typed.Length..] : null;
}
