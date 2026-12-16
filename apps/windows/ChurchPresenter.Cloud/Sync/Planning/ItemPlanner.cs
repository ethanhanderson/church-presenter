using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync.Planning;

/// <summary>One action with the ordinal sort key of its path (a conflict uses the first path of its item).</summary>
internal readonly record struct KeyedAction(string Key, SyncAction Action);

/// <summary>The item rule of <see cref="SyncPlanner.Plan"/>: one conflict per item, or an edit that beats a whole-item delete.</summary>
internal static class ItemPlanner
{
    public static IEnumerable<KeyedAction> Plan(SyncItemKey item, IReadOnlyList<PathFacts> facts)
    {
        var localEdit = facts.Any(f => f.LocalEdit);
        var remoteEdit = facts.Any(f => f.RemoteEdit);
        if (localEdit && remoteEdit)
            return [ConflictFor(item, facts)];
        if (localEdit && WholeItemDeleted(facts, remoteSide: true))
            return Keyed(facts.Select(RestoreFromLocal));
        if (remoteEdit && WholeItemDeleted(facts, remoteSide: false))
            return Keyed(facts.Select(RestoreFromRemote));
        return Keyed(facts.Select(PathRules.Decide));
    }

    private static KeyedAction ConflictFor(SyncItemKey item, IReadOnlyList<PathFacts> facts)
    {
        var paths = facts.Select(f => f.Path).OrderBy(p => p.Value, StringComparer.Ordinal).ToList();
        return new KeyedAction(paths[0].Value!, new SyncAction.Conflict(item, paths));
    }

    /// <summary>The baseline holds at least one path of the item, and the chosen side deleted every one of them.</summary>
    private static bool WholeItemDeleted(IReadOnlyList<PathFacts> facts, bool remoteSide)
    {
        var known = facts.Where(f => f.Base is not null).ToList();
        return known.Count > 0 && known.All(f => remoteSide ? f.RemoteDeletedBase : f.LocalDeletedBase);
    }

    private static SyncAction? RestoreFromLocal(PathFacts f)
    {
        if (f.Local is null)
            return f.Base is not null && f.Remote is { Deleted: true } t ? new SyncAction.AdoptRemote(t) : null;
        if (f.Remote is { Deleted: false } live)
            return f.Converged ? new SyncAction.AdoptRemote(live) : null;
        return new SyncAction.Upload(f.Local, f.Remote?.Revision ?? 0);
    }

    private static SyncAction? RestoreFromRemote(PathFacts f)
    {
        var remote = f.EffectiveRemote;
        if (remote is { Deleted: false })
            return f.Converged ? new SyncAction.AdoptRemote(remote) : new SyncAction.Download(remote);
        return remote is not null && f.Local is null ? new SyncAction.AdoptRemote(remote) : null;
    }

    private static IEnumerable<KeyedAction> Keyed(IEnumerable<SyncAction?> actions) =>
        actions.OfType<SyncAction>().Select(a => new KeyedAction(KeyOf(a), a));

    private static string KeyOf(SyncAction action) => action switch
    {
        SyncAction.Upload u => u.Local.Path.Value!,
        SyncAction.Download d => d.Remote.Path.Value!,
        SyncAction.DeleteLocal d => d.Path.Value!,
        SyncAction.DeleteRemote d => d.Path.Value!,
        SyncAction.AdoptRemote a => a.Remote.Path.Value!,
        SyncAction.Conflict c => c.Paths[0].Value!,
    };
}
