using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync.Planning;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>The pure three-way decision: baseline, local scan, and remote rows in; a plan out.</summary>
public static class SyncPlanner
{
    /// <summary>Plans one sync round.</summary>
    /// <remarks>
    /// Requires: the three maps are keyed by the path inside each value; no key is <c>default</c>. <c>remote</c> is the engine's merged view:
    /// the baseline as remote rows, overlaid with the rows pulled since the last cursor (newest per path, tombstones included). A baseline row
    /// made into a remote row has Size 0, ChangeSeq 0, no device, and its baseline sha256 and revision; a download needs only the sha256.
    /// Paths for which <see cref="SyncScope.IsSynced"/> is false are ignored in all three maps.
    /// <para>Definitions. B = baseline entry, L = local file, R = remote row. "R absent" with B present means R is unchanged (R = B).
    /// Compare sha256 before revision. L is unchanged when L.Sha256 equals B.Sha256 and deleted when there is no L. R is unchanged when
    /// R is live and R.Sha256 equals B.Sha256; if its revision differs, only the revision moved ("revision drift"). R is deleted when R is a
    /// tombstone. A path where L and R both have the same sha256, or are both deleted, is converged: it counts as changed on neither side.</para>
    /// <para>Per-path rule table:</para>
    /// <list type="bullet">
    /// <item>no B, L only (R absent or tombstone): Upload(L, R.Revision of the tombstone, else 0).</item>
    /// <item>no B, R live only: Download(R).</item>
    /// <item>no B, L and R live: same sha256 gives AdoptRemote(R); different gives Conflict.</item>
    /// <item>B, L unchanged, R unchanged: no action; with revision drift, AdoptRemote(R) (baseline revision only).</item>
    /// <item>B, L changed, R unchanged: Upload(L, B.Revision); with revision drift, AdoptRemote(R) this round and the Upload next round
    /// (an Upload never goes out over a moved revision, except over a tombstone).</item>
    /// <item>B, L unchanged, R changed and live: Download(R).</item>
    /// <item>B, L unchanged, R tombstone: DeleteLocal(path, R.Revision).</item>
    /// <item>B, L deleted, R unchanged: DeleteRemote(path, B.Revision); with revision drift, AdoptRemote(R) first, then the delete next round.</item>
    /// <item>B, L deleted, R tombstone: AdoptRemote(R); the baseline entry is dropped.</item>
    /// <item>B, L changed, R changed and live: same sha256 gives AdoptRemote(R); different gives Conflict.</item>
    /// <item>B, L changed, R tombstone: Upload(L, R.Revision). An edit beats a delete.</item>
    /// <item>B, L deleted, R changed and live: Download(R). An edit beats a delete.</item>
    /// <item>no B, no L, R tombstone or absent: no action.</item>
    /// </list>
    /// <para>Item rule (the item is the conflict unit). If L changed any path of one <see cref="SyncItemKey"/> and R changed any path of the
    /// same item (content-wise, after the definitions above), the plan holds exactly one <see cref="SyncAction.Conflict"/> for the item
    /// (Paths = every in-scope path of the item in B, L, or R, ordinal order) and no other action for any file of that item (I139).
    /// Exception: if one side deleted the whole item (every path the baseline holds for it) and the other side changed any path, the edit
    /// wins for the whole item: every path of the item that exists on the editing side is restored from it (Upload with base R.Revision of the
    /// tombstone, or Download), and no Conflict is planned.</para>
    /// Ensures: never DeleteLocal a path whose local sha256 differs from B; never Upload when R.Revision differs from B.Revision, except over
    /// a tombstone (I139); never plans a path out of scope; no path appears in two actions; actions sorted by path (ordinal), a Conflict at the
    /// position of its item's first path; the same input gives the same plan. Does no I/O and reads no clock.
    /// </remarks>
    public static SyncPlan Plan(
        IReadOnlyDictionary<SyncPath, BaseEntry> baseline,
        IReadOnlyDictionary<SyncPath, FileStamp> local,
        IReadOnlyDictionary<SyncPath, RemoteEntry> remote)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(remote);

        var facts = new Dictionary<SyncPath, PathFacts>();
        foreach (var (path, entry) in baseline.Where(p => SyncScope.IsSynced(p.Key)))
            FactsFor(facts, path).Base = entry;
        foreach (var (path, stamp) in local.Where(p => SyncScope.IsSynced(p.Key)))
            FactsFor(facts, path).Local = stamp;
        foreach (var (path, row) in remote.Where(p => SyncScope.IsSynced(p.Key)))
            FactsFor(facts, path).Remote = row;

        var actions = facts.Values
            .GroupBy(f => SyncItemKey.For(f.Path))
            .SelectMany(g => ItemPlanner.Plan(g.Key, g.ToList()))
            .OrderBy(a => a.Key, StringComparer.Ordinal)
            .Select(a => a.Action)
            .ToList();
        return new SyncPlan(actions);
    }

    private static PathFacts FactsFor(Dictionary<SyncPath, PathFacts> facts, SyncPath path)
    {
        if (!facts.TryGetValue(path, out var found))
        {
            found = new PathFacts(path);
            facts[path] = found;
        }

        return found;
    }
}
