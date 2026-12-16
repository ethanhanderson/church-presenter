using ChurchPresenter.Cloud.Model;
using static ChurchPresenter.App.Tests.Cloud.PlannerKit;

namespace ChurchPresenter.App.Tests.Cloud;

[TestClass]
public sealed class SyncPlannerRuleTableTests
{
    private static void Expect(SyncPlan plan, params string[] expected) =>
        CollectionAssert.AreEqual(expected, plan.Actions.Select(a => Describe(new SyncPlan([a]))).ToArray(), Describe(plan));

    // Row 1: no B, L only.
    [TestMethod(DisplayName = "I139 row 1: new local file uploads with base 0")]
    public void NoBase_LocalOnly_uploads_new()
    {
        Expect(Run(l: [L("a.txt", "s1")]), "Upload(a.txt,0)");
        Expect(Run(l: [L("b.txt", "s2")], r: []), "Upload(b.txt,0)");
        Expect(Run(l: [L("Presentations/X/s.json", "s3")]), "Upload(Presentations/X/s.json,0)");
    }

    [TestMethod(DisplayName = "I139 row 1: new local file over a tombstone uploads with the tombstone revision")]
    public void NoBase_LocalOnly_over_tombstone()
    {
        Expect(Run(l: [L("a.txt", "s1")], r: [R("a.txt", "old", 7, deleted: true)]), "Upload(a.txt,7)");
        Expect(Run(l: [L("a.txt", "s1")], r: [R("a.txt", "old", 12, deleted: true)]), "Upload(a.txt,12)");
        Expect(Run(l: [L("A.TXT", "s1")], r: [R("a.txt", "old", 3, deleted: true)]), "Upload(A.TXT,3)");
    }

    // Row 2.
    [TestMethod(DisplayName = "I139 row 2: new remote file downloads")]
    public void NoBase_RemoteOnly_downloads()
    {
        Expect(Run(r: [R("a.txt", "s1", 1)]), "Download(a.txt)");
        Expect(Run(r: [R("Media/b.png", "s2", 9)]), "Download(Media/b.png)");
        Expect(Run(r: [R("Presentations/X/s.json", "s3", 2)]), "Download(Presentations/X/s.json)");
    }

    // Row 3.
    [TestMethod(DisplayName = "I139 row 3: same new file on both sides adopts the remote")]
    public void NoBase_BothSame_adopts()
    {
        Expect(Run(l: [L("a.txt", "s1")], r: [R("a.txt", "s1", 4)]), "Adopt(a.txt)");
        Expect(Run(l: [L("a.txt", "S1")], r: [R("a.txt", "s1", 4)]), "Adopt(a.txt)");
        Expect(Run(l: [L("Presentations/X/a", "z")], r: [R("Presentations/X/a", "z", 1)]), "Adopt(Presentations/X/a)");
    }

    [TestMethod(DisplayName = "I139 row 3: different new files on both sides conflict")]
    public void NoBase_BothDifferent_conflicts()
    {
        Expect(Run(l: [L("a.txt", "s1")], r: [R("a.txt", "s2", 4)]), "Conflict(a.txt:a.txt)");
        Expect(Run(l: [L("m/b", "s1")], r: [R("m/b", "s2", 1)]), "Conflict(m/b:m/b)");
        Expect(Run(l: [L("c", "x")], r: [R("c", "y", 8)]), "Conflict(c:c)");
    }

    // Row 4.
    [TestMethod(DisplayName = "I139 row 4: nothing changed means no action")]
    public void Unchanged_everywhere_does_nothing()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: []));
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "s", 3)]));
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "S", 3)]));
    }

    // Row 5.
    [TestMethod(DisplayName = "I139 row 5: local edit uploads with the baseline revision")]
    public void LocalChanged_RemoteUnchanged_uploads()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "n")]), "Upload(a,3)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "n")], r: [R("a", "s", 3)]), "Upload(a,3)");
        Expect(Run(b: [B("a", "s", 9)], l: [L("a", "n")], r: [R("a", "s", 9)]), "Upload(a,9)");
    }

    // Row 6.
    [TestMethod(DisplayName = "I139 row 6: remote edit downloads")]
    public void LocalUnchanged_RemoteChanged_downloads()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "n", 4)]), "Download(a)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "m", 8)]), "Download(a)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "n", 3)]), "Download(a)");
    }

    // Row 7.
    [TestMethod(DisplayName = "I139 row 7: remote tombstone deletes the unchanged local file")]
    public void LocalUnchanged_RemoteTombstone_deletes_local()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "s", 4, true)]), "DeleteLocal(a,4)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "x", 9, true)]), "DeleteLocal(a,9)");
        Expect(Run(b: [B("Media/p", "s", 1)], l: [L("Media/p", "s")], r: [R("Media/p", "s", 2, true)]), "DeleteLocal(Media/p,2)");
    }

    // Row 8.
    [TestMethod(DisplayName = "I139 row 8: local delete commits a remote delete with the baseline revision")]
    public void LocalDeleted_RemoteUnchanged_deletes_remote()
    {
        Expect(Run(b: [B("a", "s", 3)]), "DeleteRemote(a,3)");
        Expect(Run(b: [B("a", "s", 3)], r: [R("a", "s", 3)]), "DeleteRemote(a,3)");
        Expect(Run(b: [B("a", "s", 11)], r: [R("a", "S", 11)]), "DeleteRemote(a,11)");
    }

    // Row 9.
    [TestMethod(DisplayName = "I139 row 9: deleted on both sides adopts the tombstone")]
    public void LocalDeleted_RemoteTombstone_adopts()
    {
        Expect(Run(b: [B("a", "s", 3)], r: [R("a", "s", 4, true)]), "Adopt(a)");
        Expect(Run(b: [B("a", "s", 3)], r: [R("a", "x", 8, true)]), "Adopt(a)");
        Expect(Run(b: [B("m/a", "s", 3)], r: [R("m/a", "s", 5, true)]), "Adopt(m/a)");
    }

    // Row 10.
    [TestMethod(DisplayName = "I139 row 10: both edited to the same content adopts")]
    public void BothChanged_same_adopts()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "n")], r: [R("a", "n", 4)]), "Adopt(a)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "N")], r: [R("a", "n", 9)]), "Adopt(a)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "q")], r: [R("a", "q", 3)]), "Adopt(a)");
    }

    [TestMethod(DisplayName = "I139 row 10: both edited to different content conflicts")]
    public void BothChanged_different_conflicts()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "n")], r: [R("a", "m", 4)]), "Conflict(a:a)");
        Expect(Run(b: [B("x/a", "s", 3)], l: [L("x/a", "n")], r: [R("x/a", "m", 5)]), "Conflict(x/a:x/a)");
        Expect(Run(b: [B("a", "s", 1)], l: [L("a", "p")], r: [R("a", "q", 2)]), "Conflict(a:a)");
    }

    // Row 11.
    [TestMethod(DisplayName = "I139 row 11: an edit beats a remote delete")]
    public void LocalChanged_RemoteTombstone_uploads_over_tombstone()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "n")], r: [R("a", "s", 4, true)]), "Upload(a,4)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "n")], r: [R("a", "s", 10, true)]), "Upload(a,10)");
        Expect(Run(b: [B("Media/a", "s", 3)], l: [L("Media/a", "n")], r: [R("Media/a", "s", 6, true)]), "Upload(Media/a,6)");
    }

    // Row 12.
    [TestMethod(DisplayName = "I139 row 12: an edit beats a local delete")]
    public void LocalDeleted_RemoteChanged_downloads()
    {
        Expect(Run(b: [B("a", "s", 3)], r: [R("a", "n", 4)]), "Download(a)");
        Expect(Run(b: [B("a", "s", 3)], r: [R("a", "m", 9)]), "Download(a)");
        Expect(Run(b: [B("Media/a", "s", 3)], r: [R("Media/a", "n", 4)]), "Download(Media/a)");
    }

    // Row 13.
    [TestMethod(DisplayName = "I139 row 13: nothing local, tombstone or absent remote means no action")]
    public void NoBase_NoLocal_tombstone_or_absent_does_nothing()
    {
        Expect(Run(r: [R("a", "s", 3, true)]));
        Expect(Run());
        Expect(Run(r: [R("a", "s", 3, true), R("b", "t", 4, true)]));
    }

    [TestMethod(DisplayName = "I139 revision drift: adopt first, then the upload or delete next round")]
    public void Revision_drift_adopts_before_upload_or_delete()
    {
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "s")], r: [R("a", "s", 5)]), "Adopt(a)");
        Expect(Run(b: [B("a", "s", 3)], l: [L("a", "n")], r: [R("a", "s", 5)]), "Adopt(a)");
        Expect(Run(b: [B("a", "s", 3)], r: [R("a", "s", 5)]), "Adopt(a)");
        Expect(Run(b: [B("a", "s", 5)], l: [L("a", "n")], r: [R("a", "s", 3)]), "Adopt(a)");
    }

    [TestMethod(DisplayName = "I139 item rule: an edit on each side in one presentation folder is one conflict")]
    public void Item_conflict_covers_the_folder()
    {
        var b = new[] { B("Presentations/X/manifest.json", "m", 1), B("Presentations/X/slides.json", "s", 1) };
        var l = new[] { L("Presentations/X/manifest.json", "m2"), L("Presentations/X/slides.json", "s") };
        var r = new[] { R("Presentations/X/manifest.json", "m", 1), R("Presentations/X/slides.json", "s2", 2) };

        Expect(Run(b, l, r), "Conflict(Presentations/X:Presentations/X/manifest.json,Presentations/X/slides.json)");
    }

    [TestMethod(DisplayName = "I139 item rule: a new file on each side in one folder conflicts and lists every path")]
    public void Item_conflict_lists_new_paths_from_all_sides()
    {
        var b = new[] { B("Presentations/X/a", "a", 1) };
        var l = new[] { L("Presentations/X/a", "a"), L("Presentations/X/l", "1") };
        var r = new[] { R("Presentations/X/a", "a", 1), R("Presentations/X/r", "2", 2), R("Presentations/X/t", "3", 3, true) };

        Expect(Run(b, l, r), "Conflict(Presentations/X:Presentations/X/a,Presentations/X/l,Presentations/X/r,Presentations/X/t)");
    }

    [TestMethod(DisplayName = "I139 item rule: other folders and files stay independent of a conflicted item")]
    public void Item_conflict_leaves_other_items_alone()
    {
        var plan = Run(
            b: [B("Presentations/X/a", "a", 1), B("Presentations/X/b", "b", 1), B("Presentations/Y/a", "a", 1)],
            l: [L("Presentations/X/a", "a2"), L("Presentations/X/b", "b"), L("Presentations/Y/a", "a2")],
            r: [R("Presentations/X/a", "a", 1), R("Presentations/X/b", "b2", 2), R("Presentations/Y/a", "a", 1)]);

        Expect(plan, "Conflict(Presentations/X:Presentations/X/a,Presentations/X/b)", "Upload(Presentations/Y/a,1)");
    }

    [TestMethod(DisplayName = "I139 item rule: a local edit and a remote edit of different folders do not conflict")]
    public void Item_edits_in_different_items_do_not_conflict()
    {
        var plan = Run(
            b: [B("Presentations/X/a", "a", 1), B("Presentations/Y/a", "a", 1)],
            l: [L("Presentations/X/a", "a2"), L("Presentations/Y/a", "a")],
            r: [R("Presentations/X/a", "a", 1), R("Presentations/Y/a", "a2", 2)]);

        Expect(plan, "Upload(Presentations/X/a,1)", "Download(Presentations/Y/a)");
    }

    [TestMethod(DisplayName = "I139 edit beats delete: whole folder deleted remotely, one file edited locally, restores every local file")]
    public void Edit_beats_whole_item_remote_delete()
    {
        var b = new[] { B("Presentations/X/a", "a", 1), B("Presentations/X/b", "b", 2) };
        var l = new[] { L("Presentations/X/a", "a2"), L("Presentations/X/b", "b") };
        var r = new[] { R("Presentations/X/a", "a", 5, true), R("Presentations/X/b", "b", 6, true) };

        Expect(Run(b, l, r), "Upload(Presentations/X/a,5)", "Upload(Presentations/X/b,6)");
    }

    [TestMethod(DisplayName = "I139 edit beats delete: whole folder deleted locally, one file edited remotely, restores every remote file")]
    public void Edit_beats_whole_item_local_delete()
    {
        var b = new[] { B("Presentations/X/a", "a", 1), B("Presentations/X/b", "b", 2) };
        var r = new[] { R("Presentations/X/a", "a2", 3) };

        Expect(Run(b, [], r), "Download(Presentations/X/a)", "Download(Presentations/X/b)");
    }

    [TestMethod(DisplayName = "I139 edit beats delete: a whole-item delete drops the baseline of files the editing side no longer has")]
    public void Edit_beats_whole_item_delete_adopts_missing_tombstones()
    {
        var b = new[] { B("Presentations/X/a", "a", 1), B("Presentations/X/b", "b", 2) };
        var l = new[] { L("Presentations/X/a", "a2") };
        var r = new[] { R("Presentations/X/a", "a", 5, true), R("Presentations/X/b", "b", 6, true) };

        Expect(Run(b, l, r), "Upload(Presentations/X/a,5)", "Adopt(Presentations/X/b)");
    }

    [TestMethod(DisplayName = "I139 a partial remote delete is not a whole-item delete")]
    public void Partial_remote_delete_plans_per_path()
    {
        var b = new[] { B("Presentations/X/a", "a", 1), B("Presentations/X/b", "b", 2) };
        var l = new[] { L("Presentations/X/a", "a2"), L("Presentations/X/b", "b") };
        var r = new[] { R("Presentations/X/b", "b", 6, true) };

        Expect(Run(b, l, r), "Upload(Presentations/X/a,1)", "DeleteLocal(Presentations/X/b,6)");
    }

    [TestMethod(DisplayName = "I134 paths out of scope are ignored in all three maps")]
    public void Out_of_scope_paths_are_ignored()
    {
        var plan = Run(
            b: [B("a.tmp", "s", 1)],
            l: [L("~x", "s"), L("Media/.p.icloud", "s")],
            r: [R("b.tmp", "s", 1), R("Media/~t/a", "s", 2)]);

        Expect(plan);
    }

    [TestMethod(DisplayName = "I139 actions are sorted by path (ordinal) and each path appears once")]
    public void Plan_is_ordered_by_path()
    {
        var plan = Run(
            b: [B("m", "s", 1), B("b", "s", 1)],
            l: [L("z", "1"), L("m", "s"), L("a", "2")],
            r: [R("Presentations/X/q", "3", 1), R("m", "s", 1)]);

        Expect(plan, "Download(Presentations/X/q)", "Upload(a,0)", "DeleteRemote(b,1)", "Upload(z,0)");
    }

    [TestMethod(DisplayName = "I139 the same input gives the same plan")]
    public void Plan_is_deterministic()
    {
        var b = new[] { B("a", "s", 1), B("Presentations/X/a", "a", 1) };
        var l = new[] { L("a", "n"), L("Presentations/X/a", "a2"), L("new", "z") };
        var r = new[] { R("Presentations/X/a", "a3", 2), R("a", "s", 1) };

        Assert.AreEqual(Describe(Run(b, l, r)), Describe(Run(b, l, r)));
        Assert.AreEqual(Describe(Run(b, l, r)), Describe(Run(b.Reverse().ToArray(), l.Reverse().ToArray(), r.Reverse().ToArray())));
    }

    [TestMethod(DisplayName = "I139 a Conflict sits at the position of its item's first path")]
    public void Conflict_position_is_first_path_of_item()
    {
        var plan = Run(
            b: [B("Presentations/X/b", "b", 1)],
            l: [L("Presentations/X/b", "b2"), L("Presentations/X/c", "c")],
            r: [R("Presentations/X/b", "b3", 2), R("Media/a", "m", 1), R("zz", "z", 1)]);

        Expect(plan, "Download(Media/a)", "Conflict(Presentations/X:Presentations/X/b,Presentations/X/c)", "Download(zz)");
    }

    [TestMethod(DisplayName = "I139 Plan rejects null maps")]
    public void Plan_rejects_null()
    {
        var empty = new Dictionary<SyncPath, BaseEntry>();
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            ChurchPresenter.Cloud.Sync.SyncPlanner.Plan(null!, new Dictionary<SyncPath, FileStamp>(), new Dictionary<SyncPath, RemoteEntry>()));
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            ChurchPresenter.Cloud.Sync.SyncPlanner.Plan(empty, null!, new Dictionary<SyncPath, RemoteEntry>()));
    }
}
