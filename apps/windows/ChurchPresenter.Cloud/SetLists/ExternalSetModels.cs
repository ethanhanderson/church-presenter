namespace ChurchPresenter.Cloud.SetLists;

/// <summary>A group of sets in the external set-list source (for example one worship team).</summary>
public sealed record ExternalSetGroup(Guid Id, string Name);

/// <summary>One upcoming set (service plan) in the external source.</summary>
public sealed record ExternalSet(Guid Id, Guid GroupId, DateOnly ServiceDate, string? Notes);

/// <summary>One song of a set, with its lyrics and chosen arrangement. <paramref name="Position"/> is zero-based.</summary>
public sealed record ExternalSetSong(
    Guid SongId,
    int Position,
    string Title,
    string Lyrics,
    Guid? ArrangementId,
    string? ArrangementName,
    string? KeyOverride);

/// <summary>Outcome of one pull: how each song was resolved. <c>Matched + Created + Missing</c> equals the song count; <c>Ambiguous</c> counts the matched songs that had more than one title match (the first by the match order was used).</summary>
public sealed record SetListPullResult(string PlaylistId, int Matched, int Created, int Missing, int Ambiguous);
