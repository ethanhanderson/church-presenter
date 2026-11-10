using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
public sealed class SlidePaintRunPlannerTests
{
    [Fact]
    public void StaticLyricSlide_IsSingleDestinationPixelBatch()
    {
        var scene = new SlideScene
        {
            Id = "lyric",
            Version = "v1",
            RenderSize = PixelSize.FullHd,
            Nodes =
            [
                new TextSceneNode
                {
                    Id = "verse",
                    ZOrder = 0,
                    Text = "Great is Thy faithfulness",
                    PaintClass = ScenePaintClass.StaticVector,
                },
                new ShapeSceneNode
                {
                    Id = "bar",
                    ZOrder = 1,
                    PaintClass = ScenePaintClass.StaticVector,
                },
            ],
        };

        SlidePaintRunPlanner.RequiresLayeredComposition(scene).Should().BeFalse();
        IReadOnlyList<SlidePaintRun> runs = SlidePaintRunPlanner.Plan(scene);
        runs.Should().ContainSingle();
        runs[0].Kind.Should().Be(SlidePaintRunKind.StaticRaster);
        runs[0].NodeIds.Should().BeEquivalentTo("verse", "bar");
        runs[0].DrawSlideBackground.Should().BeTrue();
    }

    [Fact]
    public void TimerBetweenLyrics_SplitsStaticBatches_AC_RND_017()
    {
        var scene = new SlideScene
        {
            Id = "split",
            Version = "v1",
            RenderSize = PixelSize.FullHd,
            Nodes =
            [
                new TextSceneNode { Id = "before", ZOrder = 0, Text = "Verse" },
                new DynamicTextSceneNode
                {
                    Id = "timer",
                    ZOrder = 1,
                    Binding = new DynamicTextBinding { ProviderId = "timer:main" },
                    PaintClass = ScenePaintClass.DynamicGlyphs,
                },
                new TextSceneNode { Id = "after", ZOrder = 2, Text = "Chorus" },
            ],
        };

        IReadOnlyList<SlidePaintRun> runs = SlidePaintRunPlanner.Plan(scene);
        runs.Should().HaveCount(3);
        runs[0].Kind.Should().Be(SlidePaintRunKind.StaticRaster);
        runs[0].NodeIds.Should().Contain("before");
        runs[1].Kind.Should().Be(SlidePaintRunKind.DynamicGlyphs);
        runs[1].DynamicNodeId.Should().Be("timer");
        runs[2].Kind.Should().Be(SlidePaintRunKind.StaticRaster);
        runs[2].NodeIds.Should().Contain("after");
        SlidePaintRunPlanner.RequiresLayeredComposition(scene).Should().BeTrue();
    }

    [Fact]
    public void UnboundVideoFill_StaysInStaticRaster()
    {
        var scene = new SlideScene
        {
            Id = "unbound",
            Version = "v1",
            RenderSize = PixelSize.FullHd,
            Nodes =
            [
                new ShapeSceneNode
                {
                    Id = "shape",
                    Fills = [new SceneFill { Kind = ObjectFillKind.Video, MediaId = null, Enabled = true }],
                },
            ],
        };

        SlidePaintRunPlanner.HasLiveSurfaceBindingTarget(scene.Nodes[0], scene).Should().BeFalse();
        SlidePaintRunPlanner.Plan(scene).Should().ContainSingle(run => run.Kind == SlidePaintRunKind.StaticRaster);
    }
}
