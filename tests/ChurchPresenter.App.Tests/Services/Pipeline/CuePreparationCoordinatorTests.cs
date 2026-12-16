using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Themes;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[TestClass]
public sealed class CuePreparationCoordinatorTests
{
    [TestMethod]
    public async Task PrepareMediaAsync_reuses_warmed_cache_record()
    {
        PreparedCueCache cache = new();
        PreparedMediaCue cue = CreateMediaCue("media-1");
        PreparedCueRecord warmed = CreateMediaRecord("warmed-media-1");
        cache.Set(CuePreparationCoordinator.CreateMediaRequest(cue), warmed);
        CuePreparationCoordinator coordinator = CreateCoordinator(cache: cache);

        PreparedCueRecord? result = await coordinator.PrepareMediaAsync(cue);

        Assert.AreSame(warmed, result);
    }

    // An Inspector edit of a clip (Loop to Fade to clear) must reach the next take; the cache once returned the old Loop record.
    [TestMethod]
    public async Task PrepareMediaAsync_an_edit_of_the_playback_settings_is_not_hidden_by_the_cache()
    {
        CuePreparationCoordinator coordinator = CreateCoordinator();
        PreparedMediaCue looping = CreateMediaCue("clip");
        looping.Media.Loop = true;
        PreparedMediaCue fading = CreateMediaCue("clip");
        fading.Media.EndBehavior = ChurchPresenter.Backend.Media.MediaEndBehavior.FadeToClear;

        PreparedCueRecord? first = await coordinator.PrepareMediaAsync(looping);
        PreparedCueRecord? second = await coordinator.PrepareMediaAsync(fading);

        OutputLayerMedia live = Assert.IsExactInstanceOfType<MediaRenderPayload>(second!.Payload.Detail).Media;
        Assert.AreNotSame(first, second);
        Assert.IsFalse(live.Loop);
        Assert.AreEqual(ChurchPresenter.Backend.Media.MediaEndBehavior.FadeToClear, live.EndBehavior);
    }

    [TestMethod]
    public async Task PrepareMediaAsync_the_same_settings_reuse_the_record_and_an_invalidation_removes_every_variant()
    {
        PreparedCueCache cache = new();
        CuePreparationCoordinator coordinator = CreateCoordinator(cache: cache);
        PreparedMediaCue plain = CreateMediaCue("clip");
        PreparedMediaCue muted = CreateMediaCue("clip");
        muted.Media.Muted = true;

        PreparedCueRecord? first = await coordinator.PrepareMediaAsync(plain);
        PreparedCueRecord? again = await coordinator.PrepareMediaAsync(CreateMediaCue("clip"));
        await coordinator.PrepareMediaAsync(muted);
        coordinator.HandleInvalidation(new ContentRef { Kind = ContentRefKind.MediaAsset, Id = "clip" });

        Assert.AreSame(first, again);
        Assert.IsFalse(cache.TryGet(CuePreparationCoordinator.CreateMediaRequest(plain), out _, out _));
        Assert.IsFalse(cache.TryGet(CuePreparationCoordinator.CreateMediaRequest(muted), out _, out _));
    }

    [TestMethod]
    public async Task PrepareMediaAsync_preserves_media_transition_for_layer_router()
    {
        CuePreparationCoordinator coordinator = CreateCoordinator();

        PreparedCueRecord? result = await coordinator.PrepareMediaAsync(CreateMediaCue(
            "media-1",
            transition: new SlideTransition { Type = "cut", Duration = 0 }));

        Assert.AreEqual("cut", result!.Transition!.Type);
        Assert.AreEqual(0, result.Transition.Duration);
    }

    private static CuePreparationCoordinator CreateCoordinator(
        IPreparedCueCache? cache = null)
    {
        FakeCuePreparationService cuePreparation = new() { Strict = true };
        FakeSlideSceneCompiler slideSceneCompiler = new() { Strict = true };
        FakeThemeResolutionService themeResolution = new() { Strict = true };

        return new CuePreparationCoordinator(
            cuePreparation,
            slideSceneCompiler,
            themeResolution,
            cache ?? new PreparedCueCache(),
            new LiveInputCatalog(),
            new MaskAssetCatalog());
    }

    [TestMethod]
    public async Task PrepareAsync_live_video_builds_live_video_payload_from_catalog()
    {
        CuePreparationCoordinator coordinator = CreateCoordinator();
        CueRequest request = new()
        {
            CueKind = CueKind.LiveVideo,
            Layer = OutputLayerKind.LiveVideo,
            ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = LiveInputCatalog.DefaultCameraId },
        };

        PreparedCueRecord? result = await coordinator.PrepareAsync(request);

        Assert.IsNotNull(result);
        Assert.AreEqual(OutputLayerKind.LiveVideo, result!.Role);
        Assert.AreEqual(RenderPayloadKind.LiveVideo, result.Payload.Kind);
        Assert.AreEqual(LiveInputCatalog.DefaultCameraId, Assert.IsExactInstanceOfType<LiveVideoRenderPayload>(result.Payload.Detail).SourceId);
    }

    [TestMethod]
    public async Task PrepareAsync_mask_builds_mask_payload_with_scene()
    {
        CuePreparationCoordinator coordinator = CreateCoordinator();
        CueRequest request = new()
        {
            CueKind = CueKind.Mask,
            Layer = OutputLayerKind.Mask,
            ContentRef = new ContentRef { Kind = ContentRefKind.Mask, Id = MaskAssetCatalog.FullFrameMaskId },
        };

        PreparedCueRecord? result = await coordinator.PrepareAsync(request);

        Assert.IsNotNull(result);
        Assert.AreEqual(OutputLayerKind.Mask, result!.Role);
        Assert.AreEqual(RenderPayloadKind.Mask, result.Payload.Kind);
        MaskRenderPayload mask = Assert.IsExactInstanceOfType<MaskRenderPayload>(result.Payload.Detail);
        Assert.AreEqual("vector", mask.MaskKind);
        Assert.IsNotNull(mask.Scene);
        Assert.ContainsSingle(mask.Scene!.Nodes);
    }

    [TestMethod]
    public async Task PrepareAsync_mask_falls_back_to_full_frame_for_unknown_id()
    {
        CuePreparationCoordinator coordinator = CreateCoordinator();
        CueRequest request = new()
        {
            CueKind = CueKind.Mask,
            Layer = OutputLayerKind.Mask,
            ContentRef = new ContentRef { Kind = ContentRefKind.Mask, Id = "mask:custom-circle" },
        };

        PreparedCueRecord? result = await coordinator.PrepareAsync(request);

        Assert.IsNotNull(result);
        MaskRenderPayload mask = Assert.IsExactInstanceOfType<MaskRenderPayload>(result!.Payload.Detail);
        Assert.AreEqual("mask:custom-circle", mask.MaskId);
        Assert.IsNotNull(mask.Scene);
    }

    private static PreparedMediaCue CreateMediaCue(string mediaId, SlideTransition? transition = null) =>
        new()
        {
            Media = new OutputLayerMedia
            {
                MediaId = mediaId,
                DisplayName = mediaId,
                MediaType = "image",
                ResolvedSourcePath = $@"C:\media\{mediaId}.png",
                Transition = transition,
            },
        };

    private static PreparedCueRecord CreateMediaRecord(string mediaId) =>
        new()
        {
            Target = BuiltInLayerIds.For(OutputLayerKind.Media), Role = OutputLayerKind.Media,
            ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = mediaId },
            Payload = new RenderPayloadDescriptor
            {
                Id = mediaId,
                Kind = RenderPayloadKind.Image,
                DisplayName = mediaId,
            },
        };
}
