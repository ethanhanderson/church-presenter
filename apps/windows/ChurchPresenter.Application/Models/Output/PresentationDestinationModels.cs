using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Models.Output;

/// <summary>What a stored presentation destination means for a take.</summary>
public enum SlideDestinationKind
{
    /// <summary>The take goes to <see cref="SlideDestination.Layer"/>.</summary>
    Layer,

    /// <summary>Stage providers only; audience layer payloads stay frozen (I17).</summary>
    StageOnly,

    /// <summary>The stored id cannot receive a slide. The take is rejected and <see cref="SlideDestination.Reason"/> says why (I153).</summary>
    Rejected,
}

/// <summary>
/// Result of resolving a stored presentation destination against the layer stack.
/// <see cref="IsExplicit"/> is false when nothing was stored and <see cref="Layer"/> is the default slide layer.
/// </summary>
public sealed record SlideDestination(SlideDestinationKind Kind, LayerId? Layer, bool IsExplicit, string? Reason);

/// <summary>
/// What the Show deck header destination chip shows. <see cref="Label"/> is empty when no chip shows.
/// <see cref="IsWarning"/> is true when the stored destination cannot receive a slide (deleted, off, or wrong kind).
/// </summary>
public sealed record DestinationChipInfo(string Label, bool IsWarning, string? Reason)
{
    /// <summary>No chip.</summary>
    public static DestinationChipInfo None { get; } = new(string.Empty, false, null);
}

/// <summary>One entry of a destination menu. <see cref="Id"/> is a layer id, or <see cref="PresentationDestinationResolver.StageOnlyLayerId"/>.</summary>
public sealed record LayerDestinationChoice(string Id, string Label, bool IsChecked);

/// <summary>
/// Resolves the presentation destination stored on playlist and library references (<c>destinationLayerId</c>) against the
/// layer stack, and builds the destination menus. Pure functions of the stack (I153, I155).
/// </summary>
public static class PresentationDestinationResolver
{
    /// <summary>Portable destination id stored on playlist/presentation references for stage-only takes.</summary>
    public const string StageOnlyLayerId = "stage-only";

    /// <summary>Label of the stage-only menu entry.</summary>
    public const string StageOnlyLabel = "Stage only";

    /// <summary>Returns whether the portable id refers to a stage-only destination.</summary>
    public static bool IsStageOnlyLayerId(string? destinationLayerId) =>
        string.Equals(destinationLayerId, StageOnlyLayerId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(destinationLayerId, OutputFeedIds.Stage, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves a stored destination id.
    /// Requires: <paramref name="stack"/> is not null.
    /// Ensures (I153): null or white space gives the default slide layer (not explicit). A stage-only id gives StageOnly.
    /// A stored id gives its layer when <see cref="LayerTargetResolver"/> accepts it for Slide content. An id that is not a layer id,
    /// is unknown, is disabled, or does not accept Slide gives Rejected with a reason. The result never names another layer.
    /// </summary>
    public static SlideDestination Resolve(string? destinationLayerId, LayerStackDefinition stack)
    {
        ArgumentNullException.ThrowIfNull(stack);

        if (string.IsNullOrWhiteSpace(destinationLayerId))
            return ForTarget(stack, null, isExplicit: false);

        if (IsStageOnlyLayerId(destinationLayerId))
            return new SlideDestination(SlideDestinationKind.StageOnly, null, true, null);

        if (!LayerId.TryNormalize(destinationLayerId, out LayerId layer))
            return Rejected(true, $"The destination '{destinationLayerId.Trim()}' is not a layer id.");

        return ForTarget(stack, layer, isExplicit: true);
    }

    /// <summary>Gets the role that prepares the slide payload: Announcements for the built-in announcements layer, else Slide.</summary>
    public static OutputLayerKind PayloadRole(SlideDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return destination.Layer?.Value == BuiltInLayerIds.Announcements ? OutputLayerKind.Announcements : OutputLayerKind.Slide;
    }

    /// <summary>
    /// Gets the destination menu of a presentation: every enabled layer that accepts Slide (the built-in Slide layer first), then Stage only.
    /// Ensures: at most one entry is checked, the one that <see cref="Resolve"/> gives for <paramref name="currentDestinationLayerId"/>.
    /// </summary>
    public static IReadOnlyList<LayerDestinationChoice> SlideChoices(LayerStackDefinition stack, string? currentDestinationLayerId)
    {
        ArgumentNullException.ThrowIfNull(stack);

        SlideDestination current = Resolve(currentDestinationLayerId, stack);
        List<LayerDestinationChoice> choices = EnabledAccepting(stack, LayerContentKinds.Slide)
            .Select(layer => new LayerDestinationChoice(layer.Id.Value, layer.Name, current.Kind == SlideDestinationKind.Layer && current.Layer == layer.Id))
            .ToList();
        choices.Add(new LayerDestinationChoice(StageOnlyLayerId, StageOnlyLabel, current.Kind == SlideDestinationKind.StageOnly));
        return choices;
    }

    /// <summary>
    /// Gets the "Play on layer" menu of a media item: every enabled layer that accepts the content kind (Image for a still, else Media).
    /// Ensures: the built-in Media layer comes first. No entry is checked, because the choice applies to one take.
    /// </summary>
    public static IReadOnlyList<LayerDestinationChoice> MediaChoices(LayerStackDefinition stack, bool isImage)
    {
        ArgumentNullException.ThrowIfNull(stack);

        LayerContentKinds content = isImage ? LayerContentKinds.Image : LayerContentKinds.Media;
        return EnabledAccepting(stack, content)
            .Select(layer => new LayerDestinationChoice(layer.Id.Value, layer.Name, false))
            .ToList();
    }

    /// <summary>Gets the display name of the destination layer when it is not the default slide layer of the stack (C741), else null.</summary>
    public static string? NonDefaultLabel(string? destinationLayerId, LayerStackDefinition stack)
    {
        DestinationChipInfo chip = Chip(destinationLayerId, stack);
        return chip.Label.Length == 0 ? null : chip.Label;
    }

    /// <summary>
    /// Gets the deck header chip for a stored destination.
    /// Ensures: no chip (empty label) for the default slide layer of the stack. Stage only gives a plain chip. A destination that
    /// <see cref="Resolve"/> rejects (a deleted, disabled, or non-Slide layer, or a disabled default) gives the label "Unavailable layer",
    /// IsWarning true, and the reason text, so the chip can show a warning state (C743).
    /// </summary>
    public static DestinationChipInfo Chip(string? destinationLayerId, LayerStackDefinition stack)
    {
        ArgumentNullException.ThrowIfNull(stack);

        SlideDestination destination = Resolve(destinationLayerId, stack);
        return destination.Kind switch
        {
            SlideDestinationKind.StageOnly => new DestinationChipInfo(StageOnlyLabel, false, null),
            SlideDestinationKind.Rejected => new DestinationChipInfo("Unavailable layer", true, destination.Reason),
            _ when destination.Layer is { } layer && layer != LayerTargetResolver.DefaultFor(stack, LayerContentKinds.Slide) =>
                new DestinationChipInfo(stack.Find(layer)?.Name ?? layer.Value, false, null),
            _ => DestinationChipInfo.None,
        };
    }

    // The built-in layer of the content kind comes first, then the others bottom to top.
    private static IEnumerable<LayerDefinition> EnabledAccepting(LayerStackDefinition stack, LayerContentKinds content)
    {
        LayerId first = LayerTargetResolver.DefaultFor(stack, content);
        return stack.EnabledVisualBottomToTop
            .Where(layer => layer.Accepts.HasFlag(content))
            .OrderBy(layer => layer.Id == first ? 0 : 1);
    }

    private static SlideDestination ForTarget(LayerStackDefinition stack, LayerId? requested, bool isExplicit)
    {
        LayerTargetResult result = LayerTargetResolver.Resolve(stack, LayerContentKinds.Slide, requested);
        if (result.Layer is { } layer)
            return new SlideDestination(SlideDestinationKind.Layer, layer, isExplicit, null);

        LayerId id = requested ?? LayerTargetResolver.DefaultFor(stack, LayerContentKinds.Slide);
        string name = stack.Find(id)?.Name ?? id.Value;
        string reason = result.Error switch
        {
            LayerTargetErrorCode.UnknownLayer => "Its layer was deleted. Choose another destination.",
            LayerTargetErrorCode.LayerDisabled => $"The layer '{name}' is turned off.",
            _ => $"The layer '{name}' does not accept slides.",
        };
        return Rejected(isExplicit, reason);
    }

    private static SlideDestination Rejected(bool isExplicit, string reason) =>
        new(SlideDestinationKind.Rejected, null, isExplicit, reason);
}
