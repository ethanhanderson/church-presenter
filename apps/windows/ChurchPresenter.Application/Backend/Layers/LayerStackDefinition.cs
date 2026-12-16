using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Layers;

/// <summary>Failure codes for building or editing a layer stack.</summary>
public enum LayerStackErrorCode
{
    /// <summary>A built-in layer is missing.</summary>
    MissingBuiltIn,

    /// <summary>Two layers share an id.</summary>
    DuplicateId,

    /// <summary>A custom id does not match the custom id pattern.</summary>
    InvalidCustomId,

    /// <summary>Mask is not the top visual layer.</summary>
    MaskNotTop,

    /// <summary>The Audio lane appears in the visual list.</summary>
    AudioInVisualList,

    /// <summary>More than <see cref="LayerStackDefinition.MaxCustomLayers"/> custom layers.</summary>
    TooManyCustomLayers,

    /// <summary>A layer name is empty.</summary>
    EmptyName,

    /// <summary>An added or renamed layer has a name longer than <see cref="LayerStackEdits.MaxNameLength"/> characters.</summary>
    NameTooLong,

    /// <summary>An added or renamed layer has the name of another layer (case is ignored).</summary>
    DuplicateName,

    /// <summary>The edit would change or delete a built-in layer in a way that is not allowed.</summary>
    BuiltInChanged,

    /// <summary>The layer id is not in the stack.</summary>
    UnknownLayer,

    /// <summary>A layer accepts no content kind.</summary>
    AcceptsNothing,

    /// <summary>A custom layer accepts Audio or Mask. Those kinds have one built-in layer each.</summary>
    ReservedContentKind,

    /// <summary>Opacity is outside 0 to 1.</summary>
    OpacityOutOfRange,

    /// <summary>Multi occupancy is not allowed for the accepted content kinds.</summary>
    MultiNotAllowedForKind,

    /// <summary>SlideMediaLayerId is set on a layer that does not accept Slide.</summary>
    LinkOnNonSlideLayer,

    /// <summary>SlideMediaLayerId names a layer that is missing, is the layer itself, or does not accept Media or Image.</summary>
    InvalidSlideMediaLayer,

    /// <summary>A default target is set for a content kind that has no default setting (only Slide, Media, LiveVideo, Prop, and Message have one).</summary>
    InvalidDefaultTargetKind,

    /// <summary>A default target names a layer that is not in the stack.</summary>
    UnknownDefaultTarget,

    /// <summary>A default target names a layer that does not accept that content kind.</summary>
    DefaultTargetNotAccepted,

    /// <summary>An edit index is outside the allowed range.</summary>
    ZIndexOutOfRange,

    /// <summary>A persisted document is not valid (unknown enum text, missing built-in kind, or a stack that fails validation).</summary>
    InvalidDocument,

    /// <summary>Writing Output.json failed.</summary>
    IoFailed,
}

/// <summary>One stack validation or edit error.</summary>
public sealed record LayerStackError(LayerStackErrorCode Code, LayerId? Layer, string Message);

/// <summary>Result of building or editing a layer stack. Exactly one of Stack and Error is set.</summary>
public sealed record LayerStackResult
{
    /// <summary>The new stack on success.</summary>
    public LayerStackDefinition? Stack { get; init; }

    /// <summary>The error on failure.</summary>
    public LayerStackError? Error { get; init; }

    /// <summary>Whether the operation succeeded.</summary>
    public bool IsSuccess => Stack is not null && Error is null;

    internal static LayerStackResult Ok(LayerStackDefinition stack) => new() { Stack = stack };

    internal static LayerStackResult Fail(LayerStackErrorCode code, LayerId? layer, string message) =>
        new() { Error = new LayerStackError(code, layer, message) };

    internal static LayerStackResult Fail(LayerStackError error) => new() { Error = error };
}

/// <summary>
/// Immutable, validated output layer stack. Only <see cref="TryCreate"/> makes an instance.
/// Replaces the fixed order in <c>OutputLayerStack</c> once the renderer adopts it (not in this step).
/// </summary>
public sealed class LayerStackDefinition
{
    /// <summary>
    /// Most custom layers a stack may hold.
    /// Bounds GPU surfaces per screen (each visual layer can hold front and back surfaces). Measure under C738 before raising.
    /// </summary>
    public const int MaxCustomLayers = 16;

    /// <summary>
    /// The content kinds that have a default target setting, in the order the Layers page shows them.
    /// Media also stands for Image: the Media default receives images too.
    /// </summary>
    public static IReadOnlyList<LayerContentKinds> DefaultTargetKinds { get; } =
    [
        LayerContentKinds.Slide,
        LayerContentKinds.Media,
        LayerContentKinds.LiveVideo,
        LayerContentKinds.Prop,
        LayerContentKinds.Message,
    ];

    private LayerStackDefinition(
        int version,
        IReadOnlyList<LayerDefinition> visual,
        LayerDefinition audio,
        IReadOnlyDictionary<LayerContentKinds, LayerId> defaultTargets)
    {
        Version = version;
        VisualBottomToTop = visual;
        Audio = audio;
        DefaultTargets = defaultTargets;
    }

    /// <summary>Edit counter. Each successful edit adds 1.</summary>
    public int Version { get; }

    /// <summary>Visual layers from bottom (drawn first) to top. Mask is always last.</summary>
    public IReadOnlyList<LayerDefinition> VisualBottomToTop { get; }

    /// <summary>The non-visual audio lane. It is never in Looks (I101).</summary>
    public LayerDefinition Audio { get; }

    /// <summary>
    /// The layer each content kind goes to when a take names no layer. A kind without an entry uses the built-in layer
    /// (see <see cref="LayerTargetResolver"/>). Keys come from <see cref="DefaultTargetKinds"/>.
    /// </summary>
    public IReadOnlyDictionary<LayerContentKinds, LayerId> DefaultTargets { get; }

    /// <summary>Enabled visual layers from bottom to top.</summary>
    public IEnumerable<LayerDefinition> EnabledVisualBottomToTop =>
        VisualBottomToTop.Where(static layer => layer.IsEnabled);

    /// <summary>Finds a layer, including the Audio lane. Returns null when absent.</summary>
    public LayerDefinition? Find(LayerId id)
    {
        if (id == Audio.Id)
            return Audio;

        foreach (LayerDefinition layer in VisualBottomToTop)
        {
            if (layer.Id == id)
                return layer;
        }

        return null;
    }

    /// <summary>Gets the visual z-index (0 = bottom). Returns -1 when absent or for Audio.</summary>
    public int ZIndexOf(LayerId id)
    {
        for (int index = 0; index < VisualBottomToTop.Count; index++)
        {
            if (VisualBottomToTop[index].Id == id)
                return index;
        }

        return -1;
    }

    /// <summary>
    /// Validates and builds a stack.
    /// Requires: <paramref name="visualBottomToTop"/> and <paramref name="audio"/> are not null, and no element of the
    /// visual list is null (ArgumentException).
    /// Ensures (I152): a stack only when every rule holds. Otherwise an error and no stack. When several rules fail,
    /// the first failing rule in the order of <see cref="LayerStackErrorCode"/> wins. The rules are:
    /// every built-in layer appears once; ids are unique; custom ids are valid; a built-in id carries the matching
    /// BuiltInKind and a custom id has none; the audio lane has id <c>audio</c> and BuiltInKind Audio; at most
    /// <see cref="MaxCustomLayers"/> custom layers exist; Mask is the last visual layer; Audio is not in the visual
    /// list; names are not empty; every layer accepts something; a custom layer does not accept Audio or Mask; each
    /// built-in layer's Accepts and Occupancy equal the <see cref="LayerStackDefaults"/> values; opacity is 0 to 1;
    /// Multi is allowed only when Accepts is a non-empty subset of {Prop, Message}; a layer with
    /// <see cref="LayerDefinition.SlideMediaLayerId"/> accepts Slide (else LinkOnNonSlideLayer); and
    /// SlideMediaLayerId names another layer in the stack that accepts Media or Image (else InvalidSlideMediaLayer).
    /// Codes: an id and kind mismatch, a wrong audio lane, and a built-in Accepts or Occupancy mismatch give
    /// BuiltInChanged; a layer that accepts nothing gives AcceptsNothing; a custom layer that accepts Audio or
    /// Mask gives ReservedContentKind; a Multi layer with other content gives MultiNotAllowedForKind.
    /// A link to a disabled layer is valid.
    /// Default targets (C741): <paramref name="defaultTargets"/> null means none. Each key must be in
    /// <see cref="DefaultTargetKinds"/> (else InvalidDefaultTargetKind); its layer must be in the stack (else
    /// UnknownDefaultTarget) and accept the key (Media needs Media and Image; else DefaultTargetNotAccepted). A disabled
    /// default target is valid (the take then fails with LayerDisabled, I153). These rules run after the layer rules.
    /// </summary>
    public static LayerStackResult TryCreate(
        int version,
        IReadOnlyList<LayerDefinition> visualBottomToTop,
        LayerDefinition audio,
        IReadOnlyDictionary<LayerContentKinds, LayerId>? defaultTargets = null)
    {
        ArgumentNullException.ThrowIfNull(visualBottomToTop);
        ArgumentNullException.ThrowIfNull(audio);

        if (visualBottomToTop.Any(static layer => layer is null))
            throw new ArgumentException("The visual layer list holds a null element.", nameof(visualBottomToTop));

        IReadOnlyDictionary<LayerContentKinds, LayerId> targets = defaultTargets is null
            ? new Dictionary<LayerContentKinds, LayerId>()
            : new Dictionary<LayerContentKinds, LayerId>(defaultTargets);
        LayerStackError? error = LayerStackRules.FirstError(visualBottomToTop, audio, targets);
        return error is null
            ? LayerStackResult.Ok(new LayerStackDefinition(version, visualBottomToTop.ToArray(), audio, targets))
            : LayerStackResult.Fail(error);
    }
}

/// <summary>The validity rules of I152, one method per <see cref="LayerStackErrorCode"/>, run in enum order.</summary>
internal static class LayerStackRules
{
    private delegate LayerStackError? Rule(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio);

    private static readonly Rule[] Ordered =
    [
        MissingBuiltIn,
        DuplicateId,
        InvalidCustomId,
        MaskNotTop,
        AudioInVisualList,
        TooManyCustomLayers,
        EmptyName,
        BuiltInChanged,
        AcceptsNothing,
        ReservedContentKind,
        OpacityOutOfRange,
        MultiNotAllowed,
        LinkOnNonSlide,
        InvalidSlideMediaLayer,
    ];

    internal static LayerStackError? FirstError(
        IReadOnlyList<LayerDefinition> visual,
        LayerDefinition audio,
        IReadOnlyDictionary<LayerContentKinds, LayerId> defaultTargets)
    {
        foreach (Rule rule in Ordered)
        {
            LayerStackError? error = rule(visual, audio);
            if (error is not null)
                return error;
        }

        return DefaultTargetError(visual, audio, defaultTargets);
    }

    // Checks the keys in enum order, so the first failing key is the same on every run.
    private static LayerStackError? DefaultTargetError(
        IReadOnlyList<LayerDefinition> visual,
        LayerDefinition audio,
        IReadOnlyDictionary<LayerContentKinds, LayerId> defaultTargets)
    {
        foreach (KeyValuePair<LayerContentKinds, LayerId> entry in defaultTargets.OrderBy(static pair => (int)pair.Key))
        {
            LayerStackError? error = DefaultTargetEntryError(visual, audio, entry.Key, entry.Value);
            if (error is not null)
                return error;
        }

        return null;
    }

    private static LayerStackError? DefaultTargetEntryError(
        IReadOnlyList<LayerDefinition> visual,
        LayerDefinition audio,
        LayerContentKinds kind,
        LayerId target)
    {
        if (!LayerStackDefinition.DefaultTargetKinds.Contains(kind))
            return new LayerStackError(LayerStackErrorCode.InvalidDefaultTargetKind, target, $"'{kind}' has no default layer setting.");

        LayerDefinition? layer = All(visual, audio).FirstOrDefault(candidate => candidate.Id == target);
        if (layer is null)
            return new LayerStackError(LayerStackErrorCode.UnknownDefaultTarget, target, $"The default layer '{target}' for {kind} is not in the stack.");

        LayerContentKinds required = LayerTargetResolver.RequiredAccepts(kind);
        return (layer.Accepts & required) == required
            ? null
            : Error(LayerStackErrorCode.DefaultTargetNotAccepted, layer, $"The layer '{layer.Name}' does not accept {kind}.");
    }

    private static LayerStackError Error(LayerStackErrorCode code, LayerDefinition layer, string message) =>
        new(code, layer.Id, message);

    private static IEnumerable<LayerDefinition> All(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        visual.Append(audio);

    private static bool IsBuiltInSlug(LayerId id) => BuiltInLayerIds.TryGetKind(id, out _);

    private static bool IsCustom(LayerDefinition layer) => !IsBuiltInSlug(layer.Id);

    private static LayerStackError? Check(
        IEnumerable<LayerDefinition> layers,
        Func<LayerDefinition, bool> isBad,
        LayerStackErrorCode code,
        string message)
    {
        LayerDefinition? bad = layers.FirstOrDefault(isBad);
        return bad is null ? null : Error(code, bad, message);
    }

    private static LayerStackError? MissingBuiltIn(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio)
    {
        foreach (OutputLayerKind kind in Enum.GetValues<OutputLayerKind>())
        {
            LayerId id = BuiltInLayerIds.For(kind);
            if (kind != OutputLayerKind.Audio && !visual.Any(layer => layer.Id == id))
                return new LayerStackError(LayerStackErrorCode.MissingBuiltIn, id, $"Built-in layer '{id}' is missing.");
        }

        return null;
    }

    private static LayerStackError? DuplicateId(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio)
    {
        HashSet<string?> seen = [];
        LayerDefinition? duplicate = All(visual, audio).FirstOrDefault(layer => !seen.Add(layer.Id.Value));
        return duplicate is null ? null : Error(LayerStackErrorCode.DuplicateId, duplicate, "Two layers share an id.");
    }

    private static LayerStackError? InvalidCustomId(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(visual, layer => IsCustom(layer) && !LayerId.IsValidCustom(layer.Id.Value), LayerStackErrorCode.InvalidCustomId, "Custom layer id is not valid.");

    private static LayerStackError? MaskNotTop(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        visual.Count > 0 && visual[^1].Id.Value == BuiltInLayerIds.Mask
            ? null
            : new LayerStackError(LayerStackErrorCode.MaskNotTop, new LayerId(BuiltInLayerIds.Mask), "Mask must be the last visual layer.");

    private static LayerStackError? AudioInVisualList(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(visual, static layer => layer.Id.Value == BuiltInLayerIds.Audio || layer.BuiltInKind == OutputLayerKind.Audio, LayerStackErrorCode.AudioInVisualList, "The audio lane is not a visual layer.");

    private static LayerStackError? TooManyCustomLayers(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        visual.Count(IsCustom) > LayerStackDefinition.MaxCustomLayers
            ? new LayerStackError(LayerStackErrorCode.TooManyCustomLayers, null, $"At most {LayerStackDefinition.MaxCustomLayers} custom layers are allowed.")
            : null;

    private static LayerStackError? EmptyName(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(All(visual, audio), static layer => string.IsNullOrWhiteSpace(layer.Name), LayerStackErrorCode.EmptyName, "Layer name is empty.");

    private static LayerStackError? BuiltInChanged(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio)
    {
        if (audio.Id.Value != BuiltInLayerIds.Audio || audio.BuiltInKind != OutputLayerKind.Audio)
            return Error(LayerStackErrorCode.BuiltInChanged, audio, "The audio lane must have id 'audio' and kind Audio.");

        return Check(All(visual, audio), BuiltInShapeIsWrong, LayerStackErrorCode.BuiltInChanged, "A built-in layer does not match its fixed role, accepts, or occupancy.");
    }

    private static bool BuiltInShapeIsWrong(LayerDefinition layer)
    {
        if (!BuiltInLayerIds.TryGetKind(layer.Id, out OutputLayerKind kind))
            return layer.BuiltInKind is not null;

        (LayerContentKinds accepts, LayerOccupancy occupancy) = LayerStackDefaults.ShapeOf(kind);
        return layer.BuiltInKind != kind || layer.Accepts != accepts || layer.Occupancy != occupancy;
    }

    private static LayerStackError? AcceptsNothing(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(All(visual, audio), static layer => layer.Accepts == LayerContentKinds.None, LayerStackErrorCode.AcceptsNothing, "Layer accepts no content kind.");

    private static LayerStackError? ReservedContentKind(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(
            visual,
            static layer => !IsBuiltInSlug(layer.Id) && (layer.Accepts & (LayerContentKinds.Audio | LayerContentKinds.Mask)) != 0,
            LayerStackErrorCode.ReservedContentKind,
            "A custom layer cannot accept Audio or Mask.");

    private static LayerStackError? OpacityOutOfRange(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(All(visual, audio), static layer => !(layer.Opacity >= 0.0 && layer.Opacity <= 1.0), LayerStackErrorCode.OpacityOutOfRange, "Opacity must be from 0 to 1.");

    private static LayerStackError? MultiNotAllowed(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(
            All(visual, audio),
            static layer => layer.Occupancy == LayerOccupancy.Multi && (layer.Accepts & ~(LayerContentKinds.Prop | LayerContentKinds.Message)) != 0,
            LayerStackErrorCode.MultiNotAllowedForKind,
            "Multi occupancy is only for Prop and Message content.");

    private static LayerStackError? LinkOnNonSlide(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio) =>
        Check(
            All(visual, audio),
            static layer => layer.SlideMediaLayerId is not null && !layer.Accepts.HasFlag(LayerContentKinds.Slide),
            LayerStackErrorCode.LinkOnNonSlideLayer,
            "Only a layer that accepts Slide can link a slide media layer.");

    private static LayerStackError? InvalidSlideMediaLayer(IReadOnlyList<LayerDefinition> visual, LayerDefinition audio)
    {
        LayerDefinition[] all = All(visual, audio).ToArray();
        return Check(
            all,
            layer => layer.SlideMediaLayerId is { } target && !AcceptsMediaOrImage(all, layer, target),
            LayerStackErrorCode.InvalidSlideMediaLayer,
            "The slide media layer must be another layer that accepts Media or Image.");
    }

    private static bool AcceptsMediaOrImage(LayerDefinition[] all, LayerDefinition source, LayerId target)
    {
        LayerDefinition? found = target == source.Id ? null : all.FirstOrDefault(layer => layer.Id == target);
        return found is not null && (found.Accepts & (LayerContentKinds.Media | LayerContentKinds.Image)) != 0;
    }
}
