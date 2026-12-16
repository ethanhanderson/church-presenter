using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The macro editor's state rules (C808): the unsaved prompt, status texts, property edits, row texts, and field rules behind the host view models.</summary>
[TestClass]
public sealed class MacroEditorStateTests
{
    private static readonly MacroDefinition Sample = new()
    {
        Id = "m",
        Name = "Sample",
        Actions =
        [
            new ClearAllAction { Id = "a", Enabled = false },
            new IfAction(new MacroCondition.All([]), [new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" }], []) { Id = "if" },
            new UnsupportedMacroAction("audioInput", "{}") { Id = "u" },
        ],
        EventTriggers = [new MacroEventTrigger.LookActivated("look")],
    };

    [TestMethod]
    public void A_clean_request_goes_on_and_a_dirty_one_waits_for_the_prompt()
    {
        var prompts = new MacroEditorPrompts();

        Assert.IsTrue(prompts.RequestSwitch("b", dirty: false));
        Assert.IsFalse(prompts.HasUnsavedPrompt);
        Assert.AreEqual(MacroPendingAction.None, prompts.Pending);

        Assert.IsFalse(prompts.RequestSwitch("b", dirty: true));
        Assert.IsTrue(prompts.HasUnsavedPrompt);
        Assert.AreEqual(new MacroPendingAction(MacroPendingKind.Switch, "b"), prompts.Pending);

        Assert.IsFalse(prompts.RequestClose(dirty: true), "a later request replaces the waiting one");
        Assert.AreEqual(MacroPendingKind.Close, prompts.Pending.Kind);
        Assert.IsTrue(prompts.RequestCreate(dirty: false), "a clean request clears what waited");
        Assert.AreEqual(MacroPendingAction.None, prompts.Pending);
    }

    [TestMethod]
    public void Every_exit_that_does_not_go_on_clears_the_pending_action()
    {
        var prompts = new MacroEditorPrompts();

        prompts.RequestClose(dirty: true);
        prompts.Cancel();
        Assert.AreEqual(MacroPendingAction.None, prompts.Pending, "Stay");
        Assert.IsFalse(prompts.HasUnsavedPrompt);

        prompts.RequestSwitch("b", dirty: true);
        Assert.AreEqual(MacroPendingAction.None, prompts.AfterSave(MacroSaveOutcome.Invalid));
        Assert.AreEqual(MacroPendingAction.None, prompts.Pending, "an invalid save");

        prompts.RequestSwitch("b", dirty: true);
        Assert.AreEqual(MacroPendingAction.None, prompts.AfterSave(MacroSaveOutcome.Failed));
        Assert.AreEqual(MacroPendingAction.None, prompts.Pending, "a refused save");
        Assert.IsFalse(prompts.HasUnsavedPrompt);
    }

    [TestMethod]
    public void A_conflict_keeps_the_action_until_overwrite_or_reload()
    {
        var prompts = new MacroEditorPrompts();
        prompts.RequestClose(dirty: true);

        Assert.AreEqual(MacroPendingAction.None, prompts.AfterSave(MacroSaveOutcome.Conflict));
        Assert.IsFalse(prompts.HasUnsavedPrompt, "the conflict bar is the next decision");
        Assert.AreEqual(MacroPendingKind.Close, prompts.Pending.Kind);

        Assert.AreEqual(MacroPendingKind.Close, prompts.AfterSave(MacroSaveOutcome.Saved).Kind, "Overwrite succeeded: the close goes on");
        Assert.AreEqual(MacroPendingAction.None, prompts.Pending);

        prompts.RequestCreate(dirty: true);
        prompts.AfterSave(MacroSaveOutcome.Conflict);
        prompts.Cancel();
        Assert.AreEqual(MacroPendingAction.None, prompts.Pending, "Reload or a replaced editor");
    }

    [TestMethod]
    public void Discard_takes_the_action_once()
    {
        var prompts = new MacroEditorPrompts();
        prompts.RequestSwitch("b", dirty: true);

        Assert.AreEqual(new MacroPendingAction(MacroPendingKind.Switch, "b"), prompts.Take());
        Assert.AreEqual(MacroPendingAction.None, prompts.Take());
        Assert.IsFalse(prompts.HasUnsavedPrompt);
    }

    [TestMethod]
    public void A_new_untouched_macro_is_not_dirty_but_can_be_saved()
    {
        MacroDefinition initial = new() { Id = "n", Name = "Macro 1" };

        Assert.IsFalse(MacroEditorStatus.IsDirty(null, initial, initial, sessionDirty: true));
        Assert.IsTrue(MacroEditorStatus.IsDirty(null, initial with { Name = "Intro" }, initial, sessionDirty: true));
        Assert.IsFalse(MacroEditorStatus.IsDirty(Sample, Sample, Sample, sessionDirty: false), "a stored macro follows the session");
        Assert.IsTrue(MacroEditorStatus.IsDirty(Sample, Sample, Sample, sessionDirty: true));

        var invalid = new MacroValidationResult(MacroValidationError.InvalidParameter, "m/a", "bad");
        Assert.IsTrue(MacroEditorStatus.CanSave(isNew: true, dirty: false, MacroValidationResult.Valid));
        Assert.IsFalse(MacroEditorStatus.CanSave(isNew: false, dirty: false, MacroValidationResult.Valid));
        Assert.IsTrue(MacroEditorStatus.CanSave(isNew: false, dirty: true, MacroValidationResult.Valid));
        Assert.IsFalse(MacroEditorStatus.CanSave(isNew: true, dirty: true, invalid));
        Assert.AreEqual("bad", MacroEditorStatus.ValidationError(invalid));
        Assert.IsNull(MacroEditorStatus.ValidationError(MacroValidationResult.Valid));
    }

    [TestMethod]
    public void Status_texts_name_the_offered_actions_and_the_stored_macro()
    {
        Assert.IsNull(MacroEditorStatus.ConflictText(MacroEditorConflict.None));
        foreach (MacroEditorConflict conflict in new[] { MacroEditorConflict.ChangedOnDisk, MacroEditorConflict.DeletedOnDisk })
        {
            string text = MacroEditorStatus.ConflictText(conflict)!;
            StringAssert.Contains(text, "Reload");
            StringAssert.Contains(text, "Overwrite");
        }

        Assert.AreEqual("Delete \"Sample\"? This cannot be undone.", MacroEditorStatus.DeletePrompt(Sample));
        StringAssert.Contains(MacroEditorStatus.DeletePrompt(null), "never saved");

        var refused = new MacroLibraryResult(MacroLibraryError.Invalid, MacroCatalog.Empty, new MacroValidationResult(MacroValidationError.InvalidParameter, null, "no name"));
        Assert.AreEqual(MacroSaveOutcome.Failed, MacroEditorStatus.OutcomeOf(refused));
        Assert.AreEqual("Not saved: Invalid (no name)", MacroEditorStatus.SaveMessage(refused));
        Assert.AreEqual("Could not delete: Invalid (no name)", MacroEditorStatus.Failure(refused, "delete"));
        var stored = new MacroLibraryResult(MacroLibraryError.None, MacroCatalog.Empty);
        Assert.AreEqual(MacroSaveOutcome.Saved, MacroEditorStatus.OutcomeOf(stored));
        Assert.IsNull(MacroEditorStatus.Failure(stored, "delete"));
    }

    [TestMethod]
    public void Property_edits_keep_the_structure_and_shape_collections_and_colors()
    {
        MacroDefinition changed = MacroPropertyEdits.KeepStructure(Sample, Sample with { Id = "x", Actions = [], EventTriggers = [], Name = "New" });
        Assert.AreEqual("m", changed.Id);
        Assert.AreSame(Sample.Actions, changed.Actions);
        Assert.AreSame(Sample.EventTriggers, changed.EventTriggers);
        Assert.AreEqual("New", changed.Name);

        MacroDefinition inTwo = MacroPropertyEdits.WithCollection(Sample with { CollectionIds = ["c1"] }, "c2", member: true);
        CollectionAssert.AreEqual(new[] { "c1", "c2" }, inTwo.CollectionIds.ToArray());
        CollectionAssert.AreEqual(new[] { "c1", "c2" }, MacroPropertyEdits.WithCollection(inTwo, "C2", member: true).CollectionIds.Select(id => id.ToLowerInvariant()).ToArray(), "no duplicate");
        CollectionAssert.AreEqual(new[] { "c2" }, MacroPropertyEdits.WithCollection(inTwo, "C1", member: false).CollectionIds.ToArray());

        Assert.IsTrue(MacroPropertyEdits.TryParseColor("#3a7bd5", out string? color));
        Assert.AreEqual("#3A7BD5", color);
        Assert.IsTrue(MacroPropertyEdits.TryParseColor(" ", out color));
        Assert.IsNull(color);
        Assert.IsFalse(MacroPropertyEdits.TryParseColor("#3a7", out _));
        Assert.IsFalse(MacroPropertyEdits.TryParseColor("blue", out _));
        Assert.IsTrue(MacroPropertyEdits.KeepColorText("#3a7", "#FFFFFF"), "half-typed text stays");
        Assert.IsTrue(MacroPropertyEdits.KeepColorText("#ffffff", "#FFFFFF"));
        Assert.IsFalse(MacroPropertyEdits.KeepColorText("#000000", "#FFFFFF"), "another valid color is replaced by the draft");
    }

    [TestMethod]
    public void Rows_show_state_in_words_issues_and_accessible_names()
    {
        var palette = new ActionPalette(new MacroActionHandlerRegistry([new FakeCommandHandler(typeof(ClearAllAction))]));
        var validation = new MacroValidationResult(MacroValidationError.None)
        {
            Warnings = [new MacroValidationResult(MacroValidationError.UnresolvedReference, "m/if/then/w", "missing look"), new MacroValidationResult(MacroValidationError.UnresolvedReference, "m/eventTriggers/0", "no look")],
        };

        IReadOnlyList<MacroActionRowInfo> rows = MacroEditorRowText.Actions(Sample, validation, new HashSet<string>(["w"]), palette);

        CollectionAssert.AreEqual(new[] { "a", "if", "if#then", "w", "if#else", "u" }, rows.Select(row => row.Row.Key).ToArray());
        Assert.AreEqual("Off", rows[0].StateText);
        StringAssert.Contains(rows[0].AutomationName, "Off");
        Assert.IsTrue(rows[2].IsHeader);
        Assert.AreEqual("Then branch", rows[2].AutomationName);
        Assert.AreEqual(MacroEditorRowText.BranchGlyph, rows[2].Glyph);
        Assert.AreEqual("Running", rows[3].StateText);
        Assert.AreEqual("missing look", rows[3].Issue);
        StringAssert.Contains(rows[3].AutomationName, "Running");
        StringAssert.Contains(rows[3].AutomationName, "1 issue: missing look");
        Assert.IsTrue(rows[5].IsUnsupported);
        Assert.AreEqual("audioInput", rows[5].Title, "an unknown action shows its kind name");
        Assert.AreEqual(MacroEditorRowText.UnknownGlyph, rows[5].Glyph);

        MacroTriggerRowInfo trigger = Assert.ContainsSingle(MacroEditorRowText.Triggers(Sample, validation));
        Assert.AreEqual("no look", trigger.Issue);
        StringAssert.Contains(trigger.AutomationName, trigger.Title);

        Assert.AreEqual("Off, Running", MacroEditorRowText.StateText(enabled: false, active: true));
        Assert.AreEqual(string.Empty, MacroEditorRowText.StateText(enabled: true, active: false));
        Assert.AreEqual(MacroEditorRowText.UnknownGlyph, MacroEditorRowText.Glyph("nope"));
        string id = MacroEditorRowText.AutomationId("MacroEditorField", "c0_media.id");
        StringAssert.StartsWith(id, "MacroEditorField_c0mediaid_");
        Assert.AreEqual(id, MacroEditorRowText.AutomationId("MacroEditorField", "c0_media.id"), "the id is stable");
        Assert.AreNotEqual(id, MacroEditorRowText.AutomationId("MacroEditorField", "c0.media_id"), "keys that differ only in punctuation get different ids");
        Assert.AreNotEqual(MacroEditorRowText.AutomationId("P", "a-b"), MacroEditorRowText.AutomationId("P", "a_b"));
    }

    [TestMethod]
    public void Field_commits_parse_text_and_keep_typed_text_that_matches()
    {
        MacroAction wait = new WaitAction(TimeSpan.FromSeconds(1.5)) { Id = "w" };
        MacroFieldSpec<MacroAction> spec = Assert.ContainsSingle(MacroActionFields.For(wait));
        MacroAction? applied = null;

        Assert.IsNull(MacroFieldEditing.Commit(spec, wait, next => applied = next, "2"));
        Assert.AreEqual(TimeSpan.FromSeconds(2), ((WaitAction)applied!).Duration);

        applied = null;
        Assert.IsNotNull(MacroFieldEditing.Commit(spec, wait, next => applied = next, "soon"), "bad text returns the error");
        Assert.IsNull(applied);
        Assert.IsNull(MacroFieldEditing.Commit(spec, wait, next => applied = next, spec.Read(wait)));
        Assert.IsNull(applied, "an unchanged value writes nothing");
        Assert.IsNull(MacroFieldEditing.Commit(spec, null, next => applied = next, "3"), "no record, no write");

        Assert.IsTrue(MacroFieldEditing.KeepTyped(spec, wait, "1.50"), "the same value in other words stays");
        Assert.IsTrue(MacroFieldEditing.KeepTyped(spec, wait, "1.5s"), "text that does not parse yet stays");
        Assert.IsTrue(MacroFieldEditing.KeepTyped(spec, new WaitAction(TimeSpan.FromSeconds(1)), "1."), "half-typed text that was committed stays");
        Assert.IsFalse(MacroFieldEditing.KeepTyped(spec, wait, "4"), "another value is replaced by the draft");
    }

    [TestMethod]
    public void Field_choices_keep_missing_ids_and_add_the_empty_choice()
    {
        MacroReferenceOption[] options = [new("a", "A")];

        CollectionAssert.AreEqual(new[] { "a", "gone" }, MacroFieldEditing.WithMissing(options, "gone", isList: false).Select(o => o.Id).ToArray());
        Assert.AreEqual("gone (not found)", MacroFieldEditing.WithMissing(options, "gone", isList: false)[1].Name);
        Assert.HasCount(1, MacroFieldEditing.WithMissing(options, "A", isList: false), "ids compare case-insensitively");
        Assert.HasCount(1, MacroFieldEditing.WithMissing(options, string.Empty, isList: false));
        Assert.HasCount(3, MacroFieldEditing.WithMissing(options, MacroFieldText.Join(["a", "x", "y"]), isList: true));

        var spec = new MacroFieldSpec<MacroAction>("k", "K", MacroFieldKind.Choice, _ => string.Empty, (a, _) => a)
        {
            Choices = [new MacroChoice("one", "One")],
            EmptyLabel = "(none)",
        };
        CollectionAssert.AreEqual(new[] { string.Empty, "one" }, MacroFieldEditing.Choices(spec, new EmptyReferences(), null).Select(o => o.Id).ToArray());
        Assert.IsTrue(MacroFieldEditing.IsText(MacroFieldKind.Duration));
        Assert.IsTrue(MacroFieldEditing.IsPicker(MacroFieldKind.Reference));
        Assert.IsFalse(MacroFieldEditing.IsPicker(MacroFieldKind.ReferenceList));
    }

    [TestMethod]
    public void Revert_reloads_only_during_a_conflict_that_can_reload()
    {
        Assert.AreEqual(MacroRevertStep.RevertDraft, MacroEditorDecisions.Revert(MacroEditorConflict.None, canReload: true));
        Assert.AreEqual(MacroRevertStep.Reload, MacroEditorDecisions.Revert(MacroEditorConflict.ChangedOnDisk, canReload: true));
        Assert.AreEqual(MacroRevertStep.Reload, MacroEditorDecisions.Revert(MacroEditorConflict.DeletedOnDisk, canReload: true));
        Assert.AreEqual(MacroRevertStep.RevertDraft, MacroEditorDecisions.Revert(MacroEditorConflict.ChangedOnDisk, canReload: false));

        Assert.IsTrue(MacroEditorDecisions.RevertAfterDiscard(MacroPendingKind.Switch, editorReplaced: false), "a switch that could not open keeps the editor");
        Assert.IsFalse(MacroEditorDecisions.RevertAfterDiscard(MacroPendingKind.Switch, editorReplaced: true));
        Assert.IsFalse(MacroEditorDecisions.RevertAfterDiscard(MacroPendingKind.Close, editorReplaced: false));
    }

    [TestMethod]
    public void Delete_removes_only_stored_macros_and_closes_on_success()
    {
        Assert.IsFalse(MacroEditorDecisions.DeleteFromLibrary(isNew: true));
        Assert.IsTrue(MacroEditorDecisions.DeleteFromLibrary(isNew: false));
        Assert.IsTrue(MacroEditorDecisions.CloseAfterDelete(isNew: true, deleted: false));
        Assert.IsTrue(MacroEditorDecisions.CloseAfterDelete(isNew: false, deleted: true));
        Assert.IsFalse(MacroEditorDecisions.CloseAfterDelete(isNew: false, deleted: false), "a failed delete keeps the editor open");
    }

    [TestMethod]
    public void Save_is_blocked_by_a_color_error_first_then_validation_then_a_conflict()
    {
        var invalid = new MacroValidationResult(MacroValidationError.InvalidParameter, "m/a", "bad");

        Assert.IsNull(MacroEditorDecisions.SaveBlock(null, MacroValidationResult.Valid, MacroEditorConflict.None));
        MacroSaveBlock? color = MacroEditorDecisions.SaveBlock(MacroPropertyEdits.ColorError, invalid, MacroEditorConflict.ChangedOnDisk);
        Assert.AreEqual(MacroSaveOutcome.Invalid, color?.Outcome);
        StringAssert.Contains(color!.Message, "color");
        Assert.AreEqual(MacroSaveOutcome.Invalid, MacroEditorDecisions.SaveBlock(null, invalid, MacroEditorConflict.ChangedOnDisk)?.Outcome);
        Assert.AreEqual(MacroSaveOutcome.Conflict, MacroEditorDecisions.SaveBlock(null, MacroValidationResult.Valid, MacroEditorConflict.DeletedOnDisk)?.Outcome);

        Assert.IsTrue(MacroEditorDecisions.CanSave(isNew: false, dirty: true, MacroValidationResult.Valid, colorError: null));
        Assert.IsFalse(MacroEditorDecisions.CanSave(isNew: false, dirty: true, MacroValidationResult.Valid, MacroPropertyEdits.ColorError));
    }

    [TestMethod]
    public void Only_the_latest_open_applies_and_edits_made_meanwhile_prompt_first()
    {
        var gate = new MacroOpenGate();
        int first = gate.Begin();
        int second = gate.Begin();

        Assert.IsFalse(gate.IsLatest(first));
        Assert.IsTrue(gate.IsLatest(second));
        Assert.AreEqual(MacroOpenDecision.Discard, MacroEditorDecisions.AfterOpen(isLatest: false, editedWhileOpening: true));
        Assert.AreEqual(MacroOpenDecision.Prompt, MacroEditorDecisions.AfterOpen(isLatest: true, editedWhileOpening: true));
        Assert.AreEqual(MacroOpenDecision.Apply, MacroEditorDecisions.AfterOpen(isLatest: true, editedWhileOpening: false));
    }

    [TestMethod]
    public void The_cannot_save_bar_is_open_only_while_there_is_error_text()
    {
        var invalid = new MacroValidationResult(MacroValidationError.InvalidParameter, "m/eventTriggers/0", "bad trigger id");

        Assert.IsTrue(MacroEditorStatus.ShowsValidationBar(MacroEditorStatus.ValidationError(invalid)));
        Assert.IsFalse(MacroEditorStatus.ShowsValidationBar(MacroEditorStatus.ValidationError(MacroValidationResult.Valid)), "fixed error or saved: closed");
        Assert.IsFalse(MacroEditorStatus.ShowsValidationBar(string.Empty));
        Assert.IsFalse(MacroEditorStatus.ShowsValidationBar("  "));
    }

    private sealed class EmptyReferences : IMacroReferenceOptions
    {
        public IReadOnlyList<MacroReferenceOption> List(MacroReferenceKind kind, string? context = null) => [];

        public Task<bool> LoadAsync(MacroReferenceKind kind, string? context, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    [TestMethod]
    public void Field_display_text_names_toggles_and_durations_in_words()
    {
        MacroFieldSpec<MacroAction> show = MacroActionFields.For(new StageMessageAction("Hi", true)).Single(f => f.Key == "show");
        Assert.AreEqual("Show", MacroFieldDisplay.Text(show, new StageMessageAction("Hi", true)));
        Assert.AreEqual("Hide", MacroFieldDisplay.Text(show, new StageMessageAction("Hi", false)));
        Assert.AreEqual("true", show.Read(new StageMessageAction("Hi", true)), "the stored form stays the one Write parses");

        MacroFieldSpec<MacroAction> fade = MacroActionFields.For(new AudioCueAction("x", true)).Single(f => f.Key == "fadeIn");
        Assert.AreEqual("Fade in", MacroFieldDisplay.Text(fade, new AudioCueAction("x", true)));
        Assert.AreEqual(string.Empty, MacroFieldDisplay.Text(fade, new AudioCueAction("x", false)), "an off toggle with no off text is left out");

        MacroFieldSpec<MacroAction> wait = MacroActionFields.For(new WaitAction(TimeSpan.FromSeconds(2))).Single();
        Assert.AreEqual("2 s", MacroFieldDisplay.Text(wait, new WaitAction(TimeSpan.FromSeconds(2))));

        var message = new MessageAction("m1", true, new Dictionary<string, string> { ["who"] = "Guest", ["bad"] = "two\nlines" });
        string summary = string.Join(" · ", MacroActionFields.For(message).Select(f => MacroFieldDisplay.Text(f, message)).Where(t => t.Length > 0));
        Assert.DoesNotContain("kept as stored", summary, "a read-only note never shows in a summary or a menu title");
    }

    [TestMethod]
    public void Action_glyphs_are_unique_and_are_not_the_toolbar_command_glyphs()
    {
        string[] keys = ["clear-layers", "clear-group", "clear-all", "release-clear", "look", "stage-layout", "stage-message", "slide", "playlist", "build",
            "destination", "media", "audio", "video-input", "timer", "message", "prop", "wait", "wait-until", "if", "variable", "stop", "run-macro", "midi", "capture"];
        string[] glyphs = keys.Select(MacroEditorRowText.Glyph).ToArray();
        Assert.IsFalse(glyphs.Contains(MacroEditorRowText.UnknownGlyph), "every key has its own glyph");
        Assert.AreEqual(glyphs.Length, glyphs.Distinct().Count(), "no two actions share a glyph");

        // Delete (trash), Cancel (X), Play, and Copy are command icons in the panel and the editor toolbars.
        string[] commands = ["\uE74D", "\uE711", "\uE768", "\uE8C8"];
        Assert.IsFalse(glyphs.Intersect(commands).Any(), "an action never looks like a toolbar command");
    }
}
