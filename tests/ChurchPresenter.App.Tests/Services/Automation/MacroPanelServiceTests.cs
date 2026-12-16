using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>
/// The panel write path over the real <see cref="MacroLibraryService"/> and a fake shared config: one editor session per change, save only when the
/// edit adds no error, collection writes, popover commit and discard (C825, I172, I173).
/// </summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed partial class MacroPanelServiceTests
{
    private static readonly MacroDefinition Sample = new()
    {
        Id = "m",
        Name = "Walk In",
        Actions = [new ClearAllAction { Id = "a" }, new SetLookAction("look") { Id = "b" }],
    };

    private sealed record Rig(MacroPanelService Service, MacroLibraryService Library, CountingRefresh Refresh, MacroValidator Validator);

    private static async Task<Rig> CreateAsync(params MacroDefinition[] stored)
    {
        var registry = new MacroActionHandlerRegistry([]);
        var validator = new MacroValidator(registry, new FakeMacroReferenceCatalog());
        var library = new MacroLibraryService(new FakeConfig(), validator);
        await library.LoadAsync();
        foreach (MacroDefinition macro in stored)
            Assert.IsTrue((await library.SaveMacroAsync(macro)).Succeeded, macro.Id);

        IMacroAutomationService engine = MacroTestRig.CreateEngine(library, [], MacroTestRig.AcceptingDispatcher(), new FakeDeferredEffects());
        var refresh = new CountingRefresh();
        var editors = new MacroEditorService(library, validator, refresh, engine);
        // The media and icon commands have their own tests (MacroPanelImportTests); these fakes are never called here.
        var service = new MacroPanelService(editors, validator, library, engine, new FakeMediaLibraryService(), new FakeContentDirectoryService());
        return new Rig(service, library, refresh, validator);
    }

    private static async Task<Rig> WithCollectionsAsync()
    {
        Rig rig = await CreateAsync();
        Assert.IsTrue((await rig.Library.SaveCollectionAsync(new MacroCollection { Id = "c1", Name = "Sunday" })).Succeeded);
        Assert.IsTrue((await rig.Library.SaveCollectionAsync(new MacroCollection { Id = "c2", Name = "Youth" })).Succeeded);
        foreach (MacroDefinition macro in new MacroDefinition[]
        {
            Sample with { Id = "x", Name = "Alpha", CollectionIds = ["c1"] },
            Sample with { Id = "y", Name = "Bravo", CollectionIds = ["c1", "c2"] },
            Sample with { Id = "z", Name = "Charlie", CollectionIds = ["c1"] },
        })
        {
            Assert.IsTrue((await rig.Library.SaveMacroAsync(macro)).Succeeded);
        }

        return rig;
    }

    [TestMethod]
    public async Task EditAsync_saves_a_rename_without_a_media_refresh()
    {
        Rig rig = await CreateAsync(Sample);

        MacroPanelEditResult result = await rig.Service.EditAsync("m", macro => MacroPanelEdits.Rename(macro, "Doors Open"));

        Assert.AreEqual(new MacroPanelEditResult(MacroPanelEditOutcome.Saved, "m", null), result);
        Assert.AreEqual("Doors Open", rig.Library.Current.Macros["m"].Name);
        Assert.AreEqual(0, rig.Refresh.Count, "a quick edit opens its session without the media refresh (C817)");
    }

    [TestMethod]
    public async Task EditAsync_is_Unchanged_for_an_equal_macro_and_NotFound_for_an_absent_id()
    {
        Rig rig = await CreateAsync(Sample);
        long version = rig.Library.Current.Version;

        Assert.AreEqual(MacroPanelEditOutcome.Unchanged, (await rig.Service.EditAsync("m", macro => MacroPanelEdits.Rename(macro, "Walk In"))).Outcome);
        Assert.AreEqual(MacroPanelEditOutcome.Unchanged, (await rig.Service.EditAsync("m", macro => macro with { Actions = [.. macro.Actions] })).Outcome, "content equality, not list references");
        Assert.AreEqual(version, rig.Library.Current.Version, "nothing was written");
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.EditAsync("none", macro => MacroPanelEdits.Rename(macro, "X"))).Outcome);
    }

    [TestMethod]
    public async Task EditAsync_that_adds_an_error_is_Invalid_and_writes_nothing()
    {
        Rig rig = await CreateAsync(Sample);
        long version = rig.Library.Current.Version;

        MacroPanelEditResult result = await rig.Service.EditAsync("m", macro => macro with { Actions = [.. macro.Actions, new ClearAllAction { Id = "A" }] });

        Assert.AreEqual(MacroPanelEditOutcome.Invalid, result.Outcome);
        Assert.IsNotNull(result.Message);
        Assert.AreEqual(version, rig.Library.Current.Version);
        Assert.HasCount(2, rig.Library.Current.Macros["m"].Actions);
    }

    [TestMethod]
    public void The_panel_rule_refuses_only_an_edit_that_adds_an_error()
    {
        var cycle = new MacroValidationResult(MacroValidationError.MacroCycle, "m/r", "Cycle.");
        var deep = new MacroValidationResult(MacroValidationError.NestingTooDeep, "m/r", "Deep.");

        Assert.IsFalse(MacroPanelRules.AddsError(MacroValidationResult.Valid, MacroValidationResult.Valid));
        Assert.IsTrue(MacroPanelRules.AddsError(MacroValidationResult.Valid, cycle), "a valid macro gains an error");
        Assert.IsFalse(MacroPanelRules.AddsError(cycle, cycle with { Message = "other words" }), "the same error (Error and Path) is not new");
        Assert.IsFalse(MacroPanelRules.AddsError(cycle, MacroValidationResult.Valid), "a repair");
        Assert.IsTrue(MacroPanelRules.AddsError(cycle, deep), "a different error");
        Assert.IsTrue(MacroPanelRules.AddsError(cycle, cycle with { Path = "m/s" }), "the same error at another place");
    }

    [TestMethod]
    public async Task An_already_invalid_macro_refuses_an_edit_that_keeps_it_invalid()
    {
        Rig rig = await CreateAsync(DeepChain());
        Assert.IsFalse(rig.Validator.Validate("m1", rig.Library.Current).IsValid, "the stored chain is nine levels deep");

        MacroPanelEditResult result = await rig.Service.EditAsync("m1", macro => MacroPanelEdits.Rename(macro, "Renamed"));

        // The library refuses every invalid macro, so the rename writes nothing and the operator sees why.
        Assert.AreEqual(MacroPanelEditOutcome.Invalid, result.Outcome);
        Assert.IsNotNull(result.Message);
        Assert.AreNotEqual("Renamed", rig.Library.Current.Macros["m1"].Name);
    }

    [TestMethod]
    public async Task CreateAsync_saves_a_macro_named_Macro_in_the_collection()
    {
        Rig rig = await WithCollectionsAsync();

        MacroPanelEditResult inCollection = await rig.Service.CreateAsync("c2");
        MacroPanelEditResult inAll = await rig.Service.CreateAsync(MacroPanelLayout.AllMacrosId);

        Assert.AreEqual(MacroPanelEditOutcome.Saved, inCollection.Outcome);
        MacroDefinition created = rig.Library.Current.Macros[inCollection.MacroId!];
        Assert.AreEqual("Macro", created.Name);
        CollectionAssert.AreEqual(new[] { "c2" }, created.CollectionIds.ToArray());
        Assert.IsEmpty(created.Actions);
        Assert.IsEmpty(rig.Library.Current.Macros[inAll.MacroId!].CollectionIds, "All Macros adds no collection");
        CollectionAssert.Contains(MacroAutoStyle.Colors.ToArray(), created.Color, "the color generator sets the color at creation");
        Assert.IsNull(created.Icon, "the icon stays automatic");
        Assert.AreNotEqual(created.Color, rig.Library.Current.Macros[inAll.MacroId!].Color, "the second new macro takes a color no other macro uses");
    }

    [TestMethod]
    public async Task PasteAsync_saves_a_copy_with_new_ids_in_the_target_collection_only()
    {
        Rig rig = await WithCollectionsAsync();
        MacroDefinition copied = rig.Library.Current.Macros["y"] with
        {
            Actions = [new IfAction(new MacroCondition.All([]), [new ClearAllAction { Id = "t" }]) { Id = "if" }, new ClearAllAction { Id = "a" }],
            RunOnStartup = true,
        };

        MacroPanelEditResult result = await rig.Service.PasteAsync(copied, "c2");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, result.Outcome);
        Assert.AreNotEqual("y", result.MacroId);
        MacroDefinition pasted = rig.Library.Current.Macros[result.MacroId!];
        Assert.AreEqual("Bravo", pasted.Name);
        CollectionAssert.AreEqual(new[] { "c2" }, pasted.CollectionIds.ToArray());
        List<string> ids = MacroActionTree.IdList(pasted.Actions);
        Assert.HasCount(3, ids);
        Assert.IsFalse(ids.Intersect(["if", "t", "a"], StringComparer.OrdinalIgnoreCase).Any(), "every action id is new");
        Assert.IsFalse(pasted.RunOnStartup, "a pasted copy does not run at startup, as Duplicate");
        Assert.IsEmpty(pasted.EventTriggers);
        MacroPanelEditResult inAll = await rig.Service.PasteAsync(copied, MacroPanelLayout.AllMacrosId);
        Assert.IsEmpty(rig.Library.Current.Macros[inAll.MacroId!].CollectionIds);
    }

    [TestMethod]
    public async Task DuplicateAsync_returns_the_copy_and_DeleteAsync_removes_the_macro()
    {
        Rig rig = await CreateAsync(Sample);

        MacroPanelEditResult duplicate = await rig.Service.DuplicateAsync("m");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, duplicate.Outcome);
        Assert.AreEqual("Walk In copy", rig.Library.Current.Macros[duplicate.MacroId!].Name);
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.DuplicateAsync("none")).Outcome);

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.DeleteAsync("m")).Outcome);
        Assert.IsFalse(rig.Library.Current.Macros.ContainsKey("m"));
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.DeleteAsync("m")).Outcome);
    }

    [TestMethod]
    public async Task Collections_are_created_renamed_and_switched_for_hardware()
    {
        Rig rig = await WithCollectionsAsync();

        MacroPanelEditResult created = await rig.Service.CreateCollectionAsync("  Easter ");
        MacroPanelEditResult unnamed = await rig.Service.CreateCollectionAsync("  ");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, created.Outcome);
        Assert.AreEqual("Easter", rig.Library.Current.Collections.Single(c => c.Id == created.MacroId).Name);
        Assert.AreEqual("Collection", rig.Library.Current.Collections.Single(c => c.Id == unnamed.MacroId).Name);

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.RenameCollectionAsync("c1", " Morning ")).Outcome);
        Assert.AreEqual("Morning", rig.Library.Current.Collections.Single(c => c.Id == "c1").Name);
        Assert.AreEqual(MacroPanelEditOutcome.Unchanged, (await rig.Service.RenameCollectionAsync("c1", "  ")).Outcome);
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.RenameCollectionAsync("none", "X")).Outcome);

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.SetHardwareEnabledAsync("c2", false)).Outcome);
        Assert.IsFalse(rig.Library.Current.Collections.Single(c => c.Id == "c2").HardwareEnabled);
        Assert.AreEqual(MacroPanelEditOutcome.Unchanged, (await rig.Service.SetHardwareEnabledAsync("c2", false)).Outcome);
    }

    [TestMethod]
    public async Task DuplicateCollectionAsync_shares_the_members_in_order_and_DeleteCollectionAsync_keeps_the_macros()
    {
        Rig rig = await WithCollectionsAsync();
        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.ReorderAsync("c1", "z", 0)).Outcome);

        MacroPanelEditResult copy = await rig.Service.DuplicateCollectionAsync("c1");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, copy.Outcome, copy.Message);
        MacroCatalog catalog = rig.Library.Current;
        Assert.AreEqual("Sunday Copy", catalog.Collections.Single(c => c.Id == copy.MacroId).Name);
        CollectionAssert.AreEqual(new[] { "z", "x", "y" }, MacroCatalogOrder.MembersOf(catalog, copy.MacroId).Select(m => m.Id).ToArray());
        Assert.HasCount(3, catalog.Macros, "the macros are shared, not copied");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.DeleteCollectionAsync("c1")).Outcome);
        Assert.HasCount(3, rig.Library.Current.Macros);
        Assert.IsFalse(rig.Library.Current.Macros.Values.Any(m => m.CollectionIds.Contains("c1")));
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.DeleteCollectionAsync("c1")).Outcome);
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.DuplicateCollectionAsync(MacroPanelLayout.AllMacrosId)).Outcome);
    }

    [TestMethod]
    public async Task ReorderAsync_writes_the_full_member_list_with_the_move_and_keeps_membership()
    {
        Rig rig = await WithCollectionsAsync();

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.ReorderAsync("c1", "x", 99)).Outcome);
        CollectionAssert.AreEqual(new[] { "y", "z", "x" }, rig.Library.Current.Collections.Single(c => c.Id == "c1").Order.ToArray(), "past the end moves it last");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.ReorderAsync("c1", "z", 0)).Outcome);
        CollectionAssert.AreEqual(new[] { "z", "y", "x" }, rig.Library.Current.Collections.Single(c => c.Id == "c1").Order.ToArray());
        Assert.AreEqual(MacroPanelEditOutcome.Unchanged, (await rig.Service.ReorderAsync("c1", "z", 0)).Outcome);

        CollectionAssert.AreEqual(new[] { "c1" }, rig.Library.Current.Macros["x"].CollectionIds.ToArray(), "membership is unchanged");
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.ReorderAsync("c2", "x", 0)).Outcome, "x is not a member of c2");
        Assert.AreEqual(MacroPanelEditOutcome.NotFound, (await rig.Service.ReorderAsync("none", "x", 0)).Outcome);
    }

    [TestMethod]
    public async Task Run_starts_the_stored_macro_and_a_missing_macro_is_rejected()
    {
        Rig rig = await CreateAsync(Sample);

        MacroRunResult missing = await rig.Service.Run("none").Completion;
        MacroRunResult stored = await rig.Service.Run("m").Completion;

        Assert.AreEqual(MacroRunOutcome.Rejected, missing.Outcome);
        Assert.AreNotEqual(MacroRunOutcome.Rejected, stored.Outcome);
        Assert.AreEqual("m", stored.MacroId);
    }

    [TestMethod]
    public async Task OpenActionAsync_refreshes_media_and_is_null_for_an_absent_macro_or_action()
    {
        Rig rig = await CreateAsync(Sample);

        using IMacroActionPopoverSession? popover = await rig.Service.OpenActionAsync("m", "B");

        Assert.IsNotNull(popover);
        Assert.AreEqual(1, rig.Refresh.Count);
        Assert.AreEqual("m", popover.MacroId);
        Assert.AreEqual("b", popover.ActionId);
        Assert.IsInstanceOfType<SetLookAction>(popover.Action);
        Assert.AreEqual(MacroActionFields.For(popover.Action!).Count, popover.Fields.Count);
        Assert.IsFalse(popover.HasConflict);
        Assert.IsNull(await rig.Service.OpenActionAsync("none", "b"));
        Assert.IsNull(await rig.Service.OpenActionAsync("m", "none"));
    }

    [TestMethod]
    public async Task Popover_Apply_changes_the_draft_only_and_CommitAsync_saves_it()
    {
        Rig rig = await CreateAsync(Sample);
        using IMacroActionPopoverSession popover = (await rig.Service.OpenActionAsync("m", "b"))!;
        int changed = 0;
        popover.Changed += (_, _) => Interlocked.Increment(ref changed);

        popover.Apply(new SetLookAction("other") { Id = "b" });

        Assert.AreEqual("other", ((SetLookAction)popover.Action!).LookId);
        Assert.AreEqual("look", ((SetLookAction)rig.Library.Current.Macros["m"].Actions[1]).LookId, "Apply writes nothing");
        Assert.IsTrue(changed > 0);
        Assert.ThrowsExactly<ArgumentException>(() => popover.Apply(new ClearAllAction { Id = "a" }), "the popover edits its own action only");

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await popover.CommitAsync()).Outcome);
        Assert.AreEqual("other", ((SetLookAction)rig.Library.Current.Macros["m"].Actions[1]).LookId);
        Assert.AreEqual(MacroPanelEditOutcome.Unchanged, (await popover.CommitAsync()).Outcome, "the session stays open after a save");
    }

    [TestMethod]
    public async Task Popover_CommitAsync_of_a_draft_that_adds_an_error_is_Invalid_and_keeps_the_draft()
    {
        Rig rig = await CreateAsync(Sample with { Actions = [new ClearLayersAction(["slide"]) { Id = "c" }] });
        using IMacroActionPopoverSession popover = (await rig.Service.OpenActionAsync("m", "c"))!;

        popover.Apply(new ClearLayersAction([]) { Id = "c" });
        MacroPanelEditResult result = await popover.CommitAsync();

        Assert.AreEqual(MacroPanelEditOutcome.Invalid, result.Outcome);
        Assert.IsEmpty(((ClearLayersAction)popover.Action!).LayerIds, "the draft stays");
        Assert.IsNotNull(popover.Issue);
        CollectionAssert.AreEqual(new[] { "slide" }, ((ClearLayersAction)rig.Library.Current.Macros["m"].Actions[0]).LayerIds.ToArray());
    }

    [TestMethod]
    public async Task Popover_Dispose_discards_an_unsaved_draft()
    {
        Rig rig = await CreateAsync(Sample);
        IMacroActionPopoverSession popover = (await rig.Service.OpenActionAsync("m", "b"))!;
        long version = rig.Library.Current.Version;

        popover.Apply(new SetLookAction("other") { Id = "b" });
        popover.Dispose();
        popover.Dispose();

        Assert.AreEqual(version, rig.Library.Current.Version);
        using IMacroActionPopoverSession reopened = (await rig.Service.OpenActionAsync("m", "b"))!;
        Assert.AreEqual("look", ((SetLookAction)reopened.Action!).LookId);
    }

    [TestMethod]
    public async Task A_stored_change_under_an_unsaved_popover_draft_is_a_conflict_that_blocks_commit()
    {
        Rig rig = await CreateAsync(Sample);
        using IMacroActionPopoverSession popover = (await rig.Service.OpenActionAsync("m", "b"))!;
        popover.Apply(new SetLookAction("other") { Id = "b" });

        Assert.AreEqual(MacroPanelEditOutcome.Saved, (await rig.Service.EditAsync("m", macro => MacroPanelEdits.Rename(macro, "Elsewhere"))).Outcome);
        MacroPanelEditResult result = await popover.CommitAsync();

        Assert.IsTrue(popover.HasConflict);
        Assert.AreEqual(MacroPanelEditOutcome.Failed, result.Outcome);
        Assert.IsNotNull(result.Message);
        MacroDefinition stored = rig.Library.Current.Macros["m"];
        Assert.AreEqual("Elsewhere", stored.Name, "never a silent overwrite");
        Assert.AreEqual("look", ((SetLookAction)stored.Actions[1]).LookId);
    }

    // m1 runs m2 ... m8 runs m9: nine levels. Each save validates only the saved macro, so the chain is stored and m1 is invalid.
    private static MacroDefinition[] DeepChain() =>
    [
        .. Enumerable.Range(1, 8).Select(i => new MacroDefinition { Id = $"m{i}", Name = $"M{i}", Actions = [new RunMacroAction($"m{i + 1}") { Id = $"r{i}" }] }),
        new MacroDefinition { Id = "m9", Name = "M9", Actions = [new ClearAllAction { Id = "r9" }] },
    ];

    private sealed class CountingRefresh : IMacroReferenceRefresh
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public Task RefreshMediaAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return Task.CompletedTask;
        }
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
