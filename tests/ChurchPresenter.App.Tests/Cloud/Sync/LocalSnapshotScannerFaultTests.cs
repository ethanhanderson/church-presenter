using ChurchPresenter.App.Tests.Cloud.Engine;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud.Sync;

[TestClass]
public sealed class LocalSnapshotScannerFaultTests
{
    private string _root = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-scanfault-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "Media", "sub"));
        File.WriteAllText(Path.Combine(_root, "Media", "sub", "a.txt"), "inside");
        File.WriteAllText(Path.Combine(_root, "Media", "b.txt"), "outside");
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    [TestMethod]
    public async Task A_folder_that_cannot_be_read_fails_the_scan_instead_of_hiding_its_files()
    {
        using (new DenyListingScope(Path.Combine(_root, "Media", "sub")))
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new LocalSnapshotScanner().ScanAsync(_root));

        var scan = await new LocalSnapshotScanner().ScanAsync(_root);
        Assert.HasCount(2, scan);
    }
}
