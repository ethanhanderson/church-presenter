using ChurchPresenter.Cloud.Model;
using Supabase.Postgrest;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace ChurchPresenter.Cloud.Remote.SupabaseSupport;

/// <summary>Row of <c>cloud.workspace_invites</c>. The table is read-only for clients (select grant, RLS for Owner and Admin).</summary>
[Table("workspace_invites")]
internal sealed class InviteRow : BaseModel
{
    [PrimaryKey("id")]
    public Guid Id { get; set; }

    [Column("workspace_id")]
    public Guid WorkspaceId { get; set; }

    [Column("email")]
    public string Email { get; set; } = string.Empty;

    [Column("role")]
    public string Role { get; set; } = "editor";

    [Column("token")]
    public string Token { get; set; } = string.Empty;

    [Column("expires_at")]
    public DateTimeOffset ExpiresAt { get; set; }

    [Column("accepted_at")]
    public DateTimeOffset? AcceptedAt { get; set; }

    [Column("revoked_at")]
    public DateTimeOffset? RevokedAt { get; set; }

    public bool IsOpen => AcceptedAt is null && RevokedAt is null && ExpiresAt > DateTimeOffset.UtcNow;

    public CloudInvite ToInvite() => new(Id, Email, CloudRpc.ParseRole(Role), ExpiresAt, Token);
}

internal static class InviteRows
{
    /// <summary>Reads the invites of a workspace, or the one invite <paramref name="inviteId"/>.</summary>
    public static async Task<IReadOnlyList<InviteRow>> ListAsync(
        global::Supabase.Client client,
        Guid workspaceId,
        Guid? inviteId,
        CancellationToken cancellationToken)
    {
        await CloudSession.RequireAsync(client, cancellationToken).ConfigureAwait(false);
        var response = await CloudErrorMapper.GuardAsync(
            () => inviteId is { } id
                ? client.From<InviteRow>().Filter("id", Constants.Operator.Equals, id.ToString()).Get()
                : client.From<InviteRow>().Filter("workspace_id", Constants.Operator.Equals, workspaceId.ToString()).Get(),
            cancellationToken).ConfigureAwait(false);
        return response.Models;
    }
}

/// <summary>The one column of <c>cloud.workspace_files</c> the change feed reads from a realtime message (I138: the value is only a trigger).</summary>
[Table("workspace_files")]
internal sealed class ChangeSeqRow : BaseModel
{
    [Column("change_seq")]
    public long ChangeSeq { get; set; }
}
