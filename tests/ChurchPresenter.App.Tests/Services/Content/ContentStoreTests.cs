using System.Text.Json;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class ContentStoreTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    [TestMethod]
    public void GetStamp_returns_missing_failure_for_absent_file()
    {
        var store = new ContentStore(NullLogger<ContentStore>.Instance);
        var path = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"), "missing.json");

        var result = store.GetStamp(path);

        Assert.IsFalse(result.Succeeded);
        Assert.IsNotNull(result.Failure);
        Assert.AreEqual(ContentAccessFailureKind.Missing, result.Failure!.Kind);
        Assert.IsNotNull(result.Stamp);
        Assert.IsFalse(result.Stamp!.Exists);
    }

    [TestMethod]
    public async Task TryReadJsonAsync_classifies_corrupt_json()
    {
        var root = CreateTempRoot();
        var path = Path.Combine(root, "bad.json");
        await File.WriteAllTextAsync(path, "{not-json");
        var store = new ContentStore(NullLogger<ContentStore>.Instance);

        var result = await store.TryReadJsonAsync<TestRecord>(path, JsonOptions);

        Assert.IsFalse(result.Succeeded);
        Assert.IsNotNull(result.Failure);
        Assert.AreEqual(ContentAccessFailureKind.Corrupt, result.Failure!.Kind);
        Assert.IsNotNull(result.Stamp);
        Assert.IsTrue(result.Stamp!.Exists);
    }

    [TestMethod]
    public async Task TryWriteJsonAsync_writes_atomically_and_returns_stamp()
    {
        var root = CreateTempRoot();
        var path = Path.Combine(root, "state.json");
        var store = new ContentStore(NullLogger<ContentStore>.Instance);

        var result = await store.TryWriteJsonAsync(path, new TestRecord { Name = "Alpha" }, JsonOptions);

        Assert.IsTrue(result.Succeeded);
        Assert.IsNotNull(result.Value);
        Assert.IsTrue(result.Value!.Exists);
        Assert.IsTrue(File.Exists(path));

        var loaded = await store.TryReadJsonAsync<TestRecord>(path, JsonOptions);
        Assert.IsTrue(loaded.Succeeded);
        Assert.AreEqual("Alpha", loaded.Value!.Name);
    }

    [TestMethod]
    public void TryCopyFile_returns_destination_stamp()
    {
        var root = CreateTempRoot();
        var source = Path.Combine(root, "source.txt");
        var destination = Path.Combine(root, "nested", "destination.txt");
        File.WriteAllText(source, "content");
        var store = new ContentStore(NullLogger<ContentStore>.Instance);

        var result = store.TryCopyFile(source, destination);

        Assert.IsTrue(result.Succeeded);
        Assert.IsNotNull(result.Value);
        Assert.AreEqual(Path.GetFullPath(destination), result.Value!.Path);
        Assert.AreEqual<long?>(7, result.Value.Length);
    }

    [TestMethod]
    public void TryEnumerateFiles_reports_missing_directory()
    {
        var store = new ContentStore(NullLogger<ContentStore>.Instance);
        var path = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));

        var result = store.TryEnumerateFiles(path, "*.json", SearchOption.TopDirectoryOnly);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(ContentAccessFailureKind.Missing, result.Failure!.Kind);
    }

    private static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private sealed class TestRecord
    {
        public string Name { get; set; } = string.Empty;
    }
}
