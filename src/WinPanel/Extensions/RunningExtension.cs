using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace WinPanel.Extensions;

/// <summary>Runs an extension's program now and then, and keeps what it says. It is a separate process, so it can't crash the panel.</summary>
public sealed class RunningExtension : INotifyPropertyChanged
{
    private const int MaxOutput = 100_000;
    private const string WarningIcon = "\uE7BA";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _oneAtATime = new(1);
    private ExtensionOutput? _output;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Extension Info { get; }

    /// <summary>What went wrong in the last run, or null.</summary>
    public string? Error { get; private set; }

    public string Name => Info.Name;
    public IReadOnlyList<ExtensionItem> Items => Error is null ? _output?.Items ?? [] : [];
    public string Icon => Error is null ? _output?.Icon ?? "" : WarningIcon;
    public string Text => Error is null ? _output?.Text ?? "" : "";
    public string ToolTip => Error is not null ? $"{Name} has a problem" : string.IsNullOrEmpty(_output?.Tooltip) ? Name : _output.Tooltip;
    public string FullName => Text.Length > 0 ? $"{Name}: {Text}" : ToolTip;
    public Visibility IconVisibility => Icon.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TextVisibility => Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>An extension hides by writing no text and no icon.</summary>
    public Visibility Visibility => Error is null && _output is not { IsEmpty: false } ? Visibility.Collapsed : Visibility.Visible;

    public RunningExtension(Extension info)
    {
        Info = info;
        _ = KeepRunningAsync();
    }

    private async Task KeepRunningAsync()
    {
        try
        {
            while (true)
            {
                await RunAsync();
                await Task.Delay(Info.Interval, _stop.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Also ends the program if it is running.</summary>
    public void Stop() => _stop.Cancel();

    /// <param name="extra">Arguments of the row that was clicked.</param>
    public async Task RunAsync(params string[] extra)
    {
        ExtensionOutput? output = null;
        string? error = null;
        try
        {
            await _oneAtATime.WaitAsync(_stop.Token);
            try { output = ExtensionOutput.Parse(await ReadAsync(extra)); }
            finally { _oneAtATime.Release(); }
        }
        catch (OperationCanceledException) { return; }
        catch (JsonException) { error = "It didn't write valid JSON."; }
        catch (Win32Exception e) { error = $"{Info.Command} couldn't start: {new Win32Exception(e.NativeErrorCode).Message}"; }
        catch (Exception e) when (e is IOException or InvalidOperationException) { error = e.Message; }

        if (_stop.IsCancellationRequested) return;
        if (output is not null) _output = output;
        Error = error;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); // null means everything
    }

    private async Task<string> ReadAsync(string[] extra)
    {
        string command = Info.Command;
        string local = Path.Combine(Info.Folder, command);
        if (File.Exists(local)) command = local;
        // Windows runs these through cmd.exe, which can read a row's text as commands.
        if (Path.GetExtension(command).ToLowerInvariant() is ".bat" or ".cmd")
            throw new InvalidOperationException("Batch files aren't supported. Use a program such as powershell.exe.");

        var start = new ProcessStartInfo(command)
        {
            WorkingDirectory = Info.Folder,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (string argument in Info.Arguments.Concat(extra)) start.ArgumentList.Add(argument);

        using var process = await Task.Run(() => Process.Start(start)) ?? throw new InvalidOperationException("It didn't start.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        limit.CancelAfter(Limit);
        using var kill = limit.Token.Register(() => Kill(process));
        try
        {
            process.StandardInput.Close();
            var errors = ReadSomeAsync(process.StandardError, limit.Token);
            string output = await ReadSomeAsync(process.StandardOutput, limit.Token);
            string problem = await errors;
            await process.WaitForExitAsync(limit.Token);
            if (process.ExitCode == 0) return output;
            problem = problem.Trim();
            throw new InvalidOperationException(problem.Length == 0 ? $"It ended with error {process.ExitCode}."
                : problem.Length > 300 ? problem[..300] + "…" : problem);
        }
        catch (OperationCanceledException) when (!_stop.IsCancellationRequested)
        {
            throw new InvalidOperationException($"It took longer than {Limit.TotalSeconds:0} seconds.");
        }
    }

    // Reads to the end, but keeps only the first part.
    private static async Task<string> ReadSomeAsync(StreamReader reader, CancellationToken stop)
    {
        var text = new StringBuilder();
        var buffer = new char[4096];
        int count;
        while ((count = await reader.ReadAsync(buffer, stop)) > 0)
            if (text.Length < MaxOutput) text.Append(buffer, 0, count);
        return text.ToString();
    }

    private static void Kill(Process process)
    {
        try { process.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { } // already gone
    }
}
