using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Data;

/// <summary>
/// A named, ordered list of audio bin titles. A song's loop choice belongs to the playlist: by default a song loops
/// when its file does (a pad), and the operator can change that per playlist from the song's menu.
/// </summary>
public sealed class AudioPlaylist : Observable, IContent
{
    [JsonConstructor] public AudioPlaylist() { }
    public AudioPlaylist(string name, params string[] tracks) { Name = name; foreach (var t in tracks) Tracks.Add(t); }

    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    [Stored] public ObservableCollection<string> Tracks { get; } = [];
    /// <summary>The loop choices made for this playlist, by song. A song that is not here follows its file.</summary>
    [Stored] public Dictionary<string, bool> LoopChoices { get; } = [];

    /// <summary>True when the song plays again at its end: the playlist's choice, else the file's own loop flag.</summary>
    public bool Loops(string name) => LoopChoices.TryGetValue(name, out var v) ? v : SourceCatalog.Find(name)?.Cue.AtEnd == Storage.EndAction.Loop;

    public void SetLoops(string name, bool loops) { LoopChoices[name] = loops; Raise(nameof(Tracks)); }

    /// <summary>Moves a song by <paramref name="by"/> places. Ensures: the order changes only inside the list's bounds.</summary>
    public void Move(string name, int by)
    {
        int at = Tracks.IndexOf(name), to = at + by;
        if (at >= 0 && to >= 0 && to < Tracks.Count) Tracks.Move(at, to);
    }
}
