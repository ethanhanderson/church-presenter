namespace ChurchPresenter.Cloud.Sync;

/// <summary>Reads and writes <see cref="SyncState"/>. Not registered in DI.</summary>
public interface ISyncStateStore
{
    /// <summary>Loads the state of one workspace.</summary>
    /// <remarks>Ensures: null when no file exists; a damaged file is treated as no state (a full re-plan follows), never thrown.</remarks>
    Task<SyncState?> LoadAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Saves the state.</summary>
    /// <remarks>Ensures: atomic write (temp file, then replace) under <c>MachineState/Cloud/&lt;workspaceId&gt;/SyncState.json</c> (I134).</remarks>
    Task SaveAsync(SyncState state, CancellationToken cancellationToken = default);
}
