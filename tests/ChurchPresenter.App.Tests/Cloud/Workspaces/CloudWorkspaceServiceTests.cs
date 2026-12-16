using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Workspaces;

namespace ChurchPresenter.App.Tests.Cloud.Workspaces;

[TestClass]
public sealed class CloudWorkspaceServiceTests
{
    private WorkspaceKit _kit = null!;

    [TestInitialize]
    public void Setup() => _kit = new WorkspaceKit();

    [TestCleanup]
    public void Cleanup() => _kit.Dispose();

    private sealed class Collector : IProgress<CloudTransferProgress>
    {
        public List<CloudTransferProgress> Items { get; } = [];

        public void Report(CloudTransferProgress value) => Items.Add(value);
    }

    private string NewTarget(string name = "joined") => Path.Combine(_kit.Temp, name);

    private CloudWorkspaceSummary AddRemote(CloudRole role = CloudRole.Editor, string name = "Team")
    {
        var summary = new CloudWorkspaceSummary(Guid.NewGuid(), name, role, DateTimeOffset.UtcNow, 0, 1);
        _kit.Api.Workspaces.Add(summary);
        return summary;
    }

    [TestMethod]
    public async Task Convert_requires_signed_in()
    {
        _kit.Auth.State = new CloudAccountState.SignedOut();

        var ex = await Assert.ThrowsExactlyAsync<CloudException>(() => _kit.NewService().ConvertActiveRootAsync("x", new Collector()));

        Assert.IsInstanceOfType<CloudFailure.NotSignedIn>(ex.Failure);
        Assert.IsEmpty(_kit.Api.Workspaces);
    }

    [TestMethod]
    public async Task Convert_requires_an_unbound_active_root()
    {
        await _kit.Bindings.SaveAsync(new CloudWorkspaceBinding(_kit.ActiveRoot, Guid.NewGuid(), "Old", DateTimeOffset.UtcNow));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _kit.NewService().ConvertActiveRootAsync("x", new Collector()));

        Assert.IsEmpty(_kit.Api.Workspaces);
    }

    [TestMethod]
    public async Task Convert_creates_binds_and_starts_the_engine_from_an_empty_baseline()
    {
        File.WriteAllText(Path.Combine(_kit.ActiveRoot, "keep.json"), "{}");
        var progress = new Collector();

        var binding = await _kit.NewService().ConvertActiveRootAsync("Church", progress);

        var remote = _kit.Api.Workspaces.Single();
        Assert.AreEqual(remote.Id, binding.WorkspaceId);
        Assert.AreEqual("Church", binding.WorkspaceName);
        Assert.AreEqual(1, _kit.Api.Devices.Count);
        Assert.AreEqual(binding, await _kit.Bindings.GetAsync(_kit.ActiveRoot));
        Assert.AreEqual(binding, _kit.Engine.Started.Single());
        var state = await _kit.StateStore.LoadAsync(remote.Id);
        Assert.IsNotNull(state);
        Assert.AreEqual(0, state.Cursor);
        Assert.IsEmpty(state.Baseline);
        Assert.IsNotEmpty(progress.Items);
        Assert.IsTrue(File.Exists(Path.Combine(_kit.ActiveRoot, "keep.json")));
    }

    [TestMethod]
    public async Task Convert_rolls_back_when_the_first_round_fails()
    {
        _kit.Engine.Round = _ =>
        {
            _kit.Engine.Set(new SyncStatus.Failed("upload broke"));
            return Task.CompletedTask;
        };
        File.WriteAllText(Path.Combine(_kit.ActiveRoot, "keep.json"), "{}");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _kit.NewService().ConvertActiveRootAsync("Church", new Collector()));

        Assert.AreEqual(1, _kit.Api.Deleted.Count);
        Assert.IsEmpty(_kit.Api.Workspaces);
        Assert.IsNull(await _kit.Bindings.GetAsync(_kit.ActiveRoot));
        Assert.IsFalse(File.Exists(_kit.StateFile(_kit.Api.Deleted[0])));
        Assert.IsTrue(File.Exists(Path.Combine(_kit.ActiveRoot, "keep.json")));
    }

    [TestMethod]
    public async Task Convert_cancel_leaves_the_root_unbound()
    {
        using var cts = new CancellationTokenSource();
        _kit.Engine.Round = _ =>
        {
            cts.Cancel();
            return Task.CompletedTask;
        };

        await Assert.ThrowsAsync<OperationCanceledException>(() => _kit.NewService().ConvertActiveRootAsync("Church", new Collector(), cts.Token));

        Assert.IsNull(await _kit.Bindings.GetAsync(_kit.ActiveRoot));
        Assert.IsEmpty(_kit.Api.Workspaces);
    }

    [TestMethod]
    public async Task Join_requires_signed_in()
    {
        var remote = AddRemote();
        _kit.Auth.State = new CloudAccountState.Offline(Guid.NewGuid(), "a@b.c");

        await Assert.ThrowsExactlyAsync<CloudException>(() => _kit.NewService().JoinAsync(remote.Id, NewTarget(), new Collector()));
    }

    [TestMethod]
    public async Task Join_refuses_a_non_empty_folder_before_any_write()
    {
        var remote = AddRemote();
        var target = NewTarget();
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "mine.txt"), "x");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _kit.NewService().JoinAsync(remote.Id, target, new Collector()));

        Assert.IsEmpty(_kit.Api.Devices);
        Assert.IsEmpty(_kit.Engine.Started);
        Assert.IsEmpty(await _kit.Bindings.ListAsync());
        Assert.IsTrue(File.Exists(Path.Combine(target, "mine.txt")));
    }

    [TestMethod]
    public async Task Join_switches_the_active_root_only_after_the_first_round()
    {
        var remote = AddRemote();
        var oldRoot = _kit.ActiveRoot;
        var target = NewTarget();

        var binding = await _kit.NewService().JoinAsync(remote.Id, target, new Collector());

        Assert.AreEqual(oldRoot, _kit.Engine.ActiveRootDuringRound);
        Assert.AreEqual(Path.GetFullPath(target), _kit.ActiveRoot);
        Assert.AreEqual(remote.Id, binding.WorkspaceId);
        Assert.AreEqual(binding, await _kit.Bindings.GetAsync(target));
        Assert.AreEqual(1, _kit.Directories.SetDocumentsDataDirectoryOverrideAsyncCalls.Count);
    }

    [TestMethod]
    public async Task Join_that_fails_keeps_the_old_root_and_leaves_no_binding()
    {
        var remote = AddRemote();
        var oldRoot = _kit.ActiveRoot;
        var target = NewTarget();
        _kit.Engine.Round = _ =>
        {
            _kit.Engine.Set(new SyncStatus.Offline(null));
            return Task.CompletedTask;
        };

        await Assert.ThrowsExactlyAsync<CloudException>(() => _kit.NewService().JoinAsync(remote.Id, target, new Collector()));

        Assert.AreEqual(oldRoot, _kit.ActiveRoot);
        Assert.IsEmpty(_kit.Directories.SetDocumentsDataDirectoryOverrideAsyncCalls);
        Assert.IsEmpty(await _kit.Bindings.ListAsync());
        Assert.IsFalse(File.Exists(_kit.StateFile(remote.Id)));
        Assert.IsEmpty(_kit.Api.Deleted);
    }

    [TestMethod]
    public async Task Leave_unbinds_and_keeps_every_local_file()
    {
        var binding = new CloudWorkspaceBinding(_kit.ActiveRoot, Guid.NewGuid(), "Team", DateTimeOffset.UtcNow);
        await _kit.Bindings.SaveAsync(binding);
        await _kit.StateStore.SaveAsync(new SyncState(binding.WorkspaceId, "d", 3, new Dictionary<SyncPath, BaseEntry>(), null));
        File.WriteAllText(Path.Combine(_kit.ActiveRoot, "song.json"), "{}");

        await _kit.NewService().LeaveAsync();

        Assert.IsNull(await _kit.Bindings.GetAsync(_kit.ActiveRoot));
        Assert.IsFalse(File.Exists(_kit.StateFile(binding.WorkspaceId)));
        Assert.IsTrue(File.Exists(Path.Combine(_kit.ActiveRoot, "song.json")));
        Assert.AreEqual(1, _kit.Engine.StopCount);
    }

    [TestMethod]
    public async Task Delete_leaves_the_role_decision_to_the_server()
    {
        var remote = AddRemote(CloudRole.Editor);
        _kit.Api.DeleteError = new CloudException(new CloudFailure.Forbidden());

        var ex = await Assert.ThrowsExactlyAsync<CloudException>(() => _kit.NewService().DeleteAsync(remote.Id));

        Assert.IsInstanceOfType<CloudFailure.Forbidden>(ex.Failure);
        Assert.IsEmpty(_kit.Api.Deleted);
    }

    [TestMethod]
    public async Task Delete_removes_the_workspace_then_leaves_the_bound_root()
    {
        var remote = AddRemote(CloudRole.Admin);
        await _kit.Bindings.SaveAsync(new CloudWorkspaceBinding(_kit.ActiveRoot, remote.Id, remote.Name, DateTimeOffset.UtcNow));
        File.WriteAllText(Path.Combine(_kit.ActiveRoot, "song.json"), "{}");

        await _kit.NewService().DeleteAsync(remote.Id);

        CollectionAssert.AreEqual(new[] { remote.Id }, _kit.Api.Deleted);
        Assert.IsNull(await _kit.Bindings.GetAsync(_kit.ActiveRoot));
        Assert.IsTrue(File.Exists(Path.Combine(_kit.ActiveRoot, "song.json")));
    }

    [TestMethod]
    public async Task Convert_refuses_a_root_that_overlaps_a_bound_root_before_any_remote_call()
    {
        await _kit.Bindings.SaveAsync(new CloudWorkspaceBinding(Path.Combine(_kit.ActiveRoot, "inner"), Guid.NewGuid(), "In", DateTimeOffset.UtcNow));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _kit.NewService().ConvertActiveRootAsync("x", new Collector()));

        Assert.IsEmpty(_kit.Api.Workspaces);
    }

    [TestMethod]
    public async Task Convert_refuses_a_root_inside_a_bound_root()
    {
        await _kit.Bindings.SaveAsync(new CloudWorkspaceBinding(_kit.Temp.ToUpperInvariant(), Guid.NewGuid(), "Out", DateTimeOffset.UtcNow));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _kit.NewService().ConvertActiveRootAsync("x", new Collector()));

        Assert.IsEmpty(_kit.Api.Workspaces);
    }

    [TestMethod]
    public async Task Join_refuses_a_target_inside_or_around_the_active_root_or_a_bound_root()
    {
        var remote = AddRemote();
        var bound = Path.Combine(_kit.Temp, "bound");
        await _kit.Bindings.SaveAsync(new CloudWorkspaceBinding(bound, Guid.NewGuid(), "B", DateTimeOffset.UtcNow));
        var service = _kit.NewService();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.JoinAsync(remote.Id, Path.Combine(_kit.ActiveRoot, "sub"), new Collector()));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.JoinAsync(remote.Id, Path.Combine(bound, "sub"), new Collector()));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.JoinAsync(remote.Id, _kit.Temp, new Collector()));

        Assert.IsEmpty(_kit.Api.Devices);
        Assert.IsEmpty(_kit.Engine.Started);
    }

    [TestMethod]
    public async Task A_sibling_with_the_same_name_prefix_is_not_an_overlap()
    {
        var remote = AddRemote();

        var sibling = _kit.ActiveRoot + "2";
        await _kit.NewService().JoinAsync(remote.Id, sibling, new Collector());

        Assert.AreEqual(Path.GetFullPath(sibling), _kit.ActiveRoot);
    }

    [TestMethod]
    public async Task An_unreadable_binding_file_is_not_overwritten_by_a_write()
    {
        var keep = new CloudWorkspaceBinding(Path.Combine(_kit.Temp, "keep"), Guid.NewGuid(), "Keep", DateTimeOffset.UtcNow);
        await _kit.Bindings.SaveAsync(keep);
        await _kit.Bindings.RememberRootAsync(Path.Combine(_kit.Temp, "plain"), "plain");
        var file = Path.Combine(_kit.MachineState, "Cloud", "Bindings.json");

        await using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.ThrowsAsync<IOException>(() => _kit.Bindings.SaveAsync(new CloudWorkspaceBinding(Path.Combine(_kit.Temp, "x"), Guid.NewGuid(), "X", DateTimeOffset.UtcNow)));
        }

        Assert.AreEqual(keep.WorkspaceId, (await _kit.Bindings.ListAsync()).Single().WorkspaceId);
        Assert.HasCount(1, await _kit.Bindings.ListKnownRootsAsync());
    }

    [TestMethod]
    public async Task A_damaged_binding_file_is_kept_as_a_bad_copy_before_a_write_starts_fresh()
    {
        var folder = Path.Combine(_kit.MachineState, "Cloud");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Bindings.json"), "{not json");

        await _kit.Bindings.RememberRootAsync(Path.Combine(_kit.Temp, "plain"), "plain");

        var bad = Directory.GetFiles(folder, "Bindings.json.bad-*").Single();
        Assert.AreEqual("{not json", File.ReadAllText(bad));
        Assert.HasCount(1, await _kit.Bindings.ListKnownRootsAsync());
    }

    [TestMethod]
    public async Task Binding_store_round_trips_through_a_new_instance_without_case()
    {
        var binding = new CloudWorkspaceBinding(Path.Combine(_kit.Temp, "Root"), Guid.NewGuid(), "Team", new DateTimeOffset(2026, 11, 14, 1, 2, 3, TimeSpan.Zero));
        await _kit.Bindings.SaveAsync(binding);

        var reloaded = await new CloudBindingStore(() => _kit.MachineState).GetAsync(Path.Combine(_kit.Temp, "ROOT") + Path.DirectorySeparatorChar);

        Assert.AreEqual(binding.WorkspaceId, reloaded?.WorkspaceId);
        Assert.AreEqual(binding.BoundAt, reloaded?.BoundAt);
        Assert.IsTrue(File.Exists(Path.Combine(_kit.MachineState, "Cloud", "Bindings.json")));
        Assert.IsEmpty(Directory.GetFiles(Path.Combine(_kit.MachineState, "Cloud"), "*.tmp"));

        await _kit.Bindings.RemoveAsync(binding.ContentRootPath);
        Assert.IsEmpty(await new CloudBindingStore(() => _kit.MachineState).ListAsync());
    }

    [TestMethod]
    public async Task A_damaged_binding_file_reads_as_empty()
    {
        Directory.CreateDirectory(Path.Combine(_kit.MachineState, "Cloud"));
        File.WriteAllText(Path.Combine(_kit.MachineState, "Cloud", "Bindings.json"), "{not json");

        Assert.IsEmpty(await _kit.Bindings.ListAsync());
    }
}
