using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Pipeline;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[TestClass]
public sealed class NextBuildCommandTests
{
    [TestMethod]
    public void Executor_expands_next_build_command_into_next_build_action()
    {
        LiveCommandExecutor executor = new(new BackendRenderEngine());
        LiveCommand command = LiveCommandExecutor.NextBuild(BuiltInLayerIds.For(BackendOutputLayerKind.Slide), BackendOutputLayerKind.Slide, delta: 1);

        ActionBatch batch = executor.Expand(command);

        Assert.ContainsSingle(batch.Actions);
        Assert.AreEqual(LiveActionKind.NextBuild, batch.Actions[0].Kind);
        Assert.AreEqual<BackendOutputLayerKind?>(BackendOutputLayerKind.Slide, batch.Actions[0].Target.Role);
        Assert.AreEqual(1, batch.Actions[0].Delta);
    }

    [TestMethod]
    public async Task NextBuild_increments_build_index_on_frozen_slide_payload()
    {
        FakeCuePreparationCoordinator preparation = new();
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(CreateSlidePreparedCueWithBuildSteps(["layer-a", "layer-b", "layer-c"]));

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);
        CueDispatcher dispatcher = new(runtime);

        DispatchReceipt taken = await dispatcher.DispatchSlideCueAsync(new PreparedSlideCue { SlideId = "slide-1" });
        Assert.IsTrue(taken.Succeeded);

        PresentationRenderPayload initial = GetSlidePresentation(runtime);
        Assert.AreEqual(0, initial.BuildIndex);

        preparation.ClearInvocations();

        DispatchReceipt advanced = await dispatcher.NextBuildAsync();
        Assert.IsTrue(advanced.Succeeded);

        PresentationRenderPayload updated = GetSlidePresentation(runtime);
        Assert.AreEqual(1, updated.BuildIndex);

        Assert.IsEmpty(preparation.PrepareSlideAsyncCalls);
    }

    [TestMethod]
    public async Task NextBuild_past_final_build_is_successful_no_op()
    {
        FakeCuePreparationCoordinator preparation = new();
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(CreateSlidePreparedCueWithBuildSteps(["layer-a", "layer-b"]));

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);
        CueDispatcher dispatcher = new(runtime);

        await dispatcher.DispatchSlideCueAsync(new PreparedSlideCue { SlideId = "slide-1" });
        await dispatcher.NextBuildAsync();
        preparation.ClearInvocations();

        PresentationRenderPayload before = GetSlidePresentation(runtime);
        Assert.AreEqual(1, before.BuildIndex);

        DispatchReceipt pastEnd = await dispatcher.NextBuildAsync();
        Assert.IsTrue(pastEnd.Succeeded);

        Assert.AreEqual(1, GetSlidePresentation(runtime).BuildIndex);

        Assert.IsEmpty(preparation.PrepareSlideAsyncCalls);
    }

    [TestMethod]
    public void LayerRouter_next_build_does_not_replace_payload_identity()
    {
        LayerRouter router = CreateRouter();
        PreparedCueRecord prepared = CreateSlidePreparedCueWithBuildSteps(["layer-a", "layer-b"]);
        LiveSessionSnapshot snapshot = router.ApplyPreparedCue(LiveSessionSnapshot.CreateEmpty(), prepared);
        string payloadId = snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Payload!.Id;

        LiveSessionSnapshot advanced = router.ApplyNextBuild(snapshot, BuiltInLayerIds.For(BackendOutputLayerKind.Slide));

        Assert.AreEqual(payloadId, advanced.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Payload!.Id);
        Assert.AreEqual(1, GetPresentation(advanced).BuildIndex);
    }

    [TestMethod]
    public void CollectBuildStepLayerIds_prefers_slide_root_build_steps()
    {
        PresentationSlide slide = new()
        {
            BuildSteps =
            [
                new SlideBuildStep { LayerId = "from-root" },
            ],
            Animations = new SlideAnimations
            {
                BuildIn =
                [
                    new BuildStep { LayerId = "from-animation" },
                ],
            },
        };

        Assert.AreSequenceEqual(new string[] { "from-root" }, FrozenSlidePayloadMutation.CollectBuildStepLayerIds(slide));
    }

    [TestMethod]
    public void CollectBuildStepLayerIds_falls_back_to_animations_build_in()
    {
        PresentationSlide slide = new()
        {
            Animations = new SlideAnimations
            {
                BuildIn =
                [
                    new BuildStep { LayerId = "from-animation" },
                ],
            },
        };

        Assert.AreSequenceEqual(new string[] { "from-animation" }, FrozenSlidePayloadMutation.CollectBuildStepLayerIds(slide));
    }

    [TestMethod]
    public void ComputeVisibleLayerIds_build_out_hides_after_that_step()
    {
        HashSet<string> initiallyVisible = new(StringComparer.OrdinalIgnoreCase) { "title", "body" };

        Assert.AreSequenceEqual(

            new[] { "title", "body" },

            FrozenSlidePayloadMutation.ComputeVisibleLayerIds(
                initiallyVisible,
                ["body", "title"],
                buildIndex: 0,
                ["in", "out"]),

            SequenceOrder.InAnyOrder);

        Assert.AreSequenceEqual(

            new[] { "body" },

            FrozenSlidePayloadMutation.ComputeVisibleLayerIds(
                initiallyVisible,
                ["body", "title"],
                buildIndex: 1,
                ["in", "out"]),

            SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    public void CollectVisibilityBindings_reads_layer_visibility_link()
    {
        PresentationSlide slide = new()
        {
            Layers =
            [
                new TextLayer
                {
                    Id = "linked",
                    VisibilityLink = new VisibilityLinkModel
                    {
                        ProviderId = "timer-1",
                        Invert = true,
                    },
                },
                new TextLayer { Id = "plain" },
            ],
        };

        Assert.ContainsSingle(FrozenSlidePayloadMutation.CollectVisibilityBindings(slide));
        FrozenVisibilityBinding binding = FrozenSlidePayloadMutation.CollectVisibilityBindings(slide)[0];
        Assert.AreEqual("linked", binding.LayerId);
        Assert.AreEqual("timer-1", binding.ProviderId);
        Assert.IsTrue(binding.Invert);
    }

    [TestMethod]
    public void SceneHasDynamicGlyphs_includes_dynamic_text_and_paint_class()
    {
        SlideScene dynamicText = new()
        {
            Nodes =
            [
                new DynamicTextSceneNode
                {
                    Id = "clock",
                    PaintClass = ScenePaintClass.DynamicGlyphs,
                    Binding = new DynamicTextBinding { ProviderId = "timer-1" },
                },
            ],
        };

        Assert.IsTrue(FrozenSlidePayloadMutation.SceneHasDynamicGlyphs(dynamicText));
        Assert.IsFalse(FrozenSlidePayloadMutation.SceneHasDynamicGlyphs(new SlideScene
        {
            Nodes = [new TextSceneNode { Id = "static" }],
        }));
    }

    [TestMethod]
    public void NextBuild_patches_dynamic_text_and_raster_visibility()
    {
        PresentationRenderPayload payload = new()
        {
            BuildIndex = 0,
            BuildStepLayerIds = ["text-a", "raster-b"],
            InitiallyVisibleLayerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "text-a", "raster-b" },
            VisibleLayerIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "text-a" },
            Scene = new SlideScene
            {
                Nodes =
                [
                    new DynamicTextSceneNode
                    {
                        Id = "dyn",
                        SourceReference = "slideLayer:text-a",
                        IsVisible = true,
                    },
                    new RasterImageSceneNode
                    {
                        Id = "img",
                        SourceReference = "slideLayer:raster-b",
                        IsVisible = false,
                    },
                ],
            },
        };

        Assert.IsTrue(FrozenSlidePayloadMutation.TryAdvanceBuild(payload, 1, out PresentationRenderPayload updated));

        Assert.IsTrue(updated.Scene.Nodes.OfType<DynamicTextSceneNode>().Single().IsVisible);
        Assert.IsTrue(updated.Scene.Nodes.OfType<RasterImageSceneNode>().Single().IsVisible);
    }

    [TestMethod]
    public void Provider_tick_updates_glyph_tokens_without_rewriting_scene_when_visibility_unchanged()
    {
        PresentationRenderPayload payload = new()
        {
            HasDynamicGlyphs = true,
            Scene = new SlideScene { Id = "scene", Version = "v1" },
        };

        Assert.IsTrue(FrozenSlidePayloadMutation.TryApplyProviderTicks(
                payload,
                new GeneratedStateSnapshot
                {
                    Timers = new Dictionary<string, TimerSnapshot>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["timer-1"] = new TimerSnapshot
                        {
                            Id = "timer-1",
                            DisplayValue = "1:00",
                            Status = GeneratedTimerStatus.Running,
                        },
                    },
                },
                out PresentationRenderPayload updated));

        Assert.AreEqual("1:00", updated.GlyphTokens["timer-1"]);
        Assert.AreSame(payload.Scene, updated.Scene);

        Assert.IsFalse(FrozenSlidePayloadMutation.TryApplyProviderTicks(
                updated,
                new GeneratedStateSnapshot
                {
                    Timers = new Dictionary<string, TimerSnapshot>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["timer-1"] = new TimerSnapshot
                        {
                            Id = "timer-1",
                            DisplayValue = "1:00",
                            Status = GeneratedTimerStatus.Running,
                        },
                    },
                },
                out _));
    }

    private static LayerRouter CreateRouter()
    {
        BackendRenderEngine renderEngine = new();
        LiveCommandExecutor commandExecutor = new(renderEngine);
        return new LayerRouter(
            renderEngine,
            commandExecutor,
            PipelineTestRuntime.CreateDefaultRouting(),
            new ShowTransitionDefaults(),
            new FakeLayerStackService());
    }

    private static PresentationRenderPayload GetSlidePresentation(CuePipelineRuntime runtime) =>
        GetPresentation(runtime.Snapshot);

    private static PresentationRenderPayload GetPresentation(LiveSessionSnapshot snapshot) =>
        (PresentationRenderPayload)snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].PreparedCue!.Payload.Detail!;

    private static PreparedCueRecord CreateSlidePreparedCueWithBuildSteps(IReadOnlyList<string> buildStepLayerIds)
    {
        IReadOnlySet<string> initiallyVisible = buildStepLayerIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int initialBuildIndex = buildStepLayerIds.Count > 0 ? 0 : -1;
        IReadOnlySet<string> visibleLayerIds = FrozenSlidePayloadMutation.ComputeVisibleLayerIds(
            initiallyVisible,
            buildStepLayerIds,
            initialBuildIndex);

        SlideSceneNode[] nodes = buildStepLayerIds
            .Select(layerId => (SlideSceneNode)new TextSceneNode
            {
                Id = $"node-{layerId}",
                SourceReference = $"slideLayer:{layerId}",
                IsVisible = visibleLayerIds.Contains(layerId),
            })
            .ToArray();

        return new PreparedCueRecord
        {
            Target = BuiltInLayerIds.For(BackendOutputLayerKind.Slide), Role = BackendOutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = "slide-1" },
            Payload = new RenderPayloadDescriptor
            {
                Id = "slide-1",
                Kind = RenderPayloadKind.Presentation,
                DisplayName = "slide-1",
                Detail = new PresentationRenderPayload
                {
                    SlideId = "slide-1",
                    BuildIndex = initialBuildIndex,
                    BuildStepLayerIds = buildStepLayerIds,
                    InitiallyVisibleLayerIds = initiallyVisible,
                    VisibleLayerIds = visibleLayerIds,
                    Scene = new SlideScene
                    {
                        Id = "scene:slide-1",
                        Version = "v1",
                        Nodes = nodes,
                    },
                },
            },
        };
    }
}
