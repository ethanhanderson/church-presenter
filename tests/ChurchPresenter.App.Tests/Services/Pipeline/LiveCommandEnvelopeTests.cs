using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

/// <summary>
/// LiveCommand envelope and executor expansion rules (REQ-RT-002, REQ-RT-003, REQ-RT-015, REQ-AUT-002).
/// </summary>
[TestClass]
public sealed class LiveCommandEnvelopeTests
{
    private static readonly LiveCommandExecutor Executor = new(new BackendRenderEngine());

    [TestMethod]
    public void REQ_RT_002_expand_copies_id_correlation_and_source_onto_the_batch_and_the_action()
    {
        LiveCommandSource source = new() { Kind = LiveCommandSourceKind.SlideAction, Id = "slide-7" };
        LiveCommand command = LiveCommandExecutor.SetOverlay(Prop("logo"), source) with { CorrelationId = "corr-1" };

        ActionBatch batch = Executor.Expand(command);

        Assert.AreEqual(command.Id, batch.SourceCommandId);
        Assert.AreEqual("corr-1", batch.CorrelationId);
        Assert.AreEqual(source, batch.Source);
        LiveAction action = Assert.ContainsSingle(batch.Actions);
        Assert.AreEqual<Guid?>(command.Id, action.SourceCommandId);
        Assert.AreEqual("corr-1", action.CorrelationId);
        Assert.AreEqual(source, action.Source);
    }

    [TestMethod]
    public void REQ_RT_002_expand_is_pure_and_deterministic()
    {
        LiveCommand command = LiveCommandExecutor.ClearLayers([BuiltInLayerIds.For(OutputLayerKind.Props)]);

        ActionBatch first = Executor.Expand(command);
        ActionBatch second = Executor.Expand(command);

        Assert.AreEquivalent(first.Actions, second.Actions);
        Assert.AreEqual(first.SourceCommandId, second.SourceCommandId);
    }

    [TestMethod]
    public void REQ_RT_002_an_undefined_command_kind_is_rejected_before_any_state_change()
    {
        LiveRenderSessionState state = new() { Layers = LiveRenderSessionState.CreateEmptyLayers() };
        LiveCommand command = new() { Kind = (LiveCommandKind)999 };

        Action act = () => Executor.Execute(state, command);

        Assert.Throws<NotSupportedException>(act);
        Assert.IsNotEmpty(state.Layers.Values);
        Assert.IsTrue(state.Layers.Values.All(layer => layer.Payload == null));
    }

    [TestMethod]
    public void REQ_RT_015_macro_expansion_keeps_macro_order_and_macro_source()
    {
        LiveMacroDefinition macro = new()
        {
            Id = "walk-in",
            Commands =
            [
                LiveCommandExecutor.ClearLayers([BuiltInLayerIds.For(OutputLayerKind.Slide)]),
                LiveCommandExecutor.SetOverlay(Prop("logo")),
            ],
        };

        ActionBatch batch = Executor.ExpandMacro(macro);

        Assert.AreEqual("walk-in", batch.MacroId);
        Assert.AreSequenceEqual(new LiveActionKind[] { LiveActionKind.ClearLayers, LiveActionKind.SetOverlayState }, batch.Actions.Select(action => action.Kind));
        Assert.IsNotEmpty(batch.Actions);
        Assert.IsTrue(batch.Actions.All(action => action.Source.Kind == LiveCommandSourceKind.Macro && action.Source.Id == "walk-in"));
    }

    [TestMethod]
    [Ignore("Gap C104: a multi-command macro batch has a null CorrelationId and actions keep per-command ids.")]
    public void REQ_RT_015_macro_actions_share_one_non_empty_correlation_id()
    {
        LiveMacroDefinition macro = new()
        {
            Id = "walk-in",
            Commands =
            [
                LiveCommandExecutor.ClearLayers([BuiltInLayerIds.For(OutputLayerKind.Slide)]),
                LiveCommandExecutor.SetOverlay(Prop("logo")),
            ],
        };

        ActionBatch batch = Executor.ExpandMacro(macro);

        Assert.IsFalse(string.IsNullOrWhiteSpace(batch.CorrelationId));
        Assert.IsNotEmpty(batch.Actions);
        Assert.IsTrue(batch.Actions.All(action => action.CorrelationId == batch.CorrelationId));
    }

    [TestMethod]
    [Ignore("Gap C101: LiveCommandSourceKind has five values; the target set is in C101.")]
    public void REQ_RT_003_source_kind_has_the_full_target_set()
    {
        string[] target =
        [
            "Operator", "Keyboard", "HotKey", "Midi", "Osc", "Remote", "SlideAction", "Macro",
            "Timer", "Automation", "Playlist", "Capture", "Stage", "Recovery",
        ];

        Assert.ContainsAll(target, Enum.GetNames<LiveCommandSourceKind>());
    }

    private static OverlayContentState Prop(string id) => new()
    {
        Id = id,
        Name = id,
        Kind = OverlayContentKind.Prop,
        IsVisible = true,
    };
}
