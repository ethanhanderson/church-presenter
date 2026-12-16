using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The macro editor's Application model (C808, C817). Enforces I172.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroEditingTests
{
    private static readonly MacroDefinition Sample = new()
    {
        Id = "m",
        Name = "Sample",
        Actions =
        [
            new ClearAllAction { Id = "a" },
            new IfAction(new MacroCondition.All([]), [new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" }]) { Id = "if" },
            new SetLookAction("look") { Id = "b" },
        ],
    };

    [TestMethod]
    public void I172_draft_edits_return_a_new_macro_and_keep_the_input()
    {
        MacroDefinition moved = MacroDraftEdits.Move(Sample, "b", MacroActionSlot.TopLevel, 0);

        CollectionAssert.AreEqual(new[] { "b", "a", "if" }, moved.Actions.Select(a => a.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "a", "if", "b" }, Sample.Actions.Select(a => a.Id).ToArray(), "the input is unchanged");
    }

    [TestMethod]
    public void I172_moving_into_an_if_branch_and_duplicating_keep_action_ids_unique()
    {
        MacroDefinition moved = MacroDraftEdits.Move(Sample, "a", new MacroActionSlot("if", MacroIfBranch.Else), 0);
        IfAction branch = (IfAction)moved.Actions.Single(a => a.Id == "if");
        Assert.AreEqual("a", Assert.ContainsSingle(branch.Else!).Id);

        MacroDefinition copied = MacroDraftEdits.DuplicateAction(Sample, "if");
        string[] ids = AllIds(copied.Actions).ToArray();
        Assert.HasCount(ids.Length, ids.Distinct(StringComparer.OrdinalIgnoreCase), "every copied id is new, nested ones too");
        Assert.HasCount(4, copied.Actions);
        Assert.AreEqual("if", copied.Actions[1].Id);
        Assert.IsInstanceOfType<IfAction>(copied.Actions[2], "the copy sits after the original");
    }

    [TestMethod]
    public void Draft_edits_refuse_an_unknown_id_and_a_move_into_itself()
    {
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Remove(Sample, "nope"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroDraftEdits.Move(Sample, "if", new MacroActionSlot("if"), 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MacroDraftEdits.Insert(Sample, MacroActionSlot.TopLevel, 9, new ClearAllAction { Id = "new" }));
    }

    [TestMethod]
    public async Task C817_opening_the_editor_refreshes_media_first_and_a_failed_refresh_still_opens()
    {
        var library = new RecordingMacroLibrary(MacroTestRig.Catalog(Sample));
        var refresh = new CountingRefresh { Fails = true };
        IMacroEditorService service = CreateService(library, refresh);

        using IMacroEditorSession? session = await service.OpenAsync("m");

        Assert.AreEqual(1, refresh.Calls);
        Assert.IsNotNull(session);
        Assert.IsNull(await service.OpenAsync("unknown"));
    }

    [TestMethod]
    public async Task I172_the_draft_reaches_the_library_only_through_save()
    {
        var library = new RecordingMacroLibrary(MacroTestRig.Catalog(Sample));
        IMacroEditorService service = CreateService(library, new CountingRefresh());
        using IMacroEditorSession session = (await service.OpenAsync("m"))!;

        session.Update(macro => macro with { Name = "Renamed" });

        Assert.IsTrue(session.IsDirty);
        Assert.IsEmpty(library.Saved, "no save before SaveAsync");
        Assert.ThrowsExactly<ArgumentException>(() => session.Update(macro => macro with { Id = "other" }));

        MacroLibraryResult result = await session.SaveAsync();

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("Renamed", Assert.ContainsSingle(library.Saved).Name);
        Assert.IsFalse(session.IsDirty);
    }

    [TestMethod]
    public async Task A_stored_change_under_a_dirty_draft_is_a_conflict_and_a_clean_draft_follows_it()
    {
        var library = new RecordingMacroLibrary(MacroTestRig.Catalog(Sample));
        IMacroEditorService service = CreateService(library, new CountingRefresh());
        using IMacroEditorSession clean = (await service.OpenAsync("m"))!;
        using IMacroEditorSession dirty = (await service.OpenAsync("m"))!;
        dirty.Update(macro => macro with { Name = "Mine" });

        library.Replace(MacroTestRig.Catalog(Sample with { Name = "Theirs" }));

        Assert.AreEqual("Theirs", clean.Draft.Name);
        Assert.AreEqual(MacroEditorConflict.None, clean.Conflict);
        Assert.AreEqual(MacroEditorConflict.ChangedOnDisk, dirty.Conflict);
        Assert.AreEqual("Mine", dirty.Draft.Name);
    }

    [TestMethod]
    public void The_highlight_takes_the_current_action_of_runs_inside_this_macro_only()
    {
        DateTimeOffset now = DateTimeOffset.UnixEpoch;
        MacroRunStatus[] active =
        [
            new(Guid.NewGuid(), "outer", MacroTriggerKind.ShowControls, now, "x", "M", null),
            new(Guid.NewGuid(), "m", MacroTriggerKind.Remote, now, null, null, null),
            new(Guid.NewGuid(), "other", MacroTriggerKind.Midi, now, "y", "other", null),
        ];

        CollectionAssert.AreEquivalent(new[] { "x" }, MacroRunHighlight.ActiveActionIds(active, "m").ToArray());
    }

    private static IEnumerable<string> AllIds(IEnumerable<MacroAction> actions) =>
        actions.SelectMany(action => action is IfAction branch
            ? new[] { action.Id }.Concat(AllIds(branch.Then)).Concat(AllIds(branch.Else ?? []))
            : [action.Id]);

    private static IMacroEditorService CreateService(IMacroLibraryService library, IMacroReferenceRefresh refresh)
    {
        var registry = new MacroActionHandlerRegistry([]);
        IMacroAutomationService engine = MacroTestRig.CreateEngine(library, [], MacroTestRig.AcceptingDispatcher(), new FakeDeferredEffects());
        return new MacroEditorService(library, new MacroValidator(registry, new FakeMacroReferenceCatalog()), refresh, engine);
    }

    private sealed class CountingRefresh : IMacroReferenceRefresh
    {
        public int Calls { get; private set; }

        public bool Fails { get; init; }

        public Task RefreshMediaAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Fails ? Task.FromException(new IOException("media library offline")) : Task.CompletedTask;
        }
    }

    private sealed class RecordingMacroLibrary(MacroCatalog catalog) : IMacroLibraryService
    {
        public List<MacroDefinition> Saved { get; } = [];

        public MacroCatalog Current { get; private set; } = catalog;

        public event EventHandler<MacroCatalog>? Changed;

        public void Replace(MacroCatalog next)
        {
            Current = next;
            Changed?.Invoke(this, next);
        }

        public Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default)
        {
            Saved.Add(macro);
            var macros = new Dictionary<string, MacroDefinition>(Current.Macros, StringComparer.OrdinalIgnoreCase) { [macro.Id] = macro };
            Replace(Current with { Macros = macros, Version = Current.Version + 1 });
            return Task.FromResult(new MacroLibraryResult(MacroLibraryError.None, Current));
        }

        public Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
