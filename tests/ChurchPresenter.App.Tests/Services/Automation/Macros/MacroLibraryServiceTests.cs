using System.Text;
using System.Text.Json.Nodes;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Library contract: legacy upgrade on read, unreadable elements survive a save, structure-only save checks, duplicate, import. Enforces I167.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroLibraryServiceTests
{
    private static (MacroLibraryService Library, FakeShowConfig Config) Create(params string[] storedMacros)
    {
        var config = new FakeShowConfig();
        foreach (string json in storedMacros)
            config.Show.Macros.Add(JsonNode.Parse(json)!.AsObject());

        var validator = new MacroValidator(new MacroActionHandlerRegistry([]), new FakeMacroReferenceCatalog());
        return (new MacroLibraryService(config, validator), config);
    }

    private static MacroDefinition Macro(string id, params MacroAction[] actions) => new() { Id = id, Name = id, Actions = actions };

    [TestMethod]
    public async Task A_legacy_record_upgrades_on_load_and_stays_legacy_until_it_is_saved()
    {
        var (library, config) = Create("{\"id\":\"old\",\"name\":\"Old\",\"commandIds\":[\"clearGroup:g1\"]}");

        MacroCatalog catalog = await library.LoadAsync();

        Assert.IsInstanceOfType<ClearGroupAction>(catalog.Macros["old"].Actions.Single());
        Assert.IsNotNull(config.Show.Macros[0]["commandIds"]);
    }

    [TestMethod]
    public async Task An_unreadable_macro_survives_a_save_in_place_and_unchanged()
    {
        const string bad = "{\"id\":\"bad\",\"schemaVersion\":3,\"future\":{\"x\":1}}";
        var (library, config) = Create(bad, "{\"id\":\"ok\",\"name\":\"Ok\",\"actions\":[]}");
        JsonNode expected = JsonNode.Parse(bad)!;

        MacroCatalog loaded = await library.LoadAsync();
        MacroLibraryResult saved = await library.SaveMacroAsync(Macro("ok", new ClearAllAction { Id = "c" }));

        Assert.ContainsSingle(loaded.Unreadable);
        Assert.IsTrue(saved.Succeeded);
        Assert.AreEqual(2, config.Show.Macros.Count);
        Assert.IsTrue(JsonNode.DeepEquals(expected, config.Show.Macros[0]), "the unreadable element is written back unchanged at its position");
        Assert.AreEqual("ok", (string?)config.Show.Macros[1]["id"]);
        Assert.AreEqual((await library.SaveMacroAsync(Macro("bad"))).Error, MacroLibraryError.InvalidId, "an unreadable id cannot be replaced");
    }

    [TestMethod]
    public async Task A_save_that_makes_a_cycle_is_refused_and_writes_nothing()
    {
        var (library, config) = Create();
        Assert.IsTrue((await library.SaveMacroAsync(Macro("b", new RunMacroAction("a") { Id = "b1" }))).Succeeded);

        MacroLibraryResult result = await library.SaveMacroAsync(Macro("a", new RunMacroAction("b") { Id = "a1" }));

        Assert.AreEqual(MacroLibraryError.Invalid, result.Error);
        Assert.AreEqual(MacroValidationError.MacroCycle, result.Validation!.Error);
        Assert.ContainsSingle(config.Show.Macros);
        Assert.AreEqual(MacroLibraryError.InvalidId, (await library.SaveMacroAsync(Macro("  "))).Error);
    }

    [TestMethod]
    public async Task Duplicate_makes_a_new_id_a_copy_name_and_no_startup_or_triggers()
    {
        var (library, _) = Create();
        await library.SaveMacroAsync(Macro("a", new ClearAllAction { Id = "c" }) with
        {
            RunOnStartup = true,
            EventTriggers = [new MacroEventTrigger.LookActivated("l")],
        });

        MacroLibraryResult copy = await library.DuplicateMacroAsync("a");

        Assert.IsTrue(copy.Succeeded);
        MacroDefinition made = copy.Catalog.Macros.Values.Single(macro => macro.Id != "a");
        Assert.AreEqual(32, made.Id.Length);
        Assert.AreEqual("a copy", made.Name);
        Assert.IsFalse(made.RunOnStartup);
        Assert.IsEmpty(made.EventTriggers);
        Assert.AreEqual("c", made.Actions.Single().Id);
        Assert.AreEqual(MacroLibraryError.NotFound, (await library.DuplicateMacroAsync("none")).Error);
    }

    [TestMethod]
    public async Task Import_re_ids_a_clashing_macro_and_rewrites_the_runs_that_name_it_in_one_write()
    {
        var (library, config) = Create("{\"id\":\"a\",\"name\":\"Existing\",\"actions\":[]}");
        const string document = "{\"macros\":[{\"id\":\"b\",\"name\":\"B\",\"actions\":[{\"kind\":\"runMacro\",\"id\":\"x\",\"macroId\":\"a\"}]},"
            + "{\"id\":\"a\",\"name\":\"A\",\"actions\":[]}]}";

        MacroLibraryResult result = await library.ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(document)));

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(3, config.Show.Macros.Count);
        string newA = result.Catalog.Macros.Values.Single(macro => macro.Name == "A").Id;
        Assert.AreNotEqual("a", newA);
        Assert.AreEqual(newA, ((RunMacroAction)result.Catalog.Macros["b"].Actions.Single()).MacroId);
        Assert.AreEqual("Existing", result.Catalog.Macros["a"].Name);
    }

    [TestMethod]
    public async Task Import_of_a_macro_with_a_cycle_saves_nothing()
    {
        var (library, config) = Create();
        const string document = "{\"macros\":[{\"id\":\"a\",\"actions\":[{\"kind\":\"runMacro\",\"id\":\"x\",\"macroId\":\"a\"}]}]}";

        MacroLibraryResult result = await library.ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(document)));

        Assert.AreEqual(MacroLibraryError.Invalid, result.Error);
        Assert.IsEmpty(config.Show.Macros);
    }

    [TestMethod]
    public async Task A_save_keeps_unknown_top_level_properties_and_drops_legacy_keys()
    {
        var (library, config) = Create("{\"id\":\"a\",\"name\":\"A\",\"actions\":[],\"vendorNote\":{\"keep\":true}}",
            "{\"id\":\"old\",\"name\":\"Old\",\"commandIds\":[\"clearGroup:g\"],\"extra\":5}");

        MacroLibraryResult first = await library.SaveMacroAsync(Macro("a") with { Name = "Renamed" });
        MacroLibraryResult second = await library.SaveMacroAsync(Macro("old") with { Name = "New" });

        Assert.IsTrue(first.Succeeded && second.Succeeded);
        JsonObject a = config.Show.Macros[0];
        Assert.AreEqual("Renamed", (string?)a["name"]);
        Assert.IsTrue((bool?)a["vendorNote"]?["keep"]);
        JsonObject old = config.Show.Macros[1];
        Assert.IsNull(old["commandIds"]);
        Assert.AreEqual(5, (int?)old["extra"]);
        Assert.AreEqual(2, (int?)old["schemaVersion"]);
    }

    [TestMethod]
    public async Task A_failed_save_reports_IoFailed_and_restores_the_stored_lists()
    {
        var (library, config) = Create("{\"id\":\"a\",\"name\":\"A\",\"actions\":[]}");
        config.FailSave = true;

        MacroLibraryResult result = await library.SaveMacroAsync(Macro("b"));

        Assert.AreEqual(MacroLibraryError.IoFailed, result.Error);
        Assert.ContainsSingle(config.Show.Macros);
    }

    [TestMethod]
    public async Task Collections_drop_unknown_member_ids_and_delete_removes_the_macro_from_every_order()
    {
        var (library, config) = Create();
        await library.SaveMacroAsync(Macro("a"));
        await library.SaveCollectionAsync(new MacroCollection { Id = "c", Name = "C", Order = ["a", "ghost"] });

        Assert.AreEqual("a", library.Current.Collections.Single().Order.Single());

        await library.DeleteMacroAsync("a");

        Assert.IsEmpty(library.Current.Collections.Single().Order);
        Assert.AreEqual(MacroLibraryError.NotFound, (await library.DeleteCollectionAsync("none")).Error);
        Assert.IsTrue((await library.DeleteCollectionAsync("c")).Succeeded);
        Assert.IsEmpty(config.Show.MacroCollections);
    }

    private static MemoryStream Doc(string json) => new(Encoding.UTF8.GetBytes(json));

    [TestMethod]
    public async Task Import_keeps_membership_of_an_imported_collection_and_filters_its_order()
    {
        var (library, _) = Create("{\"id\":\"m0\",\"name\":\"M0\",\"actions\":[]}");
        const string document = "{\"macros\":[{\"id\":\"m1\",\"name\":\"M1\",\"collectionIds\":[\"c\",\"nope\"],\"actions\":[]}],"
            + "\"macroCollections\":[{\"id\":\"c\",\"name\":\"C\",\"order\":[\"m1\",\"m0\",\"ghost\"]}]}";

        MacroLibraryResult result = await library.ImportAsync(Doc(document));

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("c", result.Catalog.Macros["m1"].CollectionIds.Single());
        CollectionAssert.AreEqual(new[] { "m1", "m0" }, result.Catalog.Collections.Single().Order.ToArray());
    }

    [TestMethod]
    public async Task Import_re_ids_a_clashing_collection_and_remaps_the_membership()
    {
        var (library, config) = Create();
        await library.SaveCollectionAsync(new MacroCollection { Id = "c", Name = "Old" });
        const string document = "{\"macros\":[{\"id\":\"m1\",\"collectionIds\":[\"c\"],\"actions\":[]}],\"macroCollections\":[{\"id\":\"c\",\"name\":\"New\"}]}";

        MacroLibraryResult result = await library.ImportAsync(Doc(document));

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(2, config.Show.MacroCollections.Count);
        MacroCollection imported = result.Catalog.Collections.Single(collection => collection.Name == "New");
        Assert.AreNotEqual("c", imported.Id);
        Assert.AreEqual(imported.Id, result.Catalog.Macros["m1"].CollectionIds.Single());
    }

    [TestMethod]
    public async Task Import_rewrites_StopMacro_and_a_RunMacro_inside_an_If_branch()
    {
        var (library, _) = Create("{\"id\":\"a\",\"name\":\"Existing\",\"actions\":[]}");
        const string document = "{\"macros\":[{\"id\":\"a\",\"name\":\"A\",\"actions\":[]},{\"id\":\"b\",\"actions\":["
            + "{\"kind\":\"stopMacro\",\"id\":\"s\",\"macroId\":\"a\"},"
            + "{\"kind\":\"if\",\"id\":\"i\",\"condition\":{\"kind\":\"lookActive\",\"lookId\":\"l\"},\"then\":[{\"kind\":\"runMacro\",\"id\":\"r\",\"macroId\":\"a\"}]}]}]}";

        MacroLibraryResult result = await library.ImportAsync(Doc(document));

        Assert.IsTrue(result.Succeeded, result.Validation?.Message);
        string newA = result.Catalog.Macros.Values.Single(macro => macro.Name == "A").Id;
        MacroDefinition b = result.Catalog.Macros["b"];
        Assert.AreEqual(newA, ((StopMacroAction)b.Actions[0]).MacroId);
        Assert.AreEqual(newA, ((RunMacroAction)((IfAction)b.Actions[1]).Then.Single()).MacroId);
    }

    [TestMethod]
    public async Task Import_of_a_document_that_does_not_read_is_Invalid()
    {
        var (library, config) = Create();

        MacroLibraryResult result = await library.ImportAsync(Doc("{\"macros\":[{\"id\":\"a\",\"schemaVersion\":9}]}"));

        Assert.AreEqual(MacroLibraryError.Invalid, result.Error);
        Assert.IsEmpty(config.Show.Macros);
    }

    [TestMethod]
    public async Task A_save_the_config_reports_as_failed_changes_nothing_and_raises_no_Changed()
    {
        var (library, config) = Create("{\"id\":\"a\",\"name\":\"A\",\"actions\":[]}");
        MacroCatalog loaded = await library.LoadAsync();
        int raised = 0;
        library.Changed += (_, _) => raised++;
        config.FailedFiles = ["Show"];

        MacroLibraryResult result = await library.SaveMacroAsync(Macro("b"));

        Assert.AreEqual(MacroLibraryError.IoFailed, result.Error);
        Assert.AreSame(loaded, library.Current);
        Assert.AreEqual(0, raised);
        Assert.ContainsSingle(config.Show.Macros);
    }

    [TestMethod]
    public async Task Changed_is_raised_once_per_successful_save()
    {
        var (library, _) = Create();
        List<long> versions = [];
        library.Changed += (_, catalog) => versions.Add(catalog.Version);

        await library.SaveMacroAsync(Macro("a"));
        await library.SaveMacroAsync(Macro("b"));

        Assert.AreEqual(2, versions.Count);
        Assert.IsGreaterThan(versions[0], versions[1]);
    }

    [TestMethod]
    public async Task A_refused_edit_still_publishes_a_catalog_that_changed_on_disk()
    {
        var (library, config) = Create();
        await library.LoadAsync();
        config.Show.Macros.Add(JsonNode.Parse("{\"id\":\"late\",\"name\":\"Late\",\"actions\":[]}")!.AsObject());

        MacroLibraryResult result = await library.DeleteMacroAsync("none");

        Assert.AreEqual(MacroLibraryError.NotFound, result.Error);
        Assert.IsTrue(library.Current.Macros.ContainsKey("late"));
    }

    [TestMethod]
    public async Task Deleting_a_collection_removes_its_id_from_the_stored_collectionIds_of_its_members()
    {
        var (library, config) = Create("{\"id\":\"a\",\"name\":\"A\",\"actions\":[],\"collectionIds\":[\"c\",\"d\"],\"vendor\":1}");
        await library.SaveCollectionAsync(new MacroCollection { Id = "c", Name = "C" });
        await library.SaveCollectionAsync(new MacroCollection { Id = "d", Name = "D" });

        MacroLibraryResult result = await library.DeleteCollectionAsync("C");

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("d", result.Catalog.Macros["a"].CollectionIds.Single());
        Assert.AreEqual(1, (int?)config.Show.Macros[0]["vendor"]);
        Assert.AreEqual("d", (string?)config.Show.Macros[0]["collectionIds"]![0]);
    }

    [TestMethod]
    public async Task Macro_ids_match_case_insensitively_on_save_and_delete()
    {
        var (library, config) = Create();
        await library.SaveMacroAsync(Macro("Abc"));

        await library.SaveMacroAsync(Macro("aBC") with { Name = "Second" });

        Assert.ContainsSingle(config.Show.Macros);
        Assert.IsTrue((await library.DeleteMacroAsync("ABC")).Succeeded);
        Assert.IsEmpty(config.Show.Macros);
    }

    private sealed class FakeShowConfig : ISharedConfigService
    {
        public bool FailSave { get; set; }

        public IReadOnlyList<string> FailedFiles { get; set; } = [];

        public Task<ConfigSaveResult> TrySaveAsync(CancellationToken cancellationToken = default) =>
            SaveAsync(cancellationToken).ContinueWith(_ => new ConfigSaveResult(FailedFiles), cancellationToken);

        public OutputConfig Output { get; } = new();

        public ShowConfig Show { get; } = new();

        public StageConfig Stage { get; } = new();

        public EditorConfig Editor { get; } = new();

        public ReflowConfig Reflow { get; } = new();

        public AppearanceConfig Appearance { get; } = new();

        public LibraryManagementConfig LibraryManagement { get; } = new();

        public SupportConfig Support { get; } = new();
        public ChurchPresenter.Backend.Audio.AudioRoutingDocument Audio { get; private set; } = new();

        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SaveAsync(CancellationToken cancellationToken = default) =>
            FailSave ? throw new IOException("disk full") : Task.CompletedTask;

        public void UpdateOutput(Action<OutputConfig> mutator) => mutator(Output);

        public void UpdateShow(Action<ShowConfig> mutator) => mutator(Show);

        public void UpdateStage(Action<StageConfig> mutator) => mutator(Stage);

        public void UpdateEditor(Action<EditorConfig> mutator) => mutator(Editor);

        public void UpdateReflow(Action<ReflowConfig> mutator) => mutator(Reflow);

        public void UpdateAppearance(Action<AppearanceConfig> mutator) => mutator(Appearance);

        public void UpdateLibraryManagement(Action<LibraryManagementConfig> mutator) => mutator(LibraryManagement);

        public void UpdateSupport(Action<SupportConfig> mutator) => mutator(Support);

        public void UpdateAudio(ChurchPresenter.Backend.Audio.AudioRoutingDocument document) => Audio = document;
    }
}
