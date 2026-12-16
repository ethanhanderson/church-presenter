using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class SlidePaintRunPlannerTests
{
    [TestMethod]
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

        Assert.IsFalse(SlidePaintRunPlanner.RequiresLayeredComposition(scene));
        IReadOnlyList<SlidePaintRun> runs = SlidePaintRunPlanner.Plan(scene);
        Assert.ContainsSingle(runs);
        Assert.AreEqual(SlidePaintRunKind.StaticRaster, runs[0].Kind);
        Assert.AreSequenceEqual(new[] { "verse", "bar" }, runs[0].NodeIds, SequenceOrder.InAnyOrder);
        Assert.IsTrue(runs[0].DrawSlideBackground);
    }

    [TestMethod]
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
        Assert.HasCount(3, runs);
        Assert.AreEqual(SlidePaintRunKind.StaticRaster, runs[0].Kind);
        Assert.Contains("before", runs[0].NodeIds);
        Assert.AreEqual(SlidePaintRunKind.DynamicGlyphs, runs[1].Kind);
        Assert.AreEqual("timer", runs[1].DynamicNodeId);
        Assert.AreEqual(SlidePaintRunKind.StaticRaster, runs[2].Kind);
        Assert.Contains("after", runs[2].NodeIds);
        Assert.IsTrue(SlidePaintRunPlanner.RequiresLayeredComposition(scene));
    }

    [TestMethod]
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

        Assert.IsFalse(SlidePaintRunPlanner.HasLiveSurfaceBindingTarget(scene.Nodes[0], scene));
        Assert.ContainsSingle(run => run.Kind == SlidePaintRunKind.StaticRaster, SlidePaintRunPlanner.Plan(scene));
    }
}
