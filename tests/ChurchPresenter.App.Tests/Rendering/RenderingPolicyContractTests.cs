using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Rendering;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Contract tests for composition policy: background-vs-media note (REQ-RND-014), isolation triggers (REQ-RND-033),
/// thumbnail transparency (REQ-RND-040, I45), and effect caps (REQ-OBJ-014).
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class RenderingPolicyContractTests
{
    [TestMethod]
    public void REQ_RND_014_no_background_fill_gives_no_background_media_note()
    {
        RenderFrameSet frames = ComposeWithMedia(SceneBackground.Transparent);

        Assert.DoesNotContain(FrameComposer.BackgroundAboveMediaNote, frames.AudienceFrames[OutputFeedIds.Main].Diagnostics.Notes);
    }

    [TestMethod]
    public void REQ_RND_014_background_image_above_active_media_gives_the_note_once()
    {
        RenderFrameSet frames = ComposeWithMedia(new SceneBackground { MediaId = "bg-image", MediaType = "image" });

        Assert.AreEqual(1, frames.AudienceFrames[OutputFeedIds.Main].Diagnostics.Notes.Count(static note => note == FrameComposer.BackgroundAboveMediaNote));
    }

    [TestMethod]
    [Ignore("Gap C203: an opaque solid background fill above active Media gives no note; only a background MediaId does")]
    public void REQ_RND_014_opaque_solid_background_fill_above_active_media_gives_the_note()
    {
        RenderFrameSet frames = ComposeWithMedia(new SceneBackground { Color = "#202020", AlphaMode = RenderAlphaMode.Opaque });

        Assert.Contains(FrameComposer.BackgroundAboveMediaNote, frames.AudienceFrames[OutputFeedIds.Main].Diagnostics.Notes);
    }

    [TestMethod]
    public void REQ_RND_033_no_isolation_surface_without_a_listed_trigger()
    {
        SlideSceneNode[] plain =
        [
            new ShapeSceneNode { Id = "plain", Transform = new SceneNodeTransform { Width = 10, Height = 10, Opacity = 1 } },
            new ShapeSceneNode { Id = "faded", Transform = new SceneNodeTransform { Width = 10, Height = 10, Opacity = 0.5 } },
            new ShapeSceneNode { Id = "clipped", Transform = new SceneNodeTransform { Width = 10, Height = 10, Opacity = 1, ClipContent = true } },
            new ShapeSceneNode { Id = "hidden-blend", IsVisible = false, Blend = BlendModeKind.Multiply },
            new GroupSceneNode
            {
                Id = "faded-single-child",
                Transform = new SceneNodeTransform { Opacity = 0.5 },
                Children = [new ShapeSceneNode { Id = "only" }],
            },
        ];

        Assert.IsNotEmpty(plain);
        Assert.IsTrue(plain.All(static node => !IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(node)));
        Assert.IsTrue(IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(new ShapeSceneNode { Id = "blend", Blend = BlendModeKind.Screen }));
        Assert.IsTrue(IsolationSurfacePlanner.NeedsOffscreenIsolationSurface(new ShapeSceneNode { Id = "feather", Feather = new SceneFeather { Enabled = true, Radius = 4 } }));
    }

    [TestMethod]
    [Ignore("Gap C205: the thumbnail cache key holds a content-luminance checkerboard segment")]
    public void I45_thumbnail_cache_segment_does_not_depend_on_content_luminance()
    {
        PresentationSlide light = SlideWithTextColor("#FFFFFF");
        PresentationSlide dark = SlideWithTextColor("#000000");

        Assert.AreEqual(SlideCheckerboardTone.GetCacheKeySegment(dark), SlideCheckerboardTone.GetCacheKeySegment(light));
    }

    [TestMethod]
    [DataRow(LayerEffectStack.DropShadow, 8)]
    [DataRow(LayerEffectStack.InnerShadow, 8)]
    [DataRow(LayerEffectStack.LayerBlur, 1)]
    [DataRow(LayerEffectStack.BackgroundBlur, 1)]
    [DataRow(LayerEffectStack.Noise, 2)]
    [DataRow(LayerEffectStack.Texture, 1)]
    [DataRow(LayerEffectStack.Glass, 1)]
    public void AC_OBJ_016_effect_caps_stop_add_at_the_cap(string kind, int cap)
    {
        List<LayerEffectModel> effects = [];
        for (int i = 0; i < cap; i++)
        {
            Assert.IsTrue(LayerEffectStack.CanAdd(effects, kind), $"{kind} number {i + 1} is under the cap");
            effects.Add(LayerEffectStack.CreateDefault(kind));
        }

        Assert.IsFalse(LayerEffectStack.CanAdd(effects, kind), $"{kind} cap is {cap}");
        Assert.IsFalse(LayerEffectStack.CanChangeKind([.. effects, LayerEffectStack.CreateDefault(kind == LayerEffectStack.Noise ? LayerEffectStack.Glass : LayerEffectStack.Noise)], cap, kind), "a change of kind past the cap does not insert");
    }

    private static PresentationSlide SlideWithTextColor(string color) => new()
    {
        Background = new TransparentSlideBackground(),
        Layers =
        [
            new TextLayer
            {
                Visible = true,
                Content = "Hello",
                Style = new TextStyleModel { Color = color },
                Transform = new LayerTransformModel { Width = 1600, Height = 400 },
            },
        ],
    };

    private static RenderFrameSet ComposeWithMedia(SceneBackground background)
    {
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
                    Detail = new PresentationRenderPayload { Scene = SlideScene.Empty with { Background = background } },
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

        LiveSessionSnapshot empty = LiveSessionSnapshot.CreateEmpty();
        LiveSessionSnapshot snapshot = empty with
        {
            SessionState = empty.SessionState with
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

        return new FrameComposer(new BackendRenderFrameResolver()).Compose(snapshot);
    }
}
