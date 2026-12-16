using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.App.Tests.Cloud.Remote;

/// <summary>Realtime postgres_changes on <c>cloud.workspace_files</c> (I138). A message is only a trigger.</summary>
[TestClass]
public sealed class SupabaseChangeFeedIntegrationTests
{
    [TestMethod]
    public async Task Another_clients_commit_reaches_the_subscriber_within_15_seconds()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await owner.SignInAsync();
        var workspace = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test feed");
        owner.Track(workspace.Id);
        var received = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var subscription = await owner.Primary.Feed.SubscribeAsync(workspace.Id, seq =>
        {
            received.TrySetResult(seq);
            return Task.CompletedTask;
        });

        var other = await owner.SignInNewStackAsync();
        var bytes = CloudTestEnvironment.RandomBlob();
        var sha = CloudTestEnvironment.Sha256Of(bytes);
        await other.Files.UploadBlobAsync(workspace.Id, sha, new MemoryStream(bytes));
        var commit = await other.Files.CommitFileAsync(workspace.Id, SyncPath.Parse("feed.txt"), 0, sha, bytes.Length, false, "other-device");

        var seq = await received.Task.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.IsTrue(commit.Accepted);
        Assert.AreEqual(commit.ChangeSeq, seq);
    }

    [TestMethod]
    public async Task Subscribe_without_a_session_throws_NotSignedIn()
    {
        var stack = CloudTestEnvironment.NewStack();

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<ChurchPresenter.Cloud.Remote.CloudFailure.NotSignedIn>(
            () => stack.Feed.SubscribeAsync(Guid.NewGuid(), _ => Task.CompletedTask));
    }
}
