using System.Text.Json;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud.Sync;

[TestClass]
public sealed class SyncStateStoreTests
{
    private string _temp = null!;
    private string _contentRoot = null!;
    private string _machineState = null!;

    [TestInitialize]
    public void Setup()
    {
        _temp = Path.Combine(Path.GetTempPath(), "cp-syncstate-" + Guid.NewGuid().ToString("N"));
        _contentRoot = Path.Combine(_temp, "content");
        _machineState = Path.Combine(_temp, "appdata", "MachineState");
        Directory.CreateDirectory(_contentRoot);
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_temp, recursive: true);

    private SyncStateStore NewStore() => new(() => _machineState);

    private static SyncState Sample(Guid id, long cursor = 7) => new(
        id,
        "device-a",
        cursor,
        new Dictionary<SyncPath, BaseEntry>
        {
            [SyncPath.Parse("Presentations/Song/manifest.json")] = new(SyncPath.Parse("Presentations/Song/manifest.json"), "abc", 3),
            [SyncPath.Parse("Media/a.png")] = new(SyncPath.Parse("Media/a.png"), "def", 9),
        },
        new DateTimeOffset(2026, 11, 14, 10, 0, 0, TimeSpan.Zero));

    private string StatePath(Guid id) => Path.Combine(_machineState, "Cloud", id.ToString("D"), "SyncState.json");

    [TestMethod]
    public async Task Load_returns_null_when_no_file_exists()
    {
        Assert.IsNull(await NewStore().LoadAsync(Guid.NewGuid()));
    }

    [TestMethod]
    public async Task A_new_store_instance_reads_what_the_old_one_wrote()
    {
        var id = Guid.NewGuid();
        await NewStore().SaveAsync(Sample(id));

        var loaded = await NewStore().LoadAsync(id);

        Assert.IsNotNull(loaded);
        Assert.AreEqual(id, loaded.WorkspaceId);
        Assert.AreEqual("device-a", loaded.DeviceId);
        Assert.AreEqual(7, loaded.Cursor);
        Assert.AreEqual(Sample(id).PausedUntil, loaded.PausedUntil);
        Assert.HasCount(2, loaded.Baseline);
        Assert.AreEqual(9, loaded.Baseline[SyncPath.Parse("media/A.PNG")].Revision);
    }

    [TestMethod]
    public async Task Save_writes_under_machine_state_and_nothing_under_the_content_root()
    {
        var id = Guid.NewGuid();
        await NewStore().SaveAsync(Sample(id));

        Assert.IsTrue(File.Exists(StatePath(id)));
        Assert.IsEmpty(Directory.GetFileSystemEntries(_contentRoot));
    }

    [TestMethod]
    public async Task Save_leaves_no_temp_file_and_overwrites_the_old_state()
    {
        var id = Guid.NewGuid();
        var store = NewStore();
        await store.SaveAsync(Sample(id, cursor: 1));
        await store.SaveAsync(Sample(id, cursor: 2));

        Assert.AreEqual(2, (await store.LoadAsync(id))!.Cursor);
        Assert.HasCount(1, Directory.GetFiles(Path.GetDirectoryName(StatePath(id))!));
    }

    [TestMethod]
    public async Task A_crash_simulated_temp_file_never_replaces_a_good_file()
    {
        var id = Guid.NewGuid();
        await NewStore().SaveAsync(Sample(id));
        var directory = Path.GetDirectoryName(StatePath(id))!;
        await File.WriteAllTextAsync(Path.Combine(directory, "SyncState.json." + Guid.NewGuid().ToString("N") + ".tmp"), "{ \"workspaceId\": ");

        var loaded = await NewStore().LoadAsync(id);

        Assert.IsNotNull(loaded);
        Assert.AreEqual(7, loaded.Cursor);
    }

    [TestMethod]
    public async Task A_save_that_fails_before_the_swap_keeps_the_old_file_byte_identical()
    {
        var id = Guid.NewGuid();
        var store = NewStore();
        await store.SaveAsync(Sample(id));
        var before = await File.ReadAllBytesAsync(StatePath(id));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => store.SaveAsync(Sample(id, cursor: 99), cancelled.Token));

        CollectionAssert.AreEqual(before, await File.ReadAllBytesAsync(StatePath(id)));
        Assert.HasCount(1, Directory.GetFiles(Path.GetDirectoryName(StatePath(id))!));
    }

    [TestMethod]
    [DataRow("not json at all")]
    [DataRow("")]
    [DataRow("{\"workspaceId\":\"00000000-0000-0000-0000-000000000000\",\"deviceId\":\"d\",\"cursor\":1,\"baseline\":{\"CON/x\":{\"path\":\"CON/x\",\"sha256\":\"a\",\"revision\":1}}}")]
    public async Task A_damaged_file_loads_as_no_state(string content)
    {
        var id = Guid.NewGuid();
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath(id))!);
        await File.WriteAllTextAsync(StatePath(id), content);

        Assert.IsNull(await NewStore().LoadAsync(id));
    }

    [TestMethod]
    public async Task A_file_stored_for_another_workspace_loads_as_no_state()
    {
        var stored = Guid.NewGuid();
        var asked = Guid.NewGuid();
        await NewStore().SaveAsync(Sample(stored));
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath(asked))!);
        File.Copy(StatePath(stored), StatePath(asked));

        Assert.IsNull(await NewStore().LoadAsync(asked));
    }

    [TestMethod]
    public async Task The_state_file_holds_no_token_field()
    {
        var id = Guid.NewGuid();
        await NewStore().SaveAsync(Sample(id));

        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(StatePath(id)));
        var names = json.RootElement.EnumerateObject().Select(p => p.Name).ToArray();

        CollectionAssert.AreEquivalent(new[] { "workspaceId", "deviceId", "cursor", "baseline", "pausedUntil" }, names);
    }

    [TestMethod]
    public void The_path_converter_round_trips_values_and_rejects_invalid_text()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new SyncPathJsonConverter());
        var path = SyncPath.Parse("Media/a.png");

        Assert.AreEqual(path, JsonSerializer.Deserialize<SyncPath>(JsonSerializer.Serialize(path, options), options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SyncPath>("\"../x\"", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SyncPath>("5", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(SyncPath), options));
    }
}
