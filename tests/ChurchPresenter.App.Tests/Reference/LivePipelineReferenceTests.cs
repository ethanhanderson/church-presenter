using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Reference;

/// <summary>
/// Layer routing and live-session rules from the runtime area of <c>REPO_MAP.md</c>:
/// slide cues never modify the media slot and vice versa.
/// </summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class LivePipelineReferenceTests
{
    [TestMethod]
    public void Slide_take_updates_only_slide_slot_and_leaves_media_playing()
    {
        LayerRouter router = CreateRouter();
        LiveSessionSnapshot snapshot = router.ApplyPreparedCue(
            LiveSessionSnapshot.CreateEmpty(),
            CreateMediaPreparedCue("walk-in"));
        snapshot = router.ApplyPreparedCue(snapshot, CreateSlidePreparedCue("slide-2"));

        Assert.AreEqual("slide-2", snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].PreparedCue!.ContentRef.Id);
        Assert.AreEqual("walk-in", snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].PreparedCue!.ContentRef.Id);
        Assert.IsFalse(snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].IsCleared);
        Assert.IsNotNull(snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Payload);
    }

    [TestMethod]
    public void Media_take_updates_only_media_slot_and_preserves_slide_payload()
    {
        LayerRouter router = CreateRouter();
        LiveSessionSnapshot snapshot = router.ApplyPreparedCue(
            LiveSessionSnapshot.CreateEmpty(),
            CreateSlidePreparedCue("slide-1"));
        snapshot = router.ApplyPreparedCue(snapshot, CreateMediaPreparedCue("announcement"));

        Assert.AreEqual("slide-1", snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Payload!.Id);
        Assert.AreEqual("announcement", snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Payload!.Id);
        Assert.IsFalse(snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].ClearOverride);
    }

    [TestMethod]
    public void Clear_slide_slot_does_not_clear_media_slot()
    {
        LayerRouter router = CreateRouter();
        LiveSessionSnapshot snapshot = router.ApplyPreparedCue(
            LiveSessionSnapshot.CreateEmpty(),
            CreateSlidePreparedCue("slide-1"));
        snapshot = router.ApplyPreparedCue(snapshot, CreateMediaPreparedCue("walk-in"));

        LiveSessionSnapshot cleared = router.ClearLayers(snapshot, [BuiltInLayerIds.For(BackendOutputLayerKind.Slide)]);

        Assert.IsTrue(cleared.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].ClearOverride);
        Assert.IsTrue(cleared.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].IsCleared);
        Assert.IsFalse(cleared.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].IsCleared);
        Assert.IsNotNull(cleared.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Payload);
    }

    private static LayerRouter CreateRouter()
    {
        FakeOutputRoutingService routing = PipelineTestRuntime.CreateDefaultRouting();
        BackendRenderEngine renderEngine = new();
        LiveCommandExecutor commandExecutor = new(renderEngine);
        return new LayerRouter(renderEngine, commandExecutor, routing, new ShowTransitionDefaults(), new FakeLayerStackService());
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
                Kind = RenderPayloadKind.Video,
                DisplayName = mediaId,
            },
        };
}
