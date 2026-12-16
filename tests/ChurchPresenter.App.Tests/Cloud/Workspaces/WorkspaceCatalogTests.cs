using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Workspaces;

namespace ChurchPresenter.App.Tests.Cloud.Workspaces;

[TestClass]
public sealed class WorkspaceCatalogTests
{
    private WorkspaceKit _kit = null!;

    [TestInitialize]
    public void Setup() => _kit = new WorkspaceKit();

    [TestCleanup]
    public void Cleanup() => _kit.Dispose();

    private async Task<CloudWorkspaceBinding> BindAsync(string folder, string name = "Team")
    {
        Directory.CreateDirectory(folder);
        var binding = new CloudWorkspaceBinding(folder, Guid.NewGuid(), name, DateTimeOffset.UtcNow);
        await _kit.Bindings.SaveAsync(binding);
        return binding;
    }

    [TestMethod]
    public async Task ListLocal_holds_the_active_root_once_and_every_bound_root()
    {
        var other = Path.Combine(_kit.Temp, "other");
        var otherBinding = await BindAsync(other, "Youth");
        await BindAsync(_kit.ActiveRoot.ToUpperInvariant());

        var list = await _kit.NewCatalog().ListLocalAsync();

        Assert.HasCount(2, list);
        Assert.IsNotNull(list.Single(w => CloudBindingStore.SamePath(w.ContentRootPath, other)).Binding);
        Assert.AreEqual(otherBinding.WorkspaceId, list.Single(w => w.Name == "Youth").Binding?.WorkspaceId);
    }

    [TestMethod]
    public async Task ListLocal_shows_a_plain_local_root_without_a_binding()
    {
        var list = await _kit.NewCatalog().ListLocalAsync();

        var only = list.Single();
        Assert.IsNull(only.Binding);
        Assert.AreEqual("active", only.Name);
    }

    [TestMethod]
    public async Task A_joined_cloud_workspace_shows_up_as_a_bound_local_root()
    {
        var binding = await BindAsync(Path.Combine(_kit.Temp, "joined"), "Team");
        _kit.Api.Workspaces.Add(new CloudWorkspaceSummary(binding.WorkspaceId, "Team", CloudRole.Editor, DateTimeOffset.UtcNow, 1, 1));
        _kit.Api.Workspaces.Add(new CloudWorkspaceSummary(Guid.NewGuid(), "Other", CloudRole.Owner, DateTimeOffset.UtcNow, 1, 1));
        var catalog = _kit.NewCatalog();

        var cloud = await catalog.ListCloudAsync();
        var joinedIds = (await catalog.ListLocalAsync()).Where(w => w.Binding is not null).Select(w => w.Binding!.WorkspaceId).ToHashSet();

        Assert.HasCount(2, cloud);
        CollectionAssert.AreEquivalent(new[] { binding.WorkspaceId }, cloud.Where(c => joinedIds.Contains(c.Id)).Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public async Task ListCloud_requires_signed_in()
    {
        _kit.Auth.State = new CloudAccountState.SignedOut();

        var ex = await Assert.ThrowsExactlyAsync<CloudException>(() => _kit.NewCatalog().ListCloudAsync());

        Assert.IsInstanceOfType<CloudFailure.NotSignedIn>(ex.Failure);
    }

    [TestMethod]
    public async Task SwitchTo_requires_a_known_root()
    {
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _kit.NewCatalog().SwitchToAsync(Path.Combine(_kit.Temp, "nowhere")));

        Assert.IsEmpty(_kit.Directories.SetDocumentsDataDirectoryOverrideAsyncCalls);
        Assert.AreEqual(0, _kit.Engine.StopCount);
    }

    [TestMethod]
    public async Task SwitchTo_a_bound_root_stops_the_old_engine_switches_and_starts_the_new_binding()
    {
        var other = Path.Combine(_kit.Temp, "other");
        var binding = await BindAsync(other);

        await _kit.NewCatalog().SwitchToAsync(other);

        Assert.AreEqual(1, _kit.Engine.StopCount);
        Assert.AreEqual(Path.GetFullPath(other), _kit.ActiveRoot);
        Assert.AreEqual(binding.WorkspaceId, _kit.Engine.Started.Single().WorkspaceId);
        Assert.AreEqual(Path.GetFullPath(other), _kit.Engine.ActiveRootDuringRound);
    }

    [TestMethod]
    public async Task SwitchTo_a_plain_local_root_starts_no_engine_and_it_stays_listed_after_switching_away()
    {
        var bound = Path.Combine(_kit.Temp, "bound");
        await BindAsync(bound);
        await _kit.NewCatalog().SwitchToAsync(bound);
        _kit.Engine.Started.Clear();

        var listed = await _kit.NewCatalog().ListLocalAsync();
        Assert.IsTrue(listed.Any(w => CloudBindingStore.SamePath(w.ContentRootPath, Path.Combine(_kit.Temp, "active"))));

        await _kit.NewCatalog().SwitchToAsync(Path.Combine(_kit.Temp, "active"));

        Assert.IsEmpty(_kit.Engine.Started);
        Assert.AreEqual(2, _kit.Engine.StopCount);
    }

    [TestMethod]
    public async Task Known_roots_survive_a_new_store_instance_and_a_leave()
    {
        await _kit.NewCatalog().ListLocalAsync();

        var known = await new CloudBindingStore(() => _kit.MachineState).ListKnownRootsAsync();

        Assert.AreEqual("active", known.Single().Name);
    }

    [TestMethod]
    public async Task An_old_binding_file_without_known_roots_still_loads()
    {
        var id = Guid.NewGuid();
        Directory.CreateDirectory(Path.Combine(_kit.MachineState, "Cloud"));
        File.WriteAllText(
            Path.Combine(_kit.MachineState, "Cloud", "Bindings.json"),
            $$"""[{"contentRootPath":"{{Path.Combine(_kit.Temp, "old").Replace("\\", "\\\\")}}","workspaceId":"{{id}}","workspaceName":"Old","boundAt":"2026-11-14T00:00:00+00:00"}]""");

        var bindings = await _kit.Bindings.ListAsync();

        Assert.AreEqual(id, bindings.Single().WorkspaceId);
        Assert.IsEmpty(await _kit.Bindings.ListKnownRootsAsync());
    }

    [TestMethod]
    public async Task ForgetLocal_refuses_the_active_and_bound_roots_and_forgets_a_plain_one()
    {
        var catalog = _kit.NewCatalog();
        var plain = Path.Combine(_kit.Temp, "plain");
        var bound = Path.Combine(_kit.Temp, "bound");
        await BindAsync(bound);
        await _kit.Bindings.RememberRootAsync(plain, "plain");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => catalog.ForgetLocalAsync(_kit.ActiveRoot));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => catalog.ForgetLocalAsync(bound));
        await catalog.ForgetLocalAsync(plain);

        Assert.IsFalse((await catalog.ListLocalAsync()).Any(w => CloudBindingStore.SamePath(w.ContentRootPath, plain)));
        Assert.IsTrue(Directory.Exists(_kit.ActiveRoot));
    }
}
