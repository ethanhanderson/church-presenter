using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>File metadata and blob calls for one workspace. Not registered in DI.</summary>
/// <remarks>
/// Blobs are content-addressed: object <c>&lt;workspace_id&gt;/&lt;sha256&gt;</c> in bucket <c>workspace-blobs</c>.
/// Every method throws <see cref="CloudException"/>: NotSignedIn without a session, Forbidden for a non-member, Offline for a transport failure;
/// the extra cases are listed per method. Reads (<c>ListChangesAsync</c>, <c>BlobExistsAsync</c>, <c>DownloadBlobAsync</c>) cannot tell a non-member from
/// a missing row or blob: row-level security returns an empty page, false, or BlobMissing. The engine detects a lost membership or a deleted
/// workspace through <c>ICloudWorkspaceApi.ListWorkspacesAsync</c>. A <c>default</c> <see cref="SyncPath"/> argument throws <see cref="ArgumentException"/>.
/// </remarks>
public interface ICloudFileApi
{
    /// <summary>Pulls rows with <c>change_seq</c> above <paramref name="sinceCursor"/>, in <c>change_seq</c> order.</summary>
    /// <remarks>
    /// Requires: <paramref name="sinceCursor"/> is 0 or more.
    /// Ensures: the limit is clamped to 1..1000; tombstones are included; <c>HasMore</c> is true when the count equals the effective limit;
    /// <c>NextCursor</c> is the last <c>change_seq</c>, or <paramref name="sinceCursor"/> on an empty page. An empty page does not tell
    /// whether the workspace vanished: the engine detects that through <c>ICloudWorkspaceApi.ListWorkspacesAsync</c>. The page is the pull,
    /// the source of truth (I138). Throws: NotSignedIn, Forbidden, Offline.
    /// </remarks>
    Task<RemoteChangePage> ListChangesAsync(Guid workspaceId, long sinceCursor, int limit, CancellationToken cancellationToken = default);

    /// <summary>Calls the compare-and-set <c>cloud.commit_file</c>.</summary>
    /// <remarks>
    /// Requires: <paramref name="baseRevision"/> is the baseline revision; 0 means the path is absent or a tombstone. For an upload the blob is
    /// already in storage. A tombstone commit (<paramref name="deleted"/> true) sends the baseline sha256 and size 0.
    /// Ensures: accepted only when the row's revision equals <paramref name="baseRevision"/> (I139). A refusal is not an exception: it returns
    /// <c>Accepted</c> false with the row's current revision, change_seq, and sha256 (revision 0, change_seq 0, sha null when the row is absent),
    /// and the engine re-pulls. Throws: NotSignedIn, Forbidden, InvalidArgument (an invalid path or hash), StateConflict (workspace deleted),
    /// BlobMissing (upload commit without its blob), Offline.
    /// </remarks>
    Task<CommitResult> CommitFileAsync(Guid workspaceId, SyncPath path, long baseRevision, string sha256, long size, bool deleted, string deviceId, CancellationToken cancellationToken = default);

    /// <summary>Tells whether the blob exists. Ensures: an existing blob is not uploaded again. Throws: NotSignedIn, Forbidden, Offline.</summary>
    Task<bool> BlobExistsAsync(Guid workspaceId, string sha256, CancellationToken cancellationToken = default);

    /// <summary>Uploads a blob.</summary>
    /// <remarks>
    /// Requires: <paramref name="content"/> hashes to <paramref name="sha256"/>.
    /// Ensures: a duplicate object is success, not an error. A file above the hosted size limit (50 MiB on the free plan; checked before any network call, and Storage 413 EntityTooLarge)
    /// throws InvalidArgument; the host shows "file is larger than the cloud limit". Throws: NotSignedIn, Forbidden, InvalidArgument, StateConflict, Offline.
    /// </remarks>
    Task UploadBlobAsync(Guid workspaceId, string sha256, Stream content, CancellationToken cancellationToken = default);

    /// <summary>Downloads a blob into <paramref name="destination"/>.</summary>
    /// <remarks>
    /// Ensures: the caller hashes the bytes and compares with <paramref name="sha256"/> before it publishes anything; on a mismatch that path
    /// fails (a Failed status for it) and nothing is written to the content root (I138). Throws: NotSignedIn, Forbidden, BlobMissing, Offline.
    /// </remarks>
    Task DownloadBlobAsync(Guid workspaceId, string sha256, Stream destination, CancellationToken cancellationToken = default);
}
