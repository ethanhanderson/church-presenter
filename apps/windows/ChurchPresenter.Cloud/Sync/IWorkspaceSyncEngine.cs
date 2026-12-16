using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Workspaces;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>
/// Keeps one bound content root and its cloud workspace in step. Not registered in DI. Gap: C711.
/// </summary>
/// <remarks>
/// Dependencies of an implementation: <c>ICloudFileApi</c>, <c>ICloudWorkspaceApi</c>, <c>ICloudChangeFeed</c>, <see cref="ILocalSnapshotScanner"/>,
/// <see cref="ISyncStateStore"/>, <see cref="IConflictCopyWriter"/>, and Application's <c>IContentChangeBus</c>.
/// <para>Ensures: the local content root stays the source the app runs from and works offline (I138); a pull is the source of truth, so a
/// missed realtime message is harmless; downloads are atomic and local deletes go to <c>.cloud-trash/</c> (I138); sync never changes live
/// output (I10, I140) and never writes MachineState other than its own <c>SyncState.json</c> (I134); every write goes through
/// <see cref="SyncPlanner"/> (I139).</para>
/// <para>One round: (1) pull pages with <c>ListChangesAsync</c> from the cursor; the cursor advances only from those pages, never from a
/// <c>CommitResult</c>. (2) Build the remote map as the baseline as remote rows, overlaid with the pulled delta (<see cref="SyncState"/> holds the
/// baseline; nothing else is stored). (3) Scan, then plan. (4) Apply. Before any Download, DeleteLocal, or Upload, re-hash the local file; if it
/// differs from the scan, skip that item this round (it is planned again next round). A Conflict applies in this order: write the conflict copy
/// of the local item, then download every remote path of the item, then update the baseline. After downloads the engine publishes a
/// <c>ContentChangeEvent</c> through <c>IContentChangeBus</c>, so the catalog and caches refresh.</para>
/// <para>A refused commit is not an error: re-pull and plan again. A download whose bytes do not hash to the row's sha256 fails that path
/// (nothing is written) and the round continues with the other items.</para>
/// <para><c>Failed(Message)</c> carries a redacted, user-facing message: no token, no URL with a key, no exception dump (I141). Details go to the log.</para>
/// <para>A vanished workspace (missing from <c>ListWorkspacesAsync</c>, or membership lost) stops the engine, removes the binding, sets the
/// status to <c>LocalOnly</c>, and keeps every local file (I141). The engine checks the list when a pull is empty and after a Forbidden or
/// StateConflict failure.</para>
/// </remarks>
public interface IWorkspaceSyncEngine
{
    /// <summary>The current status.</summary>
    SyncStatus Status { get; }

    /// <summary>Raised after <see cref="Status"/> changes. May fire on a background thread.</summary>
    event EventHandler? StatusChanged;

    /// <summary>The conflicts not yet dismissed.</summary>
    IReadOnlyList<SyncConflict> Conflicts { get; }

    /// <summary>Paths the cloud refused because the file is larger than the storage limit.</summary>
    /// <remarks>Ensures: such a path is skipped every round until its sha256 changes; its baseline does not change; the list lives in
    /// memory only and is learned again after a restart.</remarks>
    IReadOnlyList<SyncPath> UnableToSync { get; }

    /// <summary>Starts syncing the bound root: pull, plan, apply, then follow the change feed and poll every 60 seconds while online. A local edit (a content change event for a synced path under the root, not the engine's own) starts a round after a 2 second debounce; the engine's own downloads may cause one extra round that finds nothing to do.</summary>
    /// <remarks>Requires: the root exists. Ensures: a second call replaces the first binding after stopping it.</remarks>
    Task StartAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken = default);

    /// <summary>Stops syncing. Ensures: no later write to the content root; the state file is saved.</summary>
    Task StopAsync();

    /// <summary>Runs one round now. Ensures: does nothing while paused or signed out.</summary>
    Task SyncNowAsync(CancellationToken cancellationToken = default);

    /// <summary>Pauses sync until the end of the chosen span, counted from <paramref name="now"/>.</summary>
    /// <remarks>Ensures: persists <c>PausedUntil</c> in <see cref="SyncState"/>; sync resumes by itself at that time.</remarks>
    Task PauseAsync(PauseDuration duration, DateTimeOffset now);

    /// <summary>Clears the pause and runs a round.</summary>
    Task ResumeAsync();

    /// <summary>Removes one conflict from <see cref="Conflicts"/>. Ensures: the conflict copy stays on disk.</summary>
    Task DismissConflictAsync(SyncItemKey item);
}
