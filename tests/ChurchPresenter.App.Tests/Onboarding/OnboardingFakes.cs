using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Workspaces;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Onboarding.Apply;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Onboarding.State;

namespace ChurchPresenter.App.Tests.Onboarding;

/// <summary>Shared in-memory stand-ins for the setup tests. Every fake records the calls it gets in <see cref="Calls"/> order.</summary>
internal sealed class OnboardingFakes
{
    public OnboardingFakes()
    {
        Host = new FakeHost(this);
        WorkspacesAuth = new FakeAuth(this, "workspaces");
        SundayManagerAuth = new FakeAuth(this, "sundayManager");
        Api = new FakeApi(this);
        Service = new FakeService(this);
        Catalog = new FakeCatalog();
        State = new InMemoryStateStore(this);
        Cloud = new OnboardingCloud(WorkspacesAuth, SundayManagerAuth, Api, Service, Catalog);
    }

    /// <summary>Every recorded call across all fakes, in order. Format: "Area.Member(arg)".</summary>
    public List<string> Calls { get; } = [];

    public FakeHost Host { get; }

    public FakeAuth WorkspacesAuth { get; }

    public FakeAuth SundayManagerAuth { get; }

    public FakeApi Api { get; }

    public FakeService Service { get; }

    public FakeCatalog Catalog { get; }

    public InMemoryStateStore State { get; }

    public OnboardingCloud Cloud { get; }

    /// <summary>The settings object that <see cref="FakeHost.SaveSettingsAsync"/> mutates.</summary>
    public AppSettingsDto Settings { get; } = new();

    internal sealed class FakeHost(OnboardingFakes owner) : IOnboardingHost
    {
        public List<OnboardingDisplay> Displays { get; } = [];

        public string? ActiveRoot { get; set; }

        public OnboardingTheme? PreviewedTheme { get; private set; }

        public IReadOnlyList<OnboardingDisplay> GetDisplays() => Displays.ToList();

        public void ToggleIdentify(int displayIndex) => owner.Calls.Add($"Host.ToggleIdentify({displayIndex})");

        public void HideIdentify() => owner.Calls.Add("Host.HideIdentify()");

        public void PreviewTheme(OnboardingTheme theme)
        {
            PreviewedTheme = theme;
            owner.Calls.Add($"Host.PreviewTheme({theme})");
        }

        public Task ChangeLibraryRootAsync(string path, CancellationToken cancellationToken)
        {
            ActiveRoot = path;
            owner.Calls.Add($"Host.ChangeLibraryRoot({path})");
            return Task.CompletedTask;
        }

        public Task SaveSettingsAsync(Action<AppSettingsDto> mutate, CancellationToken cancellationToken)
        {
            mutate(owner.Settings);
            owner.Calls.Add("Host.SaveSettings()");
            return Task.CompletedTask;
        }
    }

    internal sealed class FakeAuth(OnboardingFakes owner, string name) : ICloudAuthClient
    {
        public CloudAccountState State { get; set; } = new CloudAccountState.SignedOut();

        /// <summary>When set, every sign-in member throws it.</summary>
        public CloudException? Error { get; set; }

        public CloudEndpoint Endpoint => throw new NotSupportedException();

        public event EventHandler? StateChanged;

        public Task RestoreSessionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SignInWithPasswordAsync(string email, string password, CancellationToken cancellationToken = default) =>
            SignIn(email, $"{name}.SignIn({email})");

        public Task SendEmailOtpAsync(string email, CancellationToken cancellationToken = default)
        {
            owner.Calls.Add($"{name}.SendCode({email})");
            return Error is null ? Task.CompletedTask : Task.FromException(Error);
        }

        public Task VerifyEmailOtpAsync(string email, string code, CancellationToken cancellationToken = default) =>
            SignIn(email, $"{name}.Verify({email},{code})");

        public Task SignOutAsync(CancellationToken cancellationToken = default)
        {
            owner.Calls.Add($"{name}.SignOut()");
            State = new CloudAccountState.SignedOut();
            StateChanged?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        }

        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("token");

        private Task SignIn(string email, string call)
        {
            owner.Calls.Add(call);
            if (Error is not null)
                return Task.FromException(Error);

            State = new CloudAccountState.SignedIn(Guid.NewGuid(), email);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        }
    }

    internal sealed class FakeApi(OnboardingFakes owner) : ICloudWorkspaceApi
    {
        public List<CloudWorkspaceSummary> Workspaces { get; } = [];

        /// <summary>Invite code to the workspace it adds to <see cref="Workspaces"/> when accepted.</summary>
        public Dictionary<string, CloudWorkspaceSummary> Invites { get; } = new(StringComparer.Ordinal);

        public Task<IReadOnlyList<CloudWorkspaceSummary>> ListWorkspacesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloudWorkspaceSummary>>(Workspaces.ToList());

        public Task<CloudWorkspaceSummary> AcceptInviteAsync(string token, CancellationToken cancellationToken = default)
        {
            owner.Calls.Add($"Api.AcceptInvite({token})");
            if (!Invites.TryGetValue(token, out var summary))
                return Task.FromException<CloudWorkspaceSummary>(new CloudException(new CloudFailure.InvalidArgument()));

            Workspaces.Add(summary);
            return Task.FromResult(summary);
        }

        public Task<CloudWorkspaceSummary> CreateWorkspaceAsync(string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task DeleteWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RegisterDeviceAsync(Guid workspaceId, string deviceId, string deviceName, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudMember>> ListMembersAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudInvite>> ListInvitesAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CloudInvite> InviteAsync(Guid workspaceId, string email, CloudRole role, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RevokeInviteAsync(Guid inviteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SetRoleAsync(Guid workspaceId, Guid userId, CloudRole role, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task TransferOwnershipAsync(Guid workspaceId, Guid newOwnerUserId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RemoveMemberAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task LeaveAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    internal sealed class FakeService(OnboardingFakes owner) : ICloudWorkspaceService
    {
        /// <summary>When set, convert and join throw it.</summary>
        public CloudException? Error { get; set; }

        public Task<CloudWorkspaceBinding> ConvertActiveRootAsync(string name, IProgress<CloudTransferProgress> progress, CancellationToken cancellationToken = default)
        {
            owner.Calls.Add($"Service.Convert({name})");
            progress.Report(new CloudTransferProgress("upload", 1, 1, 10, 10));
            return Error is null
                ? Task.FromResult(new CloudWorkspaceBinding(owner.Host.ActiveRoot ?? "", Guid.NewGuid(), name, DateTimeOffset.UnixEpoch))
                : Task.FromException<CloudWorkspaceBinding>(Error);
        }

        public Task<CloudWorkspaceBinding> JoinAsync(Guid workspaceId, string emptyTargetFolder, IProgress<CloudTransferProgress> progress, CancellationToken cancellationToken = default)
        {
            owner.Calls.Add($"Service.Join({workspaceId},{emptyTargetFolder})");
            if (Error is not null)
                return Task.FromException<CloudWorkspaceBinding>(Error);

            owner.Host.ActiveRoot = emptyTargetFolder;
            return Task.FromResult(new CloudWorkspaceBinding(emptyTargetFolder, workspaceId, "joined", DateTimeOffset.UnixEpoch));
        }

        public Task LeaveAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task DeleteAsync(Guid workspaceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    internal sealed class FakeCatalog : IWorkspaceCatalog
    {
        public List<LocalWorkspaceSummary> Local { get; } = [];

        public Task<IReadOnlyList<LocalWorkspaceSummary>> ListLocalAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LocalWorkspaceSummary>>(Local.ToList());

        public Task<IReadOnlyList<CloudWorkspaceSummary>> ListCloudAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SwitchToAsync(string contentRootPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ForgetLocalAsync(string contentRoot, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    internal sealed class InMemoryStateStore(OnboardingFakes owner) : IOnboardingStateStore
    {
        public OnboardingState? Stored { get; set; }

        public Task<OnboardingState?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Stored);

        public Task WriteAsync(OnboardingState state, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(state);
            Stored = state;
            owner.Calls.Add($"State.Write({state.Outcome})");
            return Task.CompletedTask;
        }
    }
}
