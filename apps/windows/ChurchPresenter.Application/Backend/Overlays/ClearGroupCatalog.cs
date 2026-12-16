using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Overlays;

/// <summary>
/// Clear group members (spec member table). Each member clears one target, never a navigation state.
/// </summary>
public enum ClearMember
{
    /// <summary>Audio bin items tagged music.</summary>
    Music,

    /// <summary>Audio bin items tagged effect.</summary>
    AudioEffects,

    /// <summary>Audience messages.</summary>
    Messages,

    /// <summary>Props.</summary>
    Props,

    /// <summary>Announcements.</summary>
    Announcements,

    /// <summary>The Slide layer.</summary>
    Presentation,

    /// <summary>The Media layer only (bin, drawer, media actions). Slide-canvas media stays on Slide.</summary>
    PresentationMedia,

    /// <summary>The LiveVideo layer.</summary>
    VideoInput,
}

/// <summary>
/// Standalone clear group support record (REQ-STG-021). Target replacement for the per-Look
/// <c>OutputLookClearGroupDefinition</c>. Gap: C608.
/// </summary>
public sealed record ClearGroupDefinition
{
    /// <summary>Stable id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Operator-facing name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Icon key.</summary>
    public string? Icon { get; init; }

    /// <summary>Tint color, or null for no tint.</summary>
    public string? Tint { get; init; }

    /// <summary>Members. Empty means <c>ClearGroupEmpty</c> on execute.</summary>
    public IReadOnlyList<ClearMember> Members { get; init; } = Array.Empty<ClearMember>();

    /// <summary>Custom layers this group clears. Clear All clears every enabled custom layer.</summary>
    public IReadOnlyList<LayerId> CustomLayers { get; init; } = Array.Empty<LayerId>();

    /// <summary>Whether running the group also stops the announcement timeline.</summary>
    public bool StopAnnouncementTimeline { get; init; }

    /// <summary>Whether running the group also stops the presentation timeline.</summary>
    public bool StopPresentationTimeline { get; init; }
}

/// <summary>
/// Default clear groups and member-to-layer mapping (REQ-STG-020..024).
/// </summary>
public static class ClearGroupCatalog
{
    /// <summary>
    /// Default operator-editable groups: Clear All, Clear Slide, Clear Media, Clear Overlays, Clear Announcements.
    /// Ensures: Clear All holds all eight <see cref="ClearMember"/> values. Gap: C609.
    /// </summary>
    public static IReadOnlyList<ClearGroupDefinition> CreateDefaultGroups() =>
        throw new NotImplementedException("Skeleton stub: default clear groups.");

    /// <summary>
    /// Maps one member to its target.
    /// Ensures: Music and AudioEffects clear only Audio items with that tag (layer Audio plus a tag filter);
    /// PresentationMedia returns Media only, never Slide or Audio; Mask is never returned. Gap: C610.
    /// </summary>
    public static (OutputLayerKind Layer, string? AudioTag) ResolveTarget(ClearMember member) =>
        throw new NotImplementedException("Skeleton stub: clear member target with audio tag.");
}
