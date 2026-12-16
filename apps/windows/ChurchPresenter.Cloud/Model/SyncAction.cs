namespace ChurchPresenter.Cloud.Model;

/// <summary>One step of a <see cref="SyncPlan"/>. Closed hierarchy.</summary>
public closed record SyncAction
{
    /// <summary>Send the local file. Commit uses <paramref name="BaseRevision"/> as compare-and-set (0 = new).</summary>
    public sealed record Upload(FileStamp Local, long BaseRevision) : SyncAction;

    /// <summary>Fetch the remote file and replace the local one atomically (I138).</summary>
    public sealed record Download(RemoteEntry Remote) : SyncAction;

    /// <summary>Remove the local file after moving it to <c>.cloud-trash/</c> (I138).</summary>
    public sealed record DeleteLocal(SyncPath Path, long Revision) : SyncAction;

    /// <summary>Commit a deletion with <paramref name="BaseRevision"/> as compare-and-set.</summary>
    public sealed record DeleteRemote(SyncPath Path, long BaseRevision) : SyncAction;

    /// <summary>Both sides already hold the same content (or both deleted). Update the baseline only; move no bytes.</summary>
    public sealed record AdoptRemote(RemoteEntry Remote) : SyncAction;

    /// <summary>Both sides changed one item. Keep both: first commit wins, the other version becomes a conflict copy.</summary>
    public sealed record Conflict(SyncItemKey Item, IReadOnlyList<SyncPath> Paths) : SyncAction;
}
