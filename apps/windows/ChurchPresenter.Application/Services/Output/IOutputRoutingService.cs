using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Output;

/// <summary>
/// Stores and resolves the active Looks preset used to route output layers to specific feeds.
/// Ensures: a Look routes audience screens only; stage screens use stage layouts and are never Look columns.
/// Ensures: every Look is an ordinary, editable Look, as in ProPresenter; the app seeds one Look named "Default" (I146).
/// Gap: C119 (two Look models; active Look is persisted machine state, target is live-session state).
/// </summary>
public interface IOutputRoutingService
{
    /// <summary>Raised whenever the active look or any routed layer mapping changes.</summary>
    event EventHandler? Changed;

    /// <summary>Known output feeds that Looks can target.</summary>
    IReadOnlyList<OutputFeedDefinition> Feeds { get; }

    /// <summary>Every Look, in stored order.</summary>
    /// <remarks>
    /// Ensures: never empty. When no Look is stored, or the stored active id is <c>default</c> and no stored Look has that id,
    /// the list holds the seed Look (id <c>default</c>, name "Default", every routable layer on for every feed) in first place.
    /// The next write stores that seed Look. See I146.
    /// </remarks>
    IReadOnlyList<OutputLookDefinition> Looks { get; }

    /// <summary>Identifier of the currently active look; always the id of a Look in <see cref="Looks"/>.</summary>
    string ActiveLookId { get; }

    /// <summary>The currently active look definition.</summary>
    OutputLookDefinition ActiveLook { get; }

    /// <summary>Returns whether the current look routes <paramref name="layerKind"/> to <paramref name="feedId"/>.</summary>
    bool RoutesLayer(string feedId, OutputLayerKind layerKind);

    /// <summary>Activates the requested look id.</summary>
    /// <remarks>
    /// Ensures: an unknown or blank id activates the first Look in <see cref="Looks"/>; raises <see cref="Changed"/> once;
    /// never changes payloads, documents, selection, or screen mappings (I15).
    /// </remarks>
    Task SetActiveLookAsync(string lookId, CancellationToken cancellationToken = default);

    /// <summary>Updates routing for one feed/layer pair of the active Look.</summary>
    /// <remarks>Ensures: only the active Look changes, in place; <see cref="ActiveLookId"/> does not change. See I146.</remarks>
    Task SetLayerRoutingAsync(string feedId, OutputLayerKind layerKind, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>Replaces the active Look's audience screen routes.</summary>
    /// <remarks>Ensures: only the active Look changes, in place; <see cref="ActiveLookId"/> does not change. See I146.</remarks>
    Task SetRoutesAsync(IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default);

    /// <summary>Replaces the active Look's configured clear groups.</summary>
    /// <remarks>Ensures: only the active Look changes, in place; <see cref="ActiveLookId"/> does not change. See I146.</remarks>
    Task SetClearGroupsAsync(IEnumerable<OutputLookClearGroupDefinition> clearGroups, CancellationToken cancellationToken = default);

    /// <summary>Creates a Look, as in ProPresenter's Edit Looks window.</summary>
    /// <remarks>
    /// Requires: <paramref name="copyFromLookId"/> is null or names a Look in <see cref="Looks"/>.
    /// Ensures: the new id is <c>"look-"</c> plus 32 lowercase hex digits; the name is trimmed, "New look" when blank, and made
    /// unique among <see cref="Looks"/> (case-insensitive) by adding " 2", " 3", and so on; routes and clear groups are deep
    /// copies of the source Look, or every routable layer on for every feed when the source is null; the new Look is last;
    /// <see cref="ActiveLookId"/> does not change; <see cref="Changed"/> is raised once. See I146.
    /// </remarks>
    Task<OutputLookDefinition> CreateLookAsync(string? name, string? copyFromLookId = null, CancellationToken cancellationToken = default);

    /// <summary>Renames a Look.</summary>
    /// <remarks>
    /// Requires: <paramref name="lookId"/> names a Look in <see cref="Looks"/>; otherwise throws <see cref="InvalidOperationException"/>.
    /// Ensures: a blank name is ignored; the name is trimmed and made unique as in <see cref="CreateLookAsync"/>; routes,
    /// clear groups, and the active Look do not change; <see cref="Changed"/> is raised once. See I146.
    /// </remarks>
    Task RenameLookAsync(string lookId, string name, CancellationToken cancellationToken = default);

    /// <summary>Deletes a Look.</summary>
    /// <remarks>
    /// Requires: <paramref name="lookId"/> names a Look in <see cref="Looks"/>, is not <see cref="ActiveLookId"/>, and is not the
    /// only Look; otherwise throws <see cref="InvalidOperationException"/>.
    /// Ensures: the Look leaves the portable config; the active Look and every payload, document, selection, and screen
    /// mapping do not change (I15); <see cref="Changed"/> is raised once. See I146.
    /// </remarks>
    Task DeleteLookAsync(string lookId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the audience screen routes of one Look, active or not.</summary>
    /// <remarks>
    /// Requires: <paramref name="lookId"/> names a Look in <see cref="Looks"/>; otherwise throws <see cref="InvalidOperationException"/>.
    /// Ensures: routes are normalized to <see cref="Feeds"/> as in <see cref="SetRoutesAsync"/>; mask definitions are kept in
    /// step; other Looks and <see cref="ActiveLookId"/> do not change; <see cref="Changed"/> is raised once. See I15, I101, I146.
    /// </remarks>
    Task SetLookRoutesAsync(string lookId, IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default);
}