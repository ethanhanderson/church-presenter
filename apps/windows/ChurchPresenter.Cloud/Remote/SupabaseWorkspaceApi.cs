using System.Text.Json;
using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote.SupabaseSupport;

namespace ChurchPresenter.Cloud.Remote;

/// <summary>
/// Supabase implementation of <see cref="ICloudWorkspaceApi"/> over schema <c>cloud</c>: RPCs through the SDK, invite rows through a
/// table read. Not in DI.
/// </summary>
public sealed class SupabaseWorkspaceApi : ICloudWorkspaceApi
{
    private readonly global::Supabase.Client _client;

    public SupabaseWorkspaceApi(global::Supabase.Client client) => _client = client;

    public async Task<IReadOnlyList<CloudWorkspaceSummary>> ListWorkspacesAsync(CancellationToken cancellationToken = default)
    {
        var json = await CloudRpc.CallAsync(_client, "list_workspaces", null, cancellationToken).ConfigureAwait(false);
        return json.ValueKind == JsonValueKind.Array ? json.EnumerateArray().Select(ReadSummary).ToList() : [];
    }

    public async Task<CloudWorkspaceSummary> CreateWorkspaceAsync(string name, CancellationToken cancellationToken = default)
    {
        var json = await CloudRpc.CallAsync(_client, "create_workspace", new() { ["p_name"] = name }, cancellationToken).ConfigureAwait(false);
        return await FindSummaryAsync(json.GetGuid(), cancellationToken).ConfigureAwait(false);
    }

    public Task DeleteWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken = default) =>
        CallVoidAsync("delete_workspace", new() { ["p_workspace"] = workspaceId.ToString() }, cancellationToken);

    public async Task<IReadOnlyList<CloudMember>> ListMembersAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        var json = await CloudRpc.CallAsync(_client, "list_members", new() { ["p_workspace"] = workspaceId.ToString() }, cancellationToken).ConfigureAwait(false);
        return json.ValueKind == JsonValueKind.Array ? json.EnumerateArray().Select(ReadMember).ToList() : [];
    }

    public async Task<IReadOnlyList<CloudInvite>> ListInvitesAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        var rows = await InviteRows.ListAsync(_client, workspaceId, null, cancellationToken).ConfigureAwait(false);
        return rows.Where(r => r.IsOpen).Select(r => r.ToInvite()).ToList();
    }

    public async Task<CloudInvite> InviteAsync(Guid workspaceId, string email, CloudRole role, CancellationToken cancellationToken = default)
    {
        var args = new Dictionary<string, object>
        {
            ["p_workspace"] = workspaceId.ToString(),
            ["p_email"] = email,
            ["p_role"] = CloudRpc.RoleText(role),
        };
        var json = await CloudRpc.CallAsync(_client, "invite_member", args, cancellationToken).ConfigureAwait(false);
        var id = json.GetGuid();
        var rows = await InviteRows.ListAsync(_client, workspaceId, id, cancellationToken).ConfigureAwait(false);
        return rows.FirstOrDefault()?.ToInvite() ?? throw new CloudException(new CloudFailure.Forbidden());
    }

    public async Task RevokeInviteAsync(Guid inviteId, CancellationToken cancellationToken = default)
    {
        try
        {
            await CallVoidAsync("revoke_invite", new() { ["p_invite"] = inviteId.ToString() }, cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException ex) when (ex.Failure is CloudFailure.BlobMissing)
        {
            // P0002 invite_not_found: an invite that does not exist is not open.
            throw new CloudException(new CloudFailure.StateConflict());
        }
    }

    public async Task<CloudWorkspaceSummary> AcceptInviteAsync(string token, CancellationToken cancellationToken = default)
    {
        var json = await CloudRpc.CallAsync(_client, "accept_invite", new() { ["p_token"] = token }, cancellationToken).ConfigureAwait(false);
        return await FindSummaryAsync(json.GetGuid(), cancellationToken).ConfigureAwait(false);
    }

    public Task TransferOwnershipAsync(Guid workspaceId, Guid newOwnerUserId, CancellationToken cancellationToken = default) =>
        CallVoidAsync(
            "transfer_ownership",
            new() { ["p_workspace"] = workspaceId.ToString(), ["p_new_owner"] = newOwnerUserId.ToString() },
            cancellationToken);

    public Task SetRoleAsync(Guid workspaceId, Guid userId, CloudRole role, CancellationToken cancellationToken = default) =>
        CallVoidAsync(
            "set_member_role",
            new() { ["p_workspace"] = workspaceId.ToString(), ["p_user"] = userId.ToString(), ["p_role"] = CloudRpc.RoleText(role) },
            cancellationToken);

    public Task RemoveMemberAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken = default) =>
        CallVoidAsync(
            "remove_member",
            new() { ["p_workspace"] = workspaceId.ToString(), ["p_user"] = userId.ToString() },
            cancellationToken);

    public Task LeaveAsync(Guid workspaceId, CancellationToken cancellationToken = default) =>
        CallVoidAsync("leave_workspace", new() { ["p_workspace"] = workspaceId.ToString() }, cancellationToken);

    public Task RegisterDeviceAsync(Guid workspaceId, string deviceId, string deviceName, CancellationToken cancellationToken = default) =>
        CallVoidAsync(
            "register_device",
            new() { ["p_workspace"] = workspaceId.ToString(), ["p_device_id"] = deviceId, ["p_device_name"] = deviceName },
            cancellationToken);

    private async Task CallVoidAsync(string function, Dictionary<string, object> arguments, CancellationToken cancellationToken) =>
        _ = await CloudRpc.CallAsync(_client, function, arguments, cancellationToken).ConfigureAwait(false);

    private async Task<CloudWorkspaceSummary> FindSummaryAsync(Guid id, CancellationToken cancellationToken)
    {
        var all = await ListWorkspacesAsync(cancellationToken).ConfigureAwait(false);
        return all.FirstOrDefault(w => w.Id == id) ?? throw new CloudException(new CloudFailure.StateConflict());
    }

    private static CloudWorkspaceSummary ReadSummary(JsonElement row) => new(
        row.GetProperty("id").GetGuid(),
        row.GetProperty("name").GetString() ?? string.Empty,
        CloudRpc.ParseRole(row.GetProperty("role").GetString()),
        row.GetProperty("updated_at").GetDateTimeOffset(),
        row.GetProperty("size_bytes").GetInt64(),
        row.GetProperty("device_count").GetInt32());

    private static CloudMember ReadMember(JsonElement row) => new(
        row.GetProperty("user_id").GetGuid(),
        row.GetProperty("email").GetString() ?? string.Empty,
        CloudRpc.ParseRole(row.GetProperty("role").GetString()),
        row.GetProperty("joined_at").GetDateTimeOffset());
}
