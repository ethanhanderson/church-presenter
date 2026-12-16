using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>Hashes the synced files of a content root. Not registered in DI.</summary>
public interface ILocalSnapshotScanner
{
    /// <summary>Scans the content root.</summary>
    /// <remarks>
    /// Requires: <paramref name="contentRoot"/> is an existing folder.
    /// Ensures: includes only paths for which <see cref="SyncScope.IsSynced"/> is true; checks the reserved first segments on the raw relative
    /// name before it parses; a file whose relative name fails <see cref="SyncPath.Parse"/> is left out (it never syncs); writes nothing; a file
    /// that is locked or changes during the hash is left out of the result, not thrown (the engine never reads a left-out file as deleted if it still exists); a folder that cannot be read fails the scan (IOException or UnauthorizedAccessException), because a missing listing would look like deleted files.
    /// </remarks>
    Task<IReadOnlyDictionary<SyncPath, FileStamp>> ScanAsync(string contentRoot, CancellationToken cancellationToken = default);
}
