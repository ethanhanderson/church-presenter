using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Validator contract: structure errors refuse a macro, shape and handler findings are warnings. Enforces I126.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroValidatorTests
{
    private static MacroValidator Validator(params IMacroActionHandler[] handlers) =>
        new(new MacroActionHandlerRegistry(handlers), new FakeMacroReferenceCatalog());

    private static MacroDefinition Macro(string id, params MacroAction[] actions) => new() { Id = id, Actions = actions };

    private static MacroValidationResult Validate(string id, params MacroDefinition[] macros) =>
        Validator().Validate(id, MacroTestRig.Catalog(macros));

    [TestMethod]
    public void A_cycle_through_an_Else_branch_is_a_MacroCycle_even_when_disabled()
    {
        MacroDefinition a = Macro("a", new RunMacroAction("b") { Id = "a1", Enabled = false });
        MacroDefinition b = Macro("b", new IfAction(new MacroCondition.LookActive("x"), [], [new RunMacroAction("a") { Id = "b2" }]) { Id = "b1" });

        Assert.AreEqual(MacroValidationError.MacroCycle, Validate("a", a, b).Error);
    }

    [TestMethod]
    public void A_chain_of_eight_levels_is_valid_and_nine_is_NestingTooDeep()
    {
        MacroDefinition[] eight = Chain(8);
        MacroDefinition[] nine = Chain(9);

        Assert.IsTrue(Validate("m1", eight).IsValid);
        Assert.AreEqual(MacroValidationError.NestingTooDeep, Validate("m1", nine).Error);
    }

    [TestMethod]
    public void A_repeated_action_id_across_If_branches_is_DuplicateActionId_and_an_empty_one_too()
    {
        MacroDefinition repeated = Macro("a", new IfAction(new MacroCondition.LookActive("x"), [new ClearAllAction { Id = "same" }], [new ClearAllAction { Id = "SAME" }]) { Id = "i" });
        MacroDefinition empty = Macro("b", new ClearAllAction { Id = string.Empty });

        Assert.AreEqual(MacroValidationError.DuplicateActionId, Validate("a", repeated).Error);
        Assert.AreEqual(MacroValidationError.DuplicateActionId, Validate("b", empty).Error);
    }

    [TestMethod]
    public void A_known_kind_without_a_handler_is_a_NoHandler_warning_and_native_and_unsupported_kinds_are_not()
    {
        MacroDefinition macro = Macro(
            "a",
            new ClearAllAction { Id = "c" },
            new WaitAction(TimeSpan.FromSeconds(1)) { Id = "w" },
            new UnsupportedMacroAction("audioInput", "{\"id\":\"u\",\"kind\":\"audioInput\"}") { Id = "u" });

        MacroValidationResult result = Validate("a", macro);

        Assert.IsTrue(result.IsValid);
        Assert.ContainsSingle(result.Warnings);
        Assert.AreEqual(MacroValidationError.NoHandler, result.Warnings[0].Error);
    }

    [TestMethod]
    public void A_run_of_an_unknown_nested_id_is_not_an_error_but_an_unknown_top_level_id_is()
    {
        MacroDefinition a = Macro("a", new RunMacroAction("missing") { Id = "a1" }, new StopMacroAction("gone") { Id = "a2" });

        Assert.IsTrue(Validate("a", a).IsValid);
        Assert.AreEqual(MacroValidationError.UnknownMacroId, Validate("missing", a).Error);
    }

    [TestMethod]
    public void A_disabled_action_is_not_shape_checked_but_an_enabled_one_gives_a_warning()
    {
        var handler = new ShapeFailsHandler();
        MacroDefinition enabled = Macro("a", new ClearGroupAction("g") { Id = "g1" });
        MacroDefinition disabled = Macro("b", new ClearGroupAction("g") { Id = "g1", Enabled = false });

        MacroValidationResult withWarning = Validator(handler).Validate("a", MacroTestRig.Catalog(enabled));
        MacroValidationResult without = Validator(handler).Validate("b", MacroTestRig.Catalog(disabled));

        Assert.IsTrue(withWarning.IsValid);
        Assert.ContainsSingle(withWarning.Warnings);
        Assert.AreEqual(MacroValidationError.InvalidParameter, withWarning.Warnings[0].Error);
        Assert.IsEmpty(without.Warnings);
    }

    [TestMethod]
    public void An_empty_LayerIds_list_and_a_white_space_reference_id_are_InvalidParameter_errors_but_an_empty_reference_is_not()
    {
        Assert.AreEqual(MacroValidationError.InvalidParameter, Validate("a", Macro("a", new ClearLayersAction([]) { Id = "c" })).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, Validate("a", Macro("a", new ClearGroupAction("  ") { Id = "c" })).Error);
        Assert.IsTrue(Validate("a", Macro("a", new ClearGroupAction(string.Empty) { Id = "c" })).IsValid);
    }

    [TestMethod]
    public void An_If_block_chain_is_valid_to_eight_levels_and_NestingTooDeep_at_nine()
    {
        Assert.IsTrue(Validate("a", Macro("a", IfChain(7))).IsValid);
        Assert.AreEqual(MacroValidationError.NestingTooDeep, Validate("a", Macro("a", IfChain(8))).Error);
    }

    [TestMethod]
    public void The_expanded_count_counts_a_repeated_nested_macro_each_time_and_stops_past_500()
    {
        MacroDefinition inner = Macro("n", new ClearAllAction { Id = "leaf" });
        MacroDefinition ok = Macro("a", [.. Enumerable.Range(0, 250).Select(i => (MacroAction)new RunMacroAction("n") { Id = $"r{i}" })]);
        MacroDefinition tooMany = Macro("b", [.. Enumerable.Range(0, 251).Select(i => (MacroAction)new RunMacroAction("n") { Id = $"r{i}" })]);

        Assert.IsTrue(Validate("a", ok, inner).IsValid);
        Assert.AreEqual(MacroValidationError.TooManyActions, Validate("b", tooMany, inner).Error);
    }

    [TestMethod]
    public void A_macro_that_runs_itself_is_a_MacroCycle_and_ids_match_case_insensitively()
    {
        Assert.AreEqual(MacroValidationError.MacroCycle, Validate("a", Macro("a", new RunMacroAction("a") { Id = "x" })).Error);
        Assert.AreEqual(MacroValidationError.MacroCycle, Validate("A", Macro("a", new RunMacroAction("B") { Id = "x" }), Macro("b", new RunMacroAction("A") { Id = "y" })).Error);
        Assert.AreEqual(MacroValidationError.UnknownMacroId, Validate(" ", Macro("a")).Error);
    }

    [TestMethod]
    public void A_bad_trigger_is_InvalidParameter_and_a_low_MinInterval_is_only_a_warning()
    {
        MacroDefinition badWhen = Macro("a") with { EventTriggers = [new MacroEventTrigger.VariableChanged("v", new MacroCondition.LayerOccupied("x"))] };
        MacroDefinition emptyId = Macro("b") with { EventTriggers = [new MacroEventTrigger.LookActivated(string.Empty)] };
        MacroDefinition fast = Macro("c") with { EventTriggers = [new MacroEventTrigger.LookActivated("l") { MinInterval = TimeSpan.FromMilliseconds(10) }] };

        Assert.AreEqual(MacroValidationError.InvalidParameter, Validate("a", badWhen).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, Validate("b", emptyId).Error);
        MacroValidationResult result = Validate("c", fast);
        Assert.IsTrue(result.IsValid);
        Assert.ContainsSingle(result.Warnings);
    }

    private static MacroAction IfChain(int depth) =>
        depth == 0
            ? new ClearAllAction { Id = "leaf" }
            : new IfAction(new MacroCondition.LookActive("x"), [IfChain(depth - 1)]) { Id = $"i{depth}" };

    private static MacroDefinition[] Chain(int length) =>
        [.. Enumerable.Range(1, length).Select(index => index < length
            ? Macro($"m{index}", new RunMacroAction($"m{index + 1}") { Id = $"r{index}" })
            : Macro($"m{index}", new ClearAllAction { Id = "leaf" }))];

    private sealed class ShapeFailsHandler : IMacroActionHandler
    {
        public Type ActionType => typeof(ClearGroupAction);

        public MacroValidationResult ValidateShape(MacroAction action) => new(MacroValidationError.InvalidParameter, null, "bad shape");
    }
}
