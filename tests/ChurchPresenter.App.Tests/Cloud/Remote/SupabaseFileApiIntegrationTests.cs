using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.App.Tests.Cloud.Remote;

/// <summary>File rows, compare-and-set, paging, and blobs against the hosted project (I138, I139).</summary>
[TestClass]
public sealed class SupabaseFileApiIntegrationTests
{
    private const string Device = "cp-test-device";

    [TestMethod]
    public async Task Upload_twice_is_success_and_the_blob_exists_and_downloads_with_the_same_bytes()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var bytes = CloudTestEnvironment.RandomBlob(1024);
        var sha = CloudTestEnvironment.Sha256Of(bytes);
        var files = owner.Primary.Files;

        Assert.IsFalse(await files.BlobExistsAsync(workspace.Id, sha));
        await files.UploadBlobAsync(workspace.Id, sha, new MemoryStream(bytes));
        await files.UploadBlobAsync(workspace.Id, sha, new MemoryStream(bytes));

        Assert.IsTrue(await files.BlobExistsAsync(workspace.Id, sha));
        using var downloaded = new MemoryStream();
        await files.DownloadBlobAsync(workspace.Id, sha, downloaded);
        CollectionAssert.AreEqual(bytes, downloaded.ToArray());
        Assert.AreEqual(sha, CloudTestEnvironment.Sha256Of(downloaded.ToArray()));
    }

    [TestMethod]
    public async Task Commit_with_base_zero_is_accepted_and_a_stale_base_is_refused_with_the_current_values()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var path = SyncPath.Parse("Presentations/Song/slides.json");
        var first = await UploadAsync(owner, workspace.Id);
        var second = await UploadAsync(owner, workspace.Id);
        var files = owner.Primary.Files;

        var accepted = await files.CommitFileAsync(workspace.Id, path, 0, first.Sha, first.Bytes.Length, false, Device);
        var stale = await files.CommitFileAsync(workspace.Id, path, 0, second.Sha, second.Bytes.Length, false, Device);
        var next = await files.CommitFileAsync(workspace.Id, path, accepted.Revision, second.Sha, second.Bytes.Length, false, Device);

        Assert.IsTrue(accepted.Accepted);
        Assert.AreEqual(1, accepted.Revision);
        Assert.IsTrue(accepted.ChangeSeq > 0);
        Assert.IsFalse(stale.Accepted);
        Assert.AreEqual(1, stale.Revision);
        Assert.AreEqual(accepted.ChangeSeq, stale.ChangeSeq);
        Assert.AreEqual(first.Sha, stale.CurrentSha256);
        Assert.IsTrue(next.Accepted);
        Assert.AreEqual(2, next.Revision);
        Assert.IsTrue(next.ChangeSeq > accepted.ChangeSeq);
    }

    [TestMethod]
    public async Task A_refused_commit_on_an_absent_row_reports_revision_zero_and_no_sha()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var blob = await UploadAsync(owner, workspace.Id);

        var refused = await owner.Primary.Files.CommitFileAsync(
            workspace.Id, SyncPath.Parse("a.txt"), 5, blob.Sha, blob.Bytes.Length, false, Device);

        Assert.IsFalse(refused.Accepted);
        Assert.AreEqual(0, refused.Revision);
        Assert.AreEqual(0, refused.ChangeSeq);
        Assert.IsNull(refused.CurrentSha256);
    }

    [TestMethod]
    public async Task List_changes_pages_by_change_seq_with_HasMore_and_NextCursor_and_includes_tombstones()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var files = owner.Primary.Files;
        var blob = await UploadAsync(owner, workspace.Id);
        var seqs = new List<long>();
        foreach (var name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            var result = await files.CommitFileAsync(workspace.Id, SyncPath.Parse(name), 0, blob.Sha, blob.Bytes.Length, false, Device);
            seqs.Add(result.ChangeSeq);
        }

        var tombstone = await files.CommitFileAsync(workspace.Id, SyncPath.Parse("a.txt"), 1, blob.Sha, 0, true, Device);
        var firstPage = await files.ListChangesAsync(workspace.Id, 0, 2);
        var secondPage = await files.ListChangesAsync(workspace.Id, firstPage.NextCursor, 2);
        var thirdPage = await files.ListChangesAsync(workspace.Id, secondPage.NextCursor, 2);
        var emptyPage = await files.ListChangesAsync(workspace.Id, thirdPage.NextCursor, 100);

        // One row per path: the tombstone commit moved a.txt behind b.txt and c.txt, so the rows in change_seq order are b, c, a.
        Assert.AreEqual(2, firstPage.Entries.Count);
        Assert.IsTrue(firstPage.HasMore);
        Assert.AreEqual(seqs[2], firstPage.NextCursor);
        Assert.AreEqual("b.txt", firstPage.Entries[0].Path.Value);
        Assert.AreEqual("c.txt", firstPage.Entries[1].Path.Value);
        Assert.AreEqual(1, secondPage.Entries.Count);
        Assert.IsFalse(secondPage.HasMore);
        Assert.AreEqual(tombstone.ChangeSeq, secondPage.NextCursor);
        Assert.IsTrue(secondPage.Entries[0].Deleted);
        Assert.AreEqual(0, secondPage.Entries[0].Size);
        Assert.AreEqual(0, thirdPage.Entries.Count);
        Assert.IsFalse(thirdPage.HasMore);
        Assert.AreEqual(secondPage.NextCursor, thirdPage.NextCursor);
        Assert.AreEqual(0, emptyPage.Entries.Count);
        Assert.AreEqual(thirdPage.NextCursor, emptyPage.NextCursor);
    }

    [TestMethod]
    public async Task List_changes_clamps_the_limit_to_the_range_1_to_1000()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var blob = await UploadAsync(owner, workspace.Id);
        await owner.Primary.Files.CommitFileAsync(workspace.Id, SyncPath.Parse("a.txt"), 0, blob.Sha, blob.Bytes.Length, false, Device);
        await owner.Primary.Files.CommitFileAsync(workspace.Id, SyncPath.Parse("b.txt"), 0, blob.Sha, blob.Bytes.Length, false, Device);

        var page = await owner.Primary.Files.ListChangesAsync(workspace.Id, 0, 0);

        Assert.AreEqual(1, page.Entries.Count);
        Assert.IsTrue(page.HasMore);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => owner.Primary.Files.ListChangesAsync(workspace.Id, -1, 10));
    }

    [TestMethod]
    public async Task Commit_without_its_blob_throws_BlobMissing()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var bytes = CloudTestEnvironment.RandomBlob();

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.BlobMissing>(
            () => owner.Primary.Files.CommitFileAsync(
                workspace.Id, SyncPath.Parse("x.txt"), 0, CloudTestEnvironment.Sha256Of(bytes), bytes.Length, false, Device));
    }

    [TestMethod]
    public async Task Commit_with_an_invalid_hash_throws_InvalidArgument()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.InvalidArgument>(
            () => owner.Primary.Files.CommitFileAsync(workspace.Id, SyncPath.Parse("x.txt"), 0, "not-a-hash", 1, false, Device));
    }

    [TestMethod]
    public async Task Download_of_a_missing_blob_throws_BlobMissing()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var sha = CloudTestEnvironment.Sha256Of(CloudTestEnvironment.RandomBlob());

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.BlobMissing>(
            () => owner.Primary.Files.DownloadBlobAsync(workspace.Id, sha, new MemoryStream()));
    }

    [TestMethod]
    public async Task A_non_member_commit_throws_Forbidden()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        await using var stranger = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        await stranger.SignInAsync();
        var bytes = CloudTestEnvironment.RandomBlob();

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.Forbidden>(
            () => stranger.Primary.Files.CommitFileAsync(
                workspace.Id, SyncPath.Parse("x.txt"), 0, CloudTestEnvironment.Sha256Of(bytes), bytes.Length, false, Device));
    }

    [TestMethod]
    public async Task A_default_path_throws_ArgumentException()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);

        await Assert.ThrowsAsync<ArgumentException>(
            () => owner.Primary.Files.CommitFileAsync(workspace.Id, default, 0, new string('a', 64), 1, false, Device));
    }

    [TestMethod]
    public async Task Calls_without_a_session_throw_NotSignedIn()
    {
        var stack = CloudTestEnvironment.NewStack();

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.NotSignedIn>(
            () => stack.Files.ListChangesAsync(Guid.NewGuid(), 0, 10));
    }

    [TestMethod]
    public async Task Upload_above_the_size_limit_throws_InvalidArgument_without_a_network_call()
    {
        // No session and no server: the guard must fire before any call.
        var stack = CloudTestEnvironment.NewStack();
        using var big = new LengthOnlyStream(60L * 1024 * 1024);

        await SupabaseAuthClientIntegrationTests.AssertFailureAsync<CloudFailure.InvalidArgument>(
            () => stack.Files.UploadBlobAsync(Guid.NewGuid(), new string('a', 64), big));
    }

    [TestMethod]
    public async Task Download_streams_a_multi_megabyte_blob_with_the_same_bytes()
    {
        await using var owner = await CloudTestEnvironment.CreateUserAsync();
        var workspace = await OwnerWorkspaceAsync(owner);
        var bytes = CloudTestEnvironment.RandomBlob(5 * 1024 * 1024);
        var sha = CloudTestEnvironment.Sha256Of(bytes);
        await owner.Primary.Files.UploadBlobAsync(workspace.Id, sha, new MemoryStream(bytes));

        using var downloaded = new MemoryStream();
        await owner.Primary.Files.DownloadBlobAsync(workspace.Id, sha, downloaded);

        Assert.AreEqual(sha, CloudTestEnvironment.Sha256Of(downloaded.ToArray()));
    }

    private sealed class LengthOnlyStream(long length) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("The guard must not read the stream.");
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static async Task<CloudWorkspaceSummary> OwnerWorkspaceAsync(CloudTestUser owner)
    {
        await owner.SignInAsync();
        var workspace = await owner.Primary.Workspaces.CreateWorkspaceAsync("cp-test files");
        owner.Track(workspace.Id);
        return workspace;
    }

    private static async Task<(byte[] Bytes, string Sha)> UploadAsync(CloudTestUser owner, Guid workspaceId)
    {
        var bytes = CloudTestEnvironment.RandomBlob();
        var sha = CloudTestEnvironment.Sha256Of(bytes);
        await owner.Primary.Files.UploadBlobAsync(workspaceId, sha, new MemoryStream(bytes));
        return (bytes, sha);
    }
}
