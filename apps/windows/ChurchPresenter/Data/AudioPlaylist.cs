using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>
/// A named, ordered list of audio bin titles. A song's loop choice belongs to the playlist: by default a song loops
/// when its file does (a pad), and the operator can change that per playlist from the song's menu.
/// </summary>
public sealed class AudioPlaylist : Observable
{
    public AudioPlaylist(string name, params string[] tracks) { Name = name; foreach (var t in tracks) Tracks.Add(t); }

    public string Name { get; }
    public ObservableCollection<string> Tracks { get; } = [];
    readonly Dictionary<string, bool> _loops = [];

    /// <summary>True when the song plays again at its end: the playlist's choice, else the file's own loop flag.</summary>
    public bool Loops(string name) => _loops.TryGetValue(name, out var v) ? v : SourceCatalog.Find(name)?.Cue.Loop == true;

    public void SetLoops(string name, bool loops) { _loops[name] = loops; Raise(nameof(Tracks)); }

    /// <summary>Moves a song by <paramref name="by"/> places. Ensures: the order changes only inside the list's bounds.</summary>
    public void Move(string name, int by)
    {
        int at = Tracks.IndexOf(name), to = at + by;
        if (at >= 0 && to >= 0 && to < Tracks.Count) Tracks.Move(at, to);
    }
}
