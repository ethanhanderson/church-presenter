using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Models.Output;

/// <summary>
/// Take-live destination for presentation slides (AUTH-050).
/// </summary>
public enum PresentationDestination
{
    /// <summary>Audience Slide layer (default).</summary>
    Slide,

    /// <summary>Audience Announcements layer.</summary>
    Announcements,

    /// <summary>Stage providers only; audience Slide and Announcements payloads stay frozen.</summary>
    StageOnly,
}

/// <summary>
/// Resolves presentation destination from portable layer ids and maps to backend layers.
/// </summary>
public static class PresentationDestinationResolver
{
    /// <summary>Portable destination id stored on playlist/presentation references for stage-only takes.</summary>
    public const string StageOnlyLayerId = "stage-only";

    /// <summary>Resolves a portable destination layer id to a take-live destination.</summary>
    public static PresentationDestination Resolve(string? destinationLayerId)
    {
        if (OutputRoutingDefaults.LayerIdEquals(destinationLayerId, OutputLayerKind.Announcements))
            return PresentationDestination.Announcements;

        if (IsStageOnlyLayerId(destinationLayerId))
            return PresentationDestination.StageOnly;

        return PresentationDestination.Slide;
    }

    /// <summary>Returns whether the portable id refers to a stage-only destination.</summary>
    public static bool IsStageOnlyLayerId(string? destinationLayerId) =>
        string.Equals(destinationLayerId, StageOnlyLayerId, StringComparison.OrdinalIgnoreCase)
        || string.Equals(destinationLayerId, OutputFeedIds.Stage, StringComparison.OrdinalIgnoreCase);

    /// <summary>Maps a destination to the audience layer used for live-ring matching, when any.</summary>
    public static OutputLayerKind? ResolveLiveRingLayer(PresentationDestination destination) =>
        destination switch
        {
            PresentationDestination.Announcements => OutputLayerKind.Announcements,
            PresentationDestination.Slide => OutputLayerKind.Slide,
            _ => null,
        };

    /// <summary>Maps a destination to the routed output layer for audience takes.</summary>
    public static OutputLayerKind ResolveOutputLayer(PresentationDestination destination) =>
        destination switch
        {
            PresentationDestination.Announcements => OutputLayerKind.Announcements,
            _ => OutputLayerKind.Slide,
        };

    /// <summary>Returns the portable layer id stored on presentation references.</summary>
    public static string ToLayerId(PresentationDestination destination) =>
        destination switch
        {
            PresentationDestination.Announcements => OutputRoutingDefaults.GetLayerId(OutputLayerKind.Announcements),
            PresentationDestination.StageOnly => StageOnlyLayerId,
            _ => OutputRoutingDefaults.GetLayerId(OutputLayerKind.Slide),
        };
}
