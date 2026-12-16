using System.Text;

using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Services.Output;

/// <summary>One kind of custom layer an operator can add (the Add layer dialog).</summary>
public sealed record LayerContentChoice(string Label, LayerContentKinds Accepts, LayerOccupancy Occupancy);

/// <summary>
/// One row of Settings > Screens > Layers: a layer and what the operator may do with it. Plain data; the view model
/// turns it into bindable items.
/// </summary>
public sealed record LayerRow(
    LayerDefinition Layer,
    bool CanDelete,
    bool CanRename,
    bool CanMoveUp,
    bool CanMoveDown,
    bool CanEditAppearance,
    bool ShowsMediaLink)
{
    /// <summary>Stable layer id.</summary>
    public LayerId Id => Layer.Id;

    /// <summary>Whether this row is the non-visual audio lane.</summary>
    public bool IsAudio => !Layer.IsVisual;
}

/// <summary>
/// One "Default layers" setting: the content kind, its label, every layer that accepts it (enabled or not, built-in layer first,
/// then top of the output first), and the layer that is the default now.
/// </summary>
public sealed record DefaultTargetRow(
    LayerContentKinds Kind,
    string Label,
    IReadOnlyList<LayerDefinition> Candidates,
    LayerId Selected);

/// <summary>
/// The edits and the row model of the Layers settings page, over <see cref="ILayerStackService"/>.
/// Requires: <paramref name="stack"/> is not null. This class has no UI types (I2), so tests run it over the real service.
/// Ensures (I152, I154): every edit goes through <see cref="ILayerStackService.ApplyEditAsync"/>. Each edit reads the
/// stack it receives from the service, never a copy held here, so the z-index, the generated id, and the unchanged
/// appearance values are never stale.
/// </summary>
public sealed class LayerStackEditor(ILayerStackService stack)
{
    // Longest text after "custom-" in a valid custom id (LayerId.IsValidCustom).
    private const int MaxIdTail = 40;
    private const string CustomPrefix = "custom-";

    private static readonly IReadOnlyDictionary<LayerStackErrorCode, string> Messages = new Dictionary<LayerStackErrorCode, string>
    {
        [LayerStackErrorCode.MissingBuiltIn] = "A built-in layer is missing from the stack.",
        [LayerStackErrorCode.DuplicateId] = "A layer with this id already exists. Try a different name.",
        [LayerStackErrorCode.InvalidCustomId] = "The layer id is not valid. Use a name with letters or numbers.",
        [LayerStackErrorCode.MaskNotTop] = "Mask always stays on top of the output.",
        [LayerStackErrorCode.AudioInVisualList] = "The audio lane cannot be a visual layer.",
        [LayerStackErrorCode.TooManyCustomLayers] = $"You can add up to {LayerStackDefinition.MaxCustomLayers} custom layers. Remove one first.",
        [LayerStackErrorCode.EmptyName] = "Enter a name for the layer.",
        [LayerStackErrorCode.NameTooLong] = "Use a layer name of 40 characters or fewer.",
        [LayerStackErrorCode.DuplicateName] = "Another layer has this name. Use a different name.",
        [LayerStackErrorCode.BuiltInChanged] = "A built-in layer cannot be removed, and the audio lane can only be turned on or off.",
        [LayerStackErrorCode.UnknownLayer] = "That layer no longer exists. The list now shows the current layers.",
        [LayerStackErrorCode.AcceptsNothing] = "A layer must accept at least one kind of content.",
        [LayerStackErrorCode.ReservedContentKind] = "Audio and Mask belong to the built-in layers.",
        [LayerStackErrorCode.OpacityOutOfRange] = "Opacity must be between 0 and 100 percent.",
        [LayerStackErrorCode.MultiNotAllowedForKind] = "Only props and messages can hold several items at once.",
        [LayerStackErrorCode.LinkOnNonSlideLayer] = "Only a layer that shows slides can send its background media to another layer.",
        [LayerStackErrorCode.InvalidSlideMediaLayer] = "Background media can only go to another layer that accepts media or images.",
        [LayerStackErrorCode.InvalidDefaultTargetKind] = "That kind of content has no default layer setting.",
        [LayerStackErrorCode.UnknownDefaultTarget] = "That layer no longer exists. The list now shows the current layers.",
        [LayerStackErrorCode.DefaultTargetNotAccepted] = "That layer does not accept this kind of content.",
        [LayerStackErrorCode.ZIndexOutOfRange] = "The layer cannot move any further.",
        [LayerStackErrorCode.InvalidDocument] = "The saved layer settings are not valid.",
        [LayerStackErrorCode.IoFailed] = "The change could not be saved. Check that the Configurations folder can be written to.",
    };

    /// <summary>The kinds of custom layer the Add layer dialog offers.</summary>
    public static IReadOnlyList<LayerContentChoice> ContentChoices { get; } =
    [
        new("Slides", LayerContentKinds.Slide, LayerOccupancy.Single),
        new("Media and images", LayerContentKinds.Media | LayerContentKinds.Image, LayerOccupancy.Single),
        new("Live video", LayerContentKinds.LiveVideo, LayerOccupancy.Single),
        new("Props", LayerContentKinds.Prop, LayerOccupancy.Multi),
        new("Messages", LayerContentKinds.Message, LayerOccupancy.Multi),
    ];

    private readonly ILayerStackService _stack = stack ?? throw new ArgumentNullException(nameof(stack));

    /// <summary>The service the editor edits. The page listens to its <c>Changed</c> event.</summary>
    public ILayerStackService Service => _stack;

    /// <summary>
    /// Plain-language text for an error.
    /// Ensures: the text names what the operator can do; an unknown code gives the error's own message.
    /// </summary>
    public static string Describe(LayerStackError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Messages.TryGetValue(error.Code, out string? text) ? text : error.Message;
    }

    /// <summary>
    /// The rows of the current stack, top of the output first, then the audio lane last.
    /// Ensures: Mask has no move; the audio lane has only the enable toggle; only a custom layer can be deleted; a layer
    /// that accepts Slide shows the media link.
    /// </summary>
    public IReadOnlyList<LayerRow> Rows()
    {
        LayerStackDefinition current = _stack.Current;
        int top = current.VisualBottomToTop.Count - 1;
        List<LayerRow> rows = [];
        for (int z = top; z >= 0; z--)
            rows.Add(VisualRow(current.VisualBottomToTop[z], z, top));

        rows.Add(new LayerRow(current.Audio, false, false, false, false, false, false));
        return rows;
    }

    private static LayerRow VisualRow(LayerDefinition layer, int z, int top)
    {
        bool isMask = layer.Id.Value == BuiltInLayerIds.Mask;
        return new LayerRow(
            layer,
            CanDelete: !layer.IsBuiltIn,
            CanRename: true,
            // The layer just below Mask cannot pass it.
            CanMoveUp: !isMask && z < top - 1,
            CanMoveDown: !isMask && z > 0,
            CanEditAppearance: true,
            ShowsMediaLink: (layer.Accepts & LayerContentKinds.Slide) != 0);
    }

    /// <summary>
    /// The "Default layers" settings: one row for each kind of content that has more than one layer able to receive it.
    /// Ensures: kinds in <see cref="LayerStackDefinition.DefaultTargetKinds"/> order; a disabled layer is a candidate (the setting
    /// stays when a layer is turned off); Selected is <see cref="LayerTargetResolver.DefaultFor(LayerStackDefinition, LayerContentKinds)"/>.
    /// </summary>
    public IReadOnlyList<DefaultTargetRow> DefaultTargetRows()
    {
        LayerStackDefinition current = _stack.Current;
        List<DefaultTargetRow> rows = [];
        foreach (LayerContentKinds kind in LayerStackDefinition.DefaultTargetKinds)
        {
            LayerId builtIn = LayerTargetResolver.DefaultFor(kind);
            LayerContentKinds required = LayerTargetResolver.RequiredAccepts(kind);
            List<LayerDefinition> candidates = current.VisualBottomToTop
                .Where(layer => (layer.Accepts & required) == required)
                .Reverse()
                .OrderBy(layer => layer.Id == builtIn ? 0 : 1)
                .ToList();
            if (candidates.Count > 1)
                rows.Add(new DefaultTargetRow(kind, DefaultTargetLabel(kind), candidates, LayerTargetResolver.DefaultFor(current, kind)));
        }

        return rows;
    }

    /// <summary>Plain-language name of a default-layer kind.</summary>
    public static string DefaultTargetLabel(LayerContentKinds kind) => kind switch
    {
        LayerContentKinds.Slide => "Slides",
        LayerContentKinds.Media => "Media and images",
        LayerContentKinds.LiveVideo => "Live video",
        LayerContentKinds.Prop => "Props",
        LayerContentKinds.Message => "Messages",
        _ => kind.ToString(),
    };

    /// <summary>
    /// Plain-language text for a service diagnostic (the Layers page InfoBar).
    /// Ensures: says what happened and what the operator can do; an InvalidDocument text ends with the technical reason.
    /// </summary>
    public static string Describe(LayerStackDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return diagnostic.Code == LayerStackErrorCode.IoFailed
            ? "The last change was not saved, so the layers are unchanged. Check that the Configurations folder can be written to, then try again."
            : "The saved layer settings are not valid. The standard layers are in use and changes are turned off until you fix the file or reset to the defaults. Reason: " + diagnostic.Message;
    }

    /// <summary>
    /// The layers that can receive the background media of <paramref name="slideLayer"/>: every other visual layer that
    /// accepts Media or Image, a disabled one too (I152).
    /// </summary>
    public IReadOnlyList<LayerDefinition> MediaTargets(LayerId slideLayer) =>
        _stack.Current.VisualBottomToTop
            .Where(layer => layer.Id != slideLayer && (layer.Accepts & (LayerContentKinds.Media | LayerContentKinds.Image)) != 0)
            .Reverse()
            .ToList();

    // ── Edits ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Adds a custom layer directly below Mask with a generated id <c>custom-{slug}-{n}</c>.
    /// Ensures: the id is unique in the stack the service holds when the edit runs. A name with no letters or digits uses
    /// the slug "layer". Errors come back as the result; nothing throws for an invalid name.
    /// </summary>
    public Task<LayerStackResult> AddAsync(string name, LayerContentChoice content, bool visibleInNewLooks)
    {
        ArgumentNullException.ThrowIfNull(content);
        string text = name ?? string.Empty;
        return _stack.ApplyEditAsync(current => LayerStackEdits.AddCustom(
            current,
            NewId(current, text),
            text,
            content.Accepts,
            content.Occupancy,
            current.VisualBottomToTop.Count,
            visibleInNewLooks));
    }

    /// <summary>Removes a custom layer. A built-in layer gives BuiltInChanged.</summary>
    public Task<LayerStackResult> RemoveAsync(LayerId id) =>
        _stack.ApplyEditAsync(current => LayerStackEdits.Remove(current, id));

    /// <summary>Renames a layer. A blank name gives EmptyName.</summary>
    public Task<LayerStackResult> RenameAsync(LayerId id, string name) =>
        _stack.ApplyEditAsync(current => LayerStackEdits.Rename(current, id, name));

    /// <summary>Turns a layer on or off. The audio lane may be turned off, never removed.</summary>
    public Task<LayerStackResult> SetEnabledAsync(LayerId id, bool enabled) =>
        _stack.ApplyEditAsync(current => LayerStackEdits.SetEnabled(current, id, enabled));

    /// <summary>
    /// Moves a layer toward the top of the output (<paramref name="towardTop"/> true) or the bottom by one place.
    /// Ensures: a layer cannot pass Mask; a move past either end gives ZIndexOutOfRange or MaskNotTop.
    /// </summary>
    public Task<LayerStackResult> MoveAsync(LayerId id, bool towardTop) =>
        _stack.ApplyEditAsync(current =>
            LayerStackEdits.Move(current, id, current.ZIndexOf(id) + (towardTop ? 1 : -1)));

    /// <summary>Sets opacity from 0.0 to 1.0. The blend mode and the default transition stay as they are.</summary>
    public Task<LayerStackResult> SetOpacityAsync(LayerId id, double opacity) =>
        EditAppearanceAsync(id, layer => layer with { Opacity = opacity });

    /// <summary>Sets the blend mode. The opacity and the default transition stay as they are.</summary>
    public Task<LayerStackResult> SetBlendModeAsync(LayerId id, LayerBlendMode blend) =>
        EditAppearanceAsync(id, layer => layer with { BlendMode = blend });

    /// <summary>
    /// Sets the default transition (a <c>TransitionCatalog</c> key), or null for the global fallback.
    /// The opacity and the blend mode stay as they are.
    /// </summary>
    public Task<LayerStackResult> SetDefaultTransitionAsync(LayerId id, string? transitionId) =>
        EditAppearanceAsync(id, layer => layer with { DefaultTransitionId = string.IsNullOrWhiteSpace(transitionId) ? null : transitionId });

    /// <summary>Sets the layer that receives the slide's background media, or null to draw it on the slide layer.</summary>
    public Task<LayerStackResult> SetSlideMediaLayerAsync(LayerId id, LayerId? mediaLayer) =>
        _stack.ApplyEditAsync(current => LayerStackEdits.SetSlideMediaLayer(current, id, mediaLayer));

    /// <summary>
    /// Sets the default layer of a content kind, or null to use the built-in layer again.
    /// Ensures: a layer that is missing or does not accept the kind gives an error; a disabled layer is accepted (C741).
    /// </summary>
    public Task<LayerStackResult> SetDefaultTargetAsync(LayerContentKinds kind, LayerId? layer) =>
        _stack.ApplyEditAsync(current => LayerStackEdits.SetDefaultTarget(current, kind, layer));

    /// <summary>Replaces the stack with the standard layers. See <see cref="ILayerStackService.ResetToDefaultAsync"/>.</summary>
    public Task<LayerStackResult> ResetToDefaultAsync() => _stack.ResetToDefaultAsync();

    private Task<LayerStackResult> EditAppearanceAsync(LayerId id, Func<LayerDefinition, LayerDefinition> change) =>
        _stack.ApplyEditAsync(current =>
        {
            LayerDefinition? layer = current.Find(id);
            LayerDefinition changed = layer is null ? new LayerDefinition() : change(layer);
            return LayerStackEdits.SetAppearance(current, id, changed.Opacity, changed.BlendMode, changed.DefaultTransitionId);
        });

    // ── Ids ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// Builds <c>custom-{slug}-{n}</c> with the smallest n that is not used in <paramref name="current"/>.
    /// Ensures: the result matches <see cref="LayerId.IsValidCustom"/> for any name, including an empty one.
    /// </summary>
    internal static LayerId NewId(LayerStackDefinition current, string name)
    {
        string slug = Slug(name);
        for (int n = 1; ; n++)
        {
            string suffix = "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string head = slug.Length > MaxIdTail - suffix.Length ? slug[..(MaxIdTail - suffix.Length)].TrimEnd('-') : slug;
            var id = new LayerId(CustomPrefix + head + suffix);
            if (current.Find(id) is null)
                return id;
        }
    }

    private static string Slug(string name)
    {
        var builder = new StringBuilder();
        foreach (char c in name.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
                builder.Append(c);
            else if (builder.Length > 0 && builder[^1] != '-')
                builder.Append('-');
        }

        string slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "layer" : slug;
    }
}
