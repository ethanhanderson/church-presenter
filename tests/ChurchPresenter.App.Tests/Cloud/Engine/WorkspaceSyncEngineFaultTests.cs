using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud.Engine;

/// <summary>Regression tests for faults in the middle of a round: locked files, unreadable folders, interrupted rounds, and feed faults.</summary>
[TestClass]
public sealed class WorkspaceSyncEngineFaultTests
{
    private readonly Guid _workspace = Guid.NewGuid();
    private FakeCloudServer _server = null!;
    private readonly List<Machine> _machines = [];
    private readonly List<IDisposable> _locks = [];

    [TestInitialize]
    public void Setup()
    {
        _server = new FakeCloudServer();
        _server.AddWorkspace(_workspace);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        foreach (var held in _locks)
            held.Dispose();
        foreach (var machine in _machines)
            await machine.DisposeAsync();
    }

    private Machine NewMachine(string name, ILocalSnapshotScanner? scanner = null, IConflictCopyWriter? writer = null)
    {
        var machine = new Machine(_server, _workspace, name, scanner: scanner, conflictWriter: writer);
        _machines.Add(machine);
        return machine;
    }

    private static string Tombstones(FakeCloudServer server) =>
        string.Join(",", server.Rows.Where(r => r.Deleted).Select(r => r.Path.Value));

    // ---- 1: a skipped file or an unreadable folder is not a delete ----

    [TestMethod]
    public async Task A_locked_file_that_the_scanner_skips_is_not_deleted_in_the_cloud()
    {
        var a = NewMachine("A");
        a.Write("Media/a.txt", "locked soon");
        a.Write("Media/b.txt", "free");
        await a.StartAsync();

        var held = new FileStream(a.Full("Media/a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        _locks.Add(held);
        await a.Engine.SyncNowAsync();
        await a.Engine.SyncNowAsync();

        Assert.AreEqual(string.Empty, Tombstones(_server), "a file that still exists is never committed as deleted");
        Assert.IsTrue((await a.LoadStateAsync())!.Baseline.ContainsKey(SyncPath.Parse("Media/a.txt")));
        Assert.IsInstanceOfType<SyncStatus.Idle>(a.Engine.Status);
    }

    [TestMethod]
    public async Task An_unreadable_folder_fails_the_round_and_commits_nothing()
    {
        var a = NewMachine("A");
        a.Write("Media/sub/a.txt", "inside the folder");
        a.Write("Media/b.txt", "outside");
        await a.StartAsync();

        using (DenyListing(a.Full("Media/sub")))
            await a.Engine.SyncNowAsync();

        Assert.AreEqual(string.Empty, Tombstones(_server));
        Assert.IsInstanceOfType<SyncStatus.Failed>(a.Engine.Status);
        Assert.IsTrue((await a.LoadStateAsync())!.Baseline.ContainsKey(SyncPath.Parse("Media/sub/a.txt")));
    }

    private static IDisposable DenyListing(string directory) => new DenyListingScope(directory);

    // ---- 2: an interrupted round keeps what it did ----

    [TestMethod]
    public async Task An_interrupted_round_keeps_the_baseline_of_the_uploads_that_succeeded()
    {
        var a = NewMachine("A");
        await a.StartAsync();
        a.Write("Media/a.txt", "first");
        a.Write("Media/b.txt", "second");
        _server.BeforeNextCommit = () => a.Client.IsOffline = true;

        await a.Engine.SyncNowAsync();

        Assert.IsInstanceOfType<SyncStatus.Offline>(a.Engine.Status);
        var baseline = (await a.LoadStateAsync())!.Baseline;
        Assert.IsTrue(baseline.ContainsKey(SyncPath.Parse("Media/a.txt")), "the committed upload is kept");
        Assert.IsFalse(baseline.ContainsKey(SyncPath.Parse("Media/b.txt")));

        a.Client.IsOffline = false;
        var uploads = _server.BlobUploads;
        await a.Engine.SyncNowAsync();

        Assert.AreEqual(uploads + 1, _server.BlobUploads, "only the second file is sent after the interruption");
        Assert.HasCount(2, _server.Rows);
    }

    [TestMethod]
    public async Task A_manifest_title_that_is_not_text_is_a_failed_item_not_a_crash()
    {
        var a = NewMachine("A");
        a.Write("Presentations/Song/manifest.json", "{\"presentationId\":\"abc\",\"title\":\"Song\"}");
        a.Write("Presentations/Song/slides.json", "{\"s\":1}");
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();
        a.Write("Presentations/Song/slides.json", "{\"s\":\"A\"}");
        await a.Engine.SyncNowAsync();
        b.Write("Presentations/Song/slides.json", "{\"s\":\"B\"}");
        b.Write("Presentations/Song/manifest.json", "{\"presentationId\":\"abc\",\"title\":{\"nested\":true}}");

        await b.Engine.SyncNowAsync();

        Assert.IsInstanceOfType<SyncStatus.Failed>(b.Engine.Status);
        Assert.IsEmpty(b.Engine.Conflicts);
        Assert.AreEqual("{\"s\":\"B\"}", b.Read("Presentations/Song/slides.json"));
        Assert.IsFalse(b.Files().Any(f => f.Contains("(conflict", StringComparison.Ordinal)));
    }

    // ---- 3: re-hash before each replace in a conflict ----

    [TestMethod]
    public async Task A_local_edit_after_the_conflict_copy_is_not_overwritten_without_another_copy()
    {
        var writer = new HookedConflictWriter(new ConflictCopyWriter());
        var a = NewMachine("A");
        a.Write("Media/a.txt", "start");
        await a.StartAsync();
        var b = NewMachine("B", writer: writer);
        await b.StartAsync();
        a.Write("Media/a.txt", "edit from A");
        await a.Engine.SyncNowAsync();
        b.Write("Media/a.txt", "edit from B");
        var armed = true;
        writer.AfterCopy = () =>
        {
            if (!armed)
                return;
            armed = false;
            b.Write("Media/a.txt", "edit after the copy");
        };

        await b.Engine.SyncNowAsync();

        var copies = b.Files().Where(f => f.StartsWith("Media/a (conflict", StringComparison.Ordinal)).Select(b.Read).ToList();
        CollectionAssert.Contains(copies, "edit from B");
        CollectionAssert.Contains(copies, "edit after the copy", "the edit made after the first copy is kept in a second copy");
        Assert.AreEqual("edit from A", b.Read("Media/a.txt"));
    }

    // ---- 4: feed faults ----

    [TestMethod]
    public async Task A_feed_fault_that_is_not_a_cloud_failure_does_not_break_start_or_stop()
    {
        var a = NewMachine("A");
        a.Write("Media/a.txt", "one");
        a.Client.SubscribeFault = new InvalidOperationException("socket exploded");

        await a.StartAsync();

        Assert.IsInstanceOfType<SyncStatus.Idle>(a.Engine.Status);
        Assert.HasCount(1, _server.Rows);

        a.Client.SubscribeFault = null;
        await a.Engine.StopAsync();
        await a.StartAsync();
        a.Client.DisposeFault = new InvalidOperationException("dispose exploded");

        await a.Engine.StopAsync();

        Assert.IsInstanceOfType<SyncStatus.LocalOnly>(a.Engine.Status);
    }

    // ---- 5: start and stop are serialised ----

    [TestMethod]
    public async Task Two_concurrent_starts_leave_one_subscription_and_stop_removes_it()
    {
        var a = NewMachine("A");
        a.Write("Media/a.txt", "one");

        await Task.WhenAll(a.Engine.StartAsync(a.Binding), a.Engine.StartAsync(a.Binding));

        Assert.AreEqual(1, a.Client.ActiveSubscriptions);
        await a.Engine.StopAsync();
        Assert.AreEqual(0, a.Client.ActiveSubscriptions, "no orphan loop or subscription");
    }

    // ---- 6: no temp file after a failed replace ----

    [TestMethod]
    public async Task A_failed_replace_leaves_no_temp_file_and_the_next_round_succeeds()
    {
        var a = NewMachine("A");
        a.Write("Media/a.txt", "old");
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();
        a.Write("Media/a.txt", "new from A");
        await a.Engine.SyncNowAsync();

        // A reader that allows read and write but not delete: the hash check passes and the atomic move fails.
        var held = new FileStream(b.Full("Media/a.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        _locks.Add(held);
        await b.Engine.SyncNowAsync();

        Assert.IsInstanceOfType<SyncStatus.Failed>(b.Engine.Status);
        Assert.AreEqual("old", b.Read("Media/a.txt"));
        Assert.IsFalse(b.Files().Any(f => f.EndsWith(".tmp", StringComparison.Ordinal)), "the temp file is removed");

        held.Dispose();
        await b.Engine.SyncNowAsync();

        Assert.AreEqual("new from A", b.Read("Media/a.txt"));
    }

    // ---- 7: a case collision is listed, with its own message ----

    [TestMethod]
    public async Task A_path_case_collision_on_commit_lists_the_path_and_names_the_cause()
    {
        var a = NewMachine("A");
        await a.StartAsync();
        a.Write("Media/A.txt", "upper case name");
        _server.BeforeNextCommit = () => _server.PutAsOtherDevice(_workspace, "Media/a.txt", "other device");

        await a.Engine.SyncNowAsync();

        CollectionAssert.AreEqual(new[] { "Media/A.txt" }, a.Engine.UnableToSync.Select(p => p.Value).ToArray());
        var failed = Assert.IsInstanceOfType<SyncStatus.Failed>(a.Engine.Status);
        StringAssert.Contains(failed.Message, "same name with different letter case");
        Assert.DoesNotContain("Could not download", failed.Message);
        Assert.IsFalse(_server.Rows.Any(r => r.Path.Value == "Media/A.txt"));
    }
}
