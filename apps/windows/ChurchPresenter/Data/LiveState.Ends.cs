using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>What happens when a video or a song is over, and the service that goes on by itself.</summary>
public sealed partial class LiveState
{
    bool _continuous;
    /// <summary>
    /// When the video or the song of a media card is over, the next item of the service starts. Everything else has no end, so it
    /// waits for the operator: a song, a presentation, a passage, an image, a live input and a loop.
    /// </summary>
    public bool Continuous { get => _continuous; set => Set(ref _continuous, value); }

    /// <summary>A media card, or an item with Foreground, takes the room: the words go, and the audio bin too when the setting says so.</summary>
    void MakeRoom(string key, LayerCue cue)
    {
        // A cue plays its media as a bin does: the item says whether it goes behind the words or takes them off.
        bool plain = _bringer is null or { Item.Kind: ItemKind.Cue };
        if (key == "audio" || !(plain ? cue.Foreground : _bringer!.IsMedia)) return;
        // A slide with words keeps them, and TakeSlide already took the words off for a media card.
        if (plain && L("slide") is { IsOn: true, IsLocked: false } slide) { slide.IsOn = false; if (!_dry) MarkLiveItem(); }
        if (MediaSettings.Current.ForegroundStopsAudio && cue.Kind == MediaKind.Video && L("audio") is { IsOn: true, IsLocked: false } audio) { audio.FadeSeconds = 0; audio.IsOn = false; }
    }

    /// <summary>
    /// The player reached the end of a cue. It says so at once, and the tick finds it only up to a second later. Ensures: one end
    /// counts once, whoever sees it first.
    /// </summary>
    internal void PlayedOut(TransportSource t, int cue)
    {
        if (t.CueOrder != cue || !t.IsPlaying || t.IsLooping || !Transport.Contains(t) || !L(t.LayerKey).IsOn) return;
        t.GoOn(t.Duration);
        t.IsPlaying = false;
        // A macro that waits for this end goes first, as in the tick.
        foreach (var r in _runs.Where(r => r.WaitLayer == t.LayerKey).ToList()) if (!r.IsOver) Advance(r);
        OnMediaEnded(t.LayerKey, cue);
    }

    /// <summary>What a layer plays is at its end, and does not go on.</summary>
    bool IsOver(string key) => Transport.FirstOrDefault(t => t.LayerKey == key) is { IsPlaying: false, Duration: > 0 } t && t.Position >= t.Duration;

    readonly List<(TransportSource Source, int Cue, string Why)> _notPlaying = [];
    /// <summary>The videos that are on now and that the player cannot play, and why. OutputChanged tells of a change.</summary>
    public IReadOnlyList<(TransportSource Source, int Cue, string Why)> NotPlaying
    {
        get { _notPlaying.RemoveAll(n => n.Source.CueOrder != n.Cue || !Transport.Contains(n.Source) || !L(n.Source.LayerKey).IsOn); return _notPlaying.ToList(); }
    }

    int _failures;
    /// <summary>
    /// The player cannot play the file of a cue. The operator hears why. A song goes off, and in a playlist that plays on, the next song
    /// starts. A video keeps its time, so a macro or a service that waits for its end goes on, and it is in <see cref="NotPlaying"/> until then.
    /// </summary>
    internal void PlayFailed(TransportSource t, int cue, string why)
    {
        if (t.CueOrder != cue || !Transport.Contains(t)) return;
        if (t.LayerKey != "audio")
        {
            _notPlaying.RemoveAll(n => n.Source == t);
            _notPlaying.Add((t, cue, why));
            RaiseOutput();
            return;
        }
        Announce(why);
        if (!t.IsPlaying) return;
        t.IsPlaying = false;
        // A list where no song plays must not go round for ever.
        if (PlayingList is { } list && PlayThrough && ++_failures < list.Tracks.Count && _track is { } track && NextTrack(list, PlaceOf(track)) is { } next) CueTrack(list, next);
        // Nothing sounds, so the layer is off, and the next click on the song tries again.
        else { Stop(t.LayerKey); RaiseOutput(); }
    }
    /// <summary>A song plays, so the next failure is the first one again.</summary>
    internal void PlaysNow() => _failures = 0;

    /// <summary>
    /// One end makes one step at most. In this order: the next song of a playlist, the next slide of the service, the next item of the
    /// folder, and last the clear. What a slide brought never goes to the folder, so at the end of the service nothing new starts.
    /// </summary>
    void OnMediaEnded(string key, int cue)
    {
        var why = $"{L(key).Name} ended";
        // A macro that waited for this end can have put something new here. That one did not end.
        if (Transport.FirstOrDefault(t => t.LayerKey == key) is { } t && t.CueOrder == cue && L(key).IsOn)
        {
            bool next = t.AtEnd == EndAction.Next;
            if (!(PlaysOn(key, cue, next) ?? (GoesOn(key, next) || next && !IsFromService(key) && PlaysNextOfFolder(key))) && t.AtEnd == EndAction.Stop) Stop(key);
        }
        FireTriggers(TriggerKind.MediaEnds, key, why);
    }

    /// <summary>
    /// The next song of the playlist, when the playlist plays on or the song itself says so. False at the end of the playlist, and null
    /// when the song does not belong to one.
    /// </summary>
    bool? PlaysOn(string key, int cue, bool next)
    {
        if (key != "audio") return null;
        var current = L("audio").Content;
        bool started = _track is { } from && from.Cue == cue && Playlists.Contains(from.List);
        if (started && _track is { } t) return (PlayThrough || next) && NextTrack(t.List, PlaceOf(t)) is { } after && CueTrack(t.List, after);
        // The song of a card belongs to the service. Another song that did not start from a playlist goes on in the first one that has it.
        if (!PlayThrough || next || Continuous && Bringer(key) is { } spot && On(spot)!.IsMedia) return null;
        foreach (var list in Playlists.OrderByDescending(p => p == _track?.List))
        {
            int at = list.Tracks.ToList().FindIndex(p => current.StartsWith(p, StringComparison.Ordinal));
            if (at >= 0) return NextTrack(list, at) is { } following && CueTrack(list, following);
        }
        return null;
    }

    /// <summary>The next slide of the service, when the live slide brought what ended.</summary>
    bool GoesOn(string key, bool next)
    {
        // With no window there is no operator who sees that the service goes on.
        if (!_attended || Bringer(key) is not { } spot || SlideAt(spot.Index) is null || !(next || Continuous && On(spot)!.IsMedia)) return false;
        int at = spot.Index + 1;
        while (at < Slides.Count && (!Slides[at].IsEnabled || Slides[at] is { IsMedia: true, Item.IsMissing: true })) at++;
        if (at >= Slides.Count) return false;
        TakeSlide(at, step: true);
        return true;
    }

    /// <summary>True when the service goes on after this source, for the mark in the transport.</summary>
    public bool ServiceGoesOn(TransportSource t) => !t.IsLooping && Bringer(t.LayerKey) is { } spot && (Continuous && On(spot)!.IsMedia || t.AtEnd == EndAction.Next) && spot.Index + 1 < Slides.Count;

    /// <summary>True when a live slide brought what the layer plays.</summary>
    public bool IsFromService(string key) => Bringer(key) is not null;

    /// <summary>The live slide that brought what a layer plays, the one that was taken last first; null when it came from elsewhere.</summary>
    LiveSpot? Bringer(string key) => Spots.OrderByDescending(s => s == _place).FirstOrDefault(s => Brings(On(s), key));

    /// <summary>True when what a layer plays came with this slide, and not later from a bin, a playlist or a macro.</summary>
    bool Brings(Slide? slide, string key)
    {
        if (slide is null || CueOn(key) is not { } cue) return false;
        var name = cue.Source.Length > 0 ? cue.Source : cue.Title;
        return slide.Media?.Name == name || slide.Actions.Steps.OfType<CueStep>().Any(s => s.Source == name);
    }

    /// <summary>The next item of the same folder of the bin that has an end or a picture and is there.</summary>
    bool PlaysNextOfFolder(string key)
    {
        if (CueOn(key) is not { } cue || MediaBin.Find(cue.Source) is not { } item) return false;
        var after = MediaBin.Items.SkipWhile(i => i != item).Skip(1).FirstOrDefault(i => i.IsAudio == item.IsAudio && i.FolderId == item.FolderId && i is { IsMissing: false, Shader: null });
        if (after is null) return false;
        Cue(key, after.ToCue());
        return true;
    }

    /// <summary>The end clears the layer. It is not a clear by the operator, so Ctrl+Z still takes back what the operator did last.</summary>
    void Stop(string key)
    {
        if (L(key).IsLocked) return;
        L(key).FadeSeconds = 0;
        L(key).IsOn = false;
        Commit($"{L(key).Name} ended", "\uE894");
        RaiseOutput();
    }
}
