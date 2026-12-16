using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync.Planning;

/// <summary>The per-path rule table of <see cref="SyncPlanner.Plan"/>. Called only for paths that need no item-level decision.</summary>
internal static class PathRules
{
    public static SyncAction? Decide(PathFacts f) => f.Base is null ? DecideNew(f) : DecideKnown(f);

    private static SyncAction? DecideNew(PathFacts f)
    {
        var local = f.Local;
        var remote = f.Remote;
        if (local is null)
            return remote is { Deleted: false } ? new SyncAction.Download(remote) : null;
        if (remote is not { Deleted: false })
            return new SyncAction.Upload(local, remote?.Revision ?? 0);
        return AdoptIfConverged(f, remote);
    }

    private static SyncAction? DecideKnown(PathFacts f)
    {
        var remote = f.EffectiveRemote!;
        if (f.Local is null)
            return DecideLocalDeleted(f, remote);
        return remote.Deleted ? DecideRemoteDeleted(f, remote) : DecideBothPresent(f, remote);
    }

    private static SyncAction DecideLocalDeleted(PathFacts f, RemoteEntry remote)
    {
        if (remote.Deleted)
            return new SyncAction.AdoptRemote(remote);
        if (!PathFacts.SameSha(remote.Sha256, f.Base!.Sha256))
            return new SyncAction.Download(remote);
        return f.RevisionDrift ? new SyncAction.AdoptRemote(remote) : new SyncAction.DeleteRemote(f.Path, f.Base.Revision);
    }

    private static SyncAction DecideRemoteDeleted(PathFacts f, RemoteEntry tombstone)
    {
        var local = f.Local!;
        return PathFacts.SameSha(local.Sha256, f.Base!.Sha256)
            ? new SyncAction.DeleteLocal(f.Path, tombstone.Revision)
            : new SyncAction.Upload(local, tombstone.Revision);
    }

    private static SyncAction? DecideBothPresent(PathFacts f, RemoteEntry remote)
    {
        var localSame = PathFacts.SameSha(f.Local!.Sha256, f.Base!.Sha256);
        var remoteSame = PathFacts.SameSha(remote.Sha256, f.Base.Sha256);
        if (localSame && remoteSame)
            return f.RevisionDrift ? new SyncAction.AdoptRemote(remote) : null;
        if (localSame)
            return new SyncAction.Download(remote);
        if (remoteSame)
            return f.RevisionDrift ? new SyncAction.AdoptRemote(remote) : new SyncAction.Upload(f.Local, f.Base.Revision);
        return AdoptIfConverged(f, remote);
    }

    private static SyncAction AdoptIfConverged(PathFacts f, RemoteEntry remote) =>
        f.Converged
            ? new SyncAction.AdoptRemote(remote)
            : throw new InvalidOperationException($"Both sides edited '{f.Path}'; the item rule must plan a conflict first.");
}
