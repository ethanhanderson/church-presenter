using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>
/// Follows <see cref="IWorkspaceSyncEngine.Status"/> until the first round ends, and turns each Syncing status into transfer progress.
/// </summary>
/// <remarks>Ensures: ends with success only on Idle with a last sync time; Failed, Offline, SignedOut, LocalOnly, and Paused end it with an error.</remarks>
internal sealed class FirstRoundWatcher
{
    private readonly IWorkspaceSyncEngine _engine;
    private readonly string _phase;
    private readonly IProgress<CloudTransferProgress> _progress;
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _peakPending;

    public FirstRoundWatcher(IWorkspaceSyncEngine engine, string phase, IProgress<CloudTransferProgress> progress)
    {
        _engine = engine;
        _phase = phase;
        _progress = progress;
    }

    /// <summary>Starts the engine for the binding and waits for the first round.</summary>
    public async Task RunAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken)
    {
        EventHandler handler = (_, _) => Evaluate(_engine.Status);
        _engine.StatusChanged += handler;
        try
        {
            using var registration = cancellationToken.Register(() => _done.TrySetCanceled(cancellationToken));
            await _engine.StartAsync(binding, cancellationToken).ConfigureAwait(false);
            Evaluate(_engine.Status);
            await _done.Task.ConfigureAwait(false);
        }
        finally
        {
            _engine.StatusChanged -= handler;
        }
    }

    private void Evaluate(SyncStatus status)
    {
        switch (status)
        {
            case SyncStatus.Idle { LastSyncAt: not null }:
                _progress.Report(new CloudTransferProgress(_phase, _peakPending, _peakPending, 0, 0));
                _done.TrySetResult();
                break;
            case SyncStatus.Syncing syncing:
                ReportSyncing(syncing);
                break;
            case SyncStatus.Failed failed:
                _done.TrySetException(new InvalidOperationException(failed.Message));
                break;
            case SyncStatus.Offline:
                _done.TrySetException(new CloudException(new CloudFailure.Offline()));
                break;
            case SyncStatus.SignedOut:
                _done.TrySetException(new CloudException(new CloudFailure.NotSignedIn()));
                break;
            case SyncStatus.LocalOnly or SyncStatus.Paused:
                _done.TrySetException(new InvalidOperationException("Sync stopped before the first round finished."));
                break;
        }
    }

    private void ReportSyncing(SyncStatus.Syncing syncing)
    {
        var pending = syncing.PendingUp + syncing.PendingDown;
        _peakPending = Math.Max(_peakPending, pending);
        _progress.Report(new CloudTransferProgress(_phase, _peakPending - pending, _peakPending, syncing.BytesDone, syncing.BytesTotal));
    }
}
