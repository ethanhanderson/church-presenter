using ChurchPresenter.Backend.Layers;
using System.Reflection;

using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Pipeline;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

/// <summary>
/// Runtime-level checks for INVARIANTS I13, I14, I15, I16, I17, I18, I25 against the real
/// <see cref="CuePipelineRuntime"/> (only cue preparation is a test double).
/// </summary>
[TestClass]
public sealed class LiveRuntimeInvariantTests
{
    private const string PresentationPath = @"C:\shows\service.cpres";

    [TestMethod]
    public async Task I13_dispatch_receipt_carries_the_command_id_and_correlation_id()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create();
        LiveCommand command = LiveCommandExecutor.SetOverlay(Prop("logo")) with { CorrelationId = "corr-42" };

        DispatchReceipt receipt = await new CueDispatcher(runtime).DispatchAsync(command);

        Assert.IsTrue(receipt.Succeeded);
        Assert.AreEqual(command.Id, receipt.CommandId);
        Assert.AreEqual("corr-42", receipt.CorrelationId);
    }

    [TestMethod]
    [Ignore("Gap C105: the slide take path drops request.Source and request.CorrelationId.")]
    public async Task AC_AUT_003_slide_take_receipt_carries_the_caller_correlation_id()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: SlidePreparation("slide-1"));

        DispatchReceipt receipt = await new CueDispatcher(runtime).DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest
        {
            PreparedSlideCue = SlideCue("slide-1"),
            CorrelationId = "take-1",
            Source = new LiveCommandSource { Kind = LiveCommandSourceKind.Operator, Id = "show-deck" },
        });

        Assert.AreEqual("take-1", receipt.CorrelationId);
    }

    [TestMethod]
    public async Task I15_activating_a_look_keeps_every_live_prepared_cue_reference()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: SlidePreparation("slide-1"));
        await runtime.DispatchSlideCueAsync(SlideCue("slide-1"));
        Dictionary<LayerId, PreparedCueRecord?> before =
            runtime.Snapshot.LayerSlots.ToDictionary(pair => pair.Key, pair => pair.Value.PreparedCue);

        await new CueDispatcher(runtime).SetLookAsync("default");

        foreach ((LayerId layer, PreparedCueRecord? cue) in before)
            Assert.AreSame(cue, runtime.Snapshot.LayerSlots[layer].PreparedCue, $"Look activation must not touch the {layer} payload");
    }

    [TestMethod]
    public async Task I16_props_persist_across_a_slide_take()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: SlidePreparation("slide-1"));
        CueDispatcher dispatcher = new(runtime);
        await dispatcher.SetOverlayAsync(Prop("logo"));
        RenderPayloadDescriptor? propsBefore = runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Props)].Payload;

        await dispatcher.DispatchSlideCueAsync(SlideCue("slide-1"));

        Assert.IsNotNull(propsBefore);
        Assert.AreEqual(propsBefore, runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Props)].Payload);
    }

    [TestMethod]
    public async Task I17_stage_only_layout_command_keeps_the_live_audience_slide()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: SlidePreparation("slide-1"));
        CueDispatcher dispatcher = new(runtime);
        await dispatcher.DispatchSlideCueAsync(SlideCue("slide-1"));
        PreparedCueRecord? slideBefore = runtime.Snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].PreparedCue;

        await dispatcher.SetStageLayoutAsync("stage", "confidence", StageAudienceCommandMode.StageOnly);

        Assert.AreSame(slideBefore, runtime.Snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].PreparedCue);
        Assert.AreEqual("slide-1", runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Payload!.Id);
    }

    [TestMethod]
    public async Task I18_a_take_never_creates_or_removes_a_screen()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: SlidePreparation("slide-1"));
        string[] screensBefore = runtime.Snapshot.SessionState.Screens.Keys.Order().ToArray();

        await runtime.DispatchSlideCueAsync(SlideCue("slide-1"));
        await runtime.ClearLayersAsync([BuiltInLayerIds.For(BackendOutputLayerKind.Slide)]);

        Assert.AreSequenceEqual(screensBefore, runtime.Snapshot.SessionState.Screens.Keys.Order());
    }

    [TestMethod]
    public async Task I25_a_published_snapshot_never_changes_after_a_later_command()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: SlidePreparation("slide-1"));
        LiveSessionSnapshot published = runtime.Snapshot;
        long version = published.Version;

        await runtime.DispatchSlideCueAsync(SlideCue("slide-1"));
        await runtime.ClearLayersAsync([BuiltInLayerIds.For(BackendOutputLayerKind.Slide)]);

        Assert.AreEqual(version, published.Version);
        Assert.IsNull(published.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].PreparedCue);
        Assert.IsFalse(published.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].ClearOverride);
        Assert.AreNotSame(published, runtime.Snapshot);
    }

    [TestMethod]
    public void I14_operator_selection_service_holds_no_dispatcher_or_runtime()
    {
        Type[] forbidden = [typeof(ICueDispatcher), typeof(CuePipelineRuntime), typeof(ILayerRouter), typeof(ILiveCommandExecutor)];

        Assert.IsEmpty(typeof(OperatorSelectionService)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Select(field => field.FieldType)
            .Concat(typeof(OperatorSelectionService).GetConstructors().SelectMany(ctor => ctor.GetParameters()).Select(p => p.ParameterType)).Intersect(forbidden), "selection is not live (I14)");
    }

    [TestMethod]
    public void LiveSessionSnapshot_CreateEmpty_has_a_slot_for_every_layer_kind()
    {
        LiveSessionSnapshot empty = LiveSessionSnapshot.CreateEmpty();

        Assert.AreSequenceEqual(Enum.GetValues<BackendOutputLayerKind>().Select(BuiltInLayerIds.For), empty.LayerSlots.Keys, SequenceOrder.InAnyOrder);
        Assert.AreEqual<long>(0, empty.Version);
        Assert.IsNotEmpty(empty.LayerSlots.Values);
        Assert.IsTrue(empty.LayerSlots.Values.All(slot => slot.PreparedCue == null));
    }

    private static FakeCuePreparationCoordinator SlidePreparation(string slideId)
    {
        FakeCuePreparationCoordinator preparation = new();
        var prepareSlideAsyncResult = SlideRecord(slideId);
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(prepareSlideAsyncResult);
        return preparation;
    }

    private static PreparedSlideCue SlideCue(string slideId) => new()
    {
        PresentationPath = PresentationPath,
        SlideId = slideId,
        InstanceKey = slideId,
    };

    private static PreparedCueRecord SlideRecord(string slideId) => new()
    {
        Target = BuiltInLayerIds.For(BackendOutputLayerKind.Slide), Role = BackendOutputLayerKind.Slide,
        ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = slideId },
        Payload = new RenderPayloadDescriptor
        {
            Id = slideId,
            Kind = RenderPayloadKind.Presentation,
            DisplayName = slideId,
            Detail = new PresentationRenderPayload { PresentationPath = PresentationPath, SlideId = slideId },
        },
    };

    private static OverlayContentState Prop(string id) => new()
    {
        Id = id,
        Name = id,
        Kind = OverlayContentKind.Prop,
        IsVisible = true,
    };
}
