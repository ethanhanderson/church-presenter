using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>Writes the losing version of a conflicted item next to the winner. Not registered in DI.</summary>
public interface IConflictCopyWriter
{
    /// <summary>Copies the local version of the item to a conflict copy.</summary>
    /// <remarks>
    /// Requires: the item exists locally.
    /// Ensures: the copy is named "&lt;name&gt; (conflict, &lt;device&gt;, &lt;yyyy-MM-dd HH-mm&gt;)" and is a new sibling (an existing
    /// path is never overwritten); the original is untouched; returns the path of the copy (for a folder item, of its folder).
    /// The copy is a normal synced item, so it uploads on the next round. See I10, I138.
    /// </remarks>
    Task<SyncPath> WriteConflictCopyAsync(string contentRoot, SyncItemKey item, string device, DateTimeOffset at, CancellationToken cancellationToken = default);
}
