using System.Diagnostics;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Sync.Engine;
using ChurchPresenter.Models.Content;

namespace ChurchPresenter.App.Tests.Cloud.Engine;

/// <summary>
/// The engine contract (I138 to I141, C711) on real temp content roots with the real state store, scanner, conflict writer, and planner.
/// The fake server and clock stand in for the network and time. Rounds run through <c>SyncNowAsync</c>; no test waits on real time.
/// </summary>
[TestClass]
public sealed class WorkspaceSyncEngineTests
{
    private const string Manifest = "{\"formatVersion\":1,\"presentationId\":\"abc\",\"title\":\"Song\"}";

    private readonly Guid _workspace = Guid.NewGuid();
    private FakeCloudServer _server = null!;
    private readonly List<Machine> _machines = [];

    [TestInitialize]
    public void Setup()
    {
        _server = new FakeCloudServer();
        _server.AddWorkspace(_workspace);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        foreach (var machine in _machines)
            await machine.DisposeAsync();
    }

    private Machine NewMachine(string name, ILocalSnapshotScanner? scanner = null)
    {
        var machine = new Machine(_server, _workspace, name, scanner: scanner);
        _machines.Add(machine);
        return machine;
    }

    private static void SeedSong(Machine m)
    {
        m.Write("Presentations/Song/manifest.json", Manifest);
        m.Write("Presentations/Song/slides.json", "{\"slides\":[\"one\"]}");
        m.Write("Media/a.txt", "media bytes");
    }

    /// <summary>Polls a condition by yielding (no real-time wait for an outcome); fails after a generous cap.</summary>
    private static async Task EventuallyAsync(Func<bool> condition, Func<string> what)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.IsLessThan(10_000, watch.ElapsedMilliseconds, "Timed out: " + what());
            await Task.Yield();
        }
    }

    // ---- first sync, second machine ----

    [TestMethod]
    public async Task First_sync_uploads_every_synced_file_and_leaves_MachineState_alone()
    {
        var a = NewMachine("A");
        SeedSong(a);
        a.Write("MachineState/Settings.json", "{\"local\":true}");
        var before = File.GetLastWriteTimeUtc(a.Full("MachineState/Settings.json"));

        await a.StartAsync();

        var paths = _server.Rows.Select(r => r.Path.Value).ToArray();
        CollectionAssert.AreEqual(new[] { "Media/a.txt", "Presentations/Song/manifest.json", "Presentations/Song/slides.json" }, paths);
        Assert.IsTrue(_server.Rows.All(r => !r.Deleted && _server.HasBlob(r.Sha256)));
        Assert.IsInstanceOfType<SyncStatus.Idle>(a.Engine.Status);
        Assert.AreEqual(before, File.GetLastWriteTimeUtc(a.Full("MachineState/Settings.json")));
        Assert.AreEqual("{\"local\":true}", a.Read("MachineState/Settings.json"));

        var state = await a.LoadStateAsync();
        Assert.IsNotNull(state);
        Assert.HasCount(3, state.Baseline);
        Assert.AreEqual(0, state.Cursor, "the cursor comes only from a pull, never from a commit result");

        await a.Engine.SyncNowAsync();

        Assert.AreEqual(_server.LatestSeq, (await a.LoadStateAsync())!.Cursor);
    }

    [TestMethod]
    public async Task A_second_machine_downloads_everything_and_publishes_content_changes()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B");

        await b.StartAsync();

        CollectionAssert.AreEqual(a.Files().Where(f => !f.StartsWith("MachineState", StringComparison.Ordinal)).ToArray(), b.Files().ToArray());
        Assert.AreEqual(Manifest, b.Read("Presentations/Song/manifest.json"));
        Assert.IsFalse(b.Files().Any(f => f.EndsWith(".tmp", StringComparison.Ordinal)));
        Assert.IsFalse(Directory.Exists(b.Full("MachineState")), "the engine writes SyncState.json only under the machine-state folder, never in the content root");
        Assert.IsTrue(File.Exists(Path.Combine(b.MachineState, "Cloud", _workspace.ToString("D"), "SyncState.json")));
        Assert.IsTrue(b.Events.Any(e => e.Kind == ContentChangeKind.PresentationChanged && e.SubjectId == b.Full("Presentations/Song")));
        Assert.IsTrue(b.Events.Any(e => e.Kind == ContentChangeKind.CatalogRefreshed));
        Assert.IsEmpty(a.Events.Where(e => e.Kind == ContentChangeKind.PresentationChanged), "an upload changes no local file, so it publishes nothing");
    }

    [TestMethod]
    public async Task An_edit_on_A_reaches_B_after_a_feed_message()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();
        Assert.IsTrue(b.Client.IsSubscribed);

        a.Write("Media/a.txt", "media bytes, edited on A");
        var roundsBefore = b.Engine.RoundsCompleted;
        await a.Engine.SyncNowAsync();
        await b.Client.EmitChangeAsync();
        await EventuallyAsync(() => b.Time.HasTimerDueWithin(TimeSpan.FromSeconds(1)), () => "the debounce timer");
        b.Time.Advance(TimeSpan.FromMilliseconds(500));

        await EventuallyAsync(() => b.Engine.RoundsCompleted > roundsBefore, () => "the round that the feed message scheduled");
        Assert.AreEqual("media bytes, edited on A", b.Read("Media/a.txt"));
        Assert.IsInstanceOfType<SyncStatus.Idle>(b.Engine.Status);
    }

    // ---- local edit trigger ----

    private static void Publish(Machine m, string subject, string? source = null) =>
        m.Bus.Publish(new ContentChangeEvent { Kind = ContentChangeKind.PresentationUpdated, SubjectId = subject, Source = source });

    [TestMethod]
    public async Task A_local_edit_starts_a_round_after_a_two_second_debounce_that_coalesces_a_burst()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var roundsBefore = a.Engine.RoundsCompleted;

        a.Write("Media/a.txt", "edited locally");
        Publish(a, "Media/a.txt");
        Publish(a, a.Full("Media/a.txt"));
        Publish(a, "Media/a.txt");
        await EventuallyAsync(() => a.Time.HasTimerDueWithin(TimeSpan.FromSeconds(2)) && !a.Time.HasTimerDueWithin(TimeSpan.FromMilliseconds(1999)), () => "the 2 second debounce timer");
        a.Time.Advance(TimeSpan.FromMilliseconds(1999));
        Assert.AreEqual(roundsBefore, a.Engine.RoundsCompleted, "no round before the debounce ends");
        a.Time.Advance(TimeSpan.FromMilliseconds(1));
        await EventuallyAsync(() => a.Engine.RoundsCompleted > roundsBefore, () => "the round after the local edit");

        Assert.AreEqual(1, a.Engine.RoundsCompleted - roundsBefore, "a burst of events makes one round");
        Assert.AreEqual(FakeCloudServer.Sha("edited locally"), _server.Rows.Single(r => r.Path.Value == "Media/a.txt").Sha256);
    }

    [TestMethod]
    public async Task Events_for_paths_out_of_scope_or_from_the_engine_itself_start_no_round()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();

        Publish(a, "MachineState/Settings.json");
        Publish(a, Path.Combine(Path.GetTempPath(), "somewhere", "else.json"));
        Publish(a, "Media/~lock.tmp");
        Publish(a, "Media/a.txt", ChangePublisher.Source);

        Assert.AreEqual(0, a.Engine.LocalTriggerCount);
    }

    [TestMethod]
    public async Task Download_cycles_with_watcher_echoes_keep_the_round_count_bounded_and_upload_nothing()
    {
        const int cycles = 5;
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();
        var seqBefore = _server.LatestSeq;
        var roundsBefore = b.Engine.RoundsCompleted;

        for (var i = 1; i <= cycles; i++)
        {
            a.Write("Media/a.txt", $"edit number {i} from A");
            await a.Engine.SyncNowAsync();
            var expected = b.Engine.RoundsCompleted + 1;
            await b.Client.EmitChangeAsync();
            await EventuallyAsync(() => b.Time.HasTimerDueWithin(TimeSpan.FromSeconds(1)), () => "the feed debounce timer");
            b.Time.Advance(TimeSpan.FromMilliseconds(500));
            await EventuallyAsync(() => b.Engine.RoundsCompleted >= expected, () => "the download round");

            // The root watcher reports B's own download: one extra round, which must find nothing to do.
            expected = b.Engine.RoundsCompleted + 1;
            Publish(b, "Media/a.txt");
            await EventuallyAsync(() => b.Time.HasTimerDueWithin(TimeSpan.FromSeconds(2)), () => "the local debounce timer");
            b.Time.Advance(TimeSpan.FromSeconds(2));
            await EventuallyAsync(() => b.Engine.RoundsCompleted >= expected, () => "the echo round");
        }

        Assert.AreEqual(roundsBefore + (2 * cycles), b.Engine.RoundsCompleted, "exactly one round per feed message and one per echo: no loop");
        Assert.AreEqual(cycles, _server.LatestSeq - seqBefore, "B committed nothing; only A's edits are on the server");
        Assert.AreEqual($"edit number {cycles} from A", b.Read("Media/a.txt"));
        Assert.AreEqual(0, b.Engine.LocalTriggerCount - cycles, "the engine's own bus events never counted as local edits");
        Assert.IsEmpty(b.Engine.Conflicts);
    }

    // ---- conflicts, edit and delete ----

    [TestMethod]
    public async Task An_offline_edit_on_both_machines_keeps_one_conflict_copy_and_both_converge()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();

        b.Client.IsOffline = true;
        a.Write("Presentations/Song/slides.json", "{\"slides\":[\"edited on A\"]}");
        b.Write("Presentations/Song/slides.json", "{\"slides\":[\"edited on B\"]}");
        await b.Engine.SyncNowAsync();
        Assert.IsInstanceOfType<SyncStatus.Offline>(b.Engine.Status);
        await a.Engine.SyncNowAsync();
        b.Client.IsOffline = false;

        await b.Engine.SyncNowAsync();
        await b.Engine.SyncNowAsync();
        await a.Engine.SyncNowAsync();

        Assert.HasCount(1, b.Engine.Conflicts);
        var copyFolder = b.Engine.Conflicts[0].ConflictCopyPath.Value!;
        StringAssert.Contains(copyFolder, "(conflict, B, 2026-11-14 09-00)");
        Assert.AreEqual("{\"slides\":[\"edited on A\"]}", b.Read("Presentations/Song/slides.json"));
        Assert.AreEqual("{\"slides\":[\"edited on B\"]}", b.Read(copyFolder + "/slides.json"));
        CollectionAssert.AreEqual(a.Files().Where(f => !f.StartsWith("MachineState", StringComparison.Ordinal)).ToArray(), b.Files().ToArray());
        foreach (var file in b.Files())
            Assert.AreEqual(b.Read(file), a.Read(file), file);
        Assert.AreEqual(1, b.Files().Count(f => f.EndsWith("/manifest.json", StringComparison.Ordinal) && f.Contains("(conflict", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task An_edit_beats_a_delete_and_the_deleting_machine_gets_the_file_back()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();

        a.Delete("Media/a.txt");
        await a.Engine.SyncNowAsync();
        b.Write("Media/a.txt", "edited by B after A deleted it");
        await b.Engine.SyncNowAsync();
        await a.Engine.SyncNowAsync();

        Assert.IsFalse(_server.Rows.Single(r => r.Path.Value == "Media/a.txt").Deleted);
        Assert.AreEqual("edited by B after A deleted it", a.Read("Media/a.txt"));
        Assert.IsEmpty(b.Engine.Conflicts);
    }

    [TestMethod]
    public async Task A_remote_delete_moves_the_local_file_to_cloud_trash()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();

        a.Delete("Media/a.txt");
        await a.Engine.SyncNowAsync();
        await b.Engine.SyncNowAsync();

        Assert.IsFalse(b.Exists("Media/a.txt"));
        var trashed = Directory.EnumerateFiles(b.Full(".cloud-trash"), "a.txt", SearchOption.AllDirectories).Single();
        Assert.AreEqual("media bytes", File.ReadAllText(trashed));
        Assert.IsFalse(Directory.Exists(b.Full("Media")), "an emptied folder is removed");
    }

    [TestMethod]
    public async Task A_refused_commit_pulls_again_and_loses_no_data()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        a.Write("Media/a.txt", "A edit");
        _server.BeforeNextCommit = () => _server.PutAsOtherDevice(_workspace, "Media/a.txt", "other device edit");

        await a.Engine.SyncNowAsync();

        Assert.AreEqual("other device edit", a.Read("Media/a.txt"));
        Assert.IsTrue(a.Files().Any(f => f.StartsWith("Media/a (conflict", StringComparison.Ordinal) && a.Read(f) == "A edit"));
        Assert.HasCount(1, a.Engine.Conflicts);
        var state = await a.LoadStateAsync();
        Assert.AreEqual(_server.LatestSeq, state!.Cursor, "the cursor comes from the pull, after the re-pull");
    }

    [TestMethod]
    public async Task A_blob_missing_on_commit_is_uploaded_once_more()
    {
        var a = NewMachine("A");
        a.Write("Media/a.txt", "needs two uploads");
        _server.EvictNextUploadedBlob = true;

        await a.StartAsync();

        Assert.AreEqual(2, _server.BlobUploads);
        Assert.HasCount(1, _server.Rows);
        Assert.IsInstanceOfType<SyncStatus.Idle>(a.Engine.Status);
    }

    // ---- pause ----

    [TestMethod]
    public async Task Pause_blocks_rounds_persists_and_expires_by_itself()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        _server.PutAsOtherDevice(_workspace, "Media/b.txt", "from another device");

        var now = a.Time.GetUtcNow();
        await a.Engine.PauseAsync(PauseDuration.OneHour, now);
        await a.Engine.SyncNowAsync();

        Assert.AreEqual(new SyncStatus.Paused(now.AddHours(1)), a.Engine.Status);
        Assert.IsFalse(a.Exists("Media/b.txt"));
        Assert.AreEqual(now.AddHours(1), (await a.LoadStateAsync())!.PausedUntil);

        a.Time.Advance(TimeSpan.FromMinutes(61));
        await a.Engine.SyncNowAsync();

        Assert.AreEqual("from another device", a.Read("Media/b.txt"));
        Assert.IsInstanceOfType<SyncStatus.Idle>(a.Engine.Status);
        Assert.IsNull((await a.LoadStateAsync())!.PausedUntil);
    }

    [TestMethod]
    public async Task Pause_until_end_of_day_ends_at_the_next_local_midnight_and_resume_runs_a_round()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        _server.PutAsOtherDevice(_workspace, "Media/b.txt", "from another device");

        await a.Engine.PauseAsync(PauseDuration.UntilEndOfDay, a.Time.GetUtcNow());

        Assert.AreEqual(new SyncStatus.Paused(new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero)), a.Engine.Status);

        await a.Engine.ResumeAsync();

        Assert.AreEqual("from another device", a.Read("Media/b.txt"));
        Assert.IsNull((await a.LoadStateAsync())!.PausedUntil);
    }

    // ---- safety ----

    [TestMethod]
    public async Task A_local_edit_between_scan_and_apply_is_not_overwritten()
    {
        var hooked = new HookedScanner(new LocalSnapshotScanner());
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B", hooked);
        await b.StartAsync();
        a.Write("Media/a.txt", "remote edit from A");
        await a.Engine.SyncNowAsync();

        var armed = true;
        hooked.AfterScan = () =>
        {
            if (!armed)
                return;
            armed = false;
            b.Write("Media/a.txt", "late local edit on B");
        };
        await b.Engine.SyncNowAsync();

        // Pass 1 skipped the download because the file changed after the scan. Pass 2 saw a true conflict (both sides edited),
        // so the late edit lives on in a conflict copy. A silent overwrite would leave no conflict and no copy.
        Assert.HasCount(1, b.Engine.Conflicts);
        Assert.AreEqual("late local edit on B", b.Read(b.Engine.Conflicts[0].ConflictCopyPath.Value!));
        Assert.AreEqual("remote edit from A", b.Read("Media/a.txt"));
        Assert.IsFalse(b.Files().Any(f => f.EndsWith(".tmp", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task A_download_whose_bytes_do_not_match_the_sha256_writes_nothing_and_the_round_goes_on()
    {
        var a = NewMachine("A");
        a.Write("Media/bad.txt", "will be corrupted on the server");
        a.Write("Media/good.txt", "fine");
        await a.StartAsync();
        _server.CorruptBlob(FakeCloudServer.Sha("will be corrupted on the server"));
        var b = NewMachine("B");

        await b.StartAsync();

        Assert.IsFalse(b.Exists("Media/bad.txt"));
        Assert.AreEqual("fine", b.Read("Media/good.txt"));
        Assert.IsFalse(b.Files().Any(f => f.EndsWith(".tmp", StringComparison.Ordinal)));
        var failed = Assert.IsInstanceOfType<SyncStatus.Failed>(b.Engine.Status);
        StringAssert.Contains(failed.Message, "Media/bad.txt");
        Assert.DoesNotContain("Exception", failed.Message);
        Assert.DoesNotContain("http", failed.Message);
        var state = await b.LoadStateAsync();
        Assert.IsFalse(state!.Baseline.ContainsKey(SyncPath.Parse("Media/bad.txt")));
        Assert.AreEqual(0, state.Cursor, "the cursor is held while an item failed");
    }

    [TestMethod]
    public async Task A_malformed_manifest_in_a_conflict_is_reported_and_not_downloaded_over()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var b = NewMachine("B");
        await b.StartAsync();

        a.Write("Presentations/Song/slides.json", "{\"slides\":[\"A\"]}");
        await a.Engine.SyncNowAsync();
        b.Write("Presentations/Song/slides.json", "{\"slides\":[\"B\"]}");
        b.Write("Presentations/Song/manifest.json", "not json at all");
        await b.Engine.SyncNowAsync();

        Assert.AreEqual("{\"slides\":[\"B\"]}", b.Read("Presentations/Song/slides.json"));
        Assert.AreEqual("not json at all", b.Read("Presentations/Song/manifest.json"));
        Assert.IsEmpty(b.Engine.Conflicts);
        Assert.IsInstanceOfType<SyncStatus.Failed>(b.Engine.Status);
    }

    // ---- limits ----

    [TestMethod]
    public async Task A_file_above_the_cloud_limit_is_listed_skipped_and_retried_only_after_it_changes()
    {
        _server.MaxBlobBytes = 20;
        var a = NewMachine("A");
        a.Write("Media/small.txt", "small");
        a.Write("Media/big.bin", new string('x', 100));

        await a.StartAsync();

        CollectionAssert.AreEqual(new[] { "Media/big.bin" }, a.Engine.UnableToSync.Select(p => p.Value).ToArray());
        CollectionAssert.AreEqual(new[] { "Media/small.txt" }, _server.Rows.Select(r => r.Path.Value).ToArray());
        Assert.IsInstanceOfType<SyncStatus.Idle>(a.Engine.Status, "a too-large file does not fail the round");
        Assert.IsFalse((await a.LoadStateAsync())!.Baseline.ContainsKey(SyncPath.Parse("Media/big.bin")));

        var uploads = _server.BlobUploads;
        await a.Engine.SyncNowAsync();
        Assert.AreEqual(uploads, _server.BlobUploads, "the refused sha256 is not sent again");

        a.Write("Media/big.bin", "now small");
        await a.Engine.SyncNowAsync();

        Assert.IsEmpty(a.Engine.UnableToSync);
        Assert.IsTrue(_server.Rows.Any(r => r.Path.Value == "Media/big.bin"));
    }

    // ---- vanished workspace, stop ----

    [TestMethod]
    public async Task A_vanished_workspace_stops_the_engine_removes_the_binding_and_keeps_every_file()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        var filesBefore = a.Files();

        _server.RemoveWorkspace(_workspace);
        await a.Engine.SyncNowAsync();

        Assert.IsInstanceOfType<SyncStatus.LocalOnly>(a.Engine.Status);
        Assert.HasCount(1, a.Bindings.Removed);
        Assert.AreEqual(a.Binding, a.Bindings.Removed[0]);
        CollectionAssert.AreEqual(filesBefore.ToArray(), a.Files().ToArray());

        a.Write("Media/later.txt", "after the workspace vanished");
        await a.Engine.SyncNowAsync();
        Assert.IsEmpty(_server.Rows.Where(r => r.Path.Value == "Media/later.txt"));
    }

    [TestMethod]
    public async Task A_commit_to_a_deleted_workspace_also_falls_back_to_local_only()
    {
        var a = NewMachine("A");
        a.Write("Media/a.txt", "one");
        await a.StartAsync();
        _server.PutAsOtherDevice(_workspace, "Media/other.txt", "other");
        a.Write("Media/a.txt", "two");
        _server.BeforeNextCommit = () => _server.RemoveWorkspace(_workspace);

        await a.Engine.SyncNowAsync();

        Assert.IsInstanceOfType<SyncStatus.LocalOnly>(a.Engine.Status);
        Assert.HasCount(1, a.Bindings.Removed);
        Assert.AreEqual("two", a.Read("Media/a.txt"));
    }

    [TestMethod]
    public async Task Offline_reports_offline_and_a_later_round_recovers()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        a.Client.IsOffline = true;
        a.Write("Media/a.txt", "edited while offline");

        await a.Engine.SyncNowAsync();
        Assert.IsInstanceOfType<SyncStatus.Offline>(a.Engine.Status);

        a.Client.IsOffline = false;
        await a.Engine.SyncNowAsync();

        Assert.IsInstanceOfType<SyncStatus.Idle>(a.Engine.Status);
        Assert.AreEqual(FakeCloudServer.Sha("edited while offline"), _server.Rows.Single(r => r.Path.Value == "Media/a.txt").Sha256);
    }

    [TestMethod]
    public async Task A_stopped_engine_writes_nothing_and_saves_state()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        await a.Engine.StopAsync();
        _server.PutAsOtherDevice(_workspace, "Media/b.txt", "from another device");

        await a.Engine.SyncNowAsync();

        Assert.IsFalse(a.Exists("Media/b.txt"));
        Assert.IsInstanceOfType<SyncStatus.LocalOnly>(a.Engine.Status);
        Assert.IsNotNull(await a.LoadStateAsync());
    }

    [TestMethod]
    public async Task Dismissing_a_conflict_removes_it_from_the_list_and_keeps_the_copy()
    {
        var a = NewMachine("A");
        SeedSong(a);
        await a.StartAsync();
        a.Write("Media/a.txt", "A edit");
        _server.BeforeNextCommit = () => _server.PutAsOtherDevice(_workspace, "Media/a.txt", "other device edit");
        await a.Engine.SyncNowAsync();
        var conflict = a.Engine.Conflicts.Single();

        await a.Engine.DismissConflictAsync(conflict.Item);

        Assert.IsEmpty(a.Engine.Conflicts);
        Assert.IsTrue(a.Exists(conflict.ConflictCopyPath.Value!));
    }
}
