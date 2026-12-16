using System.Security.Cryptography;
using System.Text;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud.Sync;

[TestClass]
public sealed class LocalSnapshotScannerTests
{
    private string _root = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    private string Write(string relative, string content)
    {
        var full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    private static string Sha(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    [TestMethod]
    public async Task Scan_returns_path_hash_and_size_of_a_synced_file()
    {
        Write("Presentations/Song/manifest.json", "hello");

        var result = await new LocalSnapshotScanner().ScanAsync(_root);

        var stamp = result[SyncPath.Parse("Presentations/Song/manifest.json")];
        Assert.AreEqual(Sha("hello"), stamp.Sha256);
        Assert.AreEqual(5, stamp.Size);
        Assert.HasCount(1, result);
    }

    [TestMethod]
    public async Task Scan_skips_machine_state_cloud_trash_temp_files_and_invalid_names()
    {
        Write("keep.json", "k");
        Write("MachineState/Cloud/x/SyncState.json", "m");
        Write("machinestate/y.json", "m");
        Write(".cloud-trash/old.json", "t");
        Write("Media/partial.tmp", "t");
        Write("Media/~lock.docx", "t");
        Write("Media/CON.txt", "t");

        var result = await new LocalSnapshotScanner().ScanAsync(_root);

        CollectionAssert.AreEquivalent(new[] { "keep.json" }, result.Keys.Select(k => k.Value!).ToArray());
    }

    [TestMethod]
    public async Task Scan_writes_nothing()
    {
        Write("a.json", "a");
        var before = Directory.GetFileSystemEntries(_root, "*", SearchOption.AllDirectories).Order().ToArray();

        await new LocalSnapshotScanner().ScanAsync(_root);

        CollectionAssert.AreEqual(before, Directory.GetFileSystemEntries(_root, "*", SearchOption.AllDirectories).Order().ToArray());
    }

    [TestMethod]
    public async Task The_hash_cache_is_reused_when_the_file_is_unchanged()
    {
        Write("a.json", "one");
        var scanner = new LocalSnapshotScanner();

        await scanner.ScanAsync(_root);
        var second = await scanner.ScanAsync(_root);

        Assert.AreEqual(1, scanner.HashComputations);
        Assert.AreEqual(Sha("one"), second[SyncPath.Parse("a.json")].Sha256);
    }

    [TestMethod]
    public async Task The_hash_cache_is_refreshed_when_the_file_changes()
    {
        var full = Write("a.json", "one");
        var scanner = new LocalSnapshotScanner();
        await scanner.ScanAsync(_root);

        File.WriteAllText(full, "two");
        File.SetLastWriteTimeUtc(full, File.GetLastWriteTimeUtc(full).AddMinutes(5));
        var second = await scanner.ScanAsync(_root);

        Assert.AreEqual(2, scanner.HashComputations);
        Assert.AreEqual(Sha("two"), second[SyncPath.Parse("a.json")].Sha256);
    }

    [TestMethod]
    public async Task A_locked_file_is_left_out_not_thrown()
    {
        Write("ok.json", "ok");
        var locked = Write("locked.json", "x");
        await using var hold = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var result = await new LocalSnapshotScanner().ScanAsync(_root);

        CollectionAssert.AreEquivalent(new[] { "ok.json" }, result.Keys.Select(k => k.Value!).ToArray());
    }

    [TestMethod]
    public async Task Scan_rejects_a_missing_content_root()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => new LocalSnapshotScanner().ScanAsync(Path.Combine(_root, "nope")));
    }
}
