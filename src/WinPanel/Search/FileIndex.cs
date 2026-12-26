using System.IO;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;

namespace WinPanel.Search;

/// <summary>Finds files by name in the index that Windows Search keeps. Nothing leaves the PC.</summary>
public static class FileIndex
{
    private const int AtMost = 200;
    // What programs keep for themselves. Shortcuts there are the apps that search finds anyway.
    private static readonly string[] Hidden =
        [@"\AppData\", @"\ProgramData\", @"\node_modules\", @"\.git\", @"\$Recycle.Bin\", @"\Windows\"];

    /// <summary>Slow. Call it on another thread.</summary>
    /// <returns>The newest first, or null when Windows Search is off.</returns>
    public static List<string>? Find(string typed)
    {
        string[] words = new string([.. typed.Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        string wanted = string.Join(" AND ", words.Select(word => $"\"{word}*\""));

        dynamic? connection = null;
        try
        {
            connection = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection", throwOnError: true)!)!;
            connection.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            dynamic rows = connection.Execute($"SELECT TOP {AtMost} System.ItemUrl FROM SystemIndex WHERE SCOPE='file:' " +
                $"AND CONTAINS(System.FileName, '{wanted}') ORDER BY System.DateModified DESC");
            if (rows.EOF) return [];
            var found = new List<string>();
            foreach (object? value in (object[,])rows.GetRows())
                if (value is string address && ToPath(address) is { } path && !IsHidden(path) && Path.Exists(path)) found.Add(path);
            return found;
        }
        catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException) { return null; }
        finally
        {
            if (connection is not null) Marshal.FinalReleaseComObject(connection);
        }
    }

    private static string? ToPath(string address) =>
        address.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? address[5..].Replace('/', '\\') : null;

    private static bool IsHidden(string path) =>
        path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || Hidden.Any(part => path.Contains(part, StringComparison.OrdinalIgnoreCase));
}
