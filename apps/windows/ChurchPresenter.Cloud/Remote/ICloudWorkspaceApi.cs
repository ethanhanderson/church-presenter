using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>Workspace, member, invite, and device calls. Not registered in DI.</summary>
/// <remarks>
/// Ensures: the server decides every permission with row-level security (I137); a refused call throws <see cref="CloudException"/> and the
/// client never pre-judges it. A call on a deleted workspace is Forbidden (the server treats it as one the caller does not belong to).
/// Every method can throw NotSignedIn and Offline; the other cases are listed per method.
/// </remarks>
public interface ICloudWorkspaceApi
{
    /// <summary>Lists the workspaces the signed-in user belongs to.</summary>
    /// <remarks>
    /// Ensures: backed by the RPC <c>cloud.list_workspaces()</c>, which returns id, name, role, updated_at, size_bytes (the sum of live file
    /// sizes), and device_count; a soft-deleted workspace is not listed. The engine uses its absence to detect a vanished workspace.
    /// </remarks>
    Task<IReadOnlyList<CloudWorkspaceSummary>> ListWorkspacesAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a workspace. Ensures: the caller is its Owner. Throws: InvalidArgument (empty name).</summary>
    Task<CloudWorkspaceSummary> CreateWorkspaceAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Soft-deletes a workspace: it disappears for every member and its blobs are kept server side.</summary>
    /// <remarks>Requires: caller is Owner or Admin (server check). Throws: Forbidden (also for a workspace that is already deleted: the server treats a deleted workspace as one the caller does not belong to).</remarks>
    Task DeleteWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Lists members. Throws: Forbidden.</summary>
    Task<IReadOnlyList<CloudMember>> ListMembersAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Lists open invites. Requires: caller is Owner or Admin. Throws: Forbidden.</summary>
    Task<IReadOnlyList<CloudInvite>> ListInvitesAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Invites an email. Requires: caller is Owner or Admin; the role is not Owner. Throws: Forbidden, InvalidArgument.</summary>
    Task<CloudInvite> InviteAsync(Guid workspaceId, string email, CloudRole role, CancellationToken cancellationToken = default);

    /// <summary>Revokes an invite. Requires: caller is Owner or Admin. Throws: Forbidden, StateConflict (not open).</summary>
    Task RevokeInviteAsync(Guid inviteId, CancellationToken cancellationToken = default);

    /// <summary>Accepts an invite by its token. Ensures: the caller becomes a member with the invited role. Throws: InvalidArgument for every refusal (email mismatch, expired, used, revoked, unknown token): the server gives one generic error so a caller learns nothing about a token it does not own.</summary>
    Task<CloudWorkspaceSummary> AcceptInviteAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>Changes a member's role between Admin and Editor.</summary>
    /// <remarks>Requires: caller is Owner or Admin. Ensures: refuses the Owner role (InvalidArgument); use <see cref="TransferOwnershipAsync"/>. Throws: Forbidden, InvalidArgument.</remarks>
    Task SetRoleAsync(Guid workspaceId, Guid userId, CloudRole role, CancellationToken cancellationToken = default);

    /// <summary>Makes another member the Owner. Requires: caller is the Owner and the target is a member. Ensures: the old Owner becomes Admin. Throws: Forbidden, InvalidArgument, StateConflict.</summary>
    Task TransferOwnershipAsync(Guid workspaceId, Guid newOwnerUserId, CancellationToken cancellationToken = default);

    /// <summary>Removes a member. Requires: caller is Owner or Admin; the Owner cannot be removed. Throws: Forbidden, InvalidArgument.</summary>
    Task RemoveMemberAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The caller leaves the workspace. Ensures: the local copy is not touched. Throws: StateConflict (the Owner must transfer first).</summary>
    Task LeaveAsync(Guid workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Registers or renames this machine as a device of the workspace. Throws: Forbidden, InvalidArgument.</summary>
    Task RegisterDeviceAsync(Guid workspaceId, string deviceId, string deviceName, CancellationToken cancellationToken = default);
}
