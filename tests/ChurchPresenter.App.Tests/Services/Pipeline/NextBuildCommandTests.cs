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

using FluentAssertions;

using Moq;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

public sealed class NextBuildCommandTests
{
    [Fact]
    public void Executor_expands_next_build_command_into_next_build_action()
    {
        LiveCommandExecutor executor = new(new BackendRenderEngine());
        LiveCommand command = LiveCommandExecutor.NextBuild(BackendOutputLayerKind.Slide, delta: 1);

        ActionBatch batch = executor.Expand(command);

        batch.Actions.Should().ContainSingle();
        batch.Actions[0].Kind.Should().Be(LiveActionKind.NextBuild);
        batch.Actions[0].Target.LayerKind.Should().Be(BackendOutputLayerKind.Slide);
        batch.Actions[0].Delta.Should().Be(1);
    }

    [Fact]
    public async Task NextBuild_increments_build_index_on_frozen_slide_payload()
    {
        Mock<ICuePreparationCoordinator> preparation = new();
        preparation
            .Setup(service => service.PrepareSlideAsync(It.IsAny<PreparedSlideCue>(), It.IsAny<CancellationToken>()))
            .Returns<PreparedSlideCue, CancellationToken>((_, _) =>
                Task.FromResult<PreparedCueRecord?>(CreateSlidePreparedCueWithBuildSteps(["layer-a", "layer-b", "layer-c"])));

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);
        CueDispatcher dispatcher = new(runtime);

        DispatchReceipt taken = await dispatcher.DispatchSlideCueAsync(new PreparedSlideCue { SlideId = "slide-1" });
        taken.Succeeded.Should().BeTrue();

        PresentationRenderPayload initial = GetSlidePresentation(runtime);
        initial.BuildIndex.Should().Be(0);

        preparation.Invocations.Clear();

        DispatchReceipt advanced = await dispatcher.NextBuildAsync();
        advanced.Succeeded.Should().BeTrue();

        PresentationRenderPayload updated = GetSlidePresentation(runtime);
        updated.BuildIndex.Should().Be(1);

        preparation.Verify(
            service => service.PrepareSlideAsync(It.IsAny<PreparedSlideCue>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task NextBuild_past_final_build_is_successful_no_op()
    {
        Mock<ICuePreparationCoordinator> preparation = new();
        preparation
            .Setup(service => service.PrepareSlideAsync(It.IsAny<PreparedSlideCue>(), It.IsAny<CancellationToken>()))
            .Returns<PreparedSlideCue, CancellationToken>((_, _) =>
                Task.FromResult<PreparedCueRecord?>(CreateSlidePreparedCueWithBuildSteps(["layer-a", "layer-b"])));

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);
        CueDispatcher dispatcher = new(runtime);

        await dispatcher.DispatchSlideCueAsync(new PreparedSlideCue { SlideId = "slide-1" });
        await dispatcher.NextBuildAsync();
        preparation.Invocations.Clear();

        PresentationRenderPayload before = GetSlidePresentation(runtime);
        before.BuildIndex.Should().Be(1);

        DispatchReceipt pastEnd = await dispatcher.NextBuildAsync();
        pastEnd.Succeeded.Should().BeTrue();

        GetSlidePresentation(runtime).BuildIndex.Should().Be(1);

        preparation.Verify(
            service => service.PrepareSlideAsync(It.IsAny<PreparedSlideCue>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void LayerRouter_next_build_does_not_replace_payload_identity()
    {
        LayerRouter router = CreateRouter();
        PreparedCueRecord prepared = CreateSlidePreparedCueWithBuildSteps(["layer-a", "layer-b"]);
        LiveSessionSnapshot snapshot = router.ApplyPreparedCue(LiveSessionSnapshot.CreateEmpty(), prepared);
        string payloadId = snapshot.SessionState.Layers[BackendOutputLayerKind.Slide].Payload!.Id;

        LiveSessionSnapshot advanced = router.ApplyNextBuild(snapshot, BackendOutputLayerKind.Slide);

        advanced.SessionState.Layers[BackendOutputLayerKind.Slide].Payload!.Id.Should().Be(payloadId);
        GetPresentation(advanced).BuildIndex.Should().Be(1);
    }

    [Fact]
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

        FrozenSlidePayloadMutation.CollectBuildStepLayerIds(slide).Should().Equal("from-root");
    }

    [Fact]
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

        FrozenSlidePayloadMutation.CollectBuildStepLayerIds(slide).Should().Equal("from-animation");
    }

    [Fact]
    public void ComputeVisibleLayerIds_build_out_hides_after_that_step()
    {
        HashSet<string> initiallyVisible = new(StringComparer.OrdinalIgnoreCase) { "title", "body" };

        FrozenSlidePayloadMutation.ComputeVisibleLayerIds(
                initiallyVisible,
                ["body", "title"],
                buildIndex: 0,
                ["in", "out"])
            .Should().BeEquivalentTo("title", "body");

        FrozenSlidePayloadMutation.ComputeVisibleLayerIds(
                initiallyVisible,
                ["body", "title"],
                buildIndex: 1,
                ["in", "out"])
            .Should().BeEquivalentTo("body");
    }

    [Fact]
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

        FrozenSlidePayloadMutation.CollectVisibilityBindings(slide).Should().ContainSingle();
        FrozenVisibilityBinding binding = FrozenSlidePayloadMutation.CollectVisibilityBindings(slide)[0];
        binding.LayerId.Should().Be("linked");
        binding.ProviderId.Should().Be("timer-1");
        binding.Invert.Should().BeTrue();
    }

    [Fact]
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

        FrozenSlidePayloadMutation.SceneHasDynamicGlyphs(dynamicText).Should().BeTrue();
        FrozenSlidePayloadMutation.SceneHasDynamicGlyphs(new SlideScene
        {
            Nodes = [new TextSceneNode { Id = "static" }],
        }).Should().BeFalse();
    }

    [Fact]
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

        FrozenSlidePayloadMutation.TryAdvanceBuild(payload, 1, out PresentationRenderPayload updated)
            .Should()
            .BeTrue();

        updated.Scene.Nodes.OfType<DynamicTextSceneNode>().Single().IsVisible.Should().BeTrue();
        updated.Scene.Nodes.OfType<RasterImageSceneNode>().Single().IsVisible.Should().BeTrue();
    }

    [Fact]
    public void Provider_tick_updates_glyph_tokens_without_rewriting_scene_when_visibility_unchanged()
    {
        PresentationRenderPayload payload = new()
        {
            HasDynamicGlyphs = true,
            Scene = new SlideScene { Id = "scene", Version = "v1" },
        };

        FrozenSlidePayloadMutation.TryApplyProviderTicks(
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
                out PresentationRenderPayload updated)
            .Should()
            .BeTrue();

        updated.GlyphTokens["timer-1"].Should().Be("1:00");
        updated.Scene.Should().BeSameAs(payload.Scene);

        FrozenSlidePayloadMutation.TryApplyProviderTicks(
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
                out _)
            .Should()
            .BeFalse();
    }

    private static LayerRouter CreateRouter()
    {
        BackendRenderEngine renderEngine = new();
        LiveCommandExecutor commandExecutor = new(renderEngine);
        return new LayerRouter(
            renderEngine,
            commandExecutor,
            PipelineTestRuntime.CreateDefaultRouting().Object,
            new ShowTransitionDefaults());
    }

    private static PresentationRenderPayload GetSlidePresentation(CuePipelineRuntime runtime) =>
        GetPresentation(runtime.Snapshot);

    private static PresentationRenderPayload GetPresentation(LiveSessionSnapshot snapshot) =>
        (PresentationRenderPayload)snapshot.LayerSlots[BackendOutputLayerKind.Slide].PreparedCue!.Payload.Detail!;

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
            Layer = BackendOutputLayerKind.Slide,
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
