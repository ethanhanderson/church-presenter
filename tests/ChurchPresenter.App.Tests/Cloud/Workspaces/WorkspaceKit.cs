using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Workspaces;

namespace ChurchPresenter.App.Tests.Cloud.Workspaces;

/// <summary>Real temp folders and real stores; the network, the sign-in, and the engine are in-memory stand-ins.</summary>
internal sealed class WorkspaceKit : IDisposable
{
    public WorkspaceKit()
    {
        Temp = Path.Combine(Path.GetTempPath(), "cp-workspaces-" + Guid.NewGuid().ToString("N"));
        MachineState = Path.Combine(Temp, "MachineState");
        ActiveRoot = Path.Combine(Temp, "active");
        Directory.CreateDirectory(ActiveRoot);

        Directories = new FakeContentDirectoryService
        {
            GetDocumentsDataDirectoryHandler = () => ActiveRoot,
            GetMachineStateDirectoryHandler = () => MachineState,
            SetDocumentsDataDirectoryOverrideAsyncHandler = (path, _) =>
            {
                ActiveRoot = path!;
                return Task.CompletedTask;
            },
        };
        Bindings = new CloudBindingStore(() => MachineState);
        StateStore = new SyncStateStore(() => MachineState);
        Auth = new FakeAuth();
        Api = new FakeWorkspaceApi();
        Engine = new FakeEngine(this);
    }

    public string Temp { get; }

    public string MachineState { get; }

    public string ActiveRoot { get; set; }

    public FakeContentDirectoryService Directories { get; }

    public CloudBindingStore Bindings { get; }

    public SyncStateStore StateStore { get; }

    public FakeAuth Auth { get; }

    public FakeWorkspaceApi Api { get; }

    public FakeEngine Engine { get; }

    public CloudWorkspaceService NewService() => new(Auth, Api, Engine, StateStore, Bindings, Directories);

    public WorkspaceCatalog NewCatalog() => new(Auth, Api, Engine, Bindings, Directories);

    public string StateFile(Guid workspaceId) => Path.Combine(MachineState, "Cloud", workspaceId.ToString("D"), "SyncState.json");

    public void Dispose() => Directory.Delete(Temp, recursive: true);

    internal sealed class FakeAuth : ICloudAuthClient
    {
        public CloudAccountState State { get; set; } = new CloudAccountState.SignedIn(Guid.NewGuid(), "a@b.c");

        public CloudEndpoint Endpoint => throw new NotSupportedException();

        public event EventHandler? StateChanged { add { } remove { } }

        public Task RestoreSessionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SignInWithPasswordAsync(string email, string password, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SendEmailOtpAsync(string email, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task VerifyEmailOtpAsync(string email, string code, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("token");
    }

    internal sealed class FakeWorkspaceApi : ICloudWorkspaceApi
    {
        public List<CloudWorkspaceSummary> Workspaces { get; } = [];

        public List<Guid> Deleted { get; } = [];

        public CloudException? DeleteError { get; set; }

        public List<(Guid Workspace, string DeviceId)> Devices { get; } = [];

        public Task<IReadOnlyList<CloudWorkspaceSummary>> ListWorkspacesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloudWorkspaceSummary>>(Workspaces.ToList());

        public Task<CloudWorkspaceSummary> CreateWorkspaceAsync(string name, CancellationToken cancellationToken = default)
        {
            var created = new CloudWorkspaceSummary(Guid.NewGuid(), name, CloudRole.Owner, DateTimeOffset.UtcNow, 0, 0);
            Workspaces.Add(created);
            return Task.FromResult(created);
        }

        public Task DeleteWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken = default)
        {
            if (DeleteError is not null)
                throw DeleteError;

            Deleted.Add(workspaceId);
            Workspaces.RemoveAll(w => w.Id == workspaceId);
            return Task.CompletedTask;
        }

        public Task RegisterDeviceAsync(Guid workspaceId, string deviceId, string deviceName, CancellationToken cancellationToken = default)
        {
            Devices.Add((workspaceId, deviceId));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CloudMember>> ListMembersAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudInvite>> ListInvitesAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CloudInvite> InviteAsync(Guid workspaceId, string email, CloudRole role, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RevokeInviteAsync(Guid inviteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CloudWorkspaceSummary> AcceptInviteAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SetRoleAsync(Guid workspaceId, Guid userId, CloudRole role, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task TransferOwnershipAsync(Guid workspaceId, Guid newOwnerUserId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RemoveMemberAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task LeaveAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    internal sealed class FakeEngine(WorkspaceKit kit) : IWorkspaceSyncEngine
    {
        public SyncStatus Status { get; private set; } = new SyncStatus.LocalOnly();

        public event EventHandler? StatusChanged;

        public IReadOnlyList<SyncConflict> Conflicts => [];
        public IReadOnlyList<SyncPath> UnableToSync => [];

        /// <summary>What the first round does. The default is one Syncing step, then Idle.</summary>
        public Func<CloudWorkspaceBinding, Task>? Round { get; set; }

        public List<CloudWorkspaceBinding> Started { get; } = [];

        public int StopCount { get; private set; }

        /// <summary>The active root at the moment the first round ran.</summary>
        public string? ActiveRootDuringRound { get; private set; }

        public void Set(SyncStatus status)
        {
            Status = status;
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }

        public async Task StartAsync(CloudWorkspaceBinding binding, CancellationToken cancellationToken = default)
        {
            Started.Add(binding);
            ActiveRootDuringRound = kit.ActiveRoot;
            if (Round is { } round)
            {
                await round(binding).ConfigureAwait(false);
                return;
            }

            Set(new SyncStatus.Syncing(2, 0, 0, 10));
            Set(new SyncStatus.Idle(DateTimeOffset.UtcNow));
        }

        public Task StopAsync()
        {
            StopCount++;
            Set(new SyncStatus.LocalOnly());
            return Task.CompletedTask;
        }

        public Task SyncNowAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task PauseAsync(PauseDuration duration, DateTimeOffset now) => Task.CompletedTask;

        public Task ResumeAsync() => Task.CompletedTask;

        public Task DismissConflictAsync(SyncItemKey item) => Task.CompletedTask;
    }
}
