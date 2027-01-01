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
/// layer, so every output shows the same moment. The player shows only the picture, and a <see cref="SpreadSound"/> follows it. The live
/// state says what plays, and the transport of the layer says if it plays and where. Ensures: a player never changes the live state. The
/// live state asks <see cref="PlayedTo"/> each second, and without a player it counts the seconds itself. A player says at once when it
/// is at the end, and when it cannot play the file. A video in an object of a slide or of a shader is a clip: it has no transport, no
/// sound and no end, and it plays while something shows it. A video input is a clip too, also on a layer: it has no length, and two places
/// that show one camera must share it.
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
        /// <summary>The speed that the item had at the start. The time of the player is the time in the file, and all other times here are seconds on the clock.</summary>
        public readonly double Speed = item.Speed;
        public double Position => Player.PlaybackSession.Position.TotalSeconds / Speed;
        public readonly MediaPlayer Player = new() { IsVideoFrameServerEnabled = true };
        /// <summary>A list has the next round ready before this one ends, so the picture of a loop never waits.</summary>
        public readonly MediaPlaybackList List = new();
        /// <summary>Null for a video without a sound, and for a clip.</summary>
        public SpreadSound? Sound;
        public bool Plays;
        public Stream? File;
        public MediaSource? Media;
        public volatile bool IsOpen, HasFrame, HasFailed, HasEnded;
        /// <summary>The layer went off. The video goes on until the layer has faded.</summary>
        public bool IsLeaving;
        /// <summary>How often a clip left, so that a timer of an earlier time does nothing.</summary>
        public int Leaves;
        /// <summary>The device of a video input, while it is on.</summary>
        public InputFeed? Feed;
        /// <summary>Seconds that the pictures wait beside <see cref="VideoFrames.Delay"/>: the reserve of a file, or the delay of a video input.</summary>
        public double Later { get => Volatile.Read(ref _later); set => Volatile.Write(ref _later, value); }
        /// <summary>A file can send its pictures early, so it has a longer reserve. A video input must not come later for that.</summary>
        double _later = item.Kind == MediaKind.Input ? 0 : VideoFrames.Reserve;
        /// <summary>What the feed was made from.</summary>
        public (VideoSource, string, string) From = (item.Content as VideoInput)?.From ?? default;
        /// <summary>One thread at a time asks the player for a frame.</summary>
        public readonly Lock Copy = new();
        public volatile VideoFrames[] Outputs = [];
        /// <summary>How many frames came, so that a preview copies each one only once.</summary>
        public volatile int Came;
        double _offset = double.NaN;
        FrameTimes _times;
        /// <summary>Seconds that all garbage collections took until the last frame.</summary>
        double _stops;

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
            Player.PlaybackSession.Position = TimeSpan.FromSeconds(seconds * Speed);
            Sound?.Seek(seconds);
        }

        /// <summary>The time in the video that the outputs show now, or NaN until a frame tells it and after the end. Each thread.</summary>
        public double Shown() => HasEnded ? double.NaN : FrameClock.Now - Volatile.Read(ref _offset) - VideoFrames.Delay - Later - VideoFrames.Shows;
        /// <summary>After a pause or a jump, only the next frame tells which time shows.</summary>
        void Forget() => Volatile.Write(ref _offset, double.NaN);

        // Threads of the player.
        public void OnOpened(MediaPlayer sender, object e)
        {
            // The file did not tell its length to the app.
            if (Sound is { Length: 0 } sound) sound.Length = sender.PlaybackSession.NaturalDuration.TotalSeconds / Speed;
            // The player takes a speed only when the file is open.
            sender.PlaybackSession.PlaybackRate = Speed;
            IsOpen = true;
        }
        /// <summary>The picture plays without its sound. When the picture fails too, a moment later, only that message counts.</summary>
        public void OnSoundFailed(Exception? error)
        {
            if (error?.HResult == SoundFile.NoSound) return;
            var why = $"{Item.Name} plays without sound: {PlayerFiles.Why(Item, error)}";
            _queue?.Post(() => After(1, () => { if (IsOpen && !HasFailed) Live.Announce(why); }));
        }
        public void OnFailed(MediaPlayer sender, MediaPlayerFailedEventArgs e) { if (Item.Kind == MediaKind.Input) Lost("the camera stopped, or another app has it"); else Fail(e.Error); }
        /// <summary>A video input has no picture any more, or never had one.</summary>
        public void Lost(string why)
        {
            if (HasFailed) return;
            HasFailed = true;
            _queue?.Post(() => InputLost(this, why));
        }
        /// <summary>A list says itself that its item did not open.</summary>
        public void OnItemFailed(MediaPlaybackList sender, MediaPlaybackItemFailedEventArgs e) =>
            Fail(e.Error.ErrorCode is MediaPlaybackItemErrorCode.SourceNotSupportedError or MediaPlaybackItemErrorCode.DecodeError ? MediaPlayerError.SourceNotSupported : MediaPlayerError.Unknown);
        void Fail(MediaPlayerError error)
        {
            if (HasFailed) return;
            HasFailed = true;
            Sound?.Dispose();
            var why = PlayerFiles.Why(Item, error);
            if (Source is not null) _queue?.Post(() => { if (Find(Source) == this) Live.PlayFailed(Source, Order, why); });
        }
        public void OnEnded(MediaPlayer sender, object e)
        {
            HasEnded = true;
            if (Source is not null) _queue?.Post(() => { if (Find(Source) == this) Live.PlayedOut(Source, Order); });
        }
        public void OnFrame(MediaPlayer sender, object e)
        {
            lock (Copy)
            {
                double due = Due();
                foreach (var o in Outputs) o.Take(Player, due, Later);
                Came++;
                if (!HasFrame && Item.Kind == MediaKind.Input) _queue?.Post(() => InputCame(this));
                HasFrame = true;
            }
        }

        /// <summary>
        /// The time when the current frame must show. The position is a clock that runs, and not the time of the frame: a frame that this
        /// thread takes late has a late position too. So <see cref="FrameTimes"/> puts the frames of a file back in their steps.
        /// </summary>
        public double Due()
        {
            double position = Position, at = FrameClock.Now - position, before = Volatile.Read(ref _offset);
            double offset = double.IsNaN(before) || Math.Abs(at - before) > 0.1 ? at : before + (at - before) * 0.05;
            Volatile.Write(ref _offset, offset);
            if (Item.Kind == MediaKind.Input) return position + offset;
            double stops = GC.GetTotalPauseDuration().TotalSeconds, stopped = stops - _stops;
            _stops = stops;
            if (double.IsNaN(before)) _times = default;
            return _times.Next(position + offset, stopped);
        }
    }

    static readonly Dictionary<string, Playing> _layers = [];
    /// <summary>By the name of the media item.</summary>
    static readonly Dictionary<string, Playing> _clips = [];
    /// <summary>The video inputs that nothing shows any more, and whose device is still on for the last fade. A device opens only once.</summary>
    static readonly Dictionary<string, Playing> _parting = [];
    /// <summary>The video inputs with no picture, and how often the app tried again.</summary>
    static readonly Dictionary<string, int> _lost = [];
    /// <summary>The input that a settings page shows, or empty.</summary>
    static string _watched = "";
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
        InputSounds.Start();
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
        InputSounds.Stop();
        foreach (var t in _heard) { t.PropertyChanged -= OnTransport; t.Sought -= OnSought; }
        _heard.Clear();
        foreach (var p in _layers.Values.Concat(_clips.Values).Concat(_parting.Values)) End(p);
        _layers.Clear();
        _clips.Clear();
        _parting.Clear();
        _lost.Clear();
        _why.Clear();
    }

    /// <summary>The number of the video on a layer, or 0. It stays while the layer fades out.</summary>
    public static int On(string layer) => _layers.TryGetValue(layer, out var p) && Live.Transport.Contains(p.Source!) && p.Order == p.Source!.CueOrder ? p.Number : 0;

    /// <summary>The number of a video that an object shows, or 0 when it is not a video that plays now.</summary>
    public static int Clip(string media) => _clips.TryGetValue(media, out var p) ? p.Number : 0;

    /// <summary>Turns a video input on for a settings page, or off again with an empty name.</summary>
    public static void Watch(string input) { _watched = input; Sync(); }

    /// <summary>Why an input that something shows has no picture; empty when it has one or nothing shows it.</summary>
    public static string Trouble(string input) => _clips.TryGetValue(input, out var p) && (p.HasFailed || !p.HasFrame) ? _why.GetValueOrDefault(input, "") : "";
    /// <summary>The live inputs with no picture, and why. One that only its settings page shows is not in it: that page says it.</summary>
    public static IReadOnlyList<(VideoInput Input, string Why)> Troubles =>
        _clips.Where(c => c.Key != _watched && c.Value.Item.Content is VideoInput).Select(c => ((VideoInput)c.Value.Item.Content!, Trouble(c.Key))).Where(t => t.Item2.Length > 0).ToList();
    static readonly Dictionary<string, string> _why = [];
    /// <summary>A video input got its first picture, or lost it. The UI thread.</summary>
    public static event Action? InputChanged;

    /// <summary>The videos and the video inputs that must play now, also for a settings page or a test pattern.</summary>
    static HashSet<string> WantedClips()
    {
        var clips = Live.Clips();
        if (_watched.Length > 0 && MediaBin.Find(_watched) is not null) clips.Add(_watched);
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
        InputSounds.Sync();
        var clips = WantedClips();
        // An input that got another device starts again with that one. One with another name goes on.
        // All go out before one comes in again, because two inputs can swap their names.
        var moved = _clips.Concat(_parting).Where(c => c.Value.Item.Content is VideoInput v && (v.From != c.Value.From || v.Name != c.Key)).Select(c => (Name: c.Key, Clip: c.Value)).ToList();
        var stay = moved.Where(m => _clips.GetValueOrDefault(m.Name) == m.Clip && ((VideoInput)m.Clip.Item.Content!).From == m.Clip.From).ToList();
        foreach (var (name, p) in moved)
        {
            _clips.Remove(name);
            _parting.Remove(name);
            Forget(name);
            if (!stay.Contains((name, p))) End(p);
        }
        foreach (var (_, p) in stay) _clips[p.Item.Name] = p;
        foreach (var name in clips.Where(c => !_clips.ContainsKey(c)))
        {
            if (_parting.Remove(name, out var back))
            {
                back.IsLeaving = false;
                if (!back.HasFailed) { _clips[name] = back; continue; }
                End(back);
            }
            var p = _clips[name] = Open(null, name == TestPattern.SyncVideo ? TestPattern.SyncClip : MediaBin.Find(name)!);
            if (!p.HasFailed) p.Play();
            Tell(p);
        }
        foreach (var p in _clips.Values)
            if (p.Item.Content is VideoInput v && Math.Clamp(v.DelayMs, 0, VideoInput.MaxDelay) / 1000.0 is var later && p.Later != later) { p.Later = later; PictureCount.VideoBreaks(); }
        bool troubled = Troubles.Count > 0;
        foreach (var name in _clips.Keys.Where(c => !clips.Contains(c)).ToList()) { _clips.Remove(name, out var old); if (old!.Item.Kind == MediaKind.Input) Part(name, old); else EndSoon(old); }
        // A problem is over when nothing shows the input any more.
        if (troubled) InputChanged?.Invoke();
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
        p.List.AutoRepeatEnabled = source?.IsLooping ?? !Live.PlaysOnce(item.Name);
        player.MediaOpened += p.OnOpened;
        player.MediaFailed += p.OnFailed;
        player.MediaEnded += p.OnEnded;
        player.VideoFrameAvailable += p.OnFrame;
        p.List.ItemFailed += p.OnItemFailed;
        // A clip has no sound, except that of the sync pattern.
        if (item.Content is VideoInput input) { StartAsync(p, input).Watch(); return p; }
        (p.File, p.Media, p.Sound, var problem) = PlayerFiles.Open(player, p.List, item, source?.Position ?? 0, source is null && item != TestPattern.SyncClip ? null : p.Shown);
        p.Sound?.First.Failed += p.OnSoundFailed;
        if (problem.Length > 0) { p.HasFailed = true; if (source is not null) _queue?.Post(() => { if (Find(source) == p) Live.PlayFailed(source, p.Order, problem); }); }
        return p;
    }

    // ---- Video inputs ----

    /// <summary>The seconds without an answer after which the operator gets a message.</summary>
    const double SilentFor = 6;

    static void Forget(string input) { _lost.Remove(input); _why.Remove(input); }

    static async Task StartAsync(Playing p, VideoInput input)
    {
        // The driver of a camera can take a request and never answer. The app goes on waiting, and the operator knows why the screen is black.
        After(SilentFor, () =>
        {
            if (p.HasFrame || p.HasFailed || !_clips.TryGetValue(input.Name, out var now) || now != p || !_why.TryAdd(input.Name, "no picture comes from the camera. Windows can have a question open that asks if ChurchPresenter may use it")) return;
            InputChanged?.Invoke();
        });
        try
        {
            // Every second try shares the camera, because another app can have it for itself.
            var feed = await InputFeed.OpenAsync(input, shared: _lost.GetValueOrDefault(input.Name) % 2 == 1, why => p.Lost(why.Length > 0 ? why : "the camera stopped"));
            if (!_numbers.ContainsKey(p.Number)) { feed.Dispose(); return; }
            p.Feed = feed;
            // Without this the player collects pictures first, and the camera would be late.
            p.Player.RealTimePlayback = true;
            p.Player.IsMuted = true;
            p.Player.Source = feed.Source;
            p.Player.Play();
        }
        catch (InputFeed.Problem e) { p.Lost(e.Message); }
        // Windows can fail to list the cameras, or the player to take the picture. The next try can work.
        catch (Exception) { p.Lost("the camera did not start"); }
    }

    static void InputCame(Playing p)
    {
        Forget(p.Item.Name);
        InputChanged?.Invoke();
    }

    /// <summary>Tells that an input has no picture, which is an alert, and tries again until it has one or nothing shows it.</summary>
    static void InputLost(Playing p, string why)
    {
        // A camera can answer after its player is closed.
        if (!_numbers.ContainsKey(p.Number)) return;
        var name = p.Item.Name;
        // The device must be free for the next try and for other apps. The outputs keep the last picture.
        p.Player.Source = null;
        p.Feed?.Dispose();
        p.Feed = null;
        if (!_clips.TryGetValue(name, out var now) || now != p) return;
        _lost[name] = _lost.GetValueOrDefault(name) + 1;
        _why[name] = why;
        InputChanged?.Invoke();
        if (why != InputFeed.Refused) After(3, () => Again(name, p));
    }

    static void Again(string name, Playing p)
    {
        if (!_clips.TryGetValue(name, out var now) || now != p) return;
        _clips.Remove(name);
        End(p);
        Live.NotifyOutput();
    }

    /// <summary>One more try for the cameras and microphones that Windows refused. The user can come back from the settings of Windows.</summary>
    public static void AskAgain()
    {
        InputSounds.AskAgain();
        foreach (var (name, p) in _clips.Where(c => c.Value.HasFailed && _why.GetValueOrDefault(c.Key) == InputFeed.Refused).ToList()) Again(name, p);
    }

    /// <summary>The device stays on until the outputs have faded, and comes back at once when something shows it again in that time.</summary>
    static void Part(string name, Playing p)
    {
        _parting[name] = p;
        p.IsLeaving = true;
        int leaves = ++p.Leaves;
        After(FadeOut, () =>
        {
            if (!p.IsLeaving || p.Leaves != leaves || !_parting.Remove(name)) return;
            Forget(name);
            End(p);
        });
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
            // In that time the app can close, and its players with it.
            After(layer.FadeSeconds + 0.3, () => { if (p.IsLeaving && _numbers.ContainsKey(p.Number)) { p.Pause(); Tell(p); } });
        }
        Tell(p);
    }

    /// <summary>Tells the sound of a video what to do. The beep of the sync pattern is as loud as the media layer, and in its channels.</summary>
    static void Tell(Playing p)
    {
        if (p.Sound is not { } sound || p.HasFailed) return;
        sound.Tell(p.Plays, p.List.AutoRepeatEnabled, p.Item.Volume, p.Source?.LayerKey ?? "media");
    }

    static void OnSound()
    {
        foreach (var p in _layers.Values.Concat(_clips.Values)) Tell(p);
        SoundDeck.OnSound();
        InputSounds.Sync();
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
    static double? PlayedTo(TransportSource t) => Find(t) is { IsOpen: true, HasFailed: false } p ? p.HasEnded ? t.Duration : Math.Min(p.Position, t.Duration) : SoundDeck.PlayedTo(t);

    /// <summary>The outputs show the old video until the new one is there and its transition is over, so it must not stop at once.</summary>
    static void EndSoon(Playing p)
    {
        p.Sound?.Dispose();
        After(FadeOut, () => End(p));
    }

    /// <summary>The seconds after which no output shows what went off now.</summary>
    static double FadeOut => 1 + Math.Max(Live.Layers.Max(l => l.FadeSeconds), Live.SlidesTaken.Select(s => TransitionSettings.For(s)).Concat(Live.Layers.Where(l => l.Kind is LayerKind.Media or LayerKind.Video).Select(l => TransitionSettings.For(Live.CueOn(l.Key), l))).Max(t => t.IsCut ? 0 : t.Seconds));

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
        p.Feed?.Dispose();
    }

    /// <summary>The timers that wait. A timer that nothing holds goes away with the next garbage collection and never comes.</summary>
    static readonly HashSet<DispatcherQueueTimer> _waits = [];

    internal static void After(double seconds, Action work)
    {
        var timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        (timer.Interval, timer.IsRepeating) = (TimeSpan.FromSeconds(seconds), false);
        timer.Tick += (_, _) => { _waits.Remove(timer); Errors.Guard(work); };
        _waits.Add(timer);
        timer.Start();
    }

    // ---- Any thread ----

    /// <summary>True when the first frame is there, or never comes.</summary>
    public static bool HasFrame(int number) => !_numbers.TryGetValue(number, out var p) || p.HasFrame || p.HasFailed;

    /// <summary>
    /// The frames of a video for one device, from now on. The caller disposes it. Null when the video is gone. Two slides with the same
    /// video get the same frames, so the video goes on without a jump, and a transition between them does not show it twice.
    /// </summary>
    /// <param name="isPreview">A preview takes small copies when it draws, and the outputs never wait for it. A video input is the same as on an output, with its delay.</param>
    public static VideoFrames? Open(int number, CanvasDevice device, bool isPreview = false)
    {
        if (!_numbers.TryGetValue(number, out var p) || !p.HasFrame) return null;
        lock (p.Copy) if (p.Outputs.FirstOrDefault(o => o.Join(device)) is { } same) return same;
        var session = p.Player.PlaybackSession;
        int width = (int)session.NaturalVideoWidth, height = (int)session.NaturalVideoHeight;
        if (isPreview && p.Item.Kind != MediaKind.Input) return VideoFrames.ForPreview(device, width, height, () => p.Came, f => { lock (p.Copy) f.Take(p.Player, 0, 0); });
        var frames = new VideoFrames(device, width, height) { Fills = p.Item.Kind != MediaKind.Input };
        lock (p.Copy)
        {
            // A video that stands still sends no more frames, so this one comes now.
            frames.Take(p.Player, 0, 0);
            p.Outputs = [.. p.Outputs.Where(o => !o.IsDone), frames];
        }
        return frames;
    }
}

/// <summary>
/// The times of the frames of a video, from the moments at which they came. It learns the steps of the video and keeps to them, because
/// the player sends a frame at a refresh of the display, so each moment is a little off. A garbage collection stops the thread that takes
/// the frames. The next frame then comes much too late, and it gets the time at which it had to come.
/// </summary>
struct FrameTimes
{
    /// <summary>After more steps than this, the video stood still and the steps start again.</summary>
    const int Most = 4;
    /// <summary>How many frames the steps come from. With more, a small change of the speed would take longer.</summary>
    const int Memory = 30;
    /// <summary>Seconds after a stop in which the player sends more frames for a step that already has one.</summary>
    const double CatchesUp = 0.05;

    /// <summary>In seconds: the moment of the last frame and the step to it, the time that it got, the step of the video, and the last late frame.</summary>
    double _came, _step, _due, _every, _late;
    /// <summary>The frames that agree with the step.</summary>
    int _known;

    /// <param name="came">Seconds. Later than the one before.</param>
    /// <param name="stopped">Seconds for which all threads stood still since the frame before. Without this, a video with longer steps would look late.</param>
    /// <returns>Seconds. Never before the one before.</returns>
    public double Next(double came, double stopped)
    {
        double step = came - _came, before = _step;
        (_came, _step) = (came, step);
        // Half a refresh of a display with 60 and a little more is normal, but less when the steps are short.
        double near = Math.Min(0.0125, _every * 0.3), steps = Math.Floor((came - _due + near) / _every), off = came - _due - steps * _every;
        // A frame that waited for the end of a stop is late, so it is not the next one that comes early.
        if (stopped > 0 && steps >= 2 && off < -0.003) (steps, off) = (steps - 1, off + _every);
        if (_known > 2 && steps == 0 && came - _late < CatchesUp) return _due;
        if (_known >= 2 && steps >= 1 && steps <= (_known == 2 ? 1 : Most))
        {
            if (off <= near)
            {
                // The line through the last frames: each new one moves it less, until there are enough.
                double n = _known = Math.Min(_known + 1, Memory);
                _due += steps * _every + off * 2 * (2 * n - 1) / (n * (n + 1));
                _every += off / steps * 6 / (n * (n + 1));
                return _due;
            }
            if (_known > 2 && off <= stopped + near)
            {
                _late = came;
                return _due += steps * _every;
            }
        }
        // The first frames, or the video has other steps now. Two refreshes and then three are one step between them.
        _every = Math.Abs(step - before) < 0.017 ? (step + before) / 2 : step;
        _known = _known == 0 ? 1 : 2;
        return _due = Math.Max(came, _due);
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

    /// <summary>
    /// Seconds that a file waits beside Delay. An output can be two pictures ahead, 33 ms, and a garbage collection after a page change
    /// stops the thread that takes the frames, mostly for 20 to 40 ms. The sound follows the pictures, so it waits too.
    /// </summary>
    public const double Reserve = 0.05;

    /// <summary>
    /// The first picture shows at once. If the second one waited for the whole reserve, the first would stand too long. So the reserve grows
    /// from nothing in half a second, and each picture in that time stands a tenth longer. The sound does not change its speed for that: it
    /// starts at the place where it is right at the end of this time.
    /// </summary>
    internal bool Fills { get; init; }
    /// <summary>The time of the first frame that came by itself.</summary>
    double _first = double.NaN;

    /// <param name="since">Seconds since the first frame.</param>
    /// <param name="reserve">The seconds that a frame waits in the end.</param>
    internal static double Filled(double since, double reserve) => Math.Clamp(since * 0.1, 0, reserve);

    /// <summary>Enough for a video that does not wait.</summary>
    const int Least = 4;
    /// <summary>The most frames that a video input sends each second.</summary>
    const int Rate = 60;

    /// <summary>A frame and its time. A time of double.MaxValue means that it shows nothing.</summary>
    sealed class Slot(CanvasRenderTarget image) { public readonly CanvasRenderTarget Image = image; public double Due = double.MaxValue; }

    /// <summary>The last frame that came is the last one here. A delay makes the list longer, and it stays so until the video goes off.</summary>
    readonly List<Slot> _ring = [.. Enumerable.Range(0, Least).Select(_ => new Slot(Picture(device, width, height)))];
    readonly Lock _lock = new();

    static CanvasRenderTarget Picture(CanvasDevice device, int width, int height) => new(device, width, height, 96, DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Ignore);
    internal int Count { get { lock (_lock) return _ring.Count; } }

    public bool IsDone { get; private set; }

    /// <summary>For a preview: gets the frame that the player has now, when a newer one came. It runs when the preview draws.</summary>
    Action? _asks;

    /// <summary>The largest side of a picture in a preview, in pixels. A preview is small, and a video in 4K would cost too much for it.</summary>
    const double PreviewSide = 1280;
    /// <summary>The size of the copies for a preview, in the shape of the video.</summary>
    internal static (int W, int H) PreviewSize(int width, int height) => Math.Min(1, PreviewSide / Math.Max(width, height)) is var k ? (Math.Max(1, (int)Math.Round(width * k)), Math.Max(1, (int)Math.Round(height * k))) : default;

    /// <summary>Frames that the thread of a preview copies itself, at most one for each picture that it draws. So the thread that gives the outputs their frames never waits for a preview.</summary>
    /// <param name="came">How many frames the player has given until now.</param>
    /// <param name="take">Calls <see cref="Take"/> with the player.</param>
    internal static VideoFrames ForPreview(CanvasDevice device, int width, int height, Func<int> came, Action<VideoFrames> take)
    {
        var (w, h) = PreviewSize(width, height);
        var frames = new VideoFrames(device, w, h);
        int taken = -1;
        frames._asks = () => { if (came() is var n && n != taken) { taken = n; take(frames); } };
        return frames;
    }

    int _users = 1;
    /// <summary>One more part of the same output shows these frames, and disposes them too. False when they are for another device or done. The thread of the output.</summary>
    public bool Join(CanvasDevice other)
    {
        if (other != device || IsDone) return false;
        _users++;
        return true;
    }

    /// <summary>Copies the frame that the player has now.</summary>
    /// <param name="later">Seconds that it waits after its time.</param>
    public void Take(MediaPlayer player, double due, double later)
    {
        if (IsDone) return;
        Slot? slot = null;
        try
        {
            // The player and the thread of the output use one device. Without this lock the graphics driver stops the app.
            using (device.Lock())
            {
                if (IsDone) return;
                // Out of the list, so that no output shows it while it changes.
                lock (_lock) if (IsFree(later)) { slot = _ring[0]; _ring.RemoveAt(0); slot.Due = double.MaxValue; }
                slot ??= new(Picture(device, width, height));
                try { player.CopyFrameToVideoSurface(slot.Image); }
                catch (Exception) { lock (_lock) _ring.Insert(0, slot); throw; }
                if (due != 0 && double.IsNaN(_first)) _first = due;
                double at = due == 0 ? 0 : due + Delay + (Fills ? Filled(due - _first, later) : later);
                lock (_lock)
                {
                    // After a jump in the video, or with a shorter delay, the old times mean nothing.
                    if (_ring[^1].Due is < double.MaxValue and var last && at < last) foreach (var s in _ring) s.Due = double.MaxValue;
                    slot.Due = at;
                    _ring.Add(slot);
                }
            }
        }
        // The output lost its device, or the player closed at this moment. The output makes new frames when it draws again.
        catch (Exception) { }
    }

    /// <summary>True when the oldest frame has shown, or when there are enough frames for this delay.</summary>
    bool IsFree(double later) => _ring[0].Due == double.MaxValue || _ring.Count >= Least + (int)Math.Ceiling(later * Rate) || _ring[2].Due <= FrameClock.Now;

    /// <summary>The frame to show at this time, or the oldest one when all are for later. Null when there is none.</summary>
    public CanvasBitmap? At(double time)
    {
        _asks?.Invoke();
        lock (_lock)
        {
            var slot = _ring.FindLast(s => s.Due <= time) ?? _ring.Find(s => s.Due < double.MaxValue);
            if (slot is null) return null;
            PictureCount.Here?.Video(this, slot.Due);
            return slot.Image;
        }
    }

    public void Dispose()
    {
        if (--_users > 0) return;
        using (device.Lock()) IsDone = true;
        foreach (var s in _ring) s.Image.Dispose();
    }
}
