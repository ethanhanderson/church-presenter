using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>
/// The macro editor's editing rules added for full parity (C808): token pairs, timer overrides, the slide value fields, condition trees,
/// drop gaps, the keyboard move, the docked palette, and Export and Import texts.
/// </summary>
[TestClass]
public sealed class MacroEditorEditingTests
{
    private static readonly MacroDefinition Sample = new()
    {
        Id = "m",
        Name = "Sample",
        Actions =
        [
            new ClearAllAction { Id = "a" },
            new IfAction(new MacroCondition.All([]), [new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" }], [new RunMacroAction("other") { Id = "r" }]) { Id = "if" },
            new SetLookAction("look") { Id = "b" },
        ],
    };

    private static readonly MacroCondition Look = new MacroCondition.LookActive("l");
    private static readonly MacroCondition Timer = new MacroCondition.TimerIs("t", MacroTimerState.Running);

    [TestMethod]
    public void Token_pairs_round_trip_and_refuse_bad_lines()
    {
        IReadOnlyDictionary<string, string>? pairs = MacroFieldText.ParsePairs("who=Ann\n\r\n time = {now} \r");

        Assert.IsNotNull(pairs);
        Assert.AreEqual("Ann", pairs["who"]);
        Assert.AreEqual(" {now} ", pairs["time"], "the name is trimmed; the value is kept as typed");
        Assert.AreEqual("who=Ann\rtime= {now} ", MacroFieldText.Pairs(pairs));
        Assert.IsNull(MacroFieldText.ParsePairs(" \r\n"), "no pair stores no tokens");
        Assert.ThrowsExactly<FormatException>(() => MacroFieldText.ParsePairs("who"));
        Assert.ThrowsExactly<FormatException>(() => MacroFieldText.ParsePairs("=x"));
        Assert.ThrowsExactly<FormatException>(() => MacroFieldText.ParsePairs("a=1\ra=2"));

        var message = new MessageAction("msg", true, new Dictionary<string, string> { ["who"] = "Ann" }) { Id = "x" };
        MacroFieldSpec<MacroAction> tokens = MacroActionFields.For(message).Single(field => field.Key == "tokens");
        Assert.AreEqual(MacroFieldKind.Pairs, tokens.Kind);
        Assert.AreEqual(MacroReferenceKind.MessageToken, tokens.HintReference);
        Assert.AreEqual("msg", tokens.Context!(message));
        Assert.IsNull(((MessageAction)tokens.Write(message, string.Empty)).Tokens);

        int applied = 0;
        Assert.IsNull(MacroFieldEditing.Commit(tokens, (MacroAction)message, _ => applied++, "who=Ann"));
        Assert.AreEqual(0, applied, "the same pairs in a new dictionary are not an edit");
        Assert.IsTrue(MacroFieldEditing.KeepTyped(tokens, (MacroAction)message, "who=Ann\r"), "a typed new line stays while it means the same pairs");
    }

    [TestMethod]
    public void Values_stay_text_unless_the_number_reads_back_the_same()
    {
        Assert.AreEqual(MacroValue.Of(1.5), MacroFieldText.ParseValue("1.5"));
        Assert.AreEqual(MacroValue.Of(-2), MacroFieldText.ParseValue("-2"));
        Assert.AreEqual(MacroValue.Of(true), MacroFieldText.ParseValue("true"));
        foreach (string text in new[] { "007", "1e3", "NaN", "Infinity", "-Infinity", "1.50", " 2" })
        {
            Assert.AreEqual(MacroValue.Of(text), MacroFieldText.ParseValue(text), text);
            Assert.AreEqual(text, MacroFieldText.Value(MacroFieldText.ParseValue(text)), "the text round-trips as typed");
        }

        var compare = new MacroCondition.VariableCompare("v", MacroCompareOperator.Equal, MacroValue.Of(1));
        MacroFieldSpec<MacroCondition> value = MacroConditionList.FieldsOf(compare).Single(field => field.Key == "value");
        Assert.AreEqual(MacroValue.Of("007"), ((MacroCondition.VariableCompare)value.Write(compare, "007")).Value);
    }

    [TestMethod]
    public void Days_and_positions_refuse_bad_values()
    {
        CollectionAssert.AreEqual(new[] { DayOfWeek.Monday, DayOfWeek.Friday }, MacroFieldText.ParseDays("Friday,Monday")!.ToArray());
        Assert.IsNull(MacroFieldText.ParseDays(string.Empty));
        Assert.ThrowsExactly<FormatException>(() => MacroFieldText.ParseDays("Funday"));
        Assert.ThrowsExactly<FormatException>(() => MacroFieldText.ParseDays("1"), "a number is not a day name");
        Assert.ThrowsExactly<FormatException>(() => MacroFieldText.ParseDays("9"));

        var byPosition = new TakeSlideAction(new PresentationRef.Live(), new SlideRef.ByPosition(2)) { Id = "x" };
        MacroFieldSpec<MacroAction> position = Field(byPosition, "slidePosition");
        Assert.AreEqual(new SlideRef.ByPosition(1), ((TakeSlideAction)position.Write(byPosition, "1")).Slide);
        Assert.ThrowsExactly<FormatException>(() => position.Write(byPosition, "0"));
        Assert.ThrowsExactly<FormatException>(() => position.Write(byPosition, "-3"));
    }

    [TestMethod]
    public void Stored_tokens_a_text_box_cannot_hold_show_read_only_and_are_kept()
    {
        var typeable = new MessageAction("msg", true, new Dictionary<string, string> { ["who"] = "Ann" }) { Id = "x" };
        var multiLine = typeable with { Tokens = new Dictionary<string, string> { ["who"] = "Ann\nLee" } };
        var equalsName = typeable with { Tokens = new Dictionary<string, string> { ["a=b"] = "1" } };

        Assert.IsTrue(MacroFieldText.PairsAreTypeable(typeable.Tokens));
        Assert.IsTrue(MacroFieldText.PairsAreTypeable(null));
        Assert.IsFalse(MacroFieldText.PairsAreTypeable(multiLine.Tokens));
        Assert.IsFalse(MacroFieldText.PairsAreTypeable(equalsName.Tokens));
        Assert.IsFalse(MacroFieldText.PairsAreTypeable(new Dictionary<string, string> { [" pad"] = "1" }), "a name with outer spaces would be trimmed");

        foreach (MessageAction kept in new[] { multiLine, equalsName })
        {
            Assert.IsFalse(MacroFieldEditing.IsVisible(Field(kept, "tokens"), kept));
            MacroFieldSpec<MacroAction> note = Field(kept, "tokensKept");
            Assert.AreEqual(MacroFieldKind.ReadOnly, note.Kind);
            Assert.IsTrue(MacroFieldEditing.IsVisible(note, kept));
            StringAssert.Contains(note.Read(kept), "kept as stored");
            int applied = 0;
            Assert.IsNull(MacroFieldEditing.Commit(note, (MacroAction)kept, _ => applied++, "who=x"));
            Assert.AreEqual(0, applied, "a read-only note never writes");
        }

        Assert.IsTrue(MacroFieldEditing.IsVisible(Field(typeable, "tokens"), typeable));
        Assert.IsFalse(MacroFieldEditing.IsVisible(Field(typeable, "tokensKept"), typeable));
    }

    [TestMethod]
    public void Timer_override_fields_store_only_set_values_and_show_with_reset()
    {
        var start = new TimerAction("t", MacroTimerVerb.Start) { Id = "x" };
        var reset = start with { Verb = MacroTimerVerb.Reset };
        Assert.IsFalse(MacroFieldEditing.IsVisible(Field(start, "overrideKind"), start), "Start takes no override");
        Assert.IsTrue(MacroFieldEditing.IsVisible(Field(reset, "overrideKind"), reset));
        Assert.IsTrue(MacroFieldEditing.IsVisible(Field(reset, "overrideDuration"), reset));
        Assert.IsFalse(MacroFieldEditing.IsVisible(Field(reset, "overrideTargetTime"), reset));

        var toTime = (TimerAction)Field(reset, "overrideKind").Write(reset, "countdownToTime");
        Assert.AreEqual(new MacroTimerOverride(Kind: "countdownToTime"), toTime.Override);
        Assert.IsTrue(MacroFieldEditing.IsVisible(Field(toTime, "overrideTargetTime"), toTime));
        Assert.IsFalse(MacroFieldEditing.IsVisible(Field(toTime, "overrideDuration"), toTime));
        toTime = (TimerAction)Field(toTime, "overrideTargetTime").Write(toTime, "18:30:15");
        Assert.AreEqual(new TimeOnly(18, 30, 15), toTime.Override!.TargetTime);
        Assert.AreEqual("18:30:15", Field(toTime, "overrideTargetTime").Read(toTime));
        Assert.AreEqual("09:05", MacroFieldText.TimeWithSeconds(new TimeOnly(9, 5)));
        Assert.ThrowsExactly<FormatException>(() => Field(toTime, "overrideTargetTime").Write(toTime, "6pm"));
        Assert.ThrowsExactly<FormatException>(() => Field(reset, "overrideDuration").Write(reset, "-1"));
        Assert.AreEqual(false, ((TimerAction)Field(reset, "overrideAllowOverrun").Write(reset, "false")).Override!.AllowOverrun);

        var cleared = (TimerAction)Field(toTime, "overrideKind").Write(toTime, string.Empty);
        cleared = (TimerAction)Field(cleared, "overrideTargetTime").Write(cleared, string.Empty);
        Assert.IsNull(cleared.Override, "an override with no value set is no override");

        var stale = start with { Override = new MacroTimerOverride(DurationSeconds: 5) };
        Assert.IsTrue(MacroFieldEditing.IsVisible(Field(stale, "overrideDuration"), stale), "a stored override shows so it can be cleared");
        CollectionAssert.AreEqual(new[] { "countdown", "countdownToTime", "elapsed" }, MacroTimerOverrideFields.KindChoices.Select(choice => choice.Key).ToArray());
    }

    [TestMethod]
    public void Slide_value_fields_show_for_their_mode_and_pick_slides_of_the_presentation()
    {
        var byId = new TakeSlideAction(new PresentationRef.ByPath("Presentations/Song"), new SlideRef.ById("s1")) { Id = "x" };
        var liveById = byId with { Presentation = new PresentationRef.Live() };
        var next = byId with { Slide = new SlideRef.Relative(SlideStep.Next) };

        MacroFieldSpec<MacroAction> picker = Field(byId, "slideId");
        Assert.AreEqual(MacroReferenceKind.Slide, picker.Reference);
        Assert.AreEqual("Presentations/Song", picker.Context!(byId));
        Assert.IsTrue(MacroFieldEditing.IsVisible(picker, byId));
        Assert.IsFalse(MacroFieldEditing.IsVisible(picker, liveById), "the live presentation's slides are not known: a text box shows");
        Assert.IsTrue(MacroFieldEditing.IsVisible(Field(liveById, "slideIdText"), liveById));
        Assert.IsFalse(MacroFieldEditing.IsVisible(Field(next, "slidePosition"), next));
        Assert.AreEqual(new SlideRef.ById("s2"), ((TakeSlideAction)picker.Write(byId, "s2")).Slide);

        var shows = new MacroCondition.LayerShows(null, "Presentations/Song");
        MacroFieldSpec<MacroCondition> slide = MacroConditionList.FieldsOf(shows).Single(field => field.Key == "slideId");
        Assert.AreEqual(MacroReferenceKind.Slide, slide.Reference);
        Assert.AreEqual("Presentations/Song", slide.Context!(shows));
        Assert.AreEqual("Any slide", slide.EmptyLabel);
    }

    [TestMethod]
    public void Condition_trees_flatten_and_edit_at_any_depth()
    {
        MacroCondition tree = new MacroCondition.Any([Look, new MacroCondition.Not(new MacroCondition.All([Timer]))]);
        IReadOnlyList<MacroConditionNode> rows = MacroConditionTree.Flatten(tree);

        CollectionAssert.AreEqual(new[] { "root", "0", "1", "1.0" }, rows.Select(row => row.Key).ToArray());
        Assert.AreEqual(MacroConditionMatch.Any, rows[0].Match);
        Assert.IsTrue(rows[2].Negated && rows[2].IsGroup);
        Assert.AreEqual("Any of these is true", MacroConditionTree.Title(rows[0]));
        Assert.AreEqual("Look is active", MacroConditionTree.Title(rows[1]));

        MacroCondition added = MacroConditionTree.Add(tree, [1], Look);
        Assert.HasCount(5, MacroConditionTree.Flatten(added));
        Assert.IsInstanceOfType<MacroCondition.Not>(((MacroCondition.Any)added).Conditions[1], "the Not of the group is kept");

        MacroCondition flipped = MacroConditionTree.SetMatch(tree, [1], MacroConditionMatch.Any);
        Assert.AreEqual(MacroConditionMatch.Any, MacroConditionTree.Flatten(flipped)[2].Match);
        Assert.IsTrue(MacroConditionTree.Flatten(flipped)[2].Negated);
        Assert.IsFalse(MacroConditionTree.Flatten(MacroConditionTree.SetNegated(tree, [1], false))[2].Negated);
        Assert.IsTrue(MacroConditionTree.Flatten(MacroConditionTree.SetNegated(tree, [0], true))[1].Negated);
        Assert.HasCount(2, MacroConditionTree.Flatten(MacroConditionTree.Remove(tree, [1])));
        Assert.AreSame(Look, ((MacroCondition.Any)MacroConditionTree.ReplaceBody(tree, [1, 0], Look)).Conditions[0], "nodes off the path stay the same instance");

        MacroCondition indented = MacroConditionTree.Indent(tree, [0]);
        CollectionAssert.AreEqual(new[] { "root", "0", "0.0", "1", "1.0" }, MacroConditionTree.Flatten(indented).Select(row => row.Key).ToArray(), "no group before: a new All wraps it");
        MacroCondition intoGroup = MacroConditionTree.Indent(MacroConditionTree.Add(tree, [], Look), [2]);
        CollectionAssert.AreEqual(new[] { "root", "0", "1", "1.0", "1.1" }, MacroConditionTree.Flatten(intoGroup).Select(row => row.Key).ToArray(), "a group before: it joins that group");
        MacroCondition outdented = MacroConditionTree.Outdent(tree, [1, 0]);
        CollectionAssert.AreEqual(new[] { "root", "0", "1", "2" }, MacroConditionTree.Flatten(outdented).Select(row => row.Key).ToArray());

        Assert.IsFalse(MacroConditionTree.CanIndent(rows[0]));
        Assert.IsFalse(MacroConditionTree.CanOutdent(rows[1]));
        Assert.IsTrue(MacroConditionTree.CanOutdent(rows[3]));
        Assert.ThrowsExactly<ArgumentException>(() => MacroConditionTree.Add(tree, [0], Look), "a leaf is not a group");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MacroConditionTree.Remove(tree, [5]));
    }

    [TestMethod]
    public void A_leaf_root_reads_as_an_All_group_and_double_Not_reads_as_none()
    {
        Assert.AreEqual(MacroConditionMatch.All, Assert.ContainsSingle(MacroConditionTree.Flatten(new MacroCondition.All([])), "an empty group is one row").Match);
        IReadOnlyList<MacroConditionNode> rows = MacroConditionTree.Flatten(new MacroCondition.Not(Look));
        Assert.HasCount(2, rows);
        Assert.IsTrue(rows[1].Negated);
        Assert.IsFalse(MacroConditionTree.Flatten(new MacroCondition.All([new MacroCondition.Not(new MacroCondition.Not(Look))]))[1].Negated);
        Assert.IsInstanceOfType<MacroCondition.All>(MacroConditionTree.Add(Look, [], Timer), "the first edit stores the root as a group");

        var trigger = new MacroEventTrigger.VariableChanged("v");
        Assert.IsTrue(MacroTriggerFields.HasWhen(trigger));
        Assert.IsNull(MacroTriggerFields.WhenOf(trigger));
        Assert.AreEqual(Look, MacroTriggerFields.WhenOf(MacroTriggerFields.WithWhen(trigger, Look)));
        Assert.IsFalse(MacroTriggerFields.HasWhen(new MacroEventTrigger.LookActivated("l")));
    }

    [TestMethod]
    public void Drop_gaps_reach_every_branch_end_and_the_place_after_an_If()
    {
        IReadOnlyList<MacroEditorRow> rows = MacroEditorLayout.Flatten(Sample); // a, if, if#then, w, if#else, r, b
        var then = new MacroActionSlot("if", MacroIfBranch.Then);
        var other = new MacroActionSlot("if", MacroIfBranch.Else);

        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 0), MacroEditorLayout.GapTarget(Sample, rows, 0, 0, null));
        Assert.AreEqual(new MacroEditorTarget(then, 0), MacroEditorLayout.GapTarget(Sample, rows, 3, 0, null), "below a header: the branch start");
        Assert.AreEqual(new MacroEditorTarget(then, 1), MacroEditorLayout.GapTarget(Sample, rows, 4, 0, null), "above the Else header: the end of Then");
        Assert.AreEqual(new MacroEditorTarget(other, 0), MacroEditorLayout.GapTarget(Sample, rows, 5, 0, null));
        Assert.AreEqual(new MacroEditorTarget(other, 1), MacroEditorLayout.GapTarget(Sample, rows, 6, 1, null), "pointer at the branch indent: the end of Else");
        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 2), MacroEditorLayout.GapTarget(Sample, rows, 6, 0, null), "pointer left of it: after the If");
        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 3), MacroEditorLayout.GapTarget(Sample, rows, 99, 0, null));
        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 1), MacroEditorLayout.GapTarget(Sample, rows, 6, 0, "a"), "counts after a is taken out");
        Assert.IsNull(MacroEditorLayout.GapTarget(Sample, rows, 3, 0, "if"), "an If action cannot move into its own branch");
    }

    [TestMethod]
    public void Move_targets_list_the_top_level_and_each_branch_end()
    {
        IReadOnlyList<MacroMoveTarget> targets = MacroEditorLayout.MoveTargets(Sample, "b");

        CollectionAssert.AreEqual(new[] { "top", "if#then", "if#else" }, targets.Select(target => target.Key).ToArray());
        Assert.AreEqual(new MacroEditorTarget(MacroActionSlot.TopLevel, 2), targets[0].Target, "b is taken out first");
        Assert.AreEqual(new MacroEditorTarget(new MacroActionSlot("if", MacroIfBranch.Then), 1), targets[1].Target);
        Assert.AreEqual("If 1: Else (end)", targets[2].Label);
        Assert.AreEqual(new MacroEditorTarget(new MacroActionSlot("if", MacroIfBranch.Then), 0), MacroEditorLayout.MoveTargets(Sample, "w")[1].Target, "w is taken out of Then first");
        Assert.HasCount(1, MacroEditorLayout.MoveTargets(Sample, "if"), "an If cannot move into its own branches");
        Assert.IsEmpty(MacroEditorLayout.MoveTargets(Sample, "missing"));
    }

    [TestMethod]
    public void Palette_entries_group_kinds_and_transfer_texts_name_what_happened()
    {
        IReadOnlyList<MacroPaletteEntry> entries = MacroEditorTransfer.PaletteEntries(
        [
            new MacroActionDescriptor(MacroActionKinds.Wait, MacroActionCategory.Logic, "Wait", "\uE916"),
            new MacroActionDescriptor(MacroActionKinds.ClearLayers, MacroActionCategory.Clear, "Clear layers", "\uE894"),
        ]);
        CollectionAssert.AreEqual(new[] { "Clear", "Clear layers", "Logic", "Wait" }, entries.Select(entry => entry.Name).ToArray());
        Assert.IsTrue(entries[0].IsHeader);
        Assert.AreEqual("\uE894", entries[1].Glyph, "the glyph comes from the descriptor, also for a multi-word kind");
        Assert.AreEqual(MacroActionKinds.ClearLayers, entries[1].Kind);

        Assert.IsEmpty(MacroEditorTransfer.ExportIds(MacroExportScope.OpenMacro, null, [Sample]), "a never-saved macro exports nothing");
        CollectionAssert.AreEqual(new[] { "m" }, MacroEditorTransfer.ExportIds(MacroExportScope.ListedMacros, null, [Sample]).ToArray());
        Assert.AreEqual("Walk_in", MacroEditorTransfer.SuggestedFileName(MacroExportScope.OpenMacro, "Walk/in", null));
        Assert.AreEqual("Macros", MacroEditorTransfer.SuggestedFileName(MacroExportScope.ListedMacros, "x", null));
        StringAssert.StartsWith(MacroEditorTransfer.ExportMessage(0, false), "Nothing to export");
        StringAssert.Contains(MacroEditorTransfer.ExportMessage(2, true), "Unsaved changes are not in the file");
        StringAssert.StartsWith(MacroEditorTransfer.ImportMessage(new MacroLibraryResult(MacroLibraryError.None, MacroCatalog.Empty)), "Imported.");
        StringAssert.StartsWith(MacroEditorTransfer.ImportMessage(new MacroLibraryResult(MacroLibraryError.Invalid, MacroCatalog.Empty)), "Could not import");
    }

    [TestMethod]
    public void Field_hints_list_the_ids_and_hidden_fields_need_a_record()
    {
        var message = new MessageAction("msg", true) { Id = "x" };
        MacroFieldSpec<MacroAction> tokens = MacroActionFields.For(message).Single(field => field.Key == "tokens");

        Assert.AreEqual("Ids you can use: who (Guest), id", MacroFieldEditing.Hint(tokens, new Options(), message));
        Assert.IsNull(MacroFieldEditing.Hint(Field(message, "show"), new Options(), message));
        Assert.IsFalse(MacroFieldEditing.IsVisible(tokens, null));
        Assert.IsTrue(MacroFieldEditing.IsTyped(MacroFieldKind.Pairs));
        Assert.IsFalse(MacroFieldEditing.IsText(MacroFieldKind.Pairs), "pairs use a multi-line box, not the one-line one");
    }

    private static MacroFieldSpec<MacroAction> Field(MacroAction action, string key) => MacroActionFields.For(action).Single(field => field.Key == key);

    private sealed class Options : IMacroReferenceOptions
    {
        public IReadOnlyList<MacroReferenceOption> List(MacroReferenceKind kind, string? context = null) =>
            kind == MacroReferenceKind.MessageToken && context == "msg" ? [new("who", "Guest"), new("id", "id")] : [];

        public Task<bool> LoadAsync(MacroReferenceKind kind, string? context, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
