namespace ChurchPresenter.Cloud.Model;

/// <summary>A local file as scanned: content hash and size. Ensures: <paramref name="Sha256"/> is lower-case hex.</summary>
public sealed record FileStamp(SyncPath Path, string Sha256, long Size);

/// <summary>
/// The last state both sides agreed on for one path (the baseline). <paramref name="Revision"/> is the server revision at that time.
/// </summary>
public sealed record BaseEntry(SyncPath Path, string Sha256, long Revision);

/// <summary>One server row of <c>cloud.workspace_files</c>. A deleted row keeps its path as a tombstone.</summary>
/// <remarks>Ensures: <paramref name="ChangeSeq"/> grows with every accepted write in the workspace; it is the pull cursor.</remarks>
public sealed record RemoteEntry(
    SyncPath Path,
    string Sha256,
    long Size,
    long Revision,
    long ChangeSeq,
    bool Deleted,
    string? UpdatedByDevice,
    DateTimeOffset UpdatedAt);
