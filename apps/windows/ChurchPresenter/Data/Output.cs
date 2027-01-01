namespace ChurchPresenter.Data;

/// <summary>One layer at one moment: whether it shows, its text or file name, and the media cue behind it.</summary>
public sealed record LayerState(bool On, string Content, LayerCue? Cue, double Opacity = 1, double Fade = 0)
{
    /// <summary>The place of the layer on the screen; null for all of it.</summary>
    public LayerArea? Area { get; init; }
    public PictureBlend Blend { get; init; }
    /// <summary>For the messages layer: the theme slide that the message looks like; empty for the plain look.</summary>
    public string Theme { get; init; } = "";
    /// <summary>For the props layer: what is on it, the top one last.</summary>
    public IReadOnlyList<LiveProp> Props { get; init; } = [];
    /// <summary>For the announcements, the stage and a layer of slides of the user: the place of its slide in the show, or -1.</summary>
    public int Index { get; init; } = -1;
    /// <summary>The slide itself, when it has no place in the show.</summary>
    public Slide? Carried { get; init; }
    /// <summary>What finds the slide again after a change of the running order, where Index is the place of another one.</summary>
    internal LiveState.LivePlace? Stood { get; init; }
    /// <summary>The clicks of its builds that the slide had, and when the last one was, on the clock of the outputs. See <see cref="SlideBuilds"/>.</summary>
    public int Step { get; init; }
    internal double StepAt { get; init; } = double.NegativeInfinity;
    /// <summary>The slide at the place, also when the running order is another one now.</summary>
    internal Slide? Slide => Carried ?? Stood?.Slide ?? LiveState.Current.SlideAt(Index);
}

/// <summary>
/// Everything the screens show at one moment, frozen. The output views draw from a snapshot, so the same drawing
/// code shows the live output, a macro's dry run and a moment in the history.
/// </summary>
public sealed record OutputSnapshot(
    IReadOnlyDictionary<string, LayerState> Layers,
    int LiveSlide,
    string StageMessage,
    IReadOnlyDictionary<string, string> Looks,
    bool AudienceOn,
    bool StageOn)
{
    public LayerState Layer(string key) => Layers.TryGetValue(key, out var l) ? l : new LayerState(false, "", null);
    /// <summary>The stack, top first, as it was at that moment; a layer added later is not in an older snapshot.</summary>
    public IReadOnlyList<string> Order { get; init; } = [];
    /// <summary>Which screens were switched on; empty in a snapshot taken before screens were recorded.</summary>
    public IReadOnlyDictionary<string, bool> Enabled { get; init; } = new Dictionary<string, bool>();
    public bool IsOn(string key) => Layer(key).On;
    /// <summary>The slide of the service before, when that is still on the screens. It has no place in the show, so LiveSlide is -1.</summary>
    public Slide? Carried { get; init; }
    /// <summary>The slide of a layer that takes slides, also while it is off; null for none.</summary>
    internal Slide? SlideOn(string key) => key == "slide" ? Carried ?? Layer(key).Stood?.Slide ?? LiveState.Current.SlideAt(LiveSlide) : Layer(key).Slide;
    /// <summary>The present place in the show of the slide of a layer that takes slides, or -1.</summary>
    internal int PlaceOf(string key) => (Layer(key).Stood, key == "slide" ? LiveSlide : Layer(key).Index) is var (stood, at) && stood is not null ? LiveState.Current.IndexOf(stood, at) : at;
    /// <summary>The key of the layer of the last slide that the operator took.</summary>
    public string Taken { get; init; } = "slide";
    /// <summary>The place of the last cue in the show, or -1, and whether the operator took it last.</summary>
    public int Cued { get; init; } = -1;
    public bool InCue { get; init; }
    internal LiveState.LivePlace? CueStood { get; init; }
    /// <summary>The message on the messages layer; null for none.</summary>
    internal ShowMessage? Message { get; init; }
    public string LookOf(Screen s) => Looks.TryGetValue(s.Key, out var l) ? l : s.Look;

    /// <summary>Follows renamed items, so that going back to this moment still finds them.</summary>
    internal void Follow(Func<string, LayerState, LayerState> layer, Func<string, string, string> look)
    {
        var layers = (Dictionary<string, LayerState>)Layers;
        foreach (var (key, state) in layers.ToList()) layers[key] = layer(key, state);
        var looks = (Dictionary<string, string>)Looks;
        foreach (var (key, name) in looks.ToList()) looks[key] = look(key, name);
    }

    /// <summary>What differs from an earlier snapshot, in words, for the dry run and the history.</summary>
    public List<string> ChangesFrom(OutputSnapshot before, IList<Layer> names)
    {
        var list = new List<string>();
        foreach (var l in names)
        {
            var a = before.Layer(l.Key);
            var b = Layer(l.Key);
            if (a.On && !b.On) list.Add($"{l.Name}: clears {a.Content}");
            else if (!a.On && b.On) list.Add($"{l.Name}: shows {b.Content}");
            else if (a.On && b.On && a.Content != b.Content) list.Add($"{l.Name}: {a.Content} → {b.Content}");
            else if (a.On && b.On && (a.Index != b.Index || a.Carried != b.Carried)) list.Add($"{l.Name}: another slide of the same group");
            else if (a.On && b.On && a.Step != b.Step) list.Add($"{l.Name}: another build of the same slide");
            if (b.On && Math.Abs(a.Opacity - b.Opacity) > 0.01) list.Add($"{l.Name}: opacity {a.Opacity:P0} → {b.Opacity:P0}");
        }
        foreach (var (key, look) in Looks)
            if (before.Looks.TryGetValue(key, out var old) && old != look) list.Add($"Layers on {key}: {old} → {look}");
        if (StageMessage != before.StageMessage) list.Add(StageMessage.Length == 0 ? "Stage message: cleared" : $"Stage message: {StageMessage}");
        if (AudienceOn != before.AudienceOn) list.Add($"Audience output: {(AudienceOn ? "on" : "off")}");
        if (StageOn != before.StageOn) list.Add($"Stage output: {(StageOn ? "on" : "off")}");
        if (LiveSlide != before.LiveSlide || Carried != before.Carried) list.Add("Live slide changes");
        return list;
    }
}

/// <summary>A short message for the operator; see <see cref="LiveState.Announce"/>.</summary>
public sealed record NoteLine(string Text)
{
    public NoteKind Kind { get; init; }
    /// <summary>For Undo: what Ctrl+Z took back when the line came; see <see cref="LiveState.UndoMark"/>.</summary>
    internal object? Mark { get; init; }
}

/// <summary>
/// One change to the output, kept so the operator can go back to any earlier moment of the service.
/// ProPresenter undoes only the last clear; here every change is a point to return to.
/// A macro run also keeps the moment before it, so the whole run undoes in one step.
/// </summary>
public sealed class HistoryEntry
{
    public DateTime Time { get; init; } = DateTime.Now;
    public string Summary { get; init; } = "";
    public string Glyph { get; init; } = "\uE8A5";
    public OutputSnapshot After { get; init; } = null!;
    public OutputSnapshot? BeforeMacro { get; init; }
    /// <summary>The presentation whose slide came by itself. The next one of it takes the place of this entry, or a loop would fill the history.</summary>
    internal ServiceItem? Clock { get; init; }
    /// <summary>The slide whose builds went on. The next build of it takes the place of this entry.</summary>
    internal Slide? Steps { get; init; }
    public string TimeText => Time.ToString("h:mm:ss");
    public bool IsMacro => BeforeMacro is not null;
    public string Name => $"{TimeText} {Summary}";
}
