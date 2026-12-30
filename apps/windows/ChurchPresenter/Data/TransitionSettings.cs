namespace ChurchPresenter.Data;

/// <summary>
/// How new content comes on a layer: the name of a transition in <see cref="ShaderCatalog"/>, its length and the values of its inputs.
/// Content that has none (null) takes the one from the level above: a slide from its presentation, that one from its layer, and that one
/// from the control on the Show page; a media item from its layer and then from the control for media.
/// </summary>
public sealed record Transition(string Name, double Seconds, ShaderValues? Values = null)
{
    public const string CutName = "Cut", DissolveName = "Dissolve";
    public const double Longest = 10;
    public static Transition Cut { get; } = new(CutName, 0);
    /// <summary>The first length of a transition that somebody picks.</summary>
    public const double Usual = 0.6;

    public bool IsCut => Name == CutName || Seconds <= 0;
    /// <summary>As a button shows it: "Push 0.6 s".</summary>
    public string Text => IsCut ? CutName : $"{Name} {Seconds:0.0#} s";

    /// <summary>What is wrong with it, or null.</summary>
    public string? Problem =>
        Name != CutName && ShaderCatalog.FindEffect(ShaderUse.Transition, Name) is null ? $"no transition has the name \"{Name}\""
        : Seconds is < 0 or > Longest or double.NaN ? $"Seconds goes from 0 to {Longest}"
        : Name == CutName ? null : ShaderCode.Problem(ShaderCatalog.FindEffect(ShaderUse.Transition, Name)!.Inputs, Values);
}

/// <summary>What the control on the Show page says for a kind of content. Kind is 0 cut, 1 dissolve, 2 the transition named Advanced.</summary>
public sealed record TransitionSetting(int Kind, string Advanced, double Seconds, ShaderValues? Values = null)
{
    public Transition Transition => Kind switch { 0 => Transition.Cut, 1 => new(Transition.DissolveName, Seconds), _ => new(Advanced, Seconds, Values) };
}

/// <summary>
/// The transitions that all slides ("Slides") and all media ("Media") have when they have none of their own, and the favorites and the
/// last ones of the gallery. The library stores them.
/// </summary>
public static class TransitionSettings
{
    public const string Slides = "Slides", Media = "Media";
    static readonly TransitionSetting First = new(1, "Push", 0.2);
    static readonly Dictionary<string, TransitionSetting> _shared = [];

    public static IReadOnlyDictionary<string, TransitionSetting> All => _shared;
    /// <summary>Raised with the key of what changed. Each control shows the same setting.</summary>
    public static event Action<string>? Changed;

    public static TransitionSetting Of(string key) => _shared.GetValueOrDefault(key) ?? First;
    public static void Set(string key, TransitionSetting setting)
    {
        if (Of(key) == setting) return;
        _shared[key] = setting;
        if (setting.Kind == 2) Used(setting.Advanced);
        Changed?.Invoke(key);
        // The next slide reads it from the snapshot.
        LiveState.Current.NotifyOutput();
    }

    public static void Restore(IReadOnlyDictionary<string, TransitionSetting> settings)
    {
        _shared.Clear();
        // An old library calls this one by its old name.
        foreach (var (key, s) in settings) _shared[key] = s.Advanced == "Fade through black" ? s with { Advanced = "Fade Black" } : s;
        foreach (var key in new[] { Slides, Media }) Changed?.Invoke(key);
    }

    /// <summary>The names with a star, and the last ones that were used, newest first.</summary>
    public static List<string> Favorites { get; } = [];
    public static List<string> Recent { get; } = [];
    public static void Used(string name)
    {
        Recent.Remove(name);
        Recent.Insert(0, name);
        if (Recent.Count > 6) Recent.RemoveAt(6);
    }

    /// <summary>The usual transition of the layer that a slide goes to, or the one of all slides.</summary>
    static Transition Usual(Slide? slide) => (slide?.Item is { } item ? LiveState.Current.LayerOf(item).Transition : null) ?? Of(Slides).Transition;

    /// <summary>The transition that brings a slide: its own, the one of its presentation, for a media card the one of the media item, or the usual one.</summary>
    public static Transition For(Slide? slide) => slide is { IsMedia: true, Media: { } m } ? For(slide, LayerCue.From(m).Cue) : slide?.Transition ?? slide?.Item?.Transition ?? Usual(slide);
    /// <summary>The transition of media that a slide of the service brings. The slide and its media change as one, so it is the one of the slide.</summary>
    public static Transition For(Slide slide, LayerCue cue) => slide.Transition ?? slide.Item?.Transition ?? cue.Transition ?? Usual(slide);
    /// <summary>The transition of media that plays by itself, such as from the bin or from a macro.</summary>
    /// <param name="layer">The layer that it is on.</param>
    public static Transition For(LayerCue? cue, Layer? layer = null) => cue?.Transition ?? layer?.Transition ?? Of(Media).Transition;
}
