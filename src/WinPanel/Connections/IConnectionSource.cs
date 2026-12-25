namespace WinPanel.Connections;

/// <summary>One network or device in a list.</summary>
/// <param name="Rank">Lower comes first; entries with the same rank go by name.</param>
/// <param name="Action">Text of the button that acts on this entry, or null when there is nothing to do.</param>
/// <param name="Note">Something to know before acting, or null.</param>
public sealed record ConnectionEntry(string Id, string Name, string Glyph, string Detail, bool IsConnected,
    int Rank, string? Action, bool NeedsPassword = false, string? Note = null);

/// <summary>Shown in place of the list, for example when Wi-Fi is off.</summary>
public sealed record ConnectionNotice(string Text, string? Action = null, Func<Task>? RunAsync = null);

public sealed record ConnectionList(IReadOnlyList<ConnectionEntry> Entries, ConnectionNotice? Notice = null);

/// <param name="Error">What went wrong, or null after success.</param>
/// <param name="AskPassword">True when a new password could help.</param>
public sealed record ConnectionResult(string? Error = null, bool AskPassword = false);

/// <summary>Questions that come up while a device is pairing.</summary>
public interface IPairingPrompt
{
    void Show(string text);
    Task<bool> ConfirmAsync(string text);
    Task<string?> AskCodeAsync(string text);
}

/// <summary>What a <see cref="ConnectionPage"/> lists: Wi-Fi networks or Bluetooth devices.</summary>
public interface IConnectionSource : IDisposable
{
    string Title { get; }
    string SettingsText { get; }
    void OpenSettings();

    /// <summary>Returns what is known now, without searching.</summary>
    Task<ConnectionList> ReadAsync();

    /// <summary>Looks for more nearby, and ends when the search does.</summary>
    Task SearchAsync();

    /// <summary>Does what the entry's button says.</summary>
    Task<ConnectionResult> ActAsync(string id, string? password, IPairingPrompt prompt);
}
