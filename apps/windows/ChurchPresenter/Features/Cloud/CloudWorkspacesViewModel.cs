using System.Collections.ObjectModel;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Workspaces;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Cloud;

/// <summary>One content root on this PC, with the badge and switch state the page shows.</summary>
public sealed record LocalWorkspaceRow(string Path, string Name, bool IsBound, bool IsActive)
{
    public string Description => (IsBound ? "Cloud workspace" : "Local workspace") + (IsActive ? ", active" : "") + ". " + Path;
    public bool CanSwitch => !IsActive;
}

/// <summary>One cloud workspace the user belongs to.</summary>
public sealed record CloudWorkspaceRow(CloudWorkspaceSummary Summary, bool IsOnThisPc)
{
    public string Name => Summary.Name;
    public string Description => $"{Summary.Role}, {Summary.DeviceCount} device(s), {Summary.SizeBytes / 1024 / 1024} MB" + (IsOnThisPc ? ", on this PC" : "");
    public bool CanJoin => !IsOnThisPc;
    public override string ToString() => Summary.Name;
}

/// <summary>One member row. The role flags are hints only; the server decides (I137).</summary>
public sealed record MemberRow(CloudMember Member, bool CanManage, bool IsOwnerViewing, bool IsSelf)
{
    public string Header => Member.Email + (IsSelf ? " (you)" : "");
    public string Description => $"{Member.Role}, joined {Member.JoinedAt:yyyy-MM-dd}";
    public bool CanChangeRole => CanManage && Member.Role != CloudRole.Owner;
    public bool CanRemove => CanManage && Member.Role != CloudRole.Owner && !IsSelf;
    public bool CanTransfer => IsOwnerViewing && Member.Role != CloudRole.Owner;
    public string RoleToggleText => Member.Role == CloudRole.Admin ? "Make editor" : "Make admin";
}

/// <summary>One open invite row.</summary>
public sealed record InviteRow(CloudInvite Invite)
{
    public string Header => Invite.Email;
    public string Description => $"{Invite.Role}, code {Invite.Token}, expires {Invite.ExpiresAt:yyyy-MM-dd}";
}

/// <summary>
/// State and commands of the cloud workspaces settings page.
/// </summary>
/// <remarks>
/// Requires: talks to the cloud layer only through <see cref="IWorkspaceSyncEngine"/>, <see cref="ICloudAuthClient"/>,
/// <see cref="ICloudWorkspaceService"/>, <see cref="ICloudWorkspaceApi"/>, <see cref="IWorkspaceCatalog"/>.
/// Ensures: never touches the live write path (I9, I11, I140); role-based controls are a hint, the server decides (I137); a refused call
/// shows <see cref="CloudFailureMessages"/> text, never a token or URL (I141); no password or code is kept after use (I136).
/// </remarks>
public sealed partial class CloudWorkspacesViewModel : ObservableObject
{
    private readonly ICloudAuthClient _auth;
    private readonly ICloudWorkspaceApi _api;
    private readonly ICloudWorkspaceService _service;
    private readonly IWorkspaceCatalog _catalog;
    private readonly IWorkspaceSyncEngine _engine;
    private readonly IContentDirectoryService _directories;
    private readonly DispatcherQueue? _dispatcher = DispatcherQueue.GetForCurrentThread();

    public CloudWorkspacesViewModel(
        ICloudAuthClient auth,
        ICloudWorkspaceApi api,
        ICloudWorkspaceService service,
        IWorkspaceCatalog catalog,
        IWorkspaceSyncEngine engine,
        IContentDirectoryService directories)
    {
        _auth = auth;
        _api = api;
        _service = service;
        _catalog = catalog;
        _engine = engine;
        _directories = directories;
        _auth.StateChanged += (_, _) => OnUi(RefreshAccount);
        _engine.StatusChanged += (_, _) => OnUi(RefreshStatus);
        RefreshAccount();
        RefreshStatus();
    }

    [ObservableProperty]
    public partial string AccountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSignedIn { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string TransferText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double TransferFraction { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity MessageSeverity { get; set; } = InfoBarSeverity.Informational;

    [ObservableProperty]
    public partial bool HasMessage { get; set; }

    [ObservableProperty]
    public partial bool ActiveRootIsBound { get; set; }

    [ObservableProperty]
    public partial string ActiveRootName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial CloudWorkspaceRow? ManagedWorkspace { get; set; }

    [ObservableProperty]
    public partial string DeviceText { get; set; } = "Select a cloud workspace to see its devices.";

    public bool IsSignedOut => !IsSignedIn;

    public bool CanConvert => IsSignedIn && !ActiveRootIsBound && !IsBusy;

    public ObservableCollection<LocalWorkspaceRow> LocalWorkspaces { get; } = new();

    public ObservableCollection<CloudWorkspaceRow> CloudWorkspaces { get; } = new();

    public ObservableCollection<CloudWorkspaceRow> JoinableWorkspaces { get; } = new();

    public ObservableCollection<MemberRow> Members { get; } = new();

    public ObservableCollection<InviteRow> Invites { get; } = new();

    partial void OnIsSignedInChanged(bool value)
    {
        OnPropertyChanged(nameof(IsSignedOut));
        OnPropertyChanged(nameof(CanConvert));
    }

    partial void OnActiveRootIsBoundChanged(bool value) => OnPropertyChanged(nameof(CanConvert));

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanConvert));

    partial void OnManagedWorkspaceChanged(CloudWorkspaceRow? value) => _ = LoadMembersAsync();

    // ---- Account -----------------------------------------------------------------------------------------------

    public Task SignInAsync(string email, string password) =>
        RunAsync(async () =>
        {
            await _auth.SignInWithPasswordAsync(email.Trim(), password).ConfigureAwait(true);
            await RefreshAllAsync().ConfigureAwait(true);
        });

    public Task SendCodeAsync(string email) =>
        RunAsync(async () =>
        {
            await _auth.SendEmailOtpAsync(email.Trim()).ConfigureAwait(true);
            Inform("We sent a code to " + email.Trim() + ". Type it below.");
        });

    public Task VerifyCodeAsync(string email, string code) =>
        RunAsync(async () =>
        {
            await _auth.VerifyEmailOtpAsync(email.Trim(), code.Trim()).ConfigureAwait(true);
            await RefreshAllAsync().ConfigureAwait(true);
        });

    public Task SignOutAsync() =>
        RunAsync(async () =>
        {
            await _auth.SignOutAsync().ConfigureAwait(true);
            CloudWorkspaces.Clear();
            JoinableWorkspaces.Clear();
            Members.Clear();
            Invites.Clear();
            ManagedWorkspace = null;
            await LoadLocalAsync().ConfigureAwait(true);
        });

    // ---- Workspaces --------------------------------------------------------------------------------------------

    /// <summary>Loads the local list and, when signed in, the cloud list.</summary>
    public Task RefreshAsync() => RunAsync(RefreshAllAsync);

    public Task ConvertAsync(string name) =>
        RunAsync(async () =>
        {
            using var progress = new TransferReporter(this);
            await _service.ConvertActiveRootAsync(name.Trim(), progress.Progress).ConfigureAwait(true);
            Inform("Uploaded to the cloud as " + name.Trim() + ".");
            await RefreshAllAsync().ConfigureAwait(true);
        }, isFileTransfer: true);

    public Task JoinAsync(CloudWorkspaceRow workspace, string emptyFolder) =>
        RunAsync(async () =>
        {
            using var progress = new TransferReporter(this);
            await _service.JoinAsync(workspace.Summary.Id, emptyFolder, progress.Progress).ConfigureAwait(true);
            Inform("Joined " + workspace.Name + ". The copy is in " + emptyFolder + ".");
            await RefreshAllAsync().ConfigureAwait(true);
        }, isFileTransfer: true);

    public Task LeaveAsync() =>
        RunAsync(async () =>
        {
            await _service.LeaveAsync().ConfigureAwait(true);
            Inform("This workspace is now a local workspace. Your files are unchanged.");
            await RefreshAllAsync().ConfigureAwait(true);
        });

    public Task DeleteAsync(CloudWorkspaceRow workspace) =>
        RunAsync(async () =>
        {
            await _service.DeleteAsync(workspace.Summary.Id).ConfigureAwait(true);
            Inform("Deleted " + workspace.Name + " from the cloud. Every joined copy is now a local workspace.");
            ManagedWorkspace = null;
            await RefreshAllAsync().ConfigureAwait(true);
        });

    public Task SwitchAsync(LocalWorkspaceRow row) =>
        RunAsync(async () =>
        {
            await _catalog.SwitchToAsync(row.Path).ConfigureAwait(true);
            Inform("Switched to " + row.Name + ".");
            await RefreshAllAsync().ConfigureAwait(true);
        });

    // ---- Sync --------------------------------------------------------------------------------------------------

    public Task SyncNowAsync() => RunAsync(() => _engine.SyncNowAsync());

    public Task PauseAsync() => RunAsync(() => _engine.PauseAsync(PauseDuration.OneHour, DateTimeOffset.Now));

    public Task ResumeAsync() => RunAsync(() => _engine.ResumeAsync());

    // ---- Members and invites -----------------------------------------------------------------------------------

    public Task InviteAsync(string email, CloudRole role) =>
        RunAsync(async () =>
        {
            var id = RequireManaged();
            var invite = await _api.InviteAsync(id, email.Trim(), role).ConfigureAwait(true);
            Inform("Invite for " + invite.Email + ". Send them this code: " + invite.Token);
            await LoadMembersCoreAsync().ConfigureAwait(true);
        });

    public Task RevokeInviteAsync(InviteRow row) =>
        RunAsync(async () =>
        {
            await _api.RevokeInviteAsync(row.Invite.Id).ConfigureAwait(true);
            await LoadMembersCoreAsync().ConfigureAwait(true);
        });

    public Task ToggleRoleAsync(MemberRow row) =>
        RunAsync(async () =>
        {
            var role = row.Member.Role == CloudRole.Admin ? CloudRole.Editor : CloudRole.Admin;
            await _api.SetRoleAsync(RequireManaged(), row.Member.UserId, role).ConfigureAwait(true);
            await LoadMembersCoreAsync().ConfigureAwait(true);
        });

    public Task RemoveMemberAsync(MemberRow row) =>
        RunAsync(async () =>
        {
            await _api.RemoveMemberAsync(RequireManaged(), row.Member.UserId).ConfigureAwait(true);
            await LoadMembersCoreAsync().ConfigureAwait(true);
        });

    public Task TransferOwnershipAsync(MemberRow row) =>
        RunAsync(async () =>
        {
            await _api.TransferOwnershipAsync(RequireManaged(), row.Member.UserId).ConfigureAwait(true);
            Inform("Ownership moved to " + row.Member.Email + ". You are now an admin.");
            await RefreshAllAsync().ConfigureAwait(true);
        });

    public Task LoadMembersAsync() => RunAsync(LoadMembersCoreAsync);

    // ---- Internals ---------------------------------------------------------------------------------------------

    private Guid RequireManaged() =>
        ManagedWorkspace?.Summary.Id ?? throw new InvalidOperationException("Select a cloud workspace first.");

    private async Task RefreshAllAsync()
    {
        await LoadLocalAsync().ConfigureAwait(true);
        if (_auth.State is CloudAccountState.SignedIn)
            await LoadCloudAsync().ConfigureAwait(true);
        RefreshAccount();
    }

    private async Task LoadLocalAsync()
    {
        var active = FullPath(_directories.GetDocumentsDataDirectory());
        var local = await _catalog.ListLocalAsync().ConfigureAwait(true);
        LocalWorkspaces.Clear();
        foreach (var item in local)
        {
            var isActive = string.Equals(FullPath(item.ContentRootPath), active, StringComparison.OrdinalIgnoreCase);
            LocalWorkspaces.Add(new LocalWorkspaceRow(item.ContentRootPath, item.Name, item.Binding is not null, isActive));
            if (isActive)
                ActiveRootName = item.Name;
        }

        ActiveRootIsBound = LocalWorkspaces.Any(w => w.IsActive && w.IsBound);
    }

    private async Task LoadCloudAsync()
    {
        var boundIds = (await _catalog.ListLocalAsync().ConfigureAwait(true))
            .Where(l => l.Binding is not null)
            .Select(l => l.Binding!.WorkspaceId)
            .ToHashSet();
        var keep = ManagedWorkspace?.Summary.Id;
        var cloud = await _catalog.ListCloudAsync().ConfigureAwait(true);
        CloudWorkspaces.Clear();
        JoinableWorkspaces.Clear();
        foreach (var summary in cloud)
        {
            var row = new CloudWorkspaceRow(summary, boundIds.Contains(summary.Id));
            CloudWorkspaces.Add(row);
            if (!row.IsOnThisPc)
                JoinableWorkspaces.Add(row);
        }

        ManagedWorkspace = CloudWorkspaces.FirstOrDefault(r => r.Summary.Id == keep) ?? CloudWorkspaces.FirstOrDefault();
    }

    private async Task LoadMembersCoreAsync()
    {
        Members.Clear();
        Invites.Clear();
        var managed = ManagedWorkspace;
        if (managed is null || _auth.State is not CloudAccountState.SignedIn me)
        {
            DeviceText = "Select a cloud workspace to see its devices.";
            return;
        }

        DeviceText = $"{managed.Summary.DeviceCount} device(s) have joined {managed.Name}. This PC is {Environment.MachineName}.";
        var canManage = managed.Summary.Role is CloudRole.Owner or CloudRole.Admin;
        foreach (var member in await _api.ListMembersAsync(managed.Summary.Id).ConfigureAwait(true))
            Members.Add(new MemberRow(member, canManage, managed.Summary.Role == CloudRole.Owner, member.UserId == me.UserId));

        if (canManage)
        {
            foreach (var invite in await _api.ListInvitesAsync(managed.Summary.Id).ConfigureAwait(true))
                Invites.Add(new InviteRow(invite));
        }
    }

    private void RefreshAccount()
    {
        (IsSignedIn, AccountText) = _auth.State switch
        {
            CloudAccountState.SignedIn s => (true, "Signed in as " + s.Email),
            CloudAccountState.Offline o => (true, "Offline. Last signed in as " + o.Email),
            CloudAccountState.Expired x => (false, "Session expired for " + x.Email + ". Sign in again."),
            _ => (false, "Not signed in. Local workspaces work without an account."),
        };
    }

    private void RefreshStatus() =>
        StatusText = _engine.Status switch
        {
            SyncStatus.LocalOnly => "This workspace is local only.",
            SyncStatus.SignedOut => "Sign in to sync this workspace.",
            SyncStatus.Idle i => i.LastSyncAt is { } at ? "Up to date. Last sync " + at.LocalDateTime.ToString("g") : "Up to date.",
            SyncStatus.Syncing s => $"Syncing: {s.PendingUp} up, {s.PendingDown} down.",
            SyncStatus.Paused p => "Paused until " + p.Until.LocalDateTime.ToString("t") + ".",
            SyncStatus.Offline => "Offline. Sync retries by itself.",
            SyncStatus.Failed f => f.Message,
            _ => string.Empty,
        };

    private async Task RunAsync(Func<Task> work, bool isFileTransfer = false)
    {
        IsBusy = true;
        HasMessage = false;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (CloudException ex)
        {
            Fail(CloudFailureMessages.Describe(ex.Failure, isFileTransfer));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or OperationCanceledException)
        {
            Fail(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Inform(string text) => Show(text, InfoBarSeverity.Success);

    private void Fail(string text) => Show(text, InfoBarSeverity.Error);

    private void Show(string text, InfoBarSeverity severity)
    {
        Message = text;
        MessageSeverity = severity;
        HasMessage = true;
    }

    private void OnUi(Action action)
    {
        if (_dispatcher is null || _dispatcher.HasThreadAccess)
            action();
        else
            _dispatcher.TryEnqueue(() => action());
    }

    private static string FullPath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private sealed class TransferReporter : IDisposable
    {
        private readonly CloudWorkspacesViewModel _owner;

        public TransferReporter(CloudWorkspacesViewModel owner)
        {
            _owner = owner;
            Progress = new Progress<CloudTransferProgress>(Report);
        }

        public IProgress<CloudTransferProgress> Progress { get; }

        public void Dispose()
        {
            _owner.TransferText = string.Empty;
            _owner.TransferFraction = 0;
        }

        private void Report(CloudTransferProgress p)
        {
            _owner.TransferText = $"{p.Phase}: {p.FilesDone} of {p.FilesTotal} files";
            _owner.TransferFraction = p.BytesTotal > 0 ? 100.0 * p.BytesDone / p.BytesTotal : 0;
        }
    }
}
