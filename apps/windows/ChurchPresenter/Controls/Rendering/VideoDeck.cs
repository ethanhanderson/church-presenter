using System.Collections.Concurrent;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Dispatching;
using Windows.Graphics.DirectX;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Plays the videos of the layers, and <see cref="SoundDeck"/> plays the songs of the audio layer beside them: one player for each
/// layer, so every output shows the same moment. The player shows only the picture, and a <see cref="MixedSound"/> follows it. The live
/// state says what plays, and the transport of the layer says if it plays and where. Ensures: a player never changes the live state. The
/// live state asks <see cref="PlayedTo"/> each second, and without a player it counts the seconds itself. A player says at once when it
/// is at the end, and when it cannot play the file. A video in an object of a slide or of a shader is a clip: it has no transport, no
/// sound and no end, and it plays while something shows it.
/// </summary>
static class VideoDeck
{
    /// <summary>A video that plays on a layer. Its number goes into the plans, because a plan holds only values.</summary>
    sealed class Playing(int number, TransportSource? source, BinItem item)
    {
        public readonly int Number = number;
        /// <summary>Null for a clip.</summary>
        public readonly TransportSource? Source = source;
        public readonly int Order = source?.CueOrder ?? 0;
        public readonly BinItem Item = item;
        public readonly MediaPlayer Player = new() { IsVideoFrameServerEnabled = true };
        /// <summary>A list has the next round ready before this one ends, so the picture of a loop never waits.</summary>
        public readonly MediaPlaybackList List = new();
        /// <summary>Null for a video without a sound, and for a clip.</summary>
        public MixedSound? Sound;
        public bool Plays;
        public Stream? File;
        public MediaSource? Media;
        public volatile bool IsOpen, HasFrame, HasFailed, HasEnded;
        /// <summary>The layer went off. The video goes on until the layer has faded.</summary>
        public bool IsLeaving;
        /// <summary>One thread at a time asks the player for a frame.</summary>
        public readonly Lock Copy = new();
        public volatile VideoFrames[] Outputs = [];
        double _offset = double.NaN;

        public void Play()
        {
            Plays = true;
            if (IsOpen && (HasEnded || Player.PlaybackSession.PlaybackState is MediaPlaybackState.Playing or MediaPlaybackState.Opening or MediaPlaybackState.Buffering)) return;
            Forget();
            Player.Play();
        }
        /// <summary>A sound with a delay goes on after the last picture.</summary>
        public void Pause() { Player.Pause(); if (!HasEnded) Plays = false; }
        public void Seek(double seconds)
        {
            Forget();
            // Without this the picture stops after a jump, because the list has the next round ready.
            List.MoveTo(0);
            Player.PlaybackSession.Position = TimeSpan.FromSeconds(seconds);
            Sound?.Seek(seconds);
        }

        /// <summary>The time in the video that the outputs show now, or NaN until a frame tells it and after the end. Each thread.</summary>
        public double Shown() => HasEnded ? double.NaN : FrameClock.Now - Volatile.Read(ref _offset) - VideoFrames.Delay - VideoFrames.Shows;
        /// <summary>After a pause or a jump, only the next frame tells which time shows.</summary>
        void Forget() => Volatile.Write(ref _offset, double.NaN);

        // Threads of the player.
        public void OnOpened(MediaPlayer sender, object e)
        {
            // The file did not tell its length to the app.
            if (Sound is { Length: 0 } sound) sound.Length = sender.PlaybackSession.NaturalDuration.TotalSeconds;
            IsOpen = true;
        }
        /// <summary>The picture plays without its sound. When the picture fails too, a moment later, only that message counts.</summary>
        public void OnSoundFailed(Exception? error)
        {
            if (error?.HResult == SoundFile.NoSound) return;
            var why = $"{Item.Name} plays without sound: {PlayerFiles.Why(Item, error)}";
            _queue?.TryEnqueue(() => After(1, () => { if (IsOpen && !HasFailed) Live.Announce(why); }));
        }
        public void OnFailed(MediaPlayer sender, MediaPlayerFailedEventArgs e) => Fail(e.Error);
        /// <summary>A list says itself that its item did not open.</summary>
        public void OnItemFailed(MediaPlaybackList sender, MediaPlaybackItemFailedEventArgs e) =>
            Fail(e.Error.ErrorCode is MediaPlaybackItemErrorCode.SourceNotSupportedError or MediaPlaybackItemErrorCode.DecodeError ? MediaPlayerError.SourceNotSupported : MediaPlayerError.Unknown);
        void Fail(MediaPlayerError error)
        {
            if (HasFailed) return;
            HasFailed = true;
            Sound?.Dispose();
            var why = PlayerFiles.Why(Item, error);
            if (Source is not null) _queue?.TryEnqueue(() => { if (Find(Source) == this) Live.PlayFailed(Source, Order, why); });
        }
        public void OnEnded(MediaPlayer sender, object e)
        {
            HasEnded = true;
            if (Source is not null) _queue?.TryEnqueue(() => { if (Find(Source) == this) Live.PlayedOut(Source, Order); });
        }
        public void OnFrame(MediaPlayer sender, object e)
        {
            lock (Copy)
            {
                double due = Due();
                foreach (var o in Outputs) o.Take(Player, due);
                HasFrame = true;
            }
        }

        /// <summary>
        /// The time when the current frame must show. The frames come with small differences in time. The position in the video has
        /// none, so it sets the steps, and the times only move it slowly.
        /// </summary>
        public double Due()
        {
            double position = Player.PlaybackSession.Position.TotalSeconds, at = FrameClock.Now - position, before = Volatile.Read(ref _offset);
            double offset = double.IsNaN(before) || Math.Abs(at - before) > 0.1 ? at : before + (at - before) * 0.05;
            Volatile.Write(ref _offset, offset);
            return position + offset;
        }
    }

    static readonly Dictionary<string, Playing> _layers = [];
    /// <summary>By the name of the media item.</summary>
    static readonly Dictionary<string, Playing> _clips = [];
    static readonly ConcurrentDictionary<int, Playing> _numbers = [];
    static readonly HashSet<TransportSource> _heard = [];
    static int _count;
    static bool _runs;
    static DispatcherQueue? _queue;

    static LiveState Live => LiveState.Current;

    // ---- The UI thread ----

    public static void Start()
    {
        if (_runs) return;
        _runs = true;
        _queue = DispatcherQueue.GetForCurrentThread();
        SoundDeck.Start();
        Live.OutputChanged += Sync;
        Live.PlayedTo = PlayedTo;
        AudioSetup.Current.SoundChanged += OnSound;
        Sync();
    }

    public static void Stop()
    {
        if (!_runs) return;
        _runs = false;
        Live.OutputChanged -= Sync;
        Live.PlayedTo = null;
        AudioSetup.Current.SoundChanged -= OnSound;
        SoundDeck.Stop();
        foreach (var t in _heard) { t.PropertyChanged -= OnTransport; t.Sought -= OnSought; }
        _heard.Clear();
        foreach (var p in _layers.Values.Concat(_clips.Values)) End(p);
        _layers.Clear();
        _clips.Clear();
    }

    /// <summary>The number of the video on a layer, or 0. It stays while the layer fades out.</summary>
    public static int On(string layer) => _layers.TryGetValue(layer, out var p) && Live.Transport.Contains(p.Source!) && p.Order == p.Source!.CueOrder ? p.Number : 0;

    /// <summary>The number of a video that an object shows, or 0 when it is not a video that plays now.</summary>
    public static int Clip(string media) => _clips.TryGetValue(media, out var p) ? p.Number : 0;

    /// <summary>The videos in the objects of the live slides and of the shaders that are on.</summary>
    static HashSet<string> WantedClips()
    {
        IEnumerable<CanvasObject> LayersOf(string shader) => ShaderCatalog.Find(shader)?.Layers ?? [];
        var objects = Live.Layers.Where(l => l.IsOn).SelectMany(l => l.Kind switch
        {
            LayerKind.Slide when Live.LiveSlide is { } s => s.Objects.Concat(LayersOf(s.Shader)),
            LayerKind.Announcements when Live.Announcement is { } s => s.Objects.Concat(LayersOf(s.Shader)),
            LayerKind.Shader => LayersOf(l.Content),
            LayerKind.Media or LayerKind.Video when Live.CueOn(l.Key) is { Kind: MediaKind.Shader } cue => LayersOf(cue.Source),
            _ => [],
        });
        var clips = ShaderCatalog.MediaIn(objects).Where(m => MediaBin.Find(m) is { Kind: MediaKind.Video, File.Length: > 0, IsMissing: false }).ToHashSet();
        if (OutputWindows.Pattern?.Kind == PatternKind.Sync) clips.Add(TestPattern.SyncVideo);
        return clips;
    }

    /// <summary>The bin item that a layer must play, or null when it shows no video or the file is not there.</summary>
    static BinItem? Wanted(Layer layer) => layer.Kind is LayerKind.Media or LayerKind.Video && Live.CueOn(layer.Key) is { Kind: MediaKind.Video } cue
        && MediaBin.Find(cue.Source) is { File.Length: > 0, IsMissing: false } item ? item : null;

    /// <summary>Makes the players follow the layers and their transports.</summary>
    public static void Sync()
    {
        if (!_runs) return;
        foreach (var t in Live.Transport) if (_heard.Add(t)) { t.PropertyChanged += OnTransport; t.Sought += OnSought; }
        foreach (var t in _heard.Where(t => !Live.Transport.Contains(t)).ToList()) { _heard.Remove(t); t.PropertyChanged -= OnTransport; t.Sought -= OnSought; }
        foreach (var layer in Live.Layers)
        {
            var source = Live.Transport.FirstOrDefault(t => t.LayerKey == layer.Key);
            if (source is not null && layer.IsOn && On(layer.Key) == 0 && Wanted(layer) is { } item)
            {
                if (_layers.Remove(layer.Key, out var old)) EndSoon(old);
                _layers[layer.Key] = Open(source, item);
            }
            if (_layers.TryGetValue(layer.Key, out var p)) Follow(p, layer);
        }
        SoundDeck.Sync();
        var clips = WantedClips();
        foreach (var name in clips.Where(c => !_clips.ContainsKey(c)))
        {
            var p = _clips[name] = Open(null, name == TestPattern.SyncVideo ? TestPattern.SyncClip : MediaBin.Find(name)!);
            if (!p.HasFailed) p.Play();
            Tell(p);
        }
        foreach (var name in _clips.Keys.Where(c => !clips.Contains(c)).ToList()) { _clips.Remove(name, out var old); EndSoon(old!); }
        // A layer that is gone, or that shows something else now.
        foreach (var (key, p) in _layers.ToList())
            if (On(key) == 0 || Live.Layers.FirstOrDefault(l => l.Key == key) is not { } layer || layer.IsOn && Wanted(layer) is null) { _layers.Remove(key); EndSoon(p); }
    }

    static Playing Open(TransportSource? source, BinItem item)
    {
        var p = new Playing(++_count, source, item);
        _numbers[p.Number] = p;
        var player = p.Player;
        // The media keys of the keyboard and the lock screen must not stop a video on the screens.
        player.CommandManager.IsEnabled = false;
        p.List.AutoRepeatEnabled = source?.IsLooping ?? true;
        player.MediaOpened += p.OnOpened;
        player.MediaFailed += p.OnFailed;
        player.MediaEnded += p.OnEnded;
        player.VideoFrameAvailable += p.OnFrame;
        p.List.ItemFailed += p.OnItemFailed;
        // A clip has no sound, except that of the sync pattern.
        (p.File, p.Media, p.Sound, var problem) = PlayerFiles.Open(player, p.List, item, source?.Position ?? 0, source is null && item != TestPattern.SyncClip ? null : p.Shown);
        p.Sound?.Failed += p.OnSoundFailed;
        if (problem.Length > 0) { p.HasFailed = true; if (source is not null) _queue?.TryEnqueue(() => { if (Find(source) == p) Live.PlayFailed(source, p.Order, problem); }); }
        return p;
    }

    static void Follow(Playing p, Layer layer)
    {
        if (p.HasFailed) return;
        p.List.AutoRepeatEnabled = p.Source!.IsLooping;
        if (layer.IsOn)
        {
            p.IsLeaving = false;
            if (p.Source.IsPlaying) p.Play(); else p.Pause();
        }
        else if (!p.IsLeaving)
        {
            p.IsLeaving = true;
            After(layer.FadeSeconds + 0.3, () => { if (p.IsLeaving) { p.Pause(); Tell(p); } });
        }
        Tell(p);
    }

    /// <summary>Tells the sound of a video what to do. The beep of the sync pattern is as loud as the media layer, and in its channels.</summary>
    static void Tell(Playing p)
    {
        if (p.Sound is not { } sound || p.HasFailed) return;
        var (setup, layer) = (AudioSetup.Current, p.Source?.LayerKey ?? "media");
        var main = setup.Output("main");
        sound.Wish = new(p.Plays, p.List.AutoRepeatEnabled, Math.Clamp(p.Item.Volume * setup.LevelOf(layer), 0, 1), main.DelayMs / 1000, SoundPath.Of(main, setup.PairOf(layer)));
    }

    static void OnSound()
    {
        foreach (var p in _layers.Values.Concat(_clips.Values)) Tell(p);
        SoundDeck.OnSound();
    }

    static void OnTransport(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(TransportSource.IsPlaying) or nameof(TransportSource.IsLooping))) return;
        PictureCount.VideoBreaks();
        SoundDeck.Sync();
        if (Find((TransportSource)sender!) is { } p
            && Live.Layers.FirstOrDefault(l => l.Key == p.Source!.LayerKey) is { } layer) Follow(p, layer);
    }

    /// <summary>The operator moved the transport.</summary>
    static void OnSought(TransportSource t)
    {
        SoundDeck.OnSought(t);
        if (Find(t) is not { HasFailed: false } p) return;
        p.HasEnded = false;
        PictureCount.VideoBreaks();
        // A video that ended still has its sound on, for the delay.
        p.Plays = t.IsPlaying;
        Tell(p);
        // After a jump to the end of a loop, the player shows each picture one picture late. The end is also the start.
        p.Seek(t.IsLooping && t.Position >= t.Duration ? 0 : t.Position);
    }

    static Playing? Find(TransportSource t) => _layers.TryGetValue(t.LayerKey, out var p) && p.Source == t && p.Order == t.CueOrder ? p : null;

    /// <summary>Where the video of a transport is, or null when no video plays for it.</summary>
    static double? PlayedTo(TransportSource t) => Find(t) is { IsOpen: true, HasFailed: false } p ? p.HasEnded ? t.Duration : Math.Min(p.Player.PlaybackSession.Position.TotalSeconds, t.Duration) : SoundDeck.PlayedTo(t);

    /// <summary>The outputs show the old video until the new one is there and its transition is over, so it must not stop at once.</summary>
    static void EndSoon(Playing p)
    {
        p.Sound?.Dispose();
        After(1 + new[] { TransitionSettings.For(Live.LiveSlide), TransitionSettings.For(Live.Announcement), TransitionSettings.For(Live.CueOn("media")) }.Max(t => t.IsCut ? 0 : t.Seconds), () => End(p));
    }

    static void End(Playing p)
    {
        _numbers.TryRemove(p.Number, out _);
        p.Outputs = [];
        // The player holds these methods and they hold the player, so neither would ever go away.
        p.Player.MediaOpened -= p.OnOpened;
        p.Player.MediaFailed -= p.OnFailed;
        p.Player.MediaEnded -= p.OnEnded;
        p.Player.VideoFrameAvailable -= p.OnFrame;
        p.List.ItemFailed -= p.OnItemFailed;
        p.Sound?.Dispose();
        // The player does not close its source, and the source holds the decoder.
        p.Player.Source = null;
        p.Player.Dispose();
        p.Media?.Dispose();
        p.File?.Dispose();
    }

    /// <summary>The timers that wait. A timer that nothing holds goes away with the next garbage collection and never comes.</summary>
    static readonly HashSet<DispatcherQueueTimer> _waits = [];

    internal static void After(double seconds, Action work)
    {
        var timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        (timer.Interval, timer.IsRepeating) = (TimeSpan.FromSeconds(seconds), false);
        timer.Tick += (_, _) => { _waits.Remove(timer); work(); };
        _waits.Add(timer);
        timer.Start();
    }

    // ---- Any thread ----

    /// <summary>True when the first frame is there, or never comes.</summary>
    public static bool HasFrame(int number) => !_numbers.TryGetValue(number, out var p) || p.HasFrame || p.HasFailed;

    /// <summary>The frames of a video for one device, from now on. The caller disposes it. Null when the video is gone.</summary>
    public static VideoFrames? Open(int number, CanvasDevice device)
    {
        if (!_numbers.TryGetValue(number, out var p) || !p.HasFrame) return null;
        var session = p.Player.PlaybackSession;
        var frames = new VideoFrames(device, (int)session.NaturalVideoWidth, (int)session.NaturalVideoHeight);
        lock (p.Copy)
        {
            // A video that stands still sends no more frames, so this one comes now.
            frames.Take(p.Player, 0);
            p.Outputs = [.. p.Outputs.Where(o => !o.IsDone), frames];
        }
        return frames;
    }
}

/// <summary>The last frames of a video on one graphics device.</summary>
sealed partial class VideoFrames(CanvasDevice device, int width, int height) : IDisposable
{
    /// <summary>
    /// Seconds between the time of a frame and its time on the outputs. So a frame is always there when a display needs it, and a
    /// frame that comes a little late changes nothing.
    /// </summary>
    public const double Delay = 0.02;
    /// <summary>
    /// Seconds until an output shows a picture that is due: it waits for the next refresh of its display and for the picture before it.
    /// Measured at an output with 60 pictures each second against the sound at the device. Another rate changes it by less than one picture.
    /// </summary>
    public const double Shows = 0.025;

    readonly CanvasRenderTarget[] _ring = [.. Enumerable.Range(0, 4).Select(_ => new CanvasRenderTarget(device, width, height, 96, DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Ignore))];
    readonly double[] _due = [double.MaxValue, double.MaxValue, double.MaxValue, double.MaxValue];
    readonly Lock _lock = new();
    int _newest = -1;

    public bool IsDone { get; private set; }

    /// <summary>Copies the frame that the player has now.</summary>
    public void Take(MediaPlayer player, double due)
    {
        if (IsDone) return;
        int slot = (_newest + 1) % _ring.Length;
        try
        {
            // The player and the thread of the output use one device. Without this lock the graphics driver stops the app.
            using (device.Lock()) { if (IsDone) return; player.CopyFrameToVideoSurface(_ring[slot]); }
        }
        // The output lost its device, or the player closed at this moment. The output makes new frames when it draws again.
        catch (Exception) { return; }
        lock (_lock)
        {
            double at = due == 0 ? 0 : due + Delay;
            // After a jump in the video the old times mean nothing.
            if (_newest >= 0 && at < _due[_newest]) Array.Fill(_due, double.MaxValue);
            (_due[slot], _newest) = (at, slot);
        }
    }

    /// <summary>The frame to show at this time, or the oldest one when all are for later. Null when there is none.</summary>
    public CanvasBitmap? At(double time)
    {
        lock (_lock)
        {
            if (_newest < 0) return null;
            int best = -1, first = _newest;
            for (int i = 0; i < _ring.Length; i++)
            {
                if (_due[i] <= time && (best < 0 || _due[i] > _due[best])) best = i;
                if (_due[i] < _due[first]) first = i;
            }
            int slot = best >= 0 ? best : first;
            PictureCount.Here?.Video(this, _due[slot]);
            return _ring[slot];
        }
    }

    public void Dispose()
    {
        using (device.Lock()) IsDone = true;
        foreach (var r in _ring) r.Dispose();
    }
}
