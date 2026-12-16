using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>One pass of a round: pull, merge, scan, plan, apply (I138, I139). Holds no state between passes.</summary>
internal sealed class SyncRound(
    RoundContext context,
    ICloudFileApi files,
    ILocalSnapshotScanner scanner,
    IConflictCopyWriter conflictWriter,
    Func<CancellationToken, Task<bool>> workspaceExists)
{
    /// <summary>The state of the pass in progress, so a caller can keep what an interrupted pass already applied.</summary>
    public RoundState? Partial { get; private set; }

    public async Task<RoundResult> RunAsync(
        SyncState state,
        IReadOnlyDictionary<SyncPath, string> unableToSync,
        Action<SyncStatus> report,
        CancellationToken cancellationToken)
    {
        var (delta, pulledCursor) = await RemoteMap.PullAsync(files, context.WorkspaceId, state.Cursor, cancellationToken).ConfigureAwait(false);
        if (delta.Count == 0 && !await workspaceExists(cancellationToken).ConfigureAwait(false))
            throw new WorkspaceVanishedException();

        var remote = RemoteMap.Merge(state.Baseline, delta);
        var scan = await scanner.ScanAsync(context.Root, cancellationToken).ConfigureAwait(false);
        var plan = SyncPlanner.Plan(state.Baseline, scan, remote);

        var round = new RoundState(new Dictionary<SyncPath, BaseEntry>(state.Baseline)) { UnableToSync = Prune(unableToSync, scan) };
        Partial = round;
        var up = plan.Actions.Count(a => a is SyncAction.Upload or SyncAction.DeleteRemote);
        var down = plan.Actions.Count(a => a is SyncAction.Download or SyncAction.DeleteLocal or SyncAction.Conflict);
        report(new SyncStatus.Syncing(up, down, 0, 0));

        var applier = new ActionApplier(context, files, conflictWriter, scan, remote, round);
        await applier.ApplyAsync(plan, cancellationToken).ConfigureAwait(false);

        // The cursor is held when an item was skipped, refused, or failed: the delta is pulled again, which is harmless (a row equal to the baseline plans nothing).
        var cursor = round.NeedsRetry || round.Failures.Count > 0 ? state.Cursor : pulledCursor;
        return new RoundResult(round, cursor, up, down);
    }

    /// <summary>Keeps a refused path while the file still has the refused sha256, or (a case collision, empty value) while the path exists.</summary>
    private static Dictionary<SyncPath, string> Prune(IReadOnlyDictionary<SyncPath, string> unableToSync, IReadOnlyDictionary<SyncPath, FileStamp> scan) =>
        unableToSync
            .Where(p => scan.TryGetValue(p.Key, out var stamp) && (p.Value.Length == 0 || string.Equals(stamp.Sha256, p.Value, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(p => p.Key, p => p.Value);
}
