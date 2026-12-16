using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.App.Tests.Cloud.Remote;

/// <summary>Workspace, invite, and role calls against the hosted project; the server decides every permission (I137).</summary>
[TestClass]
public sealed class SupabaseWorkspaceApiIntegrationTests
{
    [TestMethod]
    public async Task Create_workspace_then_list_shows_it_with_the_Owner_role()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();

        var created = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test workspace");
        owner.Track(created.Id);
        var listed = await owner.Primary.Workspaces.ListWorkspacesAsync();

        Assert.AreEqual(CloudRole.Owner, created.Role);
        Assert.AreEqual("cp-test workspace", created.Name);
        var found = listed.Single(w => w.Id == created.Id);
        Assert.AreEqual(CloudRole.Owner, found.Role);
        Assert.AreEqual(0, found.SizeBytes);
    }

    [TestMethod]
    public async Task Invite_then_accept_by_a_second_user_lists_that_user_as_a_member()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await using var invitee = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();
        await invitee.SignInAsync();
        var workspace = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test invite");
        owner.Track(workspace.Id);

        var invite = await owner.Primary.Workspaces.InviteAsync(workspace.Id, invitee.Email, CloudRole.Editor);
        var open = await owner.Primary.Workspaces.ListInvitesAsync(workspace.Id);
        var joined = await invitee.Primary.Workspaces.AcceptInviteAsync(invite.Token);
        var members = await owner.Primary.Workspaces.ListMembersAsync(workspace.Id);

        Assert.AreEqual(invitee.Email, invite.Email);
        Assert.AreEqual(CloudRole.Editor, invite.Role);
        Assert.IsTrue(open.Any(i => i.Id == invite.Id));
        Assert.AreEqual(workspace.Id, joined.Id);
        Assert.AreEqual(CloudRole.Editor, joined.Role);
        Assert.AreEqual(CloudRole.Editor, members.Single(m => m.UserId == invitee.UserId).Role);
        Assert.AreEqual(CloudRole.Owner, members.Single(m => m.UserId == owner.UserId).Role);
        Assert.IsFalse((await owner.Primary.Workspaces.ListInvitesAsync(workspace.Id)).Any(i => i.Id == invite.Id));
    }

    [TestMethod]
    public async Task An_editor_cannot_invite_and_gets_Forbidden()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await using var editor = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();
        await editor.SignInAsync();
        var workspace = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test editor");
        owner.Track(workspace.Id);
        var invite = await owner.Primary.Workspaces.InviteAsync(workspace.Id, editor.Email, CloudRole.Editor);
        await editor.Primary.Workspaces.AcceptInviteAsync(invite.Token);

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.Forbidden>(
            () => editor.Primary.Workspaces.InviteAsync(workspace.Id, "someone@example.test", CloudRole.Editor));
    }

    [TestMethod]
    public async Task Revoke_invite_closes_it_and_a_second_revoke_throws_StateConflict()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();
        var workspace = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test revoke");
        owner.Track(workspace.Id);
        var invite = await owner.Primary.Workspaces.InviteAsync(workspace.Id, "someone@example.test", CloudRole.Editor);

        await owner.Primary.Workspaces.RevokeInviteAsync(invite.Id);

        Assert.IsFalse((await owner.Primary.Workspaces.ListInvitesAsync(workspace.Id)).Any(i => i.Id == invite.Id));
        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.StateConflict>(
            () => owner.Primary.Workspaces.RevokeInviteAsync(invite.Id));
    }

    [TestMethod]
    public async Task Create_workspace_with_an_empty_name_throws_InvalidArgument()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.InvalidArgument>(
            () => owner.Primary.Workspaces.CreateWorkspaceAsync("   "));
    }

    [TestMethod]
    public async Task Set_role_to_Owner_is_refused_with_InvalidArgument()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await using var editor = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();
        await editor.SignInAsync();
        var workspace = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test role");
        owner.Track(workspace.Id);
        var invite = await owner.Primary.Workspaces.InviteAsync(workspace.Id, editor.Email, CloudRole.Editor);
        await editor.Primary.Workspaces.AcceptInviteAsync(invite.Token);

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.InvalidArgument>(
            () => owner.Primary.Workspaces.SetRoleAsync(workspace.Id, editor.UserId, CloudRole.Owner));
        await owner.Primary.Workspaces.SetRoleAsync(workspace.Id, editor.UserId, CloudRole.Admin);

        var members = await owner.Primary.Workspaces.ListMembersAsync(workspace.Id);
        Assert.AreEqual(CloudRole.Admin, members.Single(m => m.UserId == editor.UserId).Role);
    }

    [TestMethod]
    public async Task Delete_workspace_removes_it_from_the_list()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();
        var workspace = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test delete");

        await owner.Primary.Workspaces.DeleteWorkspaceAsync(workspace.Id);

        Assert.IsFalse((await owner.Primary.Workspaces.ListWorkspacesAsync()).Any(w => w.Id == workspace.Id));
    }

    [TestMethod]
    public async Task Calls_without_a_session_throw_NotSignedIn()
    {
        var stack = CloudTestEnvironment.NewStack();

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.NotSignedIn>(
            () => stack.Workspaces.ListWorkspacesAsync());
    }
}
