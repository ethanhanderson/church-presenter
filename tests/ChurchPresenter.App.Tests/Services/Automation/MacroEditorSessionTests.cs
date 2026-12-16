using System.Text;
using System.Text.Json.Nodes;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The macro editor session over the real <see cref="MacroLibraryService"/> and a fake shared config (C808, C817). Enforces I164 and I172.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroEditorSessionTests
{
    private static readonly MacroDefinition Sample = new()
    {
        Id = "m",
        Name = "Sample",
        Actions =
        [
            new ClearAllAction { Id = "a" },
            new IfAction(new MacroCondition.All([]), [new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" }], [new ClearAllAction { Id = "e" }]) { Id = "if" },
            new SetLookAction("look") { Id = "b" },
        ],
    };

    private static async Task<(IMacroEditorService Service, MacroLibraryService Library, FakeConfig Config)> CreateAsync(params MacroDefinition[] stored)
    {
        var config = new FakeConfig();
        var registry = new MacroActionHandlerRegistry([]);
        var validator = new MacroValidator(registry, new FakeMacroReferenceCatalog());
        var library = new MacroLibraryService(config, validator);
        await library.LoadAsync();
        foreach (MacroDefinition macro in stored)
            Assert.IsTrue((await library.SaveMacroAsync(macro)).Succeeded);

        IMacroAutomationService engine = MacroTestRig.CreateEngine(library, [], MacroTestRig.AcceptingDispatcher(), new FakeDeferredEffects());
        return (new MacroEditorService(library, validator, new NoRefresh(), engine), library, config);
    }

    private static MacroActionSlot Else => new("if", MacroIfBranch.Else);

    [TestMethod]
    public void Insert_and_remove_work_in_the_top_level_and_in_both_branches()
    {
        MacroDefinition inserted = MacroDraftEdits.Insert(Sample, new MacroActionSlot("if", MacroIfBranch.Then), 1, new ClearAllAction { Id = "n1" });
        inserted = MacroDraftEdits.Insert(inserted, Else, 0, new ClearAllAction { Id = "n2" });
        inserted = MacroDraftEdits.Insert(inserted, MacroActionSlot.TopLevel, 3, new ClearAllAction { Id = "n3" });

        IfAction branch = (IfAction)inserted.Actions[1];
        CollectionAssert.AreEqual(new[] { "w", "n1" }, branch.Then.Select(a => a.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "n2", "e" }, branch.Else!.Select(a => a.Id).ToArray());
        Assert.AreEqual("n3", inserted.Actions[3].Id);

        MacroDefinition removed = MacroDraftEdits.Remove(inserted, "W");
        Assert.AreEqual("n1", Assert.ContainsSingle(((IfAction)removed.Actions[1]).Then).Id, "ids match case-insensitively at any depth");
        Assert.HasCount(1, ((IfAction)MacroDraftEdits.Remove(inserted, "n2").Actions[1]).Else!);
        Assert.HasCount(2, MacroDraftEdits.Remove(Sample, "if").Actions, "an If action leaves with its branches");
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Insert(Sample, MacroActionSlot.TopLevel, 0, new ClearAllAction { Id = "E" }), "an id nested in a branch counts");
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Insert(Sample, new MacroActionSlot("missing"), 0, new ClearAllAction { Id = "x" }));
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Insert(Sample, new MacroActionSlot("a"), 0, new ClearAllAction { Id = "x" }), "a is not an If action");
    }

    [TestMethod]
    public void Move_into_out_of_and_within_branches_counts_the_index_after_removal()
    {
        MacroDefinition into = MacroDraftEdits.Move(Sample, "b", new MacroActionSlot("if", MacroIfBranch.Then), 0);
        CollectionAssert.AreEqual(new[] { "b", "w" }, ((IfAction)into.Actions[1]).Then.Select(a => a.Id).ToArray());
        Assert.HasCount(2, into.Actions);

        MacroDefinition outOf = MacroDraftEdits.Move(Sample, "w", MacroActionSlot.TopLevel, 0);
        CollectionAssert.AreEqual(new[] { "w", "a", "if", "b" }, outOf.Actions.Select(a => a.Id).ToArray());
        Assert.IsEmpty(((IfAction)outOf.Actions[2]).Then);

        MacroDefinition within = MacroDraftEdits.Move(Sample, "a", MacroActionSlot.TopLevel, 2);
        CollectionAssert.AreEqual(new[] { "if", "b", "a" }, within.Actions.Select(a => a.Id).ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MacroDraftEdits.Move(Sample, "a", MacroActionSlot.TopLevel, 3), "only two remain after removal");
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Move(Sample, "if", new MacroActionSlot("w"), 0));
    }

    [TestMethod]
    public void Replace_and_set_enabled_change_one_action_and_duplicate_gives_fresh_nested_ids()
    {
        MacroDefinition replaced = MacroDraftEdits.Replace(Sample, new SetLookAction("other") { Id = "b", Note = "n" });
        Assert.AreEqual("other", ((SetLookAction)replaced.Actions[2]).LookId);
        Assert.AreEqual("look", ((SetLookAction)Sample.Actions[2]).LookId);
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Replace(Sample, new ClearAllAction { Id = "none" }));

        MacroDefinition disabled = MacroDraftEdits.SetEnabled(Sample, "w", false);
        Assert.IsFalse(((IfAction)disabled.Actions[1]).Then.Single().Enabled);

        MacroDefinition copied = MacroDraftEdits.DuplicateAction(Sample, "if");
        IfAction copy = (IfAction)copied.Actions[2];
        Assert.AreNotEqual("if", copy.Id);
        Assert.IsTrue(Guid.TryParse(copy.Id, out _) && Guid.TryParse(copy.Then.Single().Id, out _) && Guid.TryParse(copy.Else!.Single().Id, out _));
        Assert.IsInstanceOfType<WaitAction>(copy.Then.Single());
    }

    [TestMethod]
    public void I164_an_unknown_action_survives_edits_and_a_save_and_a_duplicate_gets_its_own_id()
    {
        const string raw = "{\"id\":\"u1\",\"kind\":\"futureKind\",\"nested\":{\"k\":[1,2]}}";
        MacroDefinition macro = Sample with { Actions = [.. Sample.Actions, new UnsupportedMacroAction("futureKind", raw) { Id = "u1" }] };

        MacroDefinition edited = MacroDraftEdits.Move(MacroDraftEdits.Replace(macro, new SetLookAction("x") { Id = "b" }), "u1", MacroActionSlot.TopLevel, 0);
        UnsupportedMacroAction kept = Assert.IsInstanceOfType<UnsupportedMacroAction>(edited.Actions[0]);
        Assert.AreEqual(raw, kept.RawJson);

        MacroDefinition copied = MacroDraftEdits.DuplicateAction(macro, "u1");
        UnsupportedMacroAction copy = Assert.IsInstanceOfType<UnsupportedMacroAction>(copied.Actions[^1]);
        Assert.AreNotEqual("u1", copy.Id);
        Assert.AreEqual(copy.Id, (string?)JsonNode.Parse(copy.RawJson)!["id"], "the raw JSON carries the new id");
        Assert.AreEqual("futureKind", (string?)JsonNode.Parse(copy.RawJson)!["kind"]);
    }

    [TestMethod]
    public async Task I164_a_saved_session_writes_the_unknown_action_back_unchanged()
    {
        const string raw = "{\"id\":\"u1\",\"kind\":\"futureKind\",\"nested\":{\"k\":[1,2]}}";
        var (service, library, config) = await CreateAsync(Sample with { Actions = [new UnsupportedMacroAction("futureKind", raw) { Id = "u1" }, new ClearAllAction { Id = "a" }] });
        using IMacroEditorSession session = (await service.OpenAsync("m"))!;

        session.Update(macro => MacroDraftEdits.Move(macro, "a", MacroActionSlot.TopLevel, 0));
        Assert.IsTrue((await session.SaveAsync()).Succeeded);

        JsonArray actions = config.Show.Macros[0]["actions"]!.AsArray();
        Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(raw), actions[1]));
        Assert.IsInstanceOfType<UnsupportedMacroAction>(library.Current.Macros["m"].Actions[1]);
    }

    [TestMethod]
    public async Task The_draft_carries_name_color_icon_collections_startup_retrigger_and_triggers_through_a_save()
    {
        var (service, library, _) = await CreateAsync(Sample);
        Assert.IsTrue((await library.SaveCollectionAsync(new MacroCollection { Id = "c1", Name = "Sunday" })).Succeeded);
        using IMacroEditorSession session = (await service.OpenAsync("m"))!;

        session.Update(macro => macro with
        {
            Name = "Renamed",
            Color = "#FF0000",
            Icon = "play",
            CollectionIds = ["c1", "gone"],
            RunOnStartup = true,
            Retrigger = MacroRetriggerPolicy.Ignore,
            EventTriggers = [new MacroEventTrigger.LookActivated("l")],
        });
        Assert.IsTrue((await session.SaveAsync()).Succeeded);

        MacroDefinition saved = library.Current.Macros["m"];
        Assert.AreEqual("Renamed", saved.Name);
        Assert.AreEqual("#FF0000", saved.Color);
        Assert.AreEqual("play", saved.Icon);
        Assert.IsTrue(saved.RunOnStartup);
        Assert.AreEqual(MacroRetriggerPolicy.Ignore, saved.Retrigger);
        Assert.IsInstanceOfType<MacroEventTrigger.LookActivated>(Assert.ContainsSingle(saved.EventTriggers));
        CollectionAssert.AreEqual(new[] { "c1" }, saved.CollectionIds.ToArray(), "the library drops unknown collections");
        Assert.IsFalse(session.IsDirty, "the session follows the library's normalized copy");
        Assert.AreEqual(MacroEditorConflict.None, session.Conflict);
    }

    [TestMethod]
    public async Task Create_makes_a_new_unsaved_macro_that_saves_through_the_library_only()
    {
        var (service, library, config) = await CreateAsync();
        Assert.IsTrue((await library.SaveCollectionAsync(new MacroCollection { Id = "c1", Name = "Sunday" })).Succeeded);

        using IMacroEditorSession session = await service.CreateAsync("c1");

        Assert.IsNull(session.Stored);
        Assert.IsTrue(session.IsDirty);
        Assert.AreEqual("New Macro", session.Draft.Name);
        Assert.IsEmpty(session.Draft.Actions);
        Assert.AreEqual(MacroRetriggerPolicy.Restart, session.Draft.Retrigger);
        Assert.IsFalse(session.Draft.RunOnStartup);
        CollectionAssert.AreEqual(new[] { "c1" }, session.Draft.CollectionIds.ToArray());
        Assert.IsTrue(Guid.TryParse(session.Draft.Id, out _));
        Assert.IsEmpty(config.Show.Macros, "nothing is stored before a save");

        session.Update(macro => macro with { Name = "Mine" });
        session.Revert();
        Assert.AreEqual("New Macro", session.Draft.Name);

        session.Update(macro => macro with { Name = "Mine" });
        Assert.IsTrue((await session.SaveAsync()).Succeeded);
        Assert.AreEqual("Mine", (string?)config.Show.Macros.Single()["name"]);
        Assert.IsFalse(session.IsDirty);
        Assert.AreEqual(session.Draft.Id, session.Stored!.Id);
    }

    [TestMethod]
    public async Task Validation_follows_each_update_and_a_refused_save_keeps_the_draft()
    {
        var (service, library, config) = await CreateAsync(Sample);
        using IMacroEditorSession session = (await service.OpenAsync("m"))!;
        Assert.IsTrue(session.Validation.IsValid);
        int raised = 0;
        session.Changed += (_, _) => raised++;

        session.Update(macro => MacroDraftEdits.Insert(macro, MacroActionSlot.TopLevel, 0, new ClearAllAction { Id = string.Empty }));

        Assert.AreEqual(MacroValidationError.DuplicateActionId, session.Validation.Error);
        Assert.AreEqual(1, raised);
        MacroLibraryResult refused = await session.SaveAsync();
        Assert.AreEqual(MacroLibraryError.Invalid, refused.Error);
        Assert.IsTrue(session.IsDirty);
        Assert.HasCount(4, session.Draft.Actions);
        Assert.HasCount(3, library.Current.Macros["m"].Actions);
        Assert.AreEqual(3, config.Show.Macros[0]["actions"]!.AsArray().Count);

        session.Revert();
        Assert.IsTrue(session.Validation.IsValid);
        Assert.IsFalse(session.IsDirty);
    }

    [TestMethod]
    public async Task A_stored_change_conflicts_with_a_dirty_draft_a_save_overwrites_and_a_delete_is_reported()
    {
        var (service, library, _) = await CreateAsync(Sample);
        using IMacroEditorSession dirty = (await service.OpenAsync("m"))!;
        using IMacroEditorSession clean = (await service.OpenAsync("m"))!;
        dirty.Update(macro => macro with { Name = "Mine" });

        Assert.IsTrue((await library.SaveMacroAsync(Sample with { Name = "Theirs" })).Succeeded);

        Assert.AreEqual(MacroEditorConflict.ChangedOnDisk, dirty.Conflict);
        Assert.AreEqual("Mine", dirty.Draft.Name);
        Assert.AreEqual("Theirs", clean.Draft.Name);
        Assert.AreEqual("Theirs", clean.Stored!.Name);
        Assert.AreEqual(MacroEditorConflict.None, clean.Conflict);

        Assert.IsTrue((await dirty.SaveAsync()).Succeeded);
        Assert.AreEqual("Mine", library.Current.Macros["m"].Name, "last writer wins");
        Assert.AreEqual(MacroEditorConflict.None, dirty.Conflict);

        Assert.IsTrue((await library.DeleteMacroAsync("m")).Succeeded);
        Assert.AreEqual(MacroEditorConflict.DeletedOnDisk, dirty.Conflict);
        Assert.IsTrue((await dirty.SaveAsync()).Succeeded, "a save creates it again");
        Assert.IsTrue(library.Current.Macros.ContainsKey("m"));
        Assert.AreEqual(MacroEditorConflict.None, dirty.Conflict);
    }

    [TestMethod]
    public async Task Open_returns_null_for_an_unreadable_macro_and_a_disposed_session_stops_listening()
    {
        var (service, library, config) = await CreateAsync(Sample);
        config.Show.Macros.Add(JsonNode.Parse("{\"id\":\"bad\",\"schemaVersion\":9}")!.AsObject());
        await library.LoadAsync();

        Assert.IsNull(await service.OpenAsync("bad"));

        IMacroEditorSession session = (await service.OpenAsync("m"))!;
        int raised = 0;
        session.Changed += (_, _) => raised++;
        session.Dispose();
        Assert.IsTrue((await library.SaveMacroAsync(Sample with { Name = "X" })).Succeeded);
        Assert.AreEqual(0, raised);
    }

    [TestMethod]
    public async Task A_macro_saved_by_the_editor_exports_and_imports_through_the_library()
    {
        var (service, library, _) = await CreateAsync();
        using IMacroEditorSession session = await service.CreateAsync();
        session.Update(macro => MacroDraftEdits.Insert(macro with { Name = "Made in editor" }, MacroActionSlot.TopLevel, 0, new ClearAllAction { Id = "a" }));
        Assert.IsTrue((await session.SaveAsync()).Succeeded);
        using var stream = new MemoryStream();

        await library.ExportAsync([session.Draft.Id], stream);
        stream.Position = 0;
        MacroLibraryResult imported = await library.ImportAsync(stream);

        Assert.IsTrue(imported.Succeeded);
        Assert.HasCount(2, library.Current.Macros, "the import gets a new id because the macro exists");
        Assert.IsTrue(library.Current.Macros.Values.All(macro => macro.Name == "Made in editor" && macro.Actions.Single().Id == "a"));
    }

    [TestMethod]
    public async Task The_highlight_follows_the_run_handle_of_the_stored_macro()
    {
        var wait = new MacroDefinition { Id = "w", Name = "w", Actions = [new WaitAction(TimeSpan.FromMinutes(5)) { Id = "slow" }] };
        var config = new FakeConfig();
        var registry = new MacroActionHandlerRegistry([]);
        var validator = new MacroValidator(registry, new FakeMacroReferenceCatalog());
        var library = new MacroLibraryService(config, validator);
        await library.LoadAsync();
        Assert.IsTrue((await library.SaveMacroAsync(wait)).Succeeded);
        IMacroAutomationService engine = MacroTestRig.CreateEngine(library, [], MacroTestRig.AcceptingDispatcher(), new FakeDeferredEffects());
        using IMacroEditorSession session = (await new MacroEditorService(library, validator, new NoRefresh(), engine).OpenAsync("w"))!;
        Assert.IsEmpty(session.ActiveActionIds);

        MacroRunHandle handle = engine.Start(new MacroRunRequest("w", MacroTriggerKind.ShowControls));

        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => session.ActiveActionIds.Contains("slow")));
        Assert.IsTrue(engine.Cancel(handle.RunId));
        await handle.Completion;
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => session.ActiveActionIds.Count == 0));
    }

    [TestMethod]
    public void The_highlight_matches_the_macro_id_without_case_and_ignores_runs_between_actions()
    {
        DateTimeOffset now = DateTimeOffset.UnixEpoch;
        MacroRunStatus[] active =
        [
            new(Guid.NewGuid(), "outer", MacroTriggerKind.Remote, now, "x", "M", null),
            new(Guid.NewGuid(), "m", MacroTriggerKind.Remote, now, "y", "m", null),
            new(Guid.NewGuid(), "m", MacroTriggerKind.Remote, now, null, null, null),
        ];

        CollectionAssert.AreEquivalent(new[] { "x", "y" }, MacroRunHighlight.ActiveActionIds(active, "m").ToArray());
    }

    private const string Raw = "{\"id\":\"u1\",\"kind\":\"futureKind\",\"nested\":{\"id\":\"inner\"}}";

    private static MacroDefinition WithUnknownInBranch() => Sample with
    {
        Actions = [new IfAction(new MacroCondition.All([]), [new UnsupportedMacroAction("futureKind", Raw) { Id = "u1" }]) { Id = "if" }, new ClearAllAction { Id = "a" }],
    };

    [TestMethod]
    public void I164_duplicating_and_moving_an_unknown_action_inside_an_if_branch_keeps_its_raw_json()
    {
        MacroDefinition macro = WithUnknownInBranch();

        MacroDefinition copied = MacroDraftEdits.DuplicateAction(macro, "u1");
        IfAction branch = (IfAction)copied.Actions[0];
        UnsupportedMacroAction copy = Assert.IsInstanceOfType<UnsupportedMacroAction>(branch.Then[1]);
        Assert.AreNotEqual("u1", copy.Id);
        JsonNode raw = JsonNode.Parse(copy.RawJson)!;
        Assert.AreEqual(copy.Id, (string?)raw["id"]);
        Assert.AreEqual("inner", (string?)raw["nested"]!["id"], "ids nested in the raw JSON are copied as they are");

        MacroDefinition moved = MacroDraftEdits.Move(macro, "u1", MacroActionSlot.TopLevel, 1);
        Assert.AreEqual(Raw, Assert.IsInstanceOfType<UnsupportedMacroAction>(moved.Actions[1]).RawJson);
        Assert.IsEmpty(((IfAction)moved.Actions[0]).Then);
    }

    [TestMethod]
    public void I164_set_enabled_and_replace_on_an_unsupported_action_write_into_the_raw_json()
    {
        MacroDefinition macro = WithUnknownInBranch();

        MacroDefinition off = MacroDraftEdits.SetEnabled(macro, "u1", false);
        UnsupportedMacroAction disabled = Assert.IsInstanceOfType<UnsupportedMacroAction>(((IfAction)off.Actions[0]).Then.Single());
        Assert.IsFalse(disabled.Enabled);
        Assert.IsFalse((bool)JsonNode.Parse(disabled.RawJson)!["enabled"]!);
        Assert.AreEqual("futureKind", (string?)JsonNode.Parse(disabled.RawJson)!["kind"]);

        MacroDefinition on = MacroDraftEdits.SetEnabled(off, "u1", true);
        Assert.IsNull(JsonNode.Parse(Assert.IsInstanceOfType<UnsupportedMacroAction>(((IfAction)on.Actions[0]).Then.Single()).RawJson)!["enabled"]);

        MacroDefinition noted = MacroDraftEdits.Replace(macro, new UnsupportedMacroAction("futureKind", Raw) { Id = "u1", Note = "careful" });
        Assert.AreEqual("careful", (string?)JsonNode.Parse(Assert.IsInstanceOfType<UnsupportedMacroAction>(((IfAction)noted.Actions[0]).Then.Single()).RawJson)!["note"]);
    }

    [TestMethod]
    public void Replace_refuses_an_id_used_elsewhere_but_allows_the_replaced_trees_own_ids()
    {
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Replace(Sample, new IfAction(new MacroCondition.All([]), [new ClearAllAction { Id = "a" }]) { Id = "if" }), "a duplicates the top-level action a");
        MacroAction nested = new IfAction(new MacroCondition.All([]), [new ClearAllAction { Id = "A" }]) { Id = "if" };
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Replace(Sample, nested), "a nested id of the replacement collides with action a");

        MacroAction keep = new IfAction(new MacroCondition.Not(new MacroCondition.All([])), [new WaitAction(TimeSpan.FromSeconds(2)) { Id = "w" }]) { Id = "if" };
        MacroDefinition replaced = MacroDraftEdits.Replace(Sample, keep);
        Assert.IsInstanceOfType<MacroCondition.Not>(((IfAction)replaced.Actions[1]).Condition);
    }

    [TestMethod]
    public async Task Our_own_save_never_sets_a_conflict_even_though_the_library_raises_Changed_first()
    {
        var (service, _, _) = await CreateAsync(Sample);
        using IMacroEditorSession session = (await service.OpenAsync("m"))!;
        session.Update(macro => macro with { Name = "Mine" });
        List<MacroEditorConflict> seen = [];
        session.Changed += (_, _) => seen.Add(session.Conflict);

        Assert.IsTrue((await session.SaveAsync()).Succeeded);

        Assert.IsNotEmpty(seen);
        Assert.IsTrue(seen.All(conflict => conflict == MacroEditorConflict.None));
        Assert.IsFalse(session.IsDirty);
    }

    [TestMethod]
    public async Task An_update_while_a_save_is_in_flight_stays_in_the_draft_and_keeps_it_dirty()
    {
        var (service, library, _) = await CreateAsync(Sample);
        var gated = new GatedLibrary(library);
        var validator = new MacroValidator(new MacroActionHandlerRegistry([]), new FakeMacroReferenceCatalog());
        IMacroAutomationService engine = MacroTestRig.CreateEngine(library, [], MacroTestRig.AcceptingDispatcher(), new FakeDeferredEffects());
        using IMacroEditorSession session = (await new MacroEditorService(gated, validator, new NoRefresh(), engine).OpenAsync("m"))!;
        session.Update(macro => macro with { Name = "First" });

        Task<MacroLibraryResult> save = session.SaveAsync();
        session.Update(macro => macro with { Name = "Later" });
        gated.Release();
        Assert.IsTrue((await save).Succeeded);

        Assert.AreEqual("Later", session.Draft.Name);
        Assert.AreEqual("First", session.Stored!.Name);
        Assert.IsTrue(session.IsDirty);
        Assert.AreEqual(MacroEditorConflict.None, session.Conflict);
    }

    [TestMethod]
    public async Task Dispose_twice_is_safe_unsubscribes_both_events_and_later_calls_throw()
    {
        var (_, library, _) = await CreateAsync(Sample);
        var engine = new CountingEngine();
        var validator = new MacroValidator(new MacroActionHandlerRegistry([]), new FakeMacroReferenceCatalog());
        IMacroEditorSession session = (await new MacroEditorService(library, validator, new NoRefresh(), engine).OpenAsync("m"))!;
        Assert.AreEqual(1, engine.Subscribers);

        session.Dispose();
        session.Dispose();

        Assert.AreEqual(0, engine.Subscribers);
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.Update(macro => macro with { Name = "x" }));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => session.SaveAsync());
    }

    private sealed class GatedLibrary(IMacroLibraryService inner) : IMacroLibraryService
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate.SetResult();

        public MacroCatalog Current => inner.Current;

        public event EventHandler<MacroCatalog>? Changed { add => inner.Changed += value; remove => inner.Changed -= value; }

        public Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default) => inner.LoadAsync(cancellationToken);

        public async Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default)
        {
            await _gate.Task;
            return await inner.SaveMacroAsync(macro, cancellationToken);
        }

        public Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default) => inner.DeleteMacroAsync(macroId, cancellationToken);

        public Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default) => inner.DuplicateMacroAsync(macroId, cancellationToken);

        public Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default) => inner.SaveCollectionAsync(collection, cancellationToken);

        public Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => inner.DeleteCollectionAsync(collectionId, cancellationToken);

        public Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default) => inner.ExportAsync(macroIds, destination, cancellationToken);

        public Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default) => inner.ImportAsync(source, cancellationToken);
    }

    private sealed class CountingEngine : IMacroAutomationService
    {
        public int Subscribers { get; private set; }

        public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged { add => Subscribers++; remove => Subscribers--; }

        public IReadOnlyList<MacroRunStatus> ActiveRuns => [];

        public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public bool Cancel(Guid runId) => false;

        public int CancelAll(string? macroId = null) => 0;
    }

    private sealed class NoRefresh : IMacroReferenceRefresh
    {
        public Task RefreshMediaAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeConfig : ISharedConfigService
    {
        public Task<ConfigSaveResult> TrySaveAsync(CancellationToken cancellationToken = default) => Task.FromResult(new ConfigSaveResult([]));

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

        public Task SaveAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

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
