using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros.Handlers;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros.Handlers;

/// <summary>Contract tests for the Phase 1 command handlers (C802): Source and CorrelationId stamping, reference failures, shape checks.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroCommandHandlerTests
{
    private readonly ConfigurableReferenceCatalog _catalog = new();
    private readonly FakeCommandBuilder _builder = new();

    private static void AssertStamped(LiveCommand? command, MacroRunContext context)
    {
        Assert.IsNotNull(command);
        Assert.AreEqual(context.CorrelationId, command.CorrelationId);
        Assert.AreEqual(LiveCommandSourceKind.Macro, command.Source.Kind);
        Assert.AreEqual("m1", command.Source.Id);
        Assert.AreEqual(context.Request.Actor, command.Source.Actor);
    }

    private static void AssertFailed(MacroStepResult result, LiveCommand? command, MacroStepError error)
    {
        Assert.AreEqual(MacroStepOutcome.Failed, result.Outcome);
        Assert.AreEqual(error, result.Error);
        Assert.IsNull(command);
    }

    [TestMethod]
    public void ClearLayers_stamps_source_and_correlation_and_names_the_layers()
    {
        MacroRunContext context = HandlerRun.Context();
        MacroStepResult result = new ClearLayersMacroHandler(_catalog).Build(new ClearLayersAction(["slide", "custom-a"]) { Id = "a1" }, context, out LiveCommand? command);

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        AssertStamped(command, context);
        Assert.HasCount(2, command!.Clear!.Layers);
    }

    [TestMethod]
    public void ClearLayers_fails_on_unknown_and_disabled_layers()
    {
        _catalog.Missing.Add("custom-gone");
        _catalog.DisabledLayers.Add("custom-off");
        var handler = new ClearLayersMacroHandler(_catalog);

        MacroStepResult unknown = handler.Build(new ClearLayersAction(["slide", "custom-gone"]) { Id = "a1" }, HandlerRun.Context(), out LiveCommand? none1);
        MacroStepResult disabled = handler.Build(new ClearLayersAction(["custom-off"]) { Id = "a2" }, HandlerRun.Context(), out LiveCommand? none2);

        AssertFailed(unknown, none1, MacroStepError.UnknownReference);
        AssertFailed(disabled, none2, MacroStepError.DisabledReference);
    }

    [TestMethod]
    public void ClearLayers_shape_rejects_no_ids_and_blank_ids()
    {
        var handler = new ClearLayersMacroHandler(_catalog);

        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new ClearLayersAction([])).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new ClearLayersAction(["slide", " "])).Error);
        Assert.IsTrue(handler.ValidateShape(new ClearLayersAction(["slide"])).IsValid);
    }

    [TestMethod]
    public void ClearGroup_stamps_and_fails_on_unknown_group()
    {
        var handler = new ClearGroupMacroHandler(_catalog);
        MacroRunContext context = HandlerRun.Context();

        MacroStepResult ok = handler.Build(new ClearGroupAction("g1") { Id = "a1" }, context, out LiveCommand? command);
        _catalog.Missing.Add("g2");
        MacroStepResult bad = handler.Build(new ClearGroupAction("g2") { Id = "a2" }, context, out LiveCommand? none);

        Assert.AreEqual(MacroStepOutcome.Succeeded, ok.Outcome);
        AssertStamped(command, context);
        Assert.AreEqual("g1", command!.Clear!.ClearGroupId);
        AssertFailed(bad, none, MacroStepError.UnknownReference);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new ClearGroupAction("")).Error);
    }

    [TestMethod]
    public void ClearAll_stamps_source_and_correlation()
    {
        MacroRunContext context = HandlerRun.Context();
        var handler = new ClearAllMacroHandler();

        MacroStepResult result = handler.Build(new ClearAllAction { Id = "a1" }, context, out LiveCommand? command);

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        AssertStamped(command, context);
        Assert.IsTrue(command!.Clear!.ClearAll);
        Assert.IsTrue(handler.ValidateShape(new ClearAllAction()).IsValid);
    }

    [TestMethod]
    public void SetLook_stamps_and_fails_on_unknown_look()
    {
        var handler = new SetLookMacroHandler(_catalog, _builder);
        MacroRunContext context = HandlerRun.Context();

        MacroStepResult ok = handler.Build(new SetLookAction("look-1") { Id = "a1" }, context, out LiveCommand? command);
        _catalog.Missing.Add("look-2");
        MacroStepResult bad = handler.Build(new SetLookAction("look-2") { Id = "a2" }, context, out LiveCommand? none);

        Assert.AreEqual(MacroStepOutcome.Succeeded, ok.Outcome);
        AssertStamped(command, context);
        AssertFailed(bad, none, MacroStepError.UnknownReference);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new SetLookAction(" ")).Error);
    }

    [TestMethod]
    public void SetStageLayout_stamps_carries_delivery_and_fails_on_unknown_screen_or_layout()
    {
        var handler = new SetStageLayoutMacroHandler(_catalog);
        MacroRunContext context = HandlerRun.Context();

        MacroStepResult ok = handler.Build(new SetStageLayoutAction("s1", "l1", StageAudienceCommandMode.StageOnly) { Id = "a1" }, context, out LiveCommand? command);
        _catalog.Missing.Add("s2");
        _catalog.Missing.Add("l3");
        MacroStepResult badScreen = handler.Build(new SetStageLayoutAction("s2", "l1") { Id = "a2" }, context, out LiveCommand? none1);
        MacroStepResult badLayout = handler.Build(new SetStageLayoutAction("s1", "l3") { Id = "a3" }, context, out LiveCommand? none2);

        Assert.AreEqual(MacroStepOutcome.Succeeded, ok.Outcome);
        AssertStamped(command, context);
        Assert.AreEqual("l1", command!.StageLayoutId);
        Assert.AreEqual(StageAudienceCommandMode.StageOnly, command.DeliveryMode);
        AssertFailed(badScreen, none1, MacroStepError.UnknownReference);
        AssertFailed(badLayout, none2, MacroStepError.UnknownReference);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new SetStageLayoutAction("", "l1")).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new SetStageLayoutAction("s1", "")).Error);
    }

    [TestMethod]
    public void StageMessage_stamps_and_passes_text_literally()
    {
        var handler = new StageMessageMacroHandler(_builder, new MacroVariableStore());
        MacroRunContext context = HandlerRun.Context();

        MacroStepResult result = handler.Build(new StageMessageAction("Hello {name}", true) { Id = "a1" }, context, out LiveCommand? command);

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        AssertStamped(command, context);
        Assert.AreEqual("Hello {name}", _builder.LastStageText);
    }

    [TestMethod]
    public void Message_show_and_hide_stamp_and_unknown_message_fails()
    {
        var handler = new MessageMacroHandler(_catalog, _builder, new MacroVariableStore());
        MacroRunContext context = HandlerRun.Context();
        var tokens = new Dictionary<string, string> { ["t"] = "{who}" };

        MacroStepResult show = handler.Build(new MessageAction("m-1", true, tokens) { Id = "a1" }, context, out LiveCommand? shown);
        MacroStepResult hide = handler.Build(new MessageAction("m-1", false) { Id = "a2" }, context, out LiveCommand? hidden);
        _catalog.Missing.Add("m-2");
        MacroStepResult bad = handler.Build(new MessageAction("m-2", true) { Id = "a3" }, context, out LiveCommand? none);

        Assert.AreEqual(MacroStepOutcome.Succeeded, show.Outcome);
        Assert.AreEqual(MacroStepOutcome.Succeeded, hide.Outcome);
        AssertStamped(shown, context);
        AssertStamped(hidden, context);
        Assert.IsTrue(shown!.Overlay!.IsVisible);
        Assert.IsFalse(hidden!.Overlay!.IsVisible);
        Assert.AreEqual("{who}", _builder.LastTokens!["t"], "an unknown name stays literal, so the expanded copy equals the stored value");
        AssertFailed(bad, none, MacroStepError.UnknownReference);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new MessageAction("", true)).Error);
    }

    [TestMethod]
    public void ClearLayers_names_exactly_the_given_layers_once_each()
    {
        MacroStepResult result = new ClearLayersMacroHandler(_catalog).Build(
            new ClearLayersAction(["slide", "SLIDE", "custom-a"]) { Id = "a1" }, HandlerRun.Context(), out LiveCommand? command);

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.IsTrue(ChurchPresenter.Backend.Layers.LayerId.TryNormalize("slide", out var slide));
        Assert.IsTrue(ChurchPresenter.Backend.Layers.LayerId.TryNormalize("custom-a", out var custom));
        Assert.HasCount(2, command!.Clear!.Layers);
        Assert.Contains(slide, command.Clear.Layers);
        Assert.Contains(custom, command.Clear.Layers);
    }

    [TestMethod]
    public void A_builder_that_returns_null_for_an_accepted_id_fails_with_UnknownReference()
    {
        _builder.NullIds.Add("x");
        MacroRunContext context = HandlerRun.Context();

        MacroStepResult look = new SetLookMacroHandler(_catalog, _builder).Build(new SetLookAction("x") { Id = "a1" }, context, out LiveCommand? none1);
        MacroStepResult show = new MessageMacroHandler(_catalog, _builder, new MacroVariableStore()).Build(new MessageAction("x", true) { Id = "a2" }, context, out LiveCommand? none2);
        MacroStepResult hide = new MessageMacroHandler(_catalog, _builder, new MacroVariableStore()).Build(new MessageAction("x", false) { Id = "a3" }, context, out LiveCommand? none3);

        AssertFailed(look, none1, MacroStepError.UnknownReference);
        AssertFailed(show, none2, MacroStepError.UnknownReference);
        AssertFailed(hide, none3, MacroStepError.UnknownReference);
    }

    [TestMethod]
    public void SetStageLayout_shape_rejects_an_undefined_delivery_mode()
    {
        var handler = new SetStageLayoutMacroHandler(_catalog);

        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new SetStageLayoutAction("s1", "l1", (StageAudienceCommandMode)999)).Error);
        Assert.IsTrue(handler.ValidateShape(new SetStageLayoutAction("s1", "l1")).IsValid);
    }

    [TestMethod]
    public void ClearAll_leaves_deferred_effects_untouched()
    {
        var deferred = new RecordingDeferredEffects();
        deferred.Schedule("prop:p1", TimeSpan.FromSeconds(1), _ => Task.CompletedTask);

        new ClearAllMacroHandler().Build(new ClearAllAction { Id = "a1" }, HandlerRun.Context(), out _);

        Assert.HasCount(1, deferred.Scheduled);
        Assert.IsEmpty(deferred.Cancelled);
    }

    [TestMethod]
    public void C805_message_and_stage_message_expand_variable_tokens_when_the_step_runs()
    {
        var variables = new MacroVariableStore();
        variables.Apply("who", MacroVariableOperation.Set, MacroValue.Of("Pastor Jo"));
        MacroRunContext context = HandlerRun.Context();

        new StageMessageMacroHandler(_builder, variables).Build(new StageMessageAction("Hi {who} {{x}}", true) { Id = "a1" }, context, out _);
        new MessageMacroHandler(_catalog, _builder, variables).Build(
            new MessageAction("m-1", true, new Dictionary<string, string> { ["t"] = "{who}", ["u"] = "{nobody}" }) { Id = "a2" }, context, out _);

        Assert.AreEqual("Hi Pastor Jo {x}", _builder.LastStageText);
        Assert.AreEqual("Pastor Jo", _builder.LastTokens!["t"]);
        Assert.AreEqual("{nobody}", _builder.LastTokens!["u"], "an unknown name stays literal");
    }
}
