using System.ComponentModel;
using System.Windows;

namespace WinPanel.Connections;

/// <summary>A row in the list: the entry itself, and what the user is doing with it.</summary>
public sealed class ConnectionItem(ConnectionEntry entry) : INotifyPropertyChanged, IPairingPrompt
{
    private ConnectionEntry _entry = entry;
    private bool _isExpanded, _isBusy, _askPassword, _promptsForCode;
    private string? _error, _prompt;
    private TaskCompletionSource<string?>? _answer;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ConnectionEntry Entry => _entry;
    public string Name => _entry.Name;
    public string Glyph => _entry.Glyph;
    public bool IsBusy => _isBusy;
    public bool IsExpanded => _isExpanded;
    public bool IsPrompting => _answer is not null;

    public string Detail => !_isBusy ? _entry.Detail : _entry.Action switch
    {
        "Disconnect" => "Disconnecting…",
        "Pair" => "Pairing…",
        _ => "Connecting…",
    };

    public string? Message => _prompt ?? (_isBusy ? null : _error ?? _entry.Note);
    public bool WantsInput => IsPrompting ? _promptsForCode : !_isBusy && (_askPassword || _entry.NeedsPassword);
    public string InputLabel => IsPrompting ? "Code" : "Password";
    public string? ButtonText => IsPrompting ? (_promptsForCode ? "OK" : "Yes") : _isBusy ? null : _entry.Action;

    public Visibility ConnectedVisibility => Show(_entry.IsConnected);
    public Visibility DetailsVisibility => Show(_isExpanded && (Message is not null || WantsInput || ButtonText is not null));
    public Visibility MessageVisibility => Show(Message is not null);
    public Visibility InputVisibility => Show(WantsInput);
    public Visibility ButtonVisibility => Show(ButtonText is not null);
    public Visibility CancelVisibility => Show(IsPrompting);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public void Update(ConnectionEntry entry)
    {
        if (entry == _entry || _isBusy) return;
        // The situation changed, so an old error no longer applies.
        if (entry.IsConnected != _entry.IsConnected) (_error, _askPassword) = (null, false);
        _entry = entry;
        Refresh();
    }

    public void SetExpanded(bool expanded)
    {
        if (!expanded && !_isBusy) _error = null;
        _isExpanded = expanded;
        Refresh();
    }

    public void Begin()
    {
        (_isBusy, _error) = (true, null);
        Refresh();
    }

    public void End(ConnectionResult result)
    {
        Answer(null);
        (_isBusy, _prompt, _error) = (false, null, result.Error);
        _askPassword = result.Error is not null && (_askPassword || result.AskPassword);
        Refresh();
    }

    public void ShowError(string error)
    {
        _error = error;
        Refresh();
    }

    void IPairingPrompt.Show(string text)
    {
        _prompt = text;
        Refresh();
    }

    async Task<bool> IPairingPrompt.ConfirmAsync(string text) => await AskAsync(text, forCode: false) is not null;

    Task<string?> IPairingPrompt.AskCodeAsync(string text) => AskAsync(text, forCode: true);

    private Task<string?> AskAsync(string text, bool forCode)
    {
        _answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        (_prompt, _promptsForCode) = (text, forCode);
        var task = _answer.Task;
        Refresh();
        return task;
    }

    /// <summary>Answers the open question; null means no.</summary>
    public void Answer(string? answer)
    {
        var waiting = _answer;
        if (waiting is null) return;
        (_answer, _prompt) = (null, null);
        waiting.TrySetResult(answer);
        Refresh();
    }

    // An empty name tells WPF to read every property again. It moves this to the UI thread itself.
    private void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
