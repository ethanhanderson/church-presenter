using ChurchPresenter.App.Tests.Schemas;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Automation;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The machine-local Macros panel view state file (C825). Uses a real temp directory; the store under test is never faked.</summary>
[TestClass]
public sealed class MacroPanelStateStoreTests
{
    private string _root = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-macro-panel-state-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string FilePath => Path.Combine(_root, "MachineState", MacroPanelStateStore.FileName);

    private MacroPanelStateStore Store()
    {
        string machineState = Path.Combine(_root, "MachineState");
        return new MacroPanelStateStore(new FakeContentDirectoryService { GetMachineStateDirectoryHandler = () => machineState });
    }

    [TestMethod]
    public async Task A_missing_file_loads_the_defaults_and_writes_nothing()
    {
        MacroPanelStateStore store = Store();

        Assert.AreEqual(MacroPanelViewState.Default, store.Current, "the defaults before the first load");
        Assert.AreEqual(MacroPanelViewState.Default, await store.LoadAsync());
        Assert.AreEqual(new MacroPanelViewState(string.Empty, string.Empty, "list"), MacroPanelViewState.Default);
        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    public async Task A_save_round_trips_through_a_fresh_instance()
    {
        var saved = new MacroPanelViewState("c1", "walk", MacroPanelViewState.GridMode);
        MacroPanelStateStore store = Store();

        await store.SaveAsync(saved);
        MacroPanelViewState loaded = await Store().LoadAsync();

        Assert.AreEqual(saved, loaded);
        Assert.AreEqual(saved, store.Current);
        Assert.IsTrue(loaded.IsGrid);
        Assert.IsFalse(File.Exists(FilePath + ".tmp"), "the write is a temporary file, then a move");
    }

    [TestMethod]
    [DataRow("{ not json", DisplayName = "malformed JSON")]
    [DataRow("", DisplayName = "an empty file")]
    [DataRow("null", DisplayName = "a JSON null")]
    [DataRow("{\"collectionId\":\"c1\"}", DisplayName = "no schema version")]
    [DataRow("{\"schemaVersion\":2,\"collectionId\":\"c1\"}", DisplayName = "a newer schema version")]
    [DataRow("{\"schemaVersion\":1,\"collectionId\":5}", DisplayName = "a number for the collection")]
    public async Task A_bad_file_loads_the_defaults_never_throws_and_the_next_save_replaces_it(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content);
        MacroPanelStateStore store = Store();

        Assert.AreEqual(MacroPanelViewState.Default, await store.LoadAsync());

        var next = new MacroPanelViewState("c2", string.Empty, MacroPanelViewState.ListMode);
        await store.SaveAsync(next);
        Assert.AreEqual(next, await Store().LoadAsync(), "view state has no read-failed lock");
    }

    [TestMethod]
    public async Task Unknown_view_modes_and_null_text_read_as_the_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, "{\"schemaVersion\":1,\"collectionId\":null,\"filter\":null,\"viewMode\":\"tiles\"}");

        Assert.AreEqual(MacroPanelViewState.Default, await Store().LoadAsync());

        await Store().SaveAsync(new MacroPanelViewState(null!, null!, "GRID"));
        Assert.AreEqual(MacroPanelViewState.Default, await Store().LoadAsync(), "a save normalizes too; view modes are case-sensitive names");
    }

    [TestMethod]
    public async Task The_written_file_is_valid_against_the_schema()
    {
        await Store().SaveAsync(new MacroPanelViewState("c1", "walk in", MacroPanelViewState.GridMode));
        string json = await File.ReadAllTextAsync(FilePath);

        Assert.IsEmpty(SchemaSet.Validate("machinestate.macropanel.schema.json", json));
        StringAssert.Contains(json, "\"schemaVersion\": 1");
        StringAssert.Contains(json, "\"viewMode\": \"grid\"");

        await Store().SaveAsync(MacroPanelViewState.Default);
        Assert.IsEmpty(SchemaSet.Validate("machinestate.macropanel.schema.json", await File.ReadAllTextAsync(FilePath)), "All Macros is the empty id");
    }

    [TestMethod]
    public void From_maps_the_panel_values()
    {
        Assert.AreEqual(new MacroPanelViewState("c1", "x", "grid"), MacroPanelViewState.From("c1", "x", isGrid: true));
        Assert.AreEqual(MacroPanelViewState.Default, MacroPanelViewState.From(null, null, isGrid: false));
    }

    [TestMethod]
    public void A_late_restore_keeps_each_value_the_operator_changed_during_the_load()
    {
        var saved = new MacroPanelViewState("c1", "saved", MacroPanelViewState.GridMode);
        var current = new MacroPanelViewState("c2", "typed", MacroPanelViewState.ListMode);

        Assert.AreEqual(saved, MacroPanelViewState.Restore(saved, current, MacroPanelViewFields.None), "no operator change: the saved state shows");
        Assert.AreEqual(
            new MacroPanelViewState("c1", "saved", MacroPanelViewState.ListMode),
            MacroPanelViewState.Restore(saved, current, MacroPanelViewFields.ViewMode),
            "a click on the list toggle during startup is not undone by the restore");
        Assert.AreEqual(current, MacroPanelViewState.Restore(saved, current, MacroPanelViewFields.Collection | MacroPanelViewFields.Filter | MacroPanelViewFields.ViewMode));
    }
}
