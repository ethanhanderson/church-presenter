using ChurchPresenter.Data;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// One sound on each output that its source plays on: a <see cref="MixedSound"/> for each one, because each device has a clock of its own.
/// The sound of a video follows the picture on every output. Without a picture, the first output leads and the others follow it, so two
/// rooms never drift apart. The first sound is always there, also when the source plays nowhere: it is silent then, and the time goes on.
/// Ensures: an output can come and go while the sound plays. UI thread.
/// </summary>
/// <param name="make">Makes the sound for one output. It gets what the sound follows, or null for the one that leads.</param>
/// <param name="picture">The time in the video that shows now, or null for a song.</param>
sealed class SpreadSound(Func<Func<double>?, MixedSound> make, Func<double>? picture = null) : IDisposable
{
    readonly MixedSound _first = make(picture);
    readonly List<MixedSound> _more = [];

    /// <summary>One for each output, the first one first.</summary>
    internal MixedSound[] All => [_first, .. _more];
    /// <summary>The one that says when the sound starts, ends and fails.</summary>
    public MixedSound First => _first;
    /// <summary>The seconds of the sound on the first output.</summary>
    public double Position => _first.Position;
    /// <summary>Seconds. A video knows it only when it is open. Each thread.</summary>
    public double Length { get => _first.Length; set { foreach (var s in All) s.Length = value; } }

    public void Seek(double seconds) { foreach (var s in All) s.Seek(seconds); }

    /// <param name="level">From 0 to 1, before the volume of each output.</param>
    /// <param name="layer">The source that plays it. Its outputs and its channels are in the audio setup.</param>
    public void Tell(bool runs, bool loops, double level, string layer)
    {
        var setup = AudioSetup.Current;
        var outputs = setup.On(setup.PlaysOn(layer));
        int pair = setup.PairOf(layer);
        for (; _more.Count > Math.Max(0, outputs.Count - 1); _more.RemoveAt(_more.Count - 1)) _more[^1].Dispose();
        if (outputs.Count == 0) { _first.Wish = new(runs, loops, 0, 0, SoundPath.Nowhere); return; }
        // A song starts later by the delay of its first output, so the others count from there.
        double lead = picture is null ? outputs[0].DelayMs : 0;
        for (int i = 0; i < outputs.Count; i++)
        {
            if (i > _more.Count) _more.Add(Follower());
            (i == 0 ? _first : _more[i - 1]).Wish = new(runs, loops, Math.Clamp(level * setup.LevelOf(layer, outputs[i]), 0, 1), (outputs[i].DelayMs - lead) / 1000, SoundPath.Of(outputs[i], pair));
        }
    }

    MixedSound Follower()
    {
        var made = make(picture ?? (() => _first.Now));
        if (Length > 0) made.Length = Length;
        return made;
    }

    public void Dispose() { foreach (var s in All) s.Dispose(); }
}
