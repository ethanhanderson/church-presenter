namespace ChurchPresenter.Data;

/// <summary>
/// The video inputs that show, and the audio inputs that are on. An audio input is on because the operator turned it on, or because a
/// video input that shows has it as its sound. Ensures: the snapshots of the undo and of the history hold no audio input, and none is saved
/// as on, so only a click, a macro or a picture turns one on.
/// </summary>
public partial class LiveState
{
    static bool IsClip(string media) => MediaBin.Find(media) is { Kind: MediaKind.Video, File.Length: > 0, IsMissing: false } or { Kind: MediaKind.Input };

    /// <summary>The media that must play in objects: what the room sees, and what the stage screens have in their layouts.</summary>
    internal HashSet<string> Clips()
    {
        var clips = RoomClips();
        var layouts = ScreensIn(ScreenGroup.Stage).Where(s => s.IsEnabled || CaptureRuns.Any(r => r.IsRunning && r.Settings.Screen == s.Key)).Select(s => StageLayout.Find(s.Look)).OfType<StageLayout>();
        clips.UnionWith(ShaderCatalog.MediaIn(layouts.SelectMany(l => l.Objects)).Where(IsClip));
        return clips;
    }

    /// <summary>
    /// The media in the objects of the live slides and of the shaders that are on, and the video inputs on the layers. The sound of an input
    /// follows only these, so a camera on a stage screen does not turn a microphone on in the room.
    /// </summary>
    internal HashSet<string> RoomClips()
    {
        IEnumerable<CanvasObject> LayersOf(string shader) => ShaderCatalog.Find(shader)?.Layers ?? [];
        var objects = Layers.Where(l => l.IsOn).SelectMany(l => l.Kind switch
        {
            LayerKind.Slide or LayerKind.Announcements or LayerKind.Slides when SlideOn(l) is { } s => ObjectsNow(SpotOf(l.Key), s).Concat(LayersOf(s.Shader)),
            LayerKind.Props => PropsOn.Select(PropCatalog.Find).OfType<PropItem>().SelectMany(p => p.Objects),
            LayerKind.Shader => LayersOf(l.Content),
            LayerKind.Media or LayerKind.Video when CueOn(l.Key) is { Kind: MediaKind.Shader } cue => LayersOf(cue.Source),
            _ => [],
        });
        var clips = ShaderCatalog.MediaIn(objects).Where(IsClip).ToHashSet();
        foreach (var l in Layers.Where(l => l.IsOn)) if (l.Kind is LayerKind.Media or LayerKind.Video && CueOn(l.Key) is { Kind: MediaKind.Input } cue && MediaBin.Find(cue.Source) is not null) clips.Add(cue.Source);
        return clips;
    }

    /// <summary>A video that a prop plays once, because the prop clears when it is over. What else shows it plays it again and again.</summary>
    internal bool PlaysOnce(string clip)
    {
        var props = PropsOn.Select(PropCatalog.Find).OfType<PropItem>().Where(p => ShaderCatalog.MediaIn(p.Objects).Contains(clip)).ToList();
        return props.Count > 0 && props.TrueForAll(p => p.ClearsAtEnd);
    }

    /// <summary>The video input that shows now and has each of these audio inputs as its sound.</summary>
    public IReadOnlyDictionary<AudioInput, VideoInput> PictureSounds()
    {
        var found = new Dictionary<AudioInput, VideoInput>();
        if (AudioInputs.All.Count > 0)
            foreach (var clip in RoomClips())
                if (MediaBin.Find(clip)?.Content is VideoInput { Sound.Length: > 0 } video && AudioInputs.Find(video.Sound) is { } sound) found.TryAdd(sound, video);
        return found;
    }

    /// <summary>The room can hear this input now, but for its mute and its level.</summary>
    public bool IsHeard(AudioInput input) => input.IsOn || PictureSounds().ContainsKey(input);

    /// <summary>Turns an input on or off for the operator. One that is the sound of a picture stays on with the picture.</summary>
    public void TurnInput(AudioInput input, bool on)
    {
        Log($"{input.Name} {(on ? "on" : "off")}");
        if (_dry || !AudioInputs.All.Contains(input)) return;
        // A mute from an earlier use would let the operator look for a fault that is not there.
        if (on && !IsHeard(input)) input.IsMuted = false;
        input.IsOn = on;
        RaiseOutput();
    }

    /// <summary>The player of the inputs says how loud the sound is that an input gets, from 0 to 100.</summary>
    internal Func<AudioInput, double>? InputLevel { get; set; }

    public void MuteInput(AudioInput input, bool mute)
    {
        Log($"{input.Name} {(mute ? "muted" : "not muted")}");
        if (_dry) return;
        input.IsMuted = mute;
        RaiseOutput();
    }

    /// <summary>The inputs that are on, for the operator or with a picture, also when they are muted.</summary>
    public List<AudioInput> HeardInputs()
    {
        var pictures = PictureSounds();
        return AudioInputs.All.Where(a => a.IsOn || pictures.ContainsKey(a)).ToList();
    }

    /// <summary>
    /// Mutes every input that is on, or ends that. Ensures: the end leaves an input muted that the operator had muted before. When each
    /// input was muted on its own, the end is for all of them.
    /// </summary>
    public void MuteHeardInputs(bool mute)
    {
        Log(mute ? "Audio inputs muted" : "Audio inputs not muted");
        if (_dry) return;
        var change = HeardInputs().Where(a => a.IsMuted != mute).ToList();
        if (!mute && change.Where(_mutedTogether.Contains).ToList() is { Count: > 0 } together) change = together;
        foreach (var a in change) a.IsMuted = mute;
        _mutedTogether = mute ? change : [];
        RaiseOutput();
    }
    List<AudioInput> _mutedTogether = [];
}
