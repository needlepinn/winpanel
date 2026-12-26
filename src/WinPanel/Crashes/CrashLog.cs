using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace WinPanel.Crashes;

/// <summary>What is known about one run of the panel.</summary>
/// <param name="Crash">The error that ended it, if .NET saw one.</param>
/// <param name="ExitCode">Only known while the taskbar was hidden, because the second process sees it.</param>
public sealed record PanelRun(int Process, DateTime Started, string Version, string? Features = null,
    string? Crash = null, int? ExitCode = null, DateTime? Ended = null);

/// <summary>
/// Writes Logs\panel.log. A small file next to it is there for as long as the panel runs, so if the next start finds
/// it, the panel didn't close normally, even if nothing recorded a crash.
/// </summary>
public sealed class CrashLog
{
    private const int MaxLogSize = 200_000, MaxBackgroundErrors = 50;

    private readonly string _log, _runFile;
    private readonly Lock _lock = new();
    private PanelRun? _run;
    private int _backgroundErrors;

    public string Folder { get; }

    public CrashLog(string settingsFolder)
    {
        Folder = Path.Combine(settingsFolder, "Logs");
        _log = Path.Combine(Folder, "panel.log");
        _runFile = RunFile(settingsFolder);
    }

    private static string RunFile(string settingsFolder) => Path.Combine(settingsFolder, "Logs", "running.json");

    /// <summary>Returns the last run if it didn't close normally.</summary>
    public PanelRun? Begin(string features)
    {
        var last = Read(_runFile);
        ShortenLog();
        _run = new PanelRun(Environment.ProcessId, DateTime.UtcNow, AppInfo.Version, features);
        Save(_runFile, _run);
        Write($"Started WinPanel {AppInfo.Version}. {AppInfo.Platform}.");
        if (last is null) return null;

        // Then the PC lost power or was restarted by force, which is not the panel's fault.
        var pcStarted = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
        bool isPcToBlame = last.Crash is null && last.Started < pcStarted;
        Write(isPcToBlame ? "The PC stopped before the panel had closed." : "The panel didn't close normally last time.");
        return isPcToBlame ? null : last;
    }

    /// <summary>The panel closes normally from here on.</summary>
    public void End(string reason)
    {
        if (_run is null || _run.Crash is not null) return;
        _run = null;
        Write(reason);
        Try(() => File.Delete(_runFile));
    }

    /// <summary>For an error that ends the panel.</summary>
    public void RecordCrash(Exception error)
    {
        string details = Private.Remove(error.ToString());
        Write($"Crashed. {details}");
        if (_run is null) return;
        _run = _run with { Crash = details, Ended = DateTime.UtcNow };
        Save(_runFile, _run);
    }

    /// <summary>For an error that the panel survives.</summary>
    public void RecordBackgroundError(Exception error)
    {
        if (Interlocked.Increment(ref _backgroundErrors) <= MaxBackgroundErrors)
            Write($"Error in the background. {Private.Remove(error.GetBaseException().ToString())}");
    }

    public void Write(string text) => Try(() =>
    {
        lock (_lock)
        {
            Directory.CreateDirectory(Folder);
            File.AppendAllText(_log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
        }
    });

    /// <summary>The second process calls this when the panel ended without closing normally.</summary>
    public static void RecordExit(string settingsFolder, int process, int? exitCode)
    {
        string file = RunFile(settingsFolder);
        if (Read(file) is { } run && run.Process == process)
            Save(file, run with { ExitCode = exitCode, Ended = run.Ended ?? DateTime.UtcNow });
    }

    private void ShortenLog() => Try(() =>
    {
        if (new FileInfo(_log) is not { Exists: true, Length: > MaxLogSize }) return;
        string text = File.ReadAllText(_log);
        File.WriteAllText(_log, text[(text.Length / 2)..]);
    });

    private static PanelRun? Read(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<PanelRun>(File.ReadAllText(file)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static void Save(string file, PanelRun run) => Try(() =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(run));
    });

    // The log must never be what stops the panel.
    private static void Try(Action write)
    {
        try { write(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.WriteLine(e); }
    }
}
