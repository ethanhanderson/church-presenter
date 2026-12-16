using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class LayerRouterTests
{
    [TestMethod]
    public void ApplyPreparedCue_sets_layer_slot_and_payload()
    {
        LayerRouter router = CreateRouter();
        LiveSessionSnapshot snapshot = LiveSessionSnapshot.CreateEmpty();
        PreparedCueRecord prepared = CreateSlidePreparedCue("slide-1");

        LiveSessionSnapshot updated = router.ApplyPreparedCue(snapshot, prepared);

        Assert.AreEqual(prepared, updated.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].PreparedCue);
        Assert.AreEqual("slide-1", updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Payload!.Id);
        Assert.IsFalse(updated.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].ClearOverride);
    }

    [TestMethod]
    public void ApplyPreparedCue_prefers_cue_transition_over_show_default()
    {
        ShowTransitionDefaults defaults = new();
        defaults.SetGlobalSlideFallback(new SlideTransition { Type = "fade", Duration = 800 });
        LayerRouter router = CreateRouter(defaults: defaults);
        PreparedCueRecord prepared = CreateSlidePreparedCue("slide-1") with
        {
            Transition = new SlideTransition { Type = "cut", Duration = 0 },
        };

        LiveSessionSnapshot updated = router.ApplyPreparedCue(LiveSessionSnapshot.CreateEmpty(), prepared);

        Assert.AreEqual("cut", updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Transition.Type);
        Assert.AreEqual(TimeSpan.Zero, updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Transition.Duration);
        Assert.AreEqual(LayerTransitionPhase.Pending, updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Transition.Phase);
    }

    [TestMethod]
    public void ApplyPreparedCue_uses_media_global_default_when_cue_has_no_transition()
    {
        ShowTransitionDefaults defaults = new();
        defaults.SetGlobalMediaFallback(new SlideTransition { Type = "fade", Duration = 400 });
        LayerRouter router = CreateRouter(defaults: defaults);

        LiveSessionSnapshot updated = router.ApplyPreparedCue(
            LiveSessionSnapshot.CreateEmpty(),
            CreateMediaPreparedCue("media-1"));

        Assert.AreEqual("fade", updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Transition.Type);
        Assert.AreEqual(TimeSpan.FromMilliseconds(400), updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Transition.Duration);
        Assert.AreEqual(LayerTransitionPhase.Pending, updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Transition.Phase);
    }

    [TestMethod]
    public void ApplyPreparedCue_prefers_media_cue_transition_over_show_default()
    {
        ShowTransitionDefaults defaults = new();
        defaults.SetGlobalMediaFallback(new SlideTransition { Type = "fade", Duration = 400 });
        LayerRouter router = CreateRouter(defaults: defaults);
        PreparedCueRecord prepared = CreateMediaPreparedCue("media-1") with
        {
            Transition = new SlideTransition { Type = "cut", Duration = 0 },
        };

        LiveSessionSnapshot updated = router.ApplyPreparedCue(LiveSessionSnapshot.CreateEmpty(), prepared);

        Assert.AreEqual("cut", updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Transition.Type);
        Assert.AreEqual(TimeSpan.Zero, updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Transition.Duration);
        Assert.AreEqual(LayerTransitionPhase.Pending, updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Transition.Phase);
    }

    [TestMethod]
    public void ApplyPreparedCue_does_not_apply_visible_transition_to_audio_layer()
    {
        LayerRouter router = CreateRouter();
        PreparedCueRecord prepared = CreateMediaPreparedCue("audio-1") with
        {
            Target = BuiltInLayerIds.For(BackendOutputLayerKind.Audio), Role = BackendOutputLayerKind.Audio,
            Transition = new SlideTransition { Type = "fade", Duration = 400 },
        };

        LiveSessionSnapshot updated = router.ApplyPreparedCue(LiveSessionSnapshot.CreateEmpty(), prepared);

        Assert.AreEqual(LayerTransitionPhase.None, updated.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Audio)].Transition.Phase);
    }

    [TestMethod]
    public void ClearLayers_marks_layers_cleared_with_override()
    {
        LayerRouter router = CreateRouter();
        LiveSessionSnapshot snapshot = router.ApplyPreparedCue(
            LiveSessionSnapshot.CreateEmpty(),
            CreateSlidePreparedCue("slide-1"));

        LiveSessionSnapshot cleared = router.ClearLayers(snapshot, [BuiltInLayerIds.For(BackendOutputLayerKind.Slide)]);

        Assert.IsTrue(cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].ClearOverride);
        Assert.IsTrue(cleared.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].IsCleared);
    }

    [TestMethod]
    public void ClearLayers_resolves_clear_transition_for_visual_layer()
    {
        ShowTransitionDefaults defaults = new();
        defaults.SetGlobalSlideFallback(new SlideTransition { Type = "fade", Duration = 350 });
        LayerRouter router = CreateRouter(defaults: defaults);
        LiveSessionSnapshot snapshot = router.ApplyPreparedCue(
            LiveSessionSnapshot.CreateEmpty(),
            CreateSlidePreparedCue("slide-1"));

        LiveSessionSnapshot cleared = router.ClearLayers(snapshot, [BuiltInLayerIds.For(BackendOutputLayerKind.Slide)]);

        Assert.AreEqual("fade", cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Transition.Type);
        Assert.AreEqual(TimeSpan.FromMilliseconds(350), cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Transition.Duration);
        Assert.AreEqual(LayerTransitionPhase.Pending, cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Transition.Phase);
        Assert.AreEqual("slide-1", cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].PriorPayload!.Id);
    }

    [TestMethod]
    public void ClearGroup_clears_configured_group_layers()
    {
        FakeOutputRoutingService routing = PipelineTestRuntime.CreateDefaultRouting();
        routing.ActiveLook = new OutputLookDefinition
        {
            Id = "default",
            Name = "Default",
            ClearGroups =
            [
                new OutputLookClearGroupDefinition
                {
                    Id = "overlays",
                    Name = "Overlays",
                    Scopes = [OutputClearScope.Messages, OutputClearScope.Props],
                    Layers = OutputRoutingDefaults.CreateClearGroupLayers(OutputClearScope.Messages, OutputClearScope.Props),
                },
            ],
        };

        LayerRouter router = CreateRouter(routing);
        LiveSessionSnapshot snapshot = LiveSessionSnapshot.CreateEmpty();
        snapshot = router.ApplyPreparedCue(snapshot, CreateOverlayPreparedCue(BackendOutputLayerKind.Messages, "welcome"));
        snapshot = router.ApplyPreparedCue(snapshot, CreateOverlayPreparedCue(BackendOutputLayerKind.Props, "lower-third"));

        LiveSessionSnapshot cleared = router.ClearGroup(snapshot, "overlays");

        Assert.IsTrue(cleared.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Messages)].IsCleared);
        Assert.IsTrue(cleared.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Props)].IsCleared);
        Assert.IsTrue(cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Messages)].ClearOverride);
        Assert.IsTrue(cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Props)].ClearOverride);
    }

    private static LayerRouter CreateRouter(
        FakeOutputRoutingService? routing = null,
        IShowTransitionDefaults? defaults = null)
    {
        routing ??= PipelineTestRuntime.CreateDefaultRouting();
        BackendRenderEngine renderEngine = new();
        LiveCommandExecutor commandExecutor = new(renderEngine);
        return new LayerRouter(renderEngine, commandExecutor, routing, defaults ?? new ShowTransitionDefaults(), new FakeLayerStackService());
    }

    private static PreparedCueRecord CreateSlidePreparedCue(string slideId) =>
        new()
        {
            Target = BuiltInLayerIds.For(BackendOutputLayerKind.Slide), Role = BackendOutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = slideId },
            Payload = new RenderPayloadDescriptor
            {
                Id = slideId,
                Kind = RenderPayloadKind.Presentation,
                DisplayName = slideId,
                Detail = new PresentationRenderPayload
                {
                    PresentationPath = @"C:\shows\service.cpres",
                    SlideId = slideId,
                },
            },
        };

    private static PreparedCueRecord CreateMediaPreparedCue(string mediaId) =>
        new()
        {
            Target = BuiltInLayerIds.For(BackendOutputLayerKind.Media), Role = BackendOutputLayerKind.Media,
            ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = mediaId },
            Payload = new RenderPayloadDescriptor
            {
                Id = mediaId,
                Kind = RenderPayloadKind.Image,
                DisplayName = mediaId,
            },
        };

    private static PreparedCueRecord CreateOverlayPreparedCue(BackendOutputLayerKind layer, string id) =>
        new()
        {
            Target = BuiltInLayerIds.For(layer), Role = layer,
            ContentRef = new ContentRef { Kind = ContentRefKind.Message, Id = id },
            Payload = new RenderPayloadDescriptor
            {
                Id = id,
                Kind = RenderPayloadKind.Overlay,
                DisplayName = id,
            },
        };
}
