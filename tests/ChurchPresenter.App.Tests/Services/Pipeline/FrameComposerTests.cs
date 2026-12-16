using ChurchPresenter.App.Tests.Backend.Layers;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Rendering;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[ReferenceArea(ReferenceAreas.OutputRouting)]
[TestClass]
public sealed class FrameComposerTests
{
    [TestMethod]
    public void Compose_produces_audience_frames_for_default_snapshot()
    {
        BackendRenderFrameResolver frameResolver = new();
        FrameComposer composer = new(frameResolver);
        LiveSessionSnapshot snapshot = LiveSessionSnapshot.CreateEmpty() with
        {
            SessionState = LiveSessionSnapshot.CreateEmpty().SessionState with
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    [OutputFeedIds.Main] = new OutputScreen
                    {
                        Id = OutputFeedIds.Main,
                        Name = "Main",
                        Kind = OutputScreenKind.Audience,
                    },
                },
                ActiveLook = new LookPreset
                {
                    Id = "default",
                    Name = "Default",
                    ScreenRoutes =
                    [
                        new ScreenLayerRouting
                        {
                            ScreenId = OutputFeedIds.Main,
                            Layers =
                            [
                                new LayerRoute { Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), IsEnabled = true },
                            ],
                        },
                    ],
                },
            },
        };

        RenderFrameSet frames = composer.Compose(snapshot);

        Assert.IsTrue(frames.AudienceFrames.ContainsKey(OutputFeedIds.Main));
        Assert.AreEqual(OutputFeedIds.Main, frames.AudienceFrames[OutputFeedIds.Main].ScreenId);
    }

    [TestMethod]
    public void Compose_orders_audience_layers_in_documented_output_stack()
    {
        BackendRenderFrameResolver frameResolver = new();
        FrameComposer composer = new(frameResolver);
        Dictionary<LayerId, LayerState> layers = new(LiveRenderSessionState.CreateEmptyLayers())
        {
            [BuiltInLayerIds.For(OutputLayerKind.Audio)] = CreateLiveLayer(OutputLayerKind.Audio),
            [BuiltInLayerIds.For(OutputLayerKind.Messages)] = CreateLiveLayer(OutputLayerKind.Messages),
            [BuiltInLayerIds.For(OutputLayerKind.Props)] = CreateLiveLayer(OutputLayerKind.Props),
            [BuiltInLayerIds.For(OutputLayerKind.Announcements)] = CreateLiveLayer(OutputLayerKind.Announcements),
            [BuiltInLayerIds.For(OutputLayerKind.Slide)] = CreateLiveLayer(OutputLayerKind.Slide),
            [BuiltInLayerIds.For(OutputLayerKind.Media)] = CreateLiveLayer(OutputLayerKind.Media),
            [BuiltInLayerIds.For(OutputLayerKind.LiveVideo)] = CreateLiveLayer(OutputLayerKind.LiveVideo),
        };
        LiveSessionSnapshot snapshot = LiveSessionSnapshot.CreateEmpty() with
        {
            SessionState = LiveSessionSnapshot.CreateEmpty().SessionState with
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    [OutputFeedIds.Main] = new OutputScreen
                    {
                        Id = OutputFeedIds.Main,
                        Name = "Main",
                        Kind = OutputScreenKind.Audience,
                    },
                },
                Layers = layers,
            },
        };

        RenderFrameSet frames = composer.Compose(snapshot);

        Assert.AreSequenceEqual(new OutputLayerKind[] { OutputLayerKind.LiveVideo, OutputLayerKind.Media, OutputLayerKind.Slide, OutputLayerKind.Announcements, OutputLayerKind.Props, OutputLayerKind.Messages, OutputLayerKind.Audio }, frames.AudienceFrames[OutputFeedIds.Main].Layers.Select(static layer => layer.Role));
    }

    [TestMethod]
    public void C743_a_layer_route_mask_reaches_the_descriptor_of_a_custom_layer_and_of_a_built_in_layer()
    {
        LayerId custom = new("custom-lobby");
        LayerStackDefinition stack = LayerTestStacks.Build([LayerTestStacks.Custom(custom.Value, LayerContentKinds.Slide)]);
        LayerState customState = CreateLiveLayer(OutputLayerKind.Slide) with { Layer = custom };
        LiveSessionSnapshot empty = LiveSessionSnapshot.CreateEmpty();
        LiveSessionSnapshot snapshot = empty with
        {
            LayerStack = stack,
            SessionState = empty.SessionState with
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    [OutputFeedIds.Main] = new OutputScreen { Id = OutputFeedIds.Main, Name = "Main", Kind = OutputScreenKind.Audience },
                },
                Layers = new Dictionary<LayerId, LayerState>(LiveRenderSessionState.CreateEmptyLayers())
                {
                    [custom] = customState,
                    [BuiltInLayerIds.For(OutputLayerKind.Media)] = CreateLiveLayer(OutputLayerKind.Media),
                },
            },
            FeedRoutings = new Dictionary<string, ChurchPresenter.Models.Output.OutputLookFeedRouting>(StringComparer.OrdinalIgnoreCase)
            {
                [OutputFeedIds.Main] = new ChurchPresenter.Models.Output.OutputLookFeedRouting
                {
                    FeedId = OutputFeedIds.Main,
                    Layers =
                    [
                        new ChurchPresenter.Models.Output.OutputLayerRouteDefinition { Layer = custom.Value, MaskId = "lobby-mask" },
                    ],
                },
            },
        };

        RenderFrameSet frames = new FrameComposer(new BackendRenderFrameResolver()).Compose(snapshot);

        IReadOnlyList<RenderLayerDescriptor> layers = frames.AudienceFrames[OutputFeedIds.Main].Layers;
        Assert.AreEqual("lobby-mask", layers.Single(layer => layer.Layer == custom).MaskId);
        Assert.IsNull(layers.Single(layer => layer.Layer == BuiltInLayerIds.For(OutputLayerKind.Media)).MaskId);
    }

    [TestMethod]
    public void Compose_keeps_cleared_prior_payload_for_host_clear_transition()
    {
        BackendRenderFrameResolver frameResolver = new();
        FrameComposer composer = new(frameResolver);
        LayerTransitionState clearTransition = new()
        {
            Type = "fade",
            Duration = TimeSpan.FromMilliseconds(300),
            Phase = LayerTransitionPhase.Pending,
        };
        RenderPayloadDescriptor priorPayload = new()
        {
            Id = "slide-1",
            Kind = RenderPayloadKind.Presentation,
            DisplayName = "Slide 1",
        };
        LiveSessionSnapshot snapshot = LiveSessionSnapshot.CreateEmpty() with
        {
            SessionState = LiveSessionSnapshot.CreateEmpty().SessionState with
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    [OutputFeedIds.Main] = new OutputScreen
                    {
                        Id = OutputFeedIds.Main,
                        Name = "Main",
                        Kind = OutputScreenKind.Audience,
                    },
                },
                Layers = new Dictionary<LayerId, LayerState>(LiveRenderSessionState.CreateEmptyLayers())
                {
                    [BuiltInLayerIds.For(OutputLayerKind.Slide)] = new LayerState
                    {
                        Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), Role = OutputLayerKind.Slide,
                        IsCleared = true,
                        ClearState = LayerClearState.Cleared,
                    },
                },
            },
            LayerSlots = new Dictionary<LayerId, LayerSlot>(LiveSessionSnapshot.CreateEmpty().LayerSlots)
            {
                [BuiltInLayerIds.For(OutputLayerKind.Slide)] = new LayerSlot
                {
                    Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), Role = OutputLayerKind.Slide,
                    ClearOverride = true,
                    PriorPayload = priorPayload,
                    Transition = clearTransition,
                    State = new LayerState
                    {
                        Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), Role = OutputLayerKind.Slide,
                        IsCleared = true,
                        ClearState = LayerClearState.Cleared,
                    },
                },
            },
        };

        RenderFrameSet frames = composer.Compose(snapshot);

        RenderLayerDescriptor layer = frames.AudienceFrames[OutputFeedIds.Main].Layers
            .Single(descriptor => descriptor.Role == OutputLayerKind.Slide);
        Assert.AreEqual(priorPayload, layer.Payload);
        Assert.IsFalse(layer.IsVisible);
        Assert.AreEqual(LayerClearState.Cleared, layer.ClearState);
        Assert.AreEqual(clearTransition, layer.Transition);
    }

    [TestMethod]
    public void Compose_emits_background_vs_media_note_when_slide_background_media_and_media_layer_active()
    {
        BackendRenderFrameResolver frameResolver = new();
        FrameComposer composer = new(frameResolver);

        Dictionary<LayerId, LayerState> layers = new(LiveRenderSessionState.CreateEmptyLayers())
        {
            [BuiltInLayerIds.For(OutputLayerKind.Slide)] = new LayerState
            {
                Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), Role = OutputLayerKind.Slide,
                IsVisible = true,
                Payload = new RenderPayloadDescriptor
                {
                    Id = "slide-1",
                    Kind = RenderPayloadKind.Presentation,
                    Detail = new PresentationRenderPayload
                    {
                        Scene = SlideScene.Empty with
                        {
                            Background = new SceneBackground { MediaId = "bg-media", MediaType = "image" },
                        },
                    },
                },
            },
            [BuiltInLayerIds.For(OutputLayerKind.Media)] = new LayerState
            {
                Layer = BuiltInLayerIds.For(OutputLayerKind.Media), Role = OutputLayerKind.Media,
                IsVisible = true,
                Payload = new RenderPayloadDescriptor
                {
                    Id = "media-1",
                    Kind = RenderPayloadKind.Video,
                    Detail = new MediaRenderPayload { Media = new OutputLayerMedia { MediaId = "media-1" } },
                },
            },
        };

        LiveSessionSnapshot snapshot = LiveSessionSnapshot.CreateEmpty() with
        {
            SessionState = LiveSessionSnapshot.CreateEmpty().SessionState with
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    [OutputFeedIds.Main] = new OutputScreen { Id = OutputFeedIds.Main, Name = "Main", Kind = OutputScreenKind.Audience },
                },
                ActiveLook = new LookPreset
                {
                    Id = "default",
                    Name = "Default",
                    ScreenRoutes =
                    [
                        new ScreenLayerRouting
                        {
                            ScreenId = OutputFeedIds.Main,
                            Layers =
                            [
                                new LayerRoute { Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), IsEnabled = true },
                                new LayerRoute { Layer = BuiltInLayerIds.For(OutputLayerKind.Media), IsEnabled = true },
                            ],
                        },
                    ],
                },
                Layers = layers,
            },
        };

        RenderFrameSet frames = composer.Compose(snapshot);

        Assert.Contains(FrameComposer.BackgroundAboveMediaNote, frames.AudienceFrames[OutputFeedIds.Main].Diagnostics.Notes);
    }

    private static LayerState CreateLiveLayer(OutputLayerKind layerKind) =>
        new()
        {
            Layer = BuiltInLayerIds.For(layerKind), Role = layerKind,
            IsVisible = true,
            Payload = new RenderPayloadDescriptor
            {
                Id = layerKind.ToString(),
                Kind = layerKind == OutputLayerKind.Audio
                    ? RenderPayloadKind.Audio
                    : RenderPayloadKind.Overlay,
                DisplayName = layerKind.ToString(),
            },
        };
}
