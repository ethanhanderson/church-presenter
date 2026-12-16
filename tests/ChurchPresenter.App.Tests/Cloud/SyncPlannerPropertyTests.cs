using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud;

/// <summary>Seeded random inputs for <see cref="SyncPlanner.Plan"/>; no package, so every failure message carries the seed and inputs.</summary>
[TestClass]
public sealed class SyncPlannerPropertyTests
{
    private const int Cases = 3000;

    private static readonly string[] Pool =
    [
        "a.txt", "A.TXT", "Media/b.png", "Presentations/X/manifest.json", "Presentations/X/slides.json",
        "presentations/x/Slides.JSON", "Presentations/Y/slides.json", "Presentations/loose.json",
        "MachineStateLike/c", "d.tmp", "Media/~e", "Media/.f.icloud",
    ];

    private static readonly string[] Shas = ["s0", "s1", "s2", "S1"];

    private sealed record Case(
        int Seed,
        Dictionary<SyncPath, BaseEntry> B,
        Dictionary<SyncPath, FileStamp> L,
        Dictionary<SyncPath, RemoteEntry> R)
    {
        public override string ToString() =>
            $"seed={Seed}\n B=[{string.Join(", ", B.Values.Select(e => $"{e.Path}:{e.Sha256}@{e.Revision}"))}]"
            + $"\n L=[{string.Join(", ", L.Values.Select(e => $"{e.Path}:{e.Sha256}"))}]"
            + $"\n R=[{string.Join(", ", R.Values.Select(e => $"{e.Path}:{e.Sha256}@{e.Revision}{(e.Deleted ? "T" : "")}"))}]";
    }

    private static Case Generate(int seed)
    {
        var rng = new Random(seed);
        var c = new Case(seed, [], [], []);
        foreach (var name in Pool)
        {
            var path = SyncPath.Parse(name);
            if (rng.Next(3) > 0)
                c.B[path] = new BaseEntry(path, Shas[rng.Next(Shas.Length)], 1 + rng.Next(3));
            if (rng.Next(3) > 0)
                c.L[path] = new FileStamp(path, Shas[rng.Next(Shas.Length)], 1);
            if (rng.Next(3) > 0)
                c.R[path] = new RemoteEntry(path, Shas[rng.Next(Shas.Length)], 1, 1 + rng.Next(3), 1, rng.Next(4) == 0, null, DateTimeOffset.UnixEpoch);
        }

        return c;
    }

    private static IEnumerable<(Case Case, SyncPlan Plan)> AllPlans()
    {
        for (var seed = 1; seed <= Cases; seed++)
        {
            var c = Generate(seed);
            yield return (c, SyncPlanner.Plan(c.B, c.L, c.R));
        }
    }

    private static IEnumerable<SyncPath> PathsOf(SyncAction a) => a switch
    {
        SyncAction.Upload u => [u.Local.Path],
        SyncAction.Download d => [d.Remote.Path],
        SyncAction.DeleteLocal d => [d.Path],
        SyncAction.DeleteRemote d => [d.Path],
        SyncAction.AdoptRemote r => [r.Remote.Path],
        SyncAction.Conflict c => c.Paths,
    };

    [TestMethod(DisplayName = "I139 property: never DeleteLocal a path whose local sha differs from the baseline")]
    public void Never_deletes_changed_local_files()
    {
        foreach (var (c, plan) in AllPlans())
            foreach (var del in plan.Actions.OfType<SyncAction.DeleteLocal>())
            {
                Assert.IsTrue(c.L.TryGetValue(del.Path, out var local), $"DeleteLocal of a missing file {del.Path}\n{c}");
                Assert.IsTrue(c.B.TryGetValue(del.Path, out var b), $"DeleteLocal without a baseline {del.Path}\n{c}");
                Assert.IsTrue(string.Equals(local.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase), $"DeleteLocal of an edited file {del.Path}\n{c}");
            }
    }

    [TestMethod(DisplayName = "I139 property: never Upload over a moved revision except over a tombstone")]
    public void Never_uploads_over_a_moved_revision()
    {
        foreach (var (c, plan) in AllPlans())
            foreach (var up in plan.Actions.OfType<SyncAction.Upload>())
                AssertUploadIsSafe(c, up);
    }

    private static void AssertUploadIsSafe(Case c, SyncAction.Upload up)
    {
        var path = up.Local.Path;
        c.R.TryGetValue(path, out var remote);
        c.B.TryGetValue(path, out var b);
        if (remote is { Deleted: true })
        {
            Assert.AreEqual(remote.Revision, up.BaseRevision, $"Upload over a tombstone must use its revision {path}\n{c}");
            return;
        }

        Assert.IsTrue(remote is null || (b is not null && remote.Revision == b.Revision), $"Upload with R.Revision != B.Revision {path}\n{c}");
        Assert.AreEqual(b?.Revision ?? 0, up.BaseRevision, $"Upload base revision {path}\n{c}");
    }

    [TestMethod(DisplayName = "I139 property: no path is in two actions and a conflict has no other action on its item")]
    public void No_path_in_two_actions()
    {
        foreach (var (c, plan) in AllPlans())
        {
            var paths = plan.Actions.SelectMany(PathsOf).ToList();
            Assert.AreEqual(paths.Count, paths.Distinct().Count(), $"A path is in two actions: {string.Join("; ", plan.Actions)}\n{c}");

            foreach (var conflict in plan.Actions.OfType<SyncAction.Conflict>())
            {
                var itemActions = plan.Actions.Where(a => PathsOf(a).Any(p => SyncItemKey.For(p) == conflict.Item)).ToList();
                Assert.AreEqual(1, itemActions.Count, $"A conflicted item has other actions {conflict.Item}\n{c}");
            }
        }
    }

    [TestMethod(DisplayName = "I139 property: the same input gives the same plan, sorted by path")]
    public void Same_input_same_plan_and_sorted()
    {
        foreach (var (c, plan) in AllPlans())
        {
            var again = SyncPlanner.Plan(c.B, c.L, c.R);
            Assert.AreEqual(PlannerKit.Describe(plan), PlannerKit.Describe(again), $"Plan changed between runs\n{c}");

            var keys = plan.Actions.Select(a => PathsOf(a).Select(p => p.Value!).Min(StringComparer.Ordinal)!).ToList();
            CollectionAssert.AreEqual(keys.Order(StringComparer.Ordinal).ToList(), keys, $"Plan is not ordered\n{c}");
        }
    }

    [TestMethod(DisplayName = "I134 property: out-of-scope paths are never planned")]
    public void Out_of_scope_paths_never_planned()
    {
        foreach (var (c, plan) in AllPlans())
            foreach (var path in plan.Actions.SelectMany(PathsOf))
                Assert.IsTrue(SyncScope.IsSynced(path), $"Planned out-of-scope path {path}\n{c}");
    }
}
