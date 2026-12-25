using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Dispatching;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Plays the songs of the audio layer. The live state says what plays, and the transport of the layer says if it plays and where, as
/// for a video. Each cue has a player of its own, so two songs can fade into each other. Ensures: a player never changes the live
/// state; it only reports that a song ended or cannot play. UI thread, but for the events of the players.
/// </summary>
static class SoundDeck
{
    sealed class Song(TransportSource source, BinItem item)
    {
        public readonly TransportSource Source = source;
        public readonly int Order = source.CueOrder;
        public readonly BinItem Item = item;
        public readonly MediaPlayer Player = new() { AudioCategory = MediaPlayerAudioCategory.Media };
        public Stream? File;
        public MediaSource? Media;
        public volatile bool IsOpen, HasEnded, HasFailed;
        /// <summary>From 0 to 1. The level goes to its goal at this speed each second.</summary>
        public double Level, Goal, Speed;
        /// <summary>The song has another one after it, so it goes away when it is silent.</summary>
        public bool IsLeaving;
        /// <summary>The song waits for the delay of Main before its first sound.</summary>
        public bool Waits;
        /// <summary>When the player started again after an error, on the clock of <see cref="Environment.TickCount64"/>.</summary>
        public long StartedAgain = long.MinValue;
    }

    static Song? _song;
    static readonly List<Song> _leaving = [];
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
    }

    /// <summary>Makes the players follow the audio layer and its transport.</summary>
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
        var player = s.Player;
        // The media keys of the keyboard must not stop a song of the service.
        player.CommandManager.IsEnabled = false;
        player.IsLoopingEnabled = source.IsLooping;
        player.MediaOpened += (_, _) => { s.IsOpen = true; _queue.TryEnqueue(Live.PlaysNow); };
        player.MediaEnded += (_, _) => { s.HasEnded = true; _queue.TryEnqueue(() => { if (_song == s) Live.PlayedOut(source, s.Order); }); };
        player.MediaFailed += (_, e) => { var error = e.Error; _queue.TryEnqueue(() => Failed(s, error)); };
        (s.File, s.Media, var problem) = PlayerFiles.Open(player, item, source.Position);
        s.Waits = Setup.Output("main").DelayMs > 0 && source.Position == 0;
        if (problem.Length > 0) { s.HasFailed = true; _queue.TryEnqueue(() => Live.PlayFailed(source, s.Order, problem)); }
        else if (s.Waits) VideoDeck.After(Setup.Output("main").DelayMs / 1000, () => { s.Waits = false; if (_song == s) Sync(); });
        return s;
    }

    static void Follow(Song s, Layer layer)
    {
        if (s.HasFailed) return;
        s.Player.IsLoopingEnabled = s.Source.IsLooping;
        if (layer.IsOn)
        {
            if (!s.Source.IsPlaying) s.Player.Pause();
            else if (!s.Waits && !s.HasEnded && s.Player.PlaybackSession.PlaybackState is not (MediaPlaybackState.Playing or MediaPlaybackState.Buffering)) s.Player.Play();
            // The song fades in from its first sound, so not while it waits.
            if (!s.Waits) Fade(s, 1, Setup.TransitionSeconds);
        }
        // A clear of a macro has its own time. The player stops when the song is silent, and an undo of the clear brings it back.
        else Fade(s, 0, layer.FadeSeconds > 0 ? layer.FadeSeconds : Setup.TransitionSeconds);
        Sound(s);
    }

    static void Leave(Song s)
    {
        s.IsLeaving = true;
        bool silent = s.HasFailed || s.HasEnded || s.Player.PlaybackSession.PlaybackState != MediaPlaybackState.Playing;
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

    static void OnFade(DispatcherQueueTimer timer, object e)
    {
        double passed = (Environment.TickCount64 - _faded) / 1000d;
        _faded = Environment.TickCount64;
        foreach (var s in _leaving.Append(_song).OfType<Song>().Where(s => s.Level != s.Goal).ToList())
            Reach(s, s.Goal > s.Level ? Math.Min(s.Goal, s.Level + passed * s.Speed) : Math.Max(s.Goal, s.Level - passed * s.Speed));
        if (_leaving.Append(_song).All(s => s is null || s.Level == s.Goal)) timer.Stop();
    }

    static void Reach(Song s, double level)
    {
        s.Level = level;
        Sound(s);
        if (level > 0 || s.Goal > 0) return;
        if (s.IsLeaving) { _leaving.Remove(s); End(s); }
        else if (!s.HasFailed) s.Player.Pause();
    }

    /// <summary>The level goes through a sine, so two songs that fade into each other stay as loud as one.</summary>
    static void Sound(Song s)
    {
        if (s.HasFailed) return;
        double level = Setup.LevelOf(s.Source.LayerKey) * s.Item.Volume * Math.Sin(s.Level * Math.PI / 2);
        (s.Player.IsMuted, s.Player.Volume) = (level <= 0, Math.Clamp(level, 0, 1));
        SoundDevices.Send(s.Player, Setup.Output("main"));
    }

    /// <summary>An output changed: its volume, its device, or whether it is on.</summary>
    public static void OnSound() { foreach (var s in _leaving.Append(_song).OfType<Song>()) Sound(s); }

    // ---- Transport ----

    public static void OnSought(TransportSource t)
    {
        if (_song is not { HasFailed: false } s || s.Source != t || s.Order != t.CueOrder) return;
        s.HasEnded = false;
        s.Player.PlaybackSession.Position = TimeSpan.FromSeconds(t.Position);
        Sync();
    }

    /// <summary>Where the song of a transport is, or null when no song plays for it.</summary>
    public static double? PlayedTo(TransportSource t) => _song is { IsOpen: true, HasFailed: false } s && s.Source == t && s.Order == t.CueOrder
        ? s.HasEnded ? t.Duration : Math.Min(s.Player.PlaybackSession.Position.TotalSeconds, t.Duration) : null;

    /// <summary>
    /// The player stopped with an error. When the song played before, its device can be the reason: the song then goes on once more from
    /// the same place, on the device that is there now. When that does not help, the operator hears it.
    /// </summary>
    static void Failed(Song s, MediaPlayerError error)
    {
        if (_song != s) { s.HasFailed = true; return; }
        long now = Environment.TickCount64;
        if (s.IsOpen && error != MediaPlayerError.DecodingError && (s.StartedAgain == long.MinValue || now - s.StartedAgain > 10_000))
        {
            End(s);
            _song = Open(s.Source, s.Item);
            (_song.StartedAgain, _song.Waits) = (now, false);
            Sync();
            return;
        }
        s.HasFailed = true;
        Live.PlayFailed(s.Source, s.Order, PlayerFiles.Why(s.Item, error));
    }

    static void End(Song s)
    {
        // The player does not close its source, and the source holds the decoder.
        s.Player.Source = null;
        s.Player.Dispose();
        s.Media?.Dispose();
        s.File?.Dispose();
    }

    // ---- Test ----

    /// <summary>Plays a short sound on the device of an output, at its volume. Returns why it cannot, or an empty text when it is over.</summary>
    public static async Task<string> Test(AudioOutput output)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Assets", "Samples", "Soft chime.m4a");
        var item = new BinItem { IsAudio = true, Name = "The test sound", Kind = MediaKind.Audio, File = file };
        using var player = new MediaPlayer { Volume = output.IsMuted || output.Device == AudioDevice.None ? 0 : output.Volume / 100 };
        player.CommandManager.IsEnabled = false;
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.MediaEnded += (_, _) => done.TrySetResult("");
        player.MediaFailed += (_, e) => done.TrySetResult(PlayerFiles.Why(item, e.Error));
        SoundDevices.Send(player, output);
        var (stream, media, problem) = PlayerFiles.Open(player, item, 0);
        if (problem.Length == 0) { player.Play(); await Task.WhenAny(done.Task, Task.Delay(6000)); }
        player.Source = null;
        media?.Dispose();
        stream?.Dispose();
        return problem.Length > 0 ? problem : done.Task.IsCompleted ? done.Task.Result : "";
    }
}

/// <summary>Opens the file of a bin item in a player, for the videos and for the songs.</summary>
static class PlayerFiles
{
    /// <summary>Problem is empty, or says why the file did not open. The player then has no source. With a list, the item plays in it.</summary>
    public static (Stream? File, MediaSource? Media, string Problem) Open(MediaPlayer player, BinItem item, double position, MediaPlaybackList? list = null)
    {
        try
        {
            // Opened in this way, the library can still rename or move the file while it plays.
            var file = new FileStream(item.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var part = PartOf(file, item);
            var media = MediaSource.CreateFromStream(file.AsRandomAccessStream(), TypeOf(item.File));
            var play = part is { } p ? new MediaPlaybackItem(media, TimeSpan.FromSeconds(p.Start), TimeSpan.FromSeconds(p.Seconds)) : new MediaPlaybackItem(media);
            list?.Items.Add(play);
            player.Source = list is null ? play : list;
            if (position > 0) player.PlaybackSession.Position = TimeSpan.FromSeconds(position);
            return (file, media, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, null, $"{item.Name} cannot play: {(e is FileNotFoundException or DirectoryNotFoundException ? "the file is missing" : e.Message)}"); }
    }

    /// <summary>What the file says about its pictures and its sound, or null when the app cannot tell.</summary>
    public static (double First, double Length, double Step, double SoundEnd)? Look(BinItem item)
    {
        try
        {
            using var file = new FileStream(item.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Mp4Pictures.Read(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The part of the file that plays, or null for all of it. A video starts at its first picture, so a loop has no gap.</summary>
    internal static (double Start, double Seconds)? PartOf(Stream file, BinItem item)
    {
        bool hasEnd = item.End > item.Start && item.End < item.FileSeconds;
        (double Start, double Seconds)? part = item.Start > 0 || hasEnd ? (item.Start, item.Seconds) : null;
        if (item.IsAudio || Mp4Pictures.Read(file) is not { } pictures) { file.Position = 0; return part; }
        file.Position = 0;
        double start = Math.Max(item.Start, pictures.First), last = pictures.First + pictures.Length;
        // The sound is often a few hundredths of a second longer than the pictures. A longer sound plays to its end.
        double end = hasEnd ? item.Start + item.Seconds : pictures.SoundEnd > last + 0.1 ? pictures.SoundEnd : last;
        return end > start ? (start, end - start) : part;
    }

    public static string Why(BinItem item, MediaPlayerError error) => error switch
    {
        MediaPlayerError.SourceNotSupported or MediaPlayerError.DecodingError => $"{item.Name} cannot play: Windows cannot read the {Path.GetExtension(item.File).TrimStart('.').ToUpperInvariant()} file",
        _ => $"{item.Name} stopped: the player reports an error with the sound or the file",
    };

    static string TypeOf(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".mov" => "video/quicktime", ".wmv" => "video/x-ms-wmv", ".mkv" => "video/x-matroska", ".webm" => "video/webm", ".avi" => "video/avi", ".mpg" or ".mpeg" => "video/mpeg",
        ".mp3" => "audio/mpeg", ".wav" => "audio/wav", ".m4a" => "audio/mp4", ".aac" => "audio/aac", ".flac" => "audio/flac", ".wma" => "audio/x-ms-wma", ".ogg" => "audio/ogg",
        _ => "video/mp4",
    };
}
