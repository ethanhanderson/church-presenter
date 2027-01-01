using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Dispatching;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Plays the songs of the audio layer, and the test tone of the routing page. The live state says what plays, and the transport of the
/// layer says if it plays and where, as for a video. Each cue has a sound of its own, so two songs can fade into each other. Ensures: a
/// sound never changes the live state; it only reports that a song ended or cannot play. UI thread, but for the events of the sounds.
/// </summary>
static class SoundDeck
{
    sealed class Song(TransportSource source, BinItem item)
    {
        public readonly TransportSource Source = source;
        public readonly int Order = source.CueOrder;
        public readonly BinItem Item = item;
        public readonly SpreadSound Sound = PlayerFiles.Hear(item);
        public volatile bool IsOpen, HasEnded, HasFailed;
        public bool Plays;
        /// <summary>From 0 to 1. The level goes to its goal at this speed each second.</summary>
        public double Level, Goal, Speed;
        /// <summary>The song has another one after it, so it goes away when it is silent.</summary>
        public bool IsLeaving;
        /// <summary>The song waits for the delay of its first output before its first sound.</summary>
        public bool Waits;
    }

    static Song? _song;
    static readonly List<Song> _leaving = [];
    static readonly Dictionary<AudioOutput, MixedSound> _tones = [];
    static DispatcherQueue _queue = null!;
    static DispatcherQueueTimer? _fader;
    static long _faded;

    static LiveState Live => LiveState.Current;
    static AudioSetup Setup => AudioSetup.Current;

    public static void Start() { _queue = DispatcherQueue.GetForCurrentThread(); }

    public static void Stop()
    {
        _fader?.Stop();
        if (_song is { } s) End(s);
        _song = null;
        foreach (var l in _leaving) End(l);
        _leaving.Clear();
        PreviewSound.Stop();
        foreach (var t in _tones.Values) t.Dispose();
        _tones.Clear();
    }

    /// <summary>Makes the songs follow the audio layer and its transport.</summary>
    public static void Sync()
    {
        if (Live.Layers.FirstOrDefault(l => l.Kind == LayerKind.Audio) is not { } layer) return;
        var source = Live.Transport.FirstOrDefault(t => t.LayerKey == layer.Key);
        if (_song is { } old && (old.Source != source || old.Order != source.CueOrder)) { _song = null; Leave(old); }
        if (_song is null && layer.IsOn && source is not null && Wanted(layer) is { } item) _song = Open(source, item);
        if (_song is { } song) Follow(song, layer);
    }

    /// <summary>The bin item that the layer must play, or null when its file is not there.</summary>
    static BinItem? Wanted(Layer layer) => Live.CueOn(layer.Key) is { Kind: MediaKind.Audio } cue && MediaBin.Find(cue.Source) is { File.Length: > 0, IsMissing: false } item ? item : null;

    static Song Open(TransportSource source, BinItem item)
    {
        var s = new Song(source, item);
        s.Sound.First.Started += () => { s.IsOpen = true; _queue.Post(Live.PlaysNow); };
        s.Sound.First.Ended += () => { s.HasEnded = true; _queue.Post(() => { if (_song == s) Live.PlayedOut(source, s.Order); }); };
        s.Sound.First.Failed += e => _queue.Post(() => Failed(s, e));
        s.Sound.Seek(source.Position);
        double delay = Setup.On(Setup.PlaysOn(source.LayerKey)).FirstOrDefault()?.DelayMs ?? 0;
        s.Waits = delay > 0 && source.Position == 0;
        if (s.Waits) VideoDeck.After(delay / 1000, () => { s.Waits = false; if (_song == s) Sync(); });
        return s;
    }

    static void Follow(Song s, Layer layer)
    {
        if (s.HasFailed) return;
        if (layer.IsOn)
        {
            s.Plays = s.Source.IsPlaying && !s.Waits;
            // The song fades in from its first sound, so not while it waits.
            if (!s.Waits) Fade(s, 1, Setup.TransitionSeconds);
        }
        // A clear of a macro has its own time. The song stops when it is silent, and an undo of the clear brings it back.
        else Fade(s, 0, layer.FadeSeconds > 0 ? layer.FadeSeconds : Setup.TransitionSeconds);
        Tell(s);
    }

    static void Leave(Song s)
    {
        s.IsLeaving = true;
        bool silent = s.HasFailed || s.HasEnded || !s.Plays;
        _leaving.Add(s);
        Fade(s, 0, silent ? 0 : Setup.TransitionSeconds);
    }

    // ---- Level ----

    static void Fade(Song s, double goal, double seconds)
    {
        if (s.Goal == goal && !(s.IsLeaving && s.Level == 0)) return;
        (s.Goal, s.Speed) = (goal, seconds > 0 ? 1 / seconds : double.PositiveInfinity);
        if (double.IsInfinity(s.Speed)) { Reach(s, goal); return; }
        _fader ??= _queue.CreateTimer();
        if (_fader.IsRunning) return;
        _fader.Interval = TimeSpan.FromMilliseconds(30);
        _fader.Tick -= OnFade;
        _fader.Tick += OnFade;
        _faded = Environment.TickCount64;
        _fader.Start();
    }

    static void OnFade(DispatcherQueueTimer timer, object e) => Errors.Guard(() =>
    {
        double passed = (Environment.TickCount64 - _faded) / 1000d;
        _faded = Environment.TickCount64;
        foreach (var s in _leaving.Append(_song).OfType<Song>().Where(s => s.Level != s.Goal).ToList())
            Reach(s, s.Goal > s.Level ? Math.Min(s.Goal, s.Level + passed * s.Speed) : Math.Max(s.Goal, s.Level - passed * s.Speed));
        if (_leaving.Append(_song).All(s => s is null || s.Level == s.Goal)) timer.Stop();
    });

    static void Reach(Song s, double level)
    {
        s.Level = level;
        Tell(s);
        if (level > 0 || s.Goal > 0) return;
        if (s.IsLeaving) { _leaving.Remove(s); End(s); }
        else { s.Plays = false; Tell(s); }
    }

    /// <summary>The level goes through a sine, so two songs that fade into each other stay as loud as one.</summary>
    static void Tell(Song s)
    {
        if (s.HasFailed) return;
        s.Sound.Tell(s.Plays, s.Source.IsLooping, s.Item.Volume * Math.Sin(s.Level * Math.PI / 2), s.Source.LayerKey);
    }

    /// <summary>The audio setup changed: an output, its routes, or the channels of a source.</summary>
    public static void OnSound()
    {
        foreach (var s in _leaving.Append(_song).OfType<Song>()) Tell(s);
        PreviewSound.Follow();
        foreach (var o in Setup.Outputs.Concat(_tones.Keys).Distinct().ToList())
        {
            if (!o.CanTurnOff && o.AnyTone && Setup.Outputs.Contains(o))
            {
                if (!_tones.TryGetValue(o, out var tone)) _tones[o] = tone = new(rate => new Tone(rate), 0, 0);
                tone.Wish = new(true, true, AudioSetup.ToneLevelOf(o), 0, SoundPath.OfTone(o));
            }
            else if (_tones.Remove(o, out var over)) over.Dispose();
        }
    }

    // ---- Transport ----

    public static void OnSought(TransportSource t)
    {
        if (_song is not { HasFailed: false } s || s.Source != t || s.Order != t.CueOrder) return;
        s.HasEnded = false;
        s.Sound.Seek(t.Position);
        Sync();
    }

    /// <summary>Where the song of a transport is, or null when no song plays for it.</summary>
    public static double? PlayedTo(TransportSource t) => _song is { IsOpen: true, HasFailed: false } s && s.Source == t && s.Order == t.CueOrder
        ? s.HasEnded ? t.Duration : Math.Min(s.Sound.Position, t.Duration) : null;

    static void Failed(Song s, Exception? error)
    {
        s.HasFailed = true;
        s.Sound.Dispose();
        if (_song == s) Live.PlayFailed(s.Source, s.Order, $"{s.Item.Name} cannot play: {PlayerFiles.Why(s.Item, error)}");
    }

    static void End(Song s) => s.Sound.Dispose();

    // ---- Test ----

    /// <summary>
    /// Plays a short sound on the device of an output, at its volume and through its routes. Returns why it cannot, or an empty text when
    /// it is over.
    /// </summary>
    public static async Task<string> Test(AudioOutput output)
    {
        var why = !output.IsOn ? $"{output.Title} is off." : output.IsMuted ? $"{output.Title} is muted." : output.Volume <= 0 ? $"The volume of {output.Title} is 0." : output.RouteCount == 0 ? "No channel has a route to the device. Look at Channel routing."
            : Enumerable.Range(1, Setup.ChannelCount).All(c => !output.IsHeard(c) || !output.Routes.Any(r => r.App == c && !output.IsDeviceMuted(r.Device))) ? "All channels with a route are muted under Channel routing." : "";
        if (why.Length > 0) return why;
        var item = new BinItem { IsAudio = true, Name = "The test sound", Kind = MediaKind.Audio, File = Path.Combine(AppContext.BaseDirectory, "Assets", "Samples", "Soft chime.m4a") };
        // The first channels that go to the device, because the first pair can have no route.
        int pair = Enumerable.Range(0, Setup.PairCount).FirstOrDefault(p => SoundPath.Of(output, p).Routes.Length > 0);
        using var sound = PlayerFiles.Hear(item).First;
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        sound.Ended += () => done.TrySetResult("");
        sound.Failed += e => done.TrySetResult($"{item.Name} cannot play: {PlayerFiles.Why(item, e)}");
        sound.Wish = new(true, false, AudioSetup.ToneLevelOf(output), 0, SoundPath.Of(output, pair));
        await Task.WhenAny(done.Task, Task.Delay(6000));
        return done.Task.IsCompleted ? done.Task.Result : "";
    }
}

/// <summary>Opens the file of a bin item: its picture in a player, and its sound in the mixer.</summary>
static class PlayerFiles
{
    /// <summary>
    /// Opens the picture of a video in a player with a list, and makes its sound when it must be heard. Problem is empty, or says why the
    /// file did not open. The player then has no source.
    /// </summary>
    /// <param name="position">Seconds that the video has played. With another speed than 1, that is not the time in the file. The sound counts so too: it asks
    /// for more samples of each second of a slow video, and plays them at the rate of the device.</param>
    /// <param name="picture">The seconds of the video until the picture that shows now, or null for a video that nobody must hear.</param>
    public static (Stream? File, MediaSource? Media, SpreadSound? Sound, string Problem) Open(MediaPlayer player, MediaPlaybackList list, BinItem item, double position, Func<double>? picture)
    {
        try
        {
            var file = Read(item);
            var times = Times(file, item);
            var part = PartOf(item, times);
            // A sound that is longer than the pictures keeps its track, because the player must go on until its end.
            Stream shown = times is not null && !IsLonger(times) ? new SilentStream(file, times.SoundTracks) : file;
            var media = MediaSource.CreateFromStream(shown.AsRandomAccessStream(), TypeOf(item.File));
            list.Items.Add(part is { } p ? new MediaPlaybackItem(media, TimeSpan.FromSeconds(p.Start), TimeSpan.FromSeconds(p.Seconds)) : new MediaPlaybackItem(media));
            player.IsMuted = true;
            player.Source = list;
            double speed = item.Speed;
            if (position > 0) player.PlaybackSession.Position = TimeSpan.FromSeconds(position * speed);
            var sound = picture is null || times is { SoundEnd: 0 } ? null
                : new SpreadSound(shows => new MixedSound(rate => new SoundFile(item.File, (int)Math.Round(rate / speed)), ((part?.Start ?? 0) + (times is null ? 0 : times.SoundStart - times.PictureStart)) / speed, (part?.Seconds ?? 0) / speed, shows), picture);
            return (shown, media, sound, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, null, null, $"{item.Name} cannot play: {Why(item, e)}"); }
    }

    /// <summary>The sound of a song, or of a video without its picture. It starts when it gets a wish.</summary>
    public static SpreadSound Hear(BinItem item)
    {
        double start = item.Start, speed = item.Speed;
        try
        {
            using var file = Read(item);
            start += Mp4Pictures.Times(file)?.SoundStart ?? 0;
        }
        // The sound opens the file again and says what is wrong.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        double seconds = item.End > item.Start && item.End < item.FileSeconds ? item.PartSeconds : 0;
        return new(leads => new MixedSound(rate => new SoundFile(item.File, (int)Math.Round(rate / speed)), Math.Max(0, start) / speed, seconds / speed, leads));
    }

    /// <summary>Opened in this way, the library can still rename or move the file while it plays.</summary>
    static FileStream Read(BinItem item) => new(item.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>The part of the file that plays, or null for all of it. A video starts at its first picture, so a loop has no gap.</summary>
    internal static (double Start, double Seconds)? PartOf(Stream file, BinItem item) => PartOf(item, Times(file, item));

    static (double Start, double Seconds)? PartOf(BinItem item, Mp4Times? times)
    {
        bool hasEnd = item.End > item.Start && item.End < item.FileSeconds;
        (double Start, double Seconds)? part = item.Start > 0 || hasEnd ? (item.Start, item.PartSeconds) : null;
        if (times is not { } pictures) return part;
        double start = Math.Max(item.Start, pictures.First), last = pictures.First + pictures.Length;
        // The sound is often a few hundredths of a second longer than the pictures. A longer sound plays to its end.
        double end = hasEnd ? item.Start + item.PartSeconds : IsLonger(pictures) ? pictures.SoundEnd : last;
        return end > start ? (start, end - start) : part;
    }

    /// <summary>When the pictures of a video come. Null for a sound, and when neither the file nor Windows tells it. It can take a moment, so ask once for each cue. The file is at its start again after it.</summary>
    static Mp4Times? Times(Stream file, BinItem item)
    {
        if (item.IsAudio) return null;
        var times = Mp4Pictures.Read(file) ?? FilePictures.Read(item.File);
        file.Position = 0;
        return times;
    }

    static bool IsLonger(Mp4Times times) => times.SoundEnd > times.First + times.Length + 0.1;

    /// <summary>Why a sound does not play. Without an error, there is no device.</summary>
    public static string Why(BinItem item, Exception? error) => error switch
    {
        null => "this computer has no sound device",
        FileNotFoundException or DirectoryNotFoundException => "the file is missing",
        IOException or UnauthorizedAccessException => error.Message,
        _ => $"Windows cannot read the sound of the {Path.GetExtension(item.File).TrimStart('.').ToUpperInvariant()} file",
    };

    public static string Why(BinItem item, MediaPlayerError error) => error switch
    {
        MediaPlayerError.SourceNotSupported or MediaPlayerError.DecodingError => $"{item.Name} cannot play: Windows cannot read the {Path.GetExtension(item.File).TrimStart('.').ToUpperInvariant()} file",
        _ => $"{item.Name} stopped: the player reports an error with the sound or the file",
    };

    public static string TypeOf(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".mov" => "video/quicktime", ".wmv" => "video/x-ms-wmv", ".mkv" => "video/x-matroska", ".webm" => "video/webm", ".avi" => "video/avi", ".mpg" or ".mpeg" => "video/mpeg",
        ".mp3" => "audio/mpeg", ".wav" => "audio/wav", ".m4a" => "audio/mp4", ".aac" => "audio/aac", ".flac" => "audio/flac", ".wma" => "audio/x-ms-wma", ".ogg" => "audio/ogg",
        _ => "video/mp4",
    };
}
