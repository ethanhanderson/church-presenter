using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>
/// Body of <see cref="ICloudWorkspaceService"/>. Not in DI. Gap: C713.
/// </summary>
/// <remarks>
/// Ensures: the active root switches only through <see cref="IContentDirectoryService.SetDocumentsDataDirectoryOverrideAsync"/>; a failed convert
/// or join leaves no binding and no SyncState (no half state); no step deletes a local file (I138).
/// </remarks>
public sealed class CloudWorkspaceService : ICloudWorkspaceService
{
    private readonly ICloudAuthClient _auth;
    private readonly ICloudWorkspaceApi _workspaceApi;
    private readonly IWorkspaceSyncEngine _engine;
    private readonly ISyncStateStore _stateStore;
    private readonly CloudBindingStore _bindings;
    private readonly IContentDirectoryService _directories;

    public CloudWorkspaceService(
        ICloudAuthClient auth,
        ICloudWorkspaceApi workspaceApi,
        IWorkspaceSyncEngine engine,
        ISyncStateStore stateStore,
        CloudBindingStore bindings,
        IContentDirectoryService directories)
    {
        _auth = auth;
        _workspaceApi = workspaceApi;
        _engine = engine;
        _stateStore = stateStore;
        _bindings = bindings;
        _directories = directories;
    }

    public async Task<CloudWorkspaceBinding> ConvertActiveRootAsync(string name, IProgress<CloudTransferProgress> progress, CancellationToken cancellationToken = default)
    {
        RequireSignedIn();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var root = CloudBindingStore.Normalize(_directories.GetDocumentsDataDirectory());
        await RequireNoOverlapAsync(root, includeActive: false, cancellationToken).ConfigureAwait(false);

        var workspace = await _workspaceApi.CreateWorkspaceAsync(name, cancellationToken).ConfigureAwait(false);
        try
        {
            var binding = await BindAsync(workspace, root, cancellationToken).ConfigureAwait(false);
            await new FirstRoundWatcher(_engine, "Uploading", progress).RunAsync(binding, cancellationToken).ConfigureAwait(false);
            return binding;
        }
        catch
        {
            await RollBackAsync(workspace.Id, root, deleteRemote: true).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<CloudWorkspaceBinding> JoinAsync(Guid workspaceId, string emptyTargetFolder, IProgress<CloudTransferProgress> progress, CancellationToken cancellationToken = default)
    {
        RequireSignedIn();
        var target = CloudBindingStore.Normalize(emptyTargetFolder);
        RequireEmptyOrMissing(target);
        await RequireNoOverlapAsync(target, includeActive: true, cancellationToken).ConfigureAwait(false);

        var workspaces = await _workspaceApi.ListWorkspacesAsync(cancellationToken).ConfigureAwait(false);
        var workspace = workspaces.FirstOrDefault(w => w.Id == workspaceId)
            ?? throw new CloudException(new CloudFailure.Forbidden());

        var previousRoot = _directories.GetDocumentsDataDirectory();
        var createdFolder = !Directory.Exists(target);
        Directory.CreateDirectory(target);
        try
        {
            await _engine.StopAsync().ConfigureAwait(false);
            var binding = await BindAsync(workspace, target, cancellationToken).ConfigureAwait(false);
            await new FirstRoundWatcher(_engine, "Downloading", progress).RunAsync(binding, cancellationToken).ConfigureAwait(false);
            await _directories.SetDocumentsDataDirectoryOverrideAsync(target, cancellationToken).ConfigureAwait(false);
            return binding;
        }
        catch
        {
            await RollBackAsync(workspaceId, target, deleteRemote: false).ConfigureAwait(false);
            RemoveFolderIfEmpty(target, createdFolder);
            await ResumePreviousAsync(previousRoot).ConfigureAwait(false);
            throw;
        }
    }

    public async Task LeaveAsync(CancellationToken cancellationToken = default)
    {
        var root = _directories.GetDocumentsDataDirectory();
        var binding = await _bindings.GetAsync(root, cancellationToken).ConfigureAwait(false);
        if (binding is null)
            return;

        await _engine.StopAsync().ConfigureAwait(false);
        await _bindings.RemoveAsync(root, cancellationToken).ConfigureAwait(false);
        WorkspaceStateCleaner.Remove(_directories, binding.WorkspaceId);
    }

    public async Task DeleteAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        RequireSignedIn();
        await _workspaceApi.DeleteWorkspaceAsync(workspaceId, cancellationToken).ConfigureAwait(false);

        var binding = await _bindings.GetAsync(_directories.GetDocumentsDataDirectory(), cancellationToken).ConfigureAwait(false);
        if (binding?.WorkspaceId == workspaceId)
            await LeaveAsync(cancellationToken).ConfigureAwait(false);
    }

    private void RequireSignedIn()
    {
        if (_auth.State is not CloudAccountState.SignedIn)
            throw new CloudException(new CloudFailure.NotSignedIn());
    }

    private async Task RequireNoOverlapAsync(string root, bool includeActive, CancellationToken cancellationToken)
    {
        var others = (await _bindings.ListAsync(cancellationToken).ConfigureAwait(false)).Select(b => b.ContentRootPath).ToList();
        if (includeActive)
            others.Add(_directories.GetDocumentsDataDirectory());

        if (others.Any(other => CloudBindingStore.Overlaps(root, other)))
            throw new InvalidOperationException("The folder is, holds, or sits inside another bound or active content root.");
    }

    private static void RequireEmptyOrMissing(string target)
    {
        if (File.Exists(target))
            throw new InvalidOperationException("The target is a file, not a folder.");
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
            throw new InvalidOperationException("The target folder is not empty.");
    }

    private async Task<CloudWorkspaceBinding> BindAsync(CloudWorkspaceSummary workspace, string root, CancellationToken cancellationToken)
    {
        var deviceId = Guid.NewGuid().ToString("N");
        await _workspaceApi.RegisterDeviceAsync(workspace.Id, deviceId, Environment.MachineName, cancellationToken).ConfigureAwait(false);

        var binding = new CloudWorkspaceBinding(root, workspace.Id, workspace.Name, DateTimeOffset.UtcNow);
        await _bindings.SaveAsync(binding, cancellationToken).ConfigureAwait(false);
        var empty = new SyncState(workspace.Id, deviceId, 0, new Dictionary<SyncPath, BaseEntry>(), null);
        await _stateStore.SaveAsync(empty, cancellationToken).ConfigureAwait(false);
        return binding;
    }

    private async Task RollBackAsync(Guid workspaceId, string root, bool deleteRemote)
    {
        await _engine.StopAsync().ConfigureAwait(false);
        if (deleteRemote)
            await TryDeleteRemoteAsync(workspaceId).ConfigureAwait(false);

        await _bindings.RemoveAsync(root).ConfigureAwait(false);
        WorkspaceStateCleaner.Remove(_directories, workspaceId);
    }

    private async Task TryDeleteRemoteAsync(Guid workspaceId)
    {
        try
        {
            await _workspaceApi.DeleteWorkspaceAsync(workspaceId).ConfigureAwait(false);
        }
        catch (CloudException)
        {
            // The server keeps a soft-deleted or unreachable workspace; the local rollback still completes.
        }
    }

    private static void RemoveFolderIfEmpty(string folder, bool createdHere)
    {
        if (createdHere && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            Directory.Delete(folder);
    }

    private async Task ResumePreviousAsync(string previousRoot)
    {
        var binding = await _bindings.GetAsync(previousRoot).ConfigureAwait(false);
        if (binding is not null)
            await _engine.StartAsync(binding).ConfigureAwait(false);
    }
}
