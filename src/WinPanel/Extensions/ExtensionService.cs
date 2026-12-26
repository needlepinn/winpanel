using System.Collections.ObjectModel;

namespace WinPanel.Extensions;

/// <summary>Runs the extensions that the user turned on, and no others.</summary>
public sealed class ExtensionService : IDisposable
{
    private string[] _ids = [];

    public ObservableCollection<RunningExtension> Running { get; } = [];

    /// <param name="ids">Names of the folders of the extensions to run.</param>
    public void Run(IEnumerable<string> ids)
    {
        var wanted = ids.Distinct().Order().ToArray();
        if (wanted.SequenceEqual(_ids)) return;
        _ids = wanted;

        foreach (var extension in Running.Where(e => !wanted.Contains(e.Info.Id)).ToList())
        {
            extension.Stop();
            Running.Remove(extension);
        }
        if (wanted.Length == 0) return;
        int index = 0;
        foreach (var found in ExtensionFolder.Find().Where(e => wanted.Contains(e.Id)))
        {
            if (index == Running.Count || Running[index].Info.Id != found.Id) Running.Insert(index, new RunningExtension(found));
            index++;
        }
    }

    public void Dispose() => Run([]);
}
