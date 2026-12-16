using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>
/// Applies the actions of one plan (step 4 of a round). Every write to the content root goes through a planned action (I139).
/// Before a Download, DeleteLocal, or Upload it re-hashes the local file and skips the item when it changed since the scan.
/// </summary>
internal sealed class ActionApplier(
    RoundContext context,
    ICloudFileApi files,
    IConflictCopyWriter conflictWriter,
    IReadOnlyDictionary<SyncPath, FileStamp> scan,
    IReadOnlyDictionary<SyncPath, RemoteEntry> remote,
    RoundState state)
{
    public async Task ApplyAsync(SyncPlan plan, CancellationToken cancellationToken)
    {
        foreach (var action in plan.Actions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ApplySafelyAsync(action, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ApplySafelyAsync(SyncAction action, CancellationToken cancellationToken)
    {
        try
        {
            await DispatchAsync(action, cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException ex) when (ex.Failure is CloudFailure.BlobMissing or CloudFailure.InvalidArgument)
        {
            state.Fail(FailureMessage(action));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state.Fail(SyncMessages.Local(Describe(action)));
        }
    }

    private Task DispatchAsync(SyncAction action, CancellationToken cancellationToken) => action switch
    {
        SyncAction.Upload u => UploadAsync(u, cancellationToken),
        SyncAction.Download d => DownloadAsync(d, cancellationToken),
        SyncAction.DeleteLocal d => DeleteLocalAsync(d, cancellationToken),
        SyncAction.DeleteRemote d => DeleteRemoteAsync(d, cancellationToken),
        SyncAction.AdoptRemote a => AdoptAsync(a),
        SyncAction.Conflict c => ConflictAsync(c, cancellationToken),
    };

    private static string FailureMessage(SyncAction action) => action switch
    {
        SyncAction.Upload u => SyncMessages.Upload(u.Local.Path.ToString()),
        SyncAction.Download d => SyncMessages.Download(d.Remote.Path.ToString()),
        SyncAction.DeleteRemote d => SyncMessages.DeleteRemote(d.Path.ToString()),
        SyncAction.Conflict c => SyncMessages.Conflict(c.Item.Value),
        _ => SyncMessages.Local(Describe(action)),
    };

    private static string Describe(SyncAction action) => action switch
    {
        SyncAction.Upload u => u.Local.Path.ToString(),
        SyncAction.Download d => d.Remote.Path.ToString(),
        SyncAction.DeleteLocal d => d.Path.ToString(),
        SyncAction.DeleteRemote d => d.Path.ToString(),
        SyncAction.AdoptRemote a => a.Remote.Path.ToString(),
        SyncAction.Conflict c => c.Item.Value,
    };

    // ---- Upload ----

    private async Task UploadAsync(SyncAction.Upload upload, CancellationToken cancellationToken)
    {
        var stamp = upload.Local;
        if (state.UnableToSync.TryGetValue(stamp.Path, out var refused) && (refused.Length == 0 || string.Equals(refused, stamp.Sha256, StringComparison.OrdinalIgnoreCase)))
            return;

        var stream = TryOpenForUpload(LocalFiles.FullPath(context.Root, stamp.Path));
        if (stream is null)
        {
            state.NeedsRetry = true;
            return;
        }

        await using (stream.ConfigureAwait(false))
        {
            if (!await StillMatchesAsync(stream, stamp, cancellationToken).ConfigureAwait(false))
            {
                state.NeedsRetry = true;
                return;
            }

            await SendAsync(stream, upload, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task SendAsync(FileStream stream, SyncAction.Upload upload, CancellationToken cancellationToken)
    {
        var stamp = upload.Local;
        if (!await EnsureBlobAsync(stream, stamp, cancellationToken).ConfigureAwait(false))
            return;

        var result = await TryCommitAsync(stream, upload, cancellationToken).ConfigureAwait(false);
        if (result is null)
            return;

        if (result.Accepted)
            state.Baseline[stamp.Path] = new BaseEntry(stamp.Path, stamp.Sha256, result.Revision);
        else
            state.NeedsRetry = true;
    }

    /// <summary>Uploads the blob unless it exists. Returns false when the cloud refuses the file (too large): it is listed as unable to sync.</summary>
    private async Task<bool> EnsureBlobAsync(FileStream stream, FileStamp stamp, CancellationToken cancellationToken)
    {
        stream.Position = 0;
        if (await files.BlobExistsAsync(context.WorkspaceId, stamp.Sha256, cancellationToken).ConfigureAwait(false))
            return true;

        try
        {
            await files.UploadBlobAsync(context.WorkspaceId, stamp.Sha256, stream, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (CloudException ex) when (ex.Failure is CloudFailure.InvalidArgument)
        {
            // The hosted limit is 50 MiB per file. Skip this path until its sha256 changes; the baseline stays as it is.
            state.UnableToSync[stamp.Path] = stamp.Sha256;
            return false;
        }
    }

    /// <summary>Commits; a server refusal of the path itself (a path_case_collision, 22023) lists the path as unable to sync until the local path changes.</summary>
    private async Task<CommitResult?> TryCommitAsync(FileStream stream, SyncAction.Upload upload, CancellationToken cancellationToken)
    {
        try
        {
            return await CommitWithBlobRetryAsync(stream, upload, cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException ex) when (ex.Failure is CloudFailure.InvalidArgument)
        {
            state.UnableToSync[upload.Local.Path] = string.Empty;
            state.Fail(SyncMessages.CaseCollision(upload.Local.Path.ToString()));
            return null;
        }
    }

    private async Task<CommitResult?> CommitWithBlobRetryAsync(FileStream stream, SyncAction.Upload upload, CancellationToken cancellationToken)
    {
        var stamp = upload.Local;
        try
        {
            return await CommitAsync(stamp.Path, upload.BaseRevision, stamp.Sha256, stamp.Size, false, cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException ex) when (ex.Failure is CloudFailure.BlobMissing)
        {
            // The blob vanished between the upload and the commit: send it once more, then commit once more.
            stream.Position = 0;
            await files.UploadBlobAsync(context.WorkspaceId, stamp.Sha256, stream, cancellationToken).ConfigureAwait(false);
            return await CommitAsync(stamp.Path, upload.BaseRevision, stamp.Sha256, stamp.Size, false, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<CommitResult> CommitAsync(SyncPath path, long baseRevision, string sha256, long size, bool deleted, CancellationToken cancellationToken) =>
        files.CommitFileAsync(context.WorkspaceId, path, baseRevision, sha256, size, deleted, context.DeviceId, cancellationToken);

    private static FileStream? TryOpenForUpload(string file)
    {
        try
        {
            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<bool> StillMatchesAsync(FileStream stream, FileStamp stamp, CancellationToken cancellationToken)
    {
        var hash = Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        stream.Position = 0;
        return string.Equals(hash, stamp.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Download ----

    private async Task DownloadAsync(SyncAction.Download download, CancellationToken cancellationToken)
    {
        var path = download.Remote.Path;
        scan.TryGetValue(path, out var expected);
        await FetchAndReplaceAsync(download.Remote, ct => LocalFiles.IsUnchangedAsync(context.Root, path, expected, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Downloads, verifies, and replaces atomically. <paramref name="localUnchanged"/> is checked before the download and again right before the
    /// move; a change in between skips the item this round. Returns true when the file was written. A temp file never outlives a failed step.
    /// </summary>
    private async Task<bool> FetchAndReplaceAsync(RemoteEntry entry, Func<CancellationToken, Task<bool>> localUnchanged, CancellationToken cancellationToken)
    {
        var path = entry.Path;
        if (!await localUnchanged(cancellationToken).ConfigureAwait(false))
            return Retry();

        var temp = await LocalFiles.FetchVerifiedAsync(files, context.WorkspaceId, context.Root, path, entry.Sha256, cancellationToken).ConfigureAwait(false);
        if (temp is null)
        {
            state.Fail(SyncMessages.DownloadChecksum(path.ToString()));
            return false;
        }

        try
        {
            if (!await localUnchanged(cancellationToken).ConfigureAwait(false))
            {
                LocalFiles.TryDelete(temp);
                return Retry();
            }

            LocalFiles.Replace(temp, LocalFiles.FullPath(context.Root, path));
        }
        catch
        {
            LocalFiles.TryDelete(temp);
            throw;
        }

        state.Baseline[path] = new BaseEntry(path, entry.Sha256, entry.Revision);
        state.Touched.Add(path);
        return true;
    }

    private bool Retry()
    {
        state.NeedsRetry = true;
        return false;
    }

    // ---- Deletes and adopt ----

    private async Task DeleteLocalAsync(SyncAction.DeleteLocal delete, CancellationToken cancellationToken)
    {
        scan.TryGetValue(delete.Path, out var expected);
        if (!await LocalFiles.IsUnchangedAsync(context.Root, delete.Path, expected, cancellationToken).ConfigureAwait(false))
        {
            state.NeedsRetry = true;
            return;
        }

        LocalFiles.MoveToTrash(context.Root, delete.Path, context.Time.GetUtcNow());
        state.Baseline.Remove(delete.Path);
        state.Touched.Add(delete.Path);
    }

    private async Task DeleteRemoteAsync(SyncAction.DeleteRemote delete, CancellationToken cancellationToken)
    {
        // The scanner leaves out a locked or changing file, and a folder it cannot read is a failed scan. A file that is still there is not deleted.
        if (File.Exists(LocalFiles.FullPath(context.Root, delete.Path)))
            return;

        var sha = state.Baseline.TryGetValue(delete.Path, out var entry) ? entry.Sha256 : string.Empty;
        var result = await CommitAsync(delete.Path, delete.BaseRevision, sha, 0, true, cancellationToken).ConfigureAwait(false);
        if (result.Accepted)
            state.Baseline.Remove(delete.Path);
        else
            state.NeedsRetry = true;
    }

    private Task AdoptAsync(SyncAction.AdoptRemote adopt)
    {
        var row = adopt.Remote;
        if (row.Deleted)
            state.Baseline.Remove(row.Path);
        else
            state.Baseline[row.Path] = new BaseEntry(row.Path, row.Sha256, row.Revision);

        return Task.CompletedTask;
    }

    // ---- Conflict ----

    /// <summary>Keeps both: the conflict copy of the local item first, then every remote path of the item, then the baseline (I10, I138).</summary>
    private async Task ConflictAsync(SyncAction.Conflict conflict, CancellationToken cancellationToken)
    {
        var now = context.Time.GetUtcNow();
        SyncPath copy;
        try
        {
            copy = await conflictWriter.WriteConflictCopyAsync(context.Root, conflict.Item, context.DeviceName, now, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            state.Fail(SyncMessages.Conflict(conflict.Item.Value));
            return;
        }

        foreach (var path in conflict.Paths)
            await TakeRemoteVersionAsync(path, UnchangedSinceCopy(conflict.Item, copy, path), cancellationToken).ConfigureAwait(false);

        state.Conflicts.Add(new SyncConflict(conflict.Item, copy, context.DeviceName, now));
        state.Touched.Add(copy);
    }

    /// <summary>True while the local file still matches its copy in the conflict copy (both absent counts as a match).</summary>
    private Func<CancellationToken, Task<bool>> UnchangedSinceCopy(SyncItemKey item, SyncPath copy, SyncPath path)
    {
        var suffix = path.Value![item.Value.Length..];
        var copyFile = LocalFiles.FullPath(context.Root, SyncPath.Parse(copy.Value + suffix));
        var localFile = LocalFiles.FullPath(context.Root, path);
        return async ct =>
        {
            var inCopy = await LocalFiles.TryHashAsync(copyFile, ct).ConfigureAwait(false);
            var now = await LocalFiles.TryHashAsync(localFile, ct).ConfigureAwait(false);
            return string.Equals(inCopy, now, StringComparison.OrdinalIgnoreCase);
        };
    }

    private async Task TakeRemoteVersionAsync(SyncPath path, Func<CancellationToken, Task<bool>> unchangedSinceCopy, CancellationToken cancellationToken)
    {
        scan.TryGetValue(path, out var local);
        if (remote.TryGetValue(path, out var row) && !row.Deleted)
        {
            if (local is not null && string.Equals(local.Sha256, row.Sha256, StringComparison.OrdinalIgnoreCase))
                state.Baseline[path] = new BaseEntry(path, row.Sha256, row.Revision);
            else
                await FetchAndReplaceAsync(row, unchangedSinceCopy, cancellationToken).ConfigureAwait(false);
            return;
        }

        // The remote side has no live file here: the winner has none, and the conflict copy holds the local file.
        if (!await unchangedSinceCopy(cancellationToken).ConfigureAwait(false))
        {
            state.NeedsRetry = true;
            return;
        }

        LocalFiles.MoveToTrash(context.Root, path, context.Time.GetUtcNow());
        state.Baseline.Remove(path);
        state.Touched.Add(path);
    }
}
