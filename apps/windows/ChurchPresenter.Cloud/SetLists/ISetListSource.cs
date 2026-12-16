namespace ChurchPresenter.Cloud.SetLists;

/// <summary>An external set-list source that fills a playlist. Not registered in DI. Gap: C714.</summary>
/// <remarks>Ensures: read-only toward the source except the song link row; the source has its own sign-in, separate from cloud workspaces (I136).</remarks>
public interface ISetListSource
{
    /// <summary>Lists the groups the signed-in user can read.</summary>
    Task<IReadOnlyList<ExternalSetGroup>> ListGroupsAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists sets of a group on or after <paramref name="from"/>, by service date.</summary>
    Task<IReadOnlyList<ExternalSet>> ListUpcomingSetsAsync(Guid groupId, DateOnly from, CancellationToken cancellationToken = default);

    /// <summary>Pulls one set into a ChurchPresenter playlist.</summary>
    /// <remarks>
    /// Requires: signed in to the source; <paramref name="libraryId"/> names an existing library (the target library for new presentations and
    /// the first library searched by title).
    /// Ensures:
    /// <list type="bullet">
    /// <item>The playlist is found by <c>ExternalSetLinkDto.SetId</c> equal to the set id; it is created when absent.</item>
    /// <item>Each song matches first by the source's presenter link (song id to local presentation id), then by exact title: the target library
    /// first, then the other libraries by name (ordinal). More than one title match counts in <c>Ambiguous</c> and the first by that order is
    /// used. With no match, a presentation is created from the lyrics (<see cref="ISongPresentationFactory"/>) and the link row is upserted.
    /// A song with empty lyrics and no match is Missing: it stays as a missing playlist row (I7).</item>
    /// <item>A re-pull rebuilds the set-sourced items in set order. Operator-added items (items with no song link) stay, after the set items, in
    /// their previous order. A song removed from the set drops its item. A presentation that is linked is matched, never re-created, and
    /// local edits to it are never overwritten.</item>
    /// <item>The playlist keeps an <c>ExternalSetLinkDto</c> (setId, groupId, serviceDate, syncedAt). Sunday Manager sets have no version column,
    /// so <c>RemoteVersion</c> is left unchanged and only <c>SyncedAt</c> is set.</item>
    /// <item>Pulling never replaces a live payload (I10, I140).</item>
    /// </list>
    /// </remarks>
    Task<SetListPullResult> PullSetAsync(Guid setId, string libraryId, CancellationToken cancellationToken = default);
}
