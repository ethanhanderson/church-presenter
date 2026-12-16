namespace ChurchPresenter.Cloud.Model;

/// <summary>Result of the server compare-and-set <c>cloud.commit_file</c>.</summary>
/// <remarks>
/// Ensures: when <paramref name="Accepted"/> is true, <paramref name="Revision"/> and <paramref name="ChangeSeq"/> are the new values.
/// When false, nothing changed and the three other fields describe the row as it is now: its revision, its change_seq, and its sha256;
/// <paramref name="Revision"/> and <paramref name="ChangeSeq"/> are 0 and <paramref name="CurrentSha256"/> is null when the row is absent.
/// The engine never advances its cursor from these values; it re-pulls (I138).
/// </remarks>
public sealed record CommitResult(bool Accepted, long Revision, long ChangeSeq, string? CurrentSha256);

/// <summary>One page of the pull.</summary>
/// <remarks>
/// Ensures: <paramref name="HasMore"/> is true when the entry count equals the effective limit; <paramref name="NextCursor"/> is the last
/// <c>ChangeSeq</c> in the page, or the <c>sinceCursor</c> that was asked for when the page is empty.
/// </remarks>
public sealed record RemoteChangePage(IReadOnlyList<RemoteEntry> Entries, long NextCursor, bool HasMore);

/// <summary>Progress of a convert or join transfer.</summary>
public sealed record CloudTransferProgress(string Phase, int FilesDone, int FilesTotal, long BytesDone, long BytesTotal);
