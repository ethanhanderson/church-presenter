using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.Workspaces;

/// <summary>Body of <see cref="IWorkspaceCatalog"/>. Not in DI. Gap: C713.</summary>
/// <remarks>
/// Ensures: the local list is the active root plus every bound root, read from machine state only. A joined cloud workspace shows as a local
/// workspace whose <see cref="LocalWorkspaceSummary.Binding"/> carries the same workspace id.
/// </remarks>
public sealed class WorkspaceCatalog : IWorkspaceCatalog
{
    private readonly ICloudAuthClient _auth;
    private readonly ICloudWorkspaceApi _workspaceApi;
    private readonly IWorkspaceSyncEngine _engine;
    private readonly CloudBindingStore _bindings;
    private readonly IContentDirectoryService _directories;

    public WorkspaceCatalog(
        ICloudAuthClient auth,
        ICloudWorkspaceApi workspaceApi,
        IWorkspaceSyncEngine engine,
        CloudBindingStore bindings,
        IContentDirectoryService directories)
    {
        _auth = auth;
        _workspaceApi = workspaceApi;
        _engine = engine;
        _bindings = bindings;
        _directories = directories;
    }

    public async Task<IReadOnlyList<LocalWorkspaceSummary>> ListLocalAsync(CancellationToken cancellationToken = default)
    {
        var bound = await _bindings.ListAsync(cancellationToken).ConfigureAwait(false);
        var known = await RememberActiveAsync(cancellationToken).ConfigureAwait(false);
        var roots = known.Select(k => k.ContentRootPath).Concat(bound.Select(b => b.ContentRootPath));

        return roots
            .DistinctBy(CloudBindingStore.Normalize, StringComparer.OrdinalIgnoreCase)
            .Select(root => Summarize(root, bound, known))
            .ToList();
    }

    /// <summary>Forgets a plain local root in the switcher. No file is touched.</summary>
    /// <remarks>Requires: the root is not the active root and not bound (else throws InvalidOperationException).</remarks>
    public async Task ForgetLocalAsync(string contentRoot, CancellationToken cancellationToken = default)
    {
        if (CloudBindingStore.SamePath(contentRoot, _directories.GetDocumentsDataDirectory()))
            throw new InvalidOperationException("The active content root cannot be forgotten.");
        if (await _bindings.GetAsync(contentRoot, cancellationToken).ConfigureAwait(false) is not null)
            throw new InvalidOperationException("A bound content root cannot be forgotten; leave the workspace first.");

        await _bindings.ForgetRootAsync(contentRoot, cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<CloudWorkspaceSummary>> ListCloudAsync(CancellationToken cancellationToken = default)
    {
        if (_auth.State is not CloudAccountState.SignedIn)
            throw new CloudException(new CloudFailure.NotSignedIn());

        return _workspaceApi.ListWorkspacesAsync(cancellationToken);
    }

    public async Task SwitchToAsync(string contentRootPath, CancellationToken cancellationToken = default)
    {
        var known = await ListLocalAsync(cancellationToken).ConfigureAwait(false);
        var target = known.FirstOrDefault(w => CloudBindingStore.SamePath(w.ContentRootPath, contentRootPath))
            ?? throw new ArgumentException("The folder is not a known content root.", nameof(contentRootPath));

        await _bindings.RememberRootAsync(target.ContentRootPath, target.Name, cancellationToken).ConfigureAwait(false);
        var previousRoot = _directories.GetDocumentsDataDirectory();
        await _engine.StopAsync().ConfigureAwait(false);
        try
        {
            await _directories.SetDocumentsDataDirectoryOverrideAsync(target.ContentRootPath, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await StartIfBoundAsync(previousRoot).ConfigureAwait(false);
            throw;
        }

        if (target.Binding is not null)
            await _engine.StartAsync(target.Binding, cancellationToken).ConfigureAwait(false);
    }

    private static LocalWorkspaceSummary Summarize(string root, IReadOnlyList<CloudWorkspaceBinding> bound, IReadOnlyList<KnownLocalRoot> known)
    {
        var path = CloudBindingStore.Normalize(root);
        var binding = bound.FirstOrDefault(b => CloudBindingStore.SamePath(b.ContentRootPath, path));
        var remembered = known.FirstOrDefault(k => CloudBindingStore.SamePath(k.ContentRootPath, path));
        return new LocalWorkspaceSummary(path, binding?.WorkspaceName ?? remembered?.Name ?? FolderName(path), binding);
    }

    private static string FolderName(string path) => Path.GetFileName(CloudBindingStore.Normalize(path));

    private async Task<IReadOnlyList<KnownLocalRoot>> RememberActiveAsync(CancellationToken cancellationToken)
    {
        var active = CloudBindingStore.Normalize(_directories.GetDocumentsDataDirectory());
        var known = await _bindings.ListKnownRootsAsync(cancellationToken).ConfigureAwait(false);
        if (known.Any(k => CloudBindingStore.SamePath(k.ContentRootPath, active)))
            return known;

        await _bindings.RememberRootAsync(active, FolderName(active), cancellationToken).ConfigureAwait(false);
        return await _bindings.ListKnownRootsAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task StartIfBoundAsync(string root)
    {
        var binding = await _bindings.GetAsync(root).ConfigureAwait(false);
        if (binding is not null)
            await _engine.StartAsync(binding).ConfigureAwait(false);
    }
}
