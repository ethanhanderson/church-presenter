
namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class SlideMediaLayerBuilderTests
{
    [TestMethod]
    public void Build_maps_legacy_cue_targets_into_current_media_layers()
    {
        var slide = new PresentationSlide
        {
            Id = "slide-1",
            MediaCues =
            [
                new SlideMediaCue
                {
                    Id = "cue-1",
                    MediaId = "media-1",
                    MediaType = "video",
                    DisplayName = "Walk In",
                    Target = "slideBackgroundMedia",
                    Loop = true,
                },
                new SlideMediaCue
                {
                    Id = "cue-2",
                    MediaId = "media-2",
                    MediaType = "image",
                    Target = "slideForegroundMedia",
                },
            ],
        };

        var state = SlideMediaLayerBuilder.Build(slide);

        Assert.IsNotNull(state.MediaUnderlay);
        Assert.AreEqual("media-1", state.MediaUnderlay!.MediaId);
        Assert.AreEqual("Walk In", state.MediaUnderlay.DisplayName);
        Assert.IsNotNull(state.MediaOverlay);
        Assert.AreEqual("media-2", state.MediaOverlay!.MediaId);
    }

    [TestMethod]
    public void Merge_overlays_slide_cues_on_existing_base_layers()
    {
        var baseState = new MediaLayersState
        {
            Audio = new OutputLayerMedia
            {
                MediaId = "audio-1",
                MediaType = "audio",
            },
        };
        var slide = new PresentationSlide
        {
            Id = "slide-1",
            MediaCues =
            [
                new SlideMediaCue
                {
                    Id = "cue-1",
                    MediaId = "underlay-1",
                    MediaType = "video",
                    Target = "mediaUnderlay",
                },
            ],
        };

        var merged = SlideMediaLayerBuilder.Merge(baseState, slide);

        Assert.IsNotNull(merged.Audio);
        Assert.AreEqual("audio-1", merged.Audio!.MediaId);
        Assert.IsNotNull(merged.MediaUnderlay);
        Assert.AreEqual("underlay-1", merged.MediaUnderlay!.MediaId);
    }

    [TestMethod]
    public void Overlay_replaces_only_non_null_layers_from_the_overlay_state()
    {
        var baseState = new MediaLayersState
        {
            MediaUnderlay = new OutputLayerMedia
            {
                MediaId = "base-underlay",
                MediaType = "image",
            },
            Audio = new OutputLayerMedia
            {
                MediaId = "base-audio",
                MediaType = "audio",
            },
        };
        var overlay = new MediaLayersState
        {
            MediaOverlay = new OutputLayerMedia
            {
                MediaId = "overlay-video",
                MediaType = "video",
            },
        };

        var merged = SlideMediaLayerBuilder.Overlay(baseState, overlay);

        Assert.IsNotNull(merged.MediaUnderlay);
        Assert.AreEqual("base-underlay", merged.MediaUnderlay!.MediaId);
        Assert.IsNotNull(merged.MediaOverlay);
        Assert.AreEqual("overlay-video", merged.MediaOverlay!.MediaId);
        Assert.IsNotNull(merged.Audio);
        Assert.AreEqual("base-audio", merged.Audio!.MediaId);
    }

    [TestMethod]
    public void Build_reads_the_end_behavior_and_the_role_of_a_cue_and_keeps_the_defaults_for_missing_or_unknown_text()
    {
        var slide = new PresentationSlide
        {
            Id = "slide-1",
            MediaCues =
            [
                new SlideMediaCue { Id = "a", MediaId = "m1", MediaType = "video", Target = "mediaUnderlay", EndBehavior = "clearAfterLastFrame", Role = "Foreground" },
                new SlideMediaCue { Id = "b", MediaId = "m2", MediaType = "video", Target = "mediaOverlay", EndBehavior = "explode", Role = "midground" },
            ],
        };

        var state = SlideMediaLayerBuilder.Build(slide);

        Assert.AreEqual(ChurchPresenter.Backend.Media.MediaEndBehavior.ClearAfterLastFrame, state.MediaUnderlay!.EndBehavior);
        Assert.AreEqual(ChurchPresenter.Backend.Media.MediaCueRole.Foreground, state.MediaUnderlay.Role);
        Assert.AreEqual(ChurchPresenter.Backend.Media.MediaEndBehavior.HoldLastFrame, state.MediaOverlay!.EndBehavior);
        Assert.AreEqual(ChurchPresenter.Backend.Media.MediaCueRole.Background, state.MediaOverlay.Role);
    }
}
