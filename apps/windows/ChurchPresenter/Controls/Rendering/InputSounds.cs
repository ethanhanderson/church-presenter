using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Plays the audio inputs: one <see cref="LiveSound"/> for each one that is on. The live state says which ones the room hears, and a settings
/// page can turn one on to show its level, which nobody hears. An input that plays on more than one output has a sound for each one, and the
/// first one opens, fails and measures for all. The operator can listen to one on Preview. Ensures: this never turns an input on by itself, and a device is off when
/// nothing uses it. When a device stops, the operator gets a message, and the app tries again. UI thread, but for the events of the sounds.
/// </summary>
static class InputSounds
{
    /// <summary>Seconds of the fade when the operator turns an input on or off.</summary>
    const double Quick = 0.1;

    /// <summary>An input that is on, or that still fades out.</summary>
    sealed class Open(AudioInput input)
    {
        public readonly AudioInput Input = input;
        public (SoundSource, string, string, int, bool) From = input.From;
        public LiveSound? Sound;
        /// <summary>The sounds on the other outputs, and on Preview.</summary>
        public readonly Dictionary<AudioOutput, LiveSound> More = [];
        /// <summary>The room hears it. False while only a settings page shows its level.</summary>
        public bool Heard;
        /// <summary>The video input that has it as its sound, and shows.</summary>
        public VideoInput? Picture;
        public double Fade = Quick;
        /// <summary>How often the device failed since it last had a sound, and why.</summary>
        public int Tries;
        public string Why = "";
        /// <summary>How often it left, so that a timer of an earlier time does nothing.</summary>
        public int Leaves;
        public bool IsLeaving;
    }

    static readonly Dictionary<AudioInput, Open> _open = [];
    static AudioInput? _watched, _listened;
    static bool _runs;
    static DispatcherQueue _queue = null!;

    static LiveState Live => LiveState.Current;
    static AudioSetup Setup => AudioSetup.Current;

    /// <summary>An input came on or went off, got its first sound, or lost it.</summary>
    public static event Action? Changed;

    public static void Start()
    {
        _runs = true;
        _queue = DispatcherQueue.GetForCurrentThread();
        Live.InputLevel = LevelOf;
    }

    public static void Stop()
    {
        _runs = false;
        Live.InputLevel = null;
        foreach (var o in _open.Values) End(o);
        _open.Clear();
    }

    /// <summary>Turns the device of an input on to show its level on a settings page, or off again with null. The room does not hear it.</summary>
    public static void Watch(AudioInput? input)
    {
        if (_watched == input) return;
        _watched = input;
        Sync();
    }
    public static bool IsWatched(AudioInput input) => _watched == input;

    /// <summary>Plays an input on Preview for the operator, or ends that with null. The room does not hear it, and a mute does not count here.</summary>
    public static void Listen(AudioInput? input)
    {
        if (_listened == input) return;
        _listened = input;
        Sync();
    }

    /// <summary>How loud the sound is that an input gets, from 0 to 100, before its level and its mute.</summary>
    public static double LevelOf(AudioInput input) => _open.GetValueOrDefault(input)?.Sound?.Level ?? 0;
    /// <summary>Seconds from the device to the room, or 0 while nobody hears it.</summary>
    public static double LatencyOf(AudioInput input) => _open.GetValueOrDefault(input)?.Sound?.Latency ?? 0;
    /// <summary>Why an input that is on has no sound; empty when it has one, and when it is off.</summary>
    public static string Trouble(AudioInput input) => _open.GetValueOrDefault(input)?.Why ?? "";

    /// <summary>The live inputs with no sound, and why. One that only its settings page shows is not in it: that page says it.</summary>
    public static IReadOnlyList<(AudioInput Input, string Why)> Troubles => _open.Values.Where(o => o.Why.Length > 0 && (o.Heard || _listened == o.Input)).Select(o => (o.Input, o.Why)).ToList();

    /// <summary>Makes the sounds follow the live state, the inputs and the audio setup.</summary>
    public static void Sync()
    {
        if (!_runs) return;
        bool changed = false;
        if (_watched is not null && !AudioInputs.All.Contains(_watched)) _watched = null;
        if (_listened is not null && !AudioInputs.All.Contains(_listened)) _listened = null;
        // One that got another device starts again with that one.
        foreach (var o in _open.Values.Where(o => !AudioInputs.All.Contains(o.Input) || o.From != o.Input.From).ToList()) { End(o); _open.Remove(o.Input); changed = true; }
        var pictures = Live.PictureSounds();
        foreach (var input in AudioInputs.All)
        {
            var picture = pictures.GetValueOrDefault(input);
            bool heard = input.IsOn || picture is not null, wanted = heard || _watched == input || _listened == input;
            var o = _open.GetValueOrDefault(input);
            if (o is null)
            {
                if (!wanted) continue;
                _open[input] = o = new(input);
                changed = true;
            }
            if (heard != o.Heard)
            {
                // With a picture, the sound fades as the picture does.
                o.Fade = input.IsOn || (picture ?? o.Picture) is not { } p ? Quick : FadeOf(p);
                (o.Heard, changed) = (heard, true);
            }
            if (picture is not null || heard) o.Picture = picture;
            if (wanted) o.IsLeaving = false; else if (!o.IsLeaving) Leave(o);
            if (o.Sound is null && o.Why.Length == 0) Begin(o); else Tell(o);
        }
        if (changed) Changed?.Invoke();
    }

    /// <summary>The seconds in which the picture of a video input comes or goes now.</summary>
    static double FadeOf(VideoInput video)
    {
        double seconds = Live.Layers.FirstOrDefault(l => Live.CueOn(l.Key)?.Source == video.Name) switch
        {
            { IsOn: true } layer => Seconds(TransitionSettings.For(Live.CueOn(layer.Key), layer)),
            { FadeSeconds: > 0 and var own } => own,
            not null => PlanBuilder.QuickFade,
            // Another picture took its place, or it is an object of a slide.
            null => Seconds(MediaBin.Find(video.Name) is not null && Live.RoomClips().Contains(video.Name) ? TransitionSettings.For(Live.LiveSlide) : TransitionSettings.For(Live.CueOn("media"))),
        };
        return Math.Max(seconds, 0.03);
        static double Seconds(Transition t) => t.IsCut ? 0 : t.Seconds;
    }

    static LiveWish WishOf(Open o, AudioOutput? on)
    {
        if (on is null) return new(o.Heard, 0, o.Fade, 0, SoundPath.Nowhere);
        double level = Math.Clamp(o.Input.Volume * AudioSetup.LevelOf(on), 0, 1);
        if (on.IsPreview) return new(_listened == o.Input, level, Quick, 0, SoundPath.Of(on, 0));
        return new(o.Heard, o.Input.IsMuted ? 0 : level, o.Fade, (Math.Clamp(o.Input.DelayMs, 0, AudioInput.MaxDelay) + on.DelayMs) / 1000, SoundPath.Of(on, Math.Min(o.Input.Pair, Setup.PairCount - 1)));
    }

    static void Tell(Open o)
    {
        var outputs = Setup.On(o.Input.Outputs);
        o.Sound?.Wish = WishOf(o, outputs.FirstOrDefault());
        var others = outputs.Skip(1).Where(x => o.Heard || o.More.ContainsKey(x)).Concat(_listened == o.Input ? new[] { Setup.Output("preview") } : Array.Empty<AudioOutput>()).ToList();
        foreach (var (output, sound) in o.More.Where(m => !others.Contains(m.Key)).ToList())
        {
            o.More.Remove(output);
            sound.Wish = sound.Wish with { Heard = false, Fade = Quick };
            VideoDeck.After(Quick + 0.1, sound.Dispose);
        }
        foreach (var output in others)
            if (o.More.TryGetValue(output, out var known)) known.Wish = WishOf(o, output);
            else
            {
                var made = o.More[output] = new(Feed(o.Input), WishOf(o, output));
                // The first sound tells why the device stopped. This one comes back with it.
                made.Lost += _ => _queue.Post(() =>
                {
                    if (o.More.GetValueOrDefault(output) != made) return;
                    o.More.Remove(output);
                    VideoDeck.After(3, () => { if (_runs && _open.GetValueOrDefault(o.Input) == o && !o.IsLeaving) Tell(o); });
                });
            }
    }

    /// <summary>Opens the device of an input. The thread of the sound calls it, so it gets a copy that the UI thread does not change.</summary>
    static Func<ILiveSource> Feed(AudioInput input)
    {
        var from = new AudioInput { Source = input.Source, Device = input.Device, DeviceName = input.DeviceName, Channel = input.Channel, Mono = input.Mono };
        return () => from.Source == SoundSource.TestSound ? new TestBeep() : new MicrophoneFeed(from);
    }

    static void Begin(Open o)
    {
        var input = o.Input;
        var sound = o.Sound = new(Feed(input), WishOf(o, Setup.On(input.Outputs).FirstOrDefault()));
        void On(Action act) => _queue.Post(() => { if (o.Sound == sound && _open.GetValueOrDefault(input) == o) act(); });
        sound.Came += () => On(() => { (o.Tries, o.Why) = (0, ""); Changed?.Invoke(); });
        sound.NoDevice += () => On(() => Live.Announce($"Nobody hears {input.Name}: this computer has no sound device"));
        sound.Lost += why => On(() => Lost(o, why));
        Tell(o);
    }

    /// <summary>Tells that an input has no sound, which is an alert, and tries again until it has one or nothing uses it.</summary>
    static void Lost(Open o, string why)
    {
        o.Sound = null;
        o.Why = why;
        Changed?.Invoke();
        if (why != MicrophoneFeed.Refused) VideoDeck.After(3, () => Again(o));
    }

    static void Again(Open o)
    {
        if (!_runs || o.Sound is not null || _open.GetValueOrDefault(o.Input) != o || o.IsLeaving) return;
        Begin(o);
    }

    /// <summary>One more try for the inputs that Windows refused.</summary>
    public static void AskAgain() { foreach (var o in _open.Values.Where(o => o.Why == MicrophoneFeed.Refused).ToList()) Again(o); }

    /// <summary>The device stays on until the sound has faded.</summary>
    static void Leave(Open o)
    {
        o.IsLeaving = true;
        int leaves = ++o.Leaves;
        VideoDeck.After(o.Fade + 0.1, () =>
        {
            if (!o.IsLeaving || o.Leaves != leaves || _open.GetValueOrDefault(o.Input) != o) return;
            _open.Remove(o.Input);
            End(o);
            Changed?.Invoke();
        });
    }

    static void End(Open o)
    {
        o.Sound?.Dispose();
        o.Sound = null;
        foreach (var s in o.More.Values) s.Dispose();
        o.More.Clear();
    }
}
