namespace ChurchPresenter.Cloud.Model;

/// <summary>
/// A member's role in one cloud workspace.
/// </summary>
/// <remarks>
/// Ensures: Owner and Admin manage members, invites, and deletion of the workspace; Editor syncs and edits only.
/// The server enforces the role with row-level security; the client only hides controls (I137). Gap: C718.
/// </remarks>
public enum CloudRole
{
    Owner,
    Admin,
    Editor,
}
