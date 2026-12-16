namespace ChurchPresenter.Cloud.Model;

/// <summary>One kept-both conflict, listed until the operator dismisses it.</summary>
/// <remarks>
/// Ensures: the other version exists on disk at <paramref name="ConflictCopyPath"/>, named
/// "&lt;name&gt; (conflict, &lt;device&gt;, &lt;yyyy-MM-dd HH-mm&gt;)"; no data is lost.
/// </remarks>
public sealed record SyncConflict(SyncItemKey Item, SyncPath ConflictCopyPath, string Device, DateTimeOffset At);
