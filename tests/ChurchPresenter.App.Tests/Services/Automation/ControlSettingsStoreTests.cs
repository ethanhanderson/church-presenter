using ChurchPresenter.App.Tests.Schemas;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Automation;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The machine-local control settings file and the API token (C822, C810, I170). Uses a real temp directory.</summary>
[TestClass]
public sealed class ControlSettingsStoreTests
{
    private string _root = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-control-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string FilePath => Path.Combine(_root, "MachineState", ControlSettingsStore.FileName);

    [TestMethod]
    public async Task C822_a_missing_file_loads_the_defaults_and_writes_nothing()
    {
        ControlSettingsStore store = Store();

        ControlSettings loaded = await store.LoadAsync();

        AssertSame(ControlSettings.Default, loaded);
        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    [DataRow("{ not json", DisplayName = "C822 malformed JSON")]
    [DataRow("", DisplayName = "C822 an empty file")]
    [DataRow("null", DisplayName = "C822 a JSON null")]
    [DataRow("{\"remoteApi\":{\"enabled\":true}}", DisplayName = "C822 no schema version")]
    [DataRow("{\"schemaVersion\":2}", DisplayName = "C822 a newer schema version")]
    [DataRow("{\"schemaVersion\":1,\"remoteApi\":{\"bindMode\":\"everywhere\"}}", DisplayName = "C822 an unknown bind mode")]
    [DataRow("{\"schemaVersion\":1,\"remoteApi\":{\"httpPort\":0}}", DisplayName = "C822 port 0")]
    [DataRow("{\"schemaVersion\":1,\"remoteApi\":{\"httpPort\":50002}}", DisplayName = "C822 equal ports")]
    [DataRow("{\"schemaVersion\":1,\"midiBindings\":[{\"kind\":\"noteOn\",\"number\":128,\"macroId\":\"m\"}]}", DisplayName = "C822 note 128")]
    public async Task C822_a_corrupt_file_loads_the_defaults_never_throws_and_is_never_written(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content);
        ControlSettingsStore store = Store();

        ControlSettings loaded = await store.LoadAsync();

        AssertSame(ControlSettings.Default, loaded);
        Assert.IsTrue(store.ReadFailed);
        Assert.IsTrue(((IControlSettingsStore)store).ReadFailed, "Settings › Control reads the lock through the interface.");
        Assert.IsNull(store.Current.RemoteApi.RemoteApiToken, "No token: the remote API refuses every state change.");
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => store.GetOrCreateApiTokenAsync());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => store.RegenerateApiTokenAsync());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => store.SaveAsync(Sample()));
        Assert.AreEqual(content, await File.ReadAllTextAsync(FilePath));
    }

    [TestMethod]
    public async Task C822_a_fresh_store_never_writes_over_a_corrupt_file_even_without_a_load()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, "{ not json");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Store().GetOrCreateApiTokenAsync());
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Store().SaveAsync(Sample()));

        Assert.AreEqual("{ not json", await File.ReadAllTextAsync(FilePath));
    }

    [TestMethod]
    public async Task C822_a_locked_file_is_read_failed_and_not_written()
    {
        await Store().SaveAsync(Sample());
        string before = await File.ReadAllTextAsync(FilePath);
        ControlSettingsStore store = Store();

        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await store.LoadAsync();
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => store.GetOrCreateApiTokenAsync());
        }

        Assert.IsTrue(store.ReadFailed);
        Assert.AreEqual(before, await File.ReadAllTextAsync(FilePath));
        await store.LoadAsync();
        Assert.IsFalse(store.ReadFailed, "A later load that reads the file clears the state.");
    }

    [TestMethod]
    public async Task C822_an_absent_file_gets_a_normal_first_write()
    {
        ControlSettingsStore store = Store();
        await store.LoadAsync();

        string token = await store.GetOrCreateApiTokenAsync();

        Assert.IsFalse(store.ReadFailed);
        Assert.IsTrue(File.Exists(FilePath));
        Assert.AreEqual(token, (await Store().LoadAsync()).RemoteApi.RemoteApiToken);
    }

    [TestMethod]
    [DataRow("short", DisplayName = "C810 a short stored token")]
    [DataRow("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", DisplayName = "C810 one repeated character")]
    [DataRow("0123456789abcdef 0123456789abcdef", DisplayName = "C810 white space")]
    public async Task C810_a_stored_token_that_breaks_the_rule_is_replaced_and_the_rest_kept(string weak)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string json = "{\"schemaVersion\":1,\"remoteApi\":{\"enabled\":true,\"httpPort\":8081,\"remoteApiToken\":" + System.Text.Json.JsonSerializer.Serialize(weak) + "}}";
        await File.WriteAllTextAsync(FilePath, json);
        ControlSettingsStore store = Store();

        ControlSettings loaded = await store.LoadAsync();
        string token = await store.GetOrCreateApiTokenAsync();

        Assert.IsFalse(store.ReadFailed);
        Assert.IsNull(loaded.RemoteApi.RemoteApiToken);
        Assert.AreEqual(8081, loaded.RemoteApi.HttpPort);
        Assert.AreNotEqual(weak, token);
        Assert.AreEqual(token, (await Store().LoadAsync()).RemoteApi.RemoteApiToken);
    }

    [TestMethod]
    public async Task C822_a_save_round_trips_through_a_fresh_store_and_raises_changed()
    {
        ControlSettingsStore store = Store();
        ControlSettings? raised = null;
        store.Changed += (_, settings) => raised = settings;
        ControlSettings saved = Sample();

        await store.SaveAsync(saved);
        ControlSettings loaded = await Store().LoadAsync();

        AssertSame(saved, loaded);
        Assert.AreSame(saved, raised);
        Assert.AreSame(saved, store.Current);
    }

    [TestMethod]
    public async Task C822_the_written_file_is_valid_against_the_schema_with_camel_case_names()
    {
        await Store().SaveAsync(Sample());
        string json = await File.ReadAllTextAsync(FilePath);

        Assert.IsEmpty(SchemaSet.Validate("machinestate.control.schema.json", json));
        StringAssert.Contains(json, "\"schemaVersion\": 1");
        StringAssert.Contains(json, "\"bindMode\": \"lan\"");
        StringAssert.Contains(json, "\"kind\": \"controlChange\"");
        StringAssert.Contains(json, "\"kind\": \"programChange\"");
        StringAssert.Contains(json, "\"deviceName\": \"Pad Controller\"");
        StringAssert.Contains(json, "\"dev-1\": \"Pad Controller\"");
        StringAssert.Contains(json, "\"order\": \"snapshotAtEdit\"");
    }

    [TestMethod]
    public async Task C822_the_default_file_is_valid_against_the_schema()
    {
        await Store().SaveAsync(ControlSettings.Default);

        Assert.IsEmpty(SchemaSet.Validate("machinestate.control.schema.json", await File.ReadAllTextAsync(FilePath)));
    }

    [TestMethod]
    [DataRow(0, 50002, DisplayName = "C822 port 0")]
    [DataRow(50001, 65536, DisplayName = "C822 port 65536")]
    [DataRow(50001, 50001, DisplayName = "C822 equal ports")]
    public async Task C822_a_bad_port_throws_and_writes_nothing(int http, int tcp)
    {
        ControlSettingsStore store = Store();
        var bad = new ControlSettings { RemoteApi = new ApiHostOptions { HttpPort = http, TcpPort = tcp } };

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(bad));

        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    public async Task C822_bad_midi_values_and_a_short_token_throw()
    {
        ControlSettingsStore store = Store();

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(new ControlSettings { MidiBindings = [new MidiMacroBinding(null, 17, MidiInputKind.NoteOn, 1, "m")] }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(new ControlSettings { MidiBindings = [new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 128, "m")] }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(new ControlSettings { MidiBindings = [new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 1, " ")] }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(new ControlSettings { MidiIndexMaps = [new MidiIndexMap(-1, "c", ControlIndexOrder.LiveOrder, [])] }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(new ControlSettings { RemoteApi = new ApiHostOptions { RemoteApiToken = "short" } }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(new ControlSettings { RemoteApi = new ApiHostOptions { RemoteApiToken = new string('z', 40) } }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.SaveAsync(new ControlSettings { RemoteApi = new ApiHostOptions { RemoteApiToken = "0123456789abcdef\t0123456789abcdef" } }));
        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    public async Task C810_the_token_is_generated_once_saved_and_kept_by_a_fresh_store()
    {
        ControlSettingsStore store = Store();
        int changes = 0;
        store.Changed += (_, _) => changes++;

        string first = await store.GetOrCreateApiTokenAsync();
        string again = await store.GetOrCreateApiTokenAsync();
        string fresh = await Store().GetOrCreateApiTokenAsync();

        Assert.IsGreaterThanOrEqualTo(32, first.Length);
        Assert.AreEqual(first, again);
        Assert.AreEqual(first, fresh);
        Assert.AreEqual(1, changes);
        Assert.AreEqual(first, (await Store().LoadAsync()).RemoteApi.RemoteApiToken);
    }

    [TestMethod]
    public async Task C810_a_fresh_store_that_never_loaded_keeps_the_stored_settings_when_it_creates_the_token()
    {
        ControlSettings saved = Sample() with { RemoteApi = Sample().RemoteApi with { RemoteApiToken = null } };
        await Store().SaveAsync(saved);

        string token = await Store().GetOrCreateApiTokenAsync();
        ControlSettings loaded = await Store().LoadAsync();

        AssertSame(saved with { RemoteApi = saved.RemoteApi with { RemoteApiToken = token } }, loaded);
    }

    [TestMethod]
    public async Task C810_concurrent_callers_get_one_token()
    {
        ControlSettingsStore store = Store();

        string[] tokens = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => store.GetOrCreateApiTokenAsync())));

        Assert.AreEqual(1, tokens.Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    public async Task C810_regenerate_replaces_the_token_and_saves_it()
    {
        ControlSettingsStore store = Store();
        string first = await store.GetOrCreateApiTokenAsync();

        string second = await store.RegenerateApiTokenAsync();

        Assert.AreNotEqual(first, second);
        Assert.AreEqual(second, (await Store().LoadAsync()).RemoteApi.RemoteApiToken);
    }

    [TestMethod]
    public async Task C822_the_file_is_under_the_machine_state_directory_only()
    {
        await Store().GetOrCreateApiTokenAsync();

        CollectionAssert.AreEquivalent(new[] { FilePath }, Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    [TestMethod]
    public async Task C822_an_update_from_a_page_never_overwrites_a_token_the_host_creates_at_the_same_time()
    {
        ControlSettingsStore store = Store();
        await store.LoadAsync();
        ControlSettings stale = store.Current;

        Task<string> created = store.GetOrCreateApiTokenAsync();
        Task<ControlSettings> updated = store.UpdateAsync(current => current with { RemoteApi = current.RemoteApi with { Enabled = true } });
        await Task.WhenAll(created, updated);

        ControlSettings reread = await Store().LoadAsync();
        Assert.IsNull(stale.RemoteApi.RemoteApiToken);
        Assert.AreEqual(await created, reread.RemoteApi.RemoteApiToken);
        Assert.IsTrue(reread.RemoteApi.Enabled);
    }

    [TestMethod]
    public async Task C822_an_update_starts_from_the_stored_value_not_from_a_copy_the_caller_holds()
    {
        ControlSettingsStore store = Store();
        await store.LoadAsync();
        string token = await store.GetOrCreateApiTokenAsync();

        ControlSettings saved = await store.UpdateAsync(current => current with { MidiInputDeviceIds = ["dev-9"] });

        Assert.AreEqual(token, saved.RemoteApi.RemoteApiToken);
        Assert.AreEqual(token, (await Store().LoadAsync()).RemoteApi.RemoteApiToken);
    }

    [TestMethod]
    public async Task C822_an_update_of_a_read_failed_store_throws_calls_no_edit_and_writes_nothing()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, "{ not json");
        ControlSettingsStore store = Store();
        await store.LoadAsync();
        bool called = false;

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateAsync(current => { called = true; return current; }));

        Assert.IsFalse(called);
        Assert.AreEqual("{ not json", await File.ReadAllTextAsync(FilePath));
    }

    [TestMethod]
    public async Task C822_an_update_that_breaks_a_rule_throws_and_writes_nothing()
    {
        ControlSettingsStore store = Store();
        await store.LoadAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => store.UpdateAsync(current => current with { RemoteApi = current.RemoteApi with { HttpPort = 0 } }));

        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    public async Task C822_a_reload_that_reads_a_hand_edit_raises_changed_once_and_an_unchanged_reload_raises_nothing()
    {
        ControlSettingsStore store = Store();
        await store.LoadAsync();
        var seen = new List<ControlSettings>();
        store.Changed += (_, settings) => seen.Add(settings);

        await Store().SaveAsync(Sample());
        await store.LoadAsync();
        await store.LoadAsync();

        AssertSame(Sample(), Assert.ContainsSingle(seen));
    }

    [TestMethod]
    public async Task C822_a_file_that_failed_and_now_reads_raises_changed_and_clears_read_failed()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, "{ not json");
        ControlSettingsStore store = Store();
        await store.LoadAsync();
        var seen = new List<ControlSettings>();
        store.Changed += (_, settings) => seen.Add(settings);

        File.Delete(FilePath);
        await Store().SaveAsync(Sample());
        await store.LoadAsync();

        Assert.IsFalse(store.ReadFailed);
        AssertSame(Sample(), Assert.ContainsSingle(seen));
    }

    [TestMethod]
    public void I170_the_record_text_never_holds_the_token()
    {
        ControlSettings settings = Sample();
        string token = settings.RemoteApi.RemoteApiToken!;

        string options = settings.RemoteApi.ToString();
        string whole = settings.ToString();

        Assert.IsFalse(options.Contains(token, StringComparison.Ordinal));
        Assert.IsFalse(whole.Contains(token, StringComparison.Ordinal));
        StringAssert.Contains(options, "RemoteApiToken = <redacted>");
        StringAssert.Contains(options, "HttpPort = 8081");
        StringAssert.Contains(new ApiHostOptions().ToString(), "RemoteApiToken = null");
    }

    private ControlSettingsStore Store()
    {
        string machineState = Path.Combine(_root, "MachineState");
        return new ControlSettingsStore(new FakeContentDirectoryService { GetMachineStateDirectoryHandler = () => machineState });
    }

    private static ControlSettings Sample() => new()
    {
        RemoteApi = new ApiHostOptions { Enabled = true, BindMode = ApiBindMode.Lan, HttpPort = 8081, TcpPort = 8082, RemoteApiToken = "k3J9x-Qp2Lr8Tz4Wm6Yv1Nc5Bd7Hf0Gs!" },
        MidiInputDeviceIds = ["dev-1"],
        MidiInputDeviceNames = new Dictionary<string, string> { ["dev-1"] = "Pad Controller" },
        MidiBindings =
        [
            new MidiMacroBinding(null, null, MidiInputKind.NoteOn, 60, "m-walk-in"),
            new MidiMacroBinding("dev-1", 2, MidiInputKind.ControlChange, 7, "m-fader", "Pad Controller"),
            new MidiMacroBinding("dev-1", 1, MidiInputKind.ProgramChange, 5, "m-scene"),
        ],
        MidiIndexMaps = [new MidiIndexMap(36, "c-service", ControlIndexOrder.SnapshotAtEdit, ["m-1", "m-2"])],
    };

    /// <summary>Structural equality: record equality compares the list members by reference.</summary>
    private static void AssertSame(ControlSettings expected, ControlSettings actual)
    {
        Assert.AreEqual(expected.RemoteApi, actual.RemoteApi);
        CollectionAssert.AreEqual(expected.MidiInputDeviceIds.ToList(), actual.MidiInputDeviceIds.ToList());
        CollectionAssert.AreEquivalent(expected.MidiInputDeviceNames.ToList(), actual.MidiInputDeviceNames.ToList());
        CollectionAssert.AreEqual(expected.MidiBindings.ToList(), actual.MidiBindings.ToList());
        Assert.HasCount(expected.MidiIndexMaps.Count, actual.MidiIndexMaps);
        for (int i = 0; i < expected.MidiIndexMaps.Count; i++)
        {
            MidiIndexMap want = expected.MidiIndexMaps[i];
            MidiIndexMap got = actual.MidiIndexMaps[i];
            Assert.AreEqual((want.StartNote, want.CollectionId, want.Order), (got.StartNote, got.CollectionId, got.Order));
            CollectionAssert.AreEqual(want.SnapshotTargetIds.ToList(), got.SnapshotTargetIds.ToList());
        }
    }
}
