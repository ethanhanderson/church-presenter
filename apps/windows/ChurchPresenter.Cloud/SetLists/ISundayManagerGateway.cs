namespace ChurchPresenter.Cloud.SetLists;

/// <summary>One row of <c>music.presenter_links</c>: the link from a source song to a local presentation.</summary>
/// <remarks><c>Id</c> is null for a link that does not exist at the source yet. <c>LocalPresentationId</c> is the manifest id of the local presentation, or null when unlinked.</remarks>
internal sealed record PresenterLink(
    Guid? Id,
    Guid GroupId,
    Guid SongId,
    string? LocalPresentationId,
    string Status,
    DateTimeOffset? LocalUpdatedAt);

/// <summary>
/// Every read and write toward the Sunday Manager project. The one network seam of the set-list pull: unit tests replace it with an
/// in-memory double. Not registered in DI. Gap: C714.
/// </summary>
/// <remarks>Ensures: a failure surfaces as <c>CloudException</c> with a <c>CloudFailure</c> case, never a raw SDK exception (I136).</remarks>
internal interface ISundayManagerGateway
{
    /// <summary>Lists the groups the signed-in user can read.</summary>
    Task<IReadOnlyList<ExternalSetGroup>> ListGroupsAsync(CancellationToken cancellationToken);

    /// <summary>Lists the sets of a group on or after <paramref name="from"/>, ordered by service date.</summary>
    Task<IReadOnlyList<ExternalSet>> ListSetsAsync(Guid groupId, DateOnly from, CancellationToken cancellationToken);

    /// <summary>Reads one set. Returns null when the set does not exist or is not readable.</summary>
    Task<ExternalSet?> GetSetAsync(Guid setId, CancellationToken cancellationToken);

    /// <summary>Reads the songs of a set joined with the song and the chosen arrangement. Ensures: ordered by position.</summary>
    Task<IReadOnlyList<ExternalSetSong>> GetSetSongsAsync(Guid setId, CancellationToken cancellationToken);

    /// <summary>Reads the link rows of the given songs in one group.</summary>
    Task<IReadOnlyList<PresenterLink>> GetPresenterLinksAsync(Guid groupId, IReadOnlyCollection<Guid> songIds, CancellationToken cancellationToken);

    /// <summary>Inserts a link row (<c>Id</c> null) or updates the local fields of an existing one. The only write.</summary>
    Task UpsertPresenterLinkAsync(PresenterLink link, CancellationToken cancellationToken);
}
