using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.SetLists;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Workspaces;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;
using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Cloud;

/// <summary>Every cloud service the host registers, built once so the internal types stay inside this project.</summary>
/// <remarks>Ensures: holds no token or key; the two auth clients are separate sessions (I136).</remarks>
public sealed record CloudStack(
    ICloudAuthClient WorkspacesAuth,
    ICloudAuthClient SundayManagerAuth,
    ICloudWorkspaceApi WorkspaceApi,
    ICloudFileApi FileApi,
    ICloudChangeFeed ChangeFeed,
    CloudBindingStore Bindings,
    IWorkspaceSyncEngine Engine,
    ICloudWorkspaceService WorkspaceService,
    IWorkspaceCatalog Catalog,
    ISongPresentationFactory SongFactory,
    ISetListSource SetListSource);

/// <summary>Public factory for <see cref="CloudStack"/>. The host calls it from its composition root.</summary>
public static class CloudComposition
{
    /// <summary>Builds the stack. No network call is made here.</summary>
    /// <remarks>Ensures: the Sunday Manager auth client and its set-list source share one client, so one sign-in serves both.</remarks>
    public static CloudStack Create(
        ICloudCredentialStore credentials,
        IContentChangeBus bus,
        IContentDirectoryService directories,
        ICatalogService catalog,
        ILocalCollectionService collection,
        IPresentationProjectService projects,
        ILoggerFactory loggers)
    {
        var workspacesClient = SupabaseAuthClient.CreateClient(CloudEndpoints.Workspaces);
        var workspacesAuth = new SupabaseAuthClient(CloudEndpoints.Workspaces, workspacesClient, credentials);
        var workspaceApi = new SupabaseWorkspaceApi(workspacesClient);
        var fileApi = new SupabaseFileApi(workspacesClient);
        var feed = new SupabaseChangeFeed(workspacesClient);

        var bindings = new CloudBindingStore(directories);
        var stateStore = new SyncStateStore(directories);
        var engine = new WorkspaceSyncEngine(
            fileApi, workspaceApi, feed, new LocalSnapshotScanner(), stateStore, new ConflictCopyWriter(), bus, bindings,
            log: loggers.CreateLogger<WorkspaceSyncEngine>());
        var service = new CloudWorkspaceService(workspacesAuth, workspaceApi, engine, stateStore, bindings, directories);
        var workspaceCatalog = new WorkspaceCatalog(workspacesAuth, workspaceApi, engine, bindings, directories);

        var musicClient = SundayManagerGateway.CreateClient(CloudEndpoints.SundayManager);
        var smAuth = new SupabaseAuthClient(CloudEndpoints.SundayManager, musicClient, credentials);
        var factory = new SongPresentationFactory(collection, catalog, projects);
        var source = new SundayManagerSetListSource(musicClient, factory, catalog, directories);

        return new CloudStack(
            workspacesAuth, smAuth, workspaceApi, fileApi, feed, bindings, engine, service, workspaceCatalog, factory, source);
    }
}
