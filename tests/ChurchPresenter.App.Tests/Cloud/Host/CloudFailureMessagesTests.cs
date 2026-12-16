using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.App.Tests.Cloud.Host;

[TestClass]
public sealed class CloudFailureMessagesTests
{
    private static readonly CloudFailure[] AllCases =
    [
        new CloudFailure.NotSignedIn(),
        new CloudFailure.Forbidden(),
        new CloudFailure.InvalidArgument(),
        new CloudFailure.StateConflict(),
        new CloudFailure.BlobMissing(),
        new CloudFailure.Offline(),
    ];

    [TestMethod(DisplayName = "I141 every failure case has a message that names no key or URL")]
    public void Every_case_has_a_clean_message()
    {
        foreach (var failure in AllCases)
        {
            var text = CloudFailureMessages.Describe(failure);
            Assert.IsFalse(string.IsNullOrWhiteSpace(text), failure.GetType().Name);
            Assert.DoesNotContain("http", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sb_", text, StringComparison.Ordinal);
        }
    }

    [TestMethod(DisplayName = "I137 Forbidden says an owner or admin role is needed")]
    public void Forbidden_names_the_role() =>
        Assert.Contains("owner or admin", CloudFailureMessages.Describe(new CloudFailure.Forbidden()));

    [TestMethod(DisplayName = "I141 InvalidArgument on a transfer names the size limit")]
    public void InvalidArgument_transfer_names_the_limit()
    {
        Assert.Contains("50 MB", CloudFailureMessages.Describe(new CloudFailure.InvalidArgument(), isFileTransfer: true));
        Assert.DoesNotContain("50 MB", CloudFailureMessages.Describe(new CloudFailure.InvalidArgument()));
    }

    [TestMethod(DisplayName = "I141 Offline says the user is offline")]
    public void Offline_says_offline() =>
        Assert.Contains("offline", CloudFailureMessages.Describe(new CloudFailure.Offline()));
}
