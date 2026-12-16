using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;

using static ChurchPresenter.App.Tests.Rendering.RenderingFixtures;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Contract tests for <see cref="RenderProfile"/>, <see cref="LastMileRasterBudget"/>, <see cref="MediaDecodePolicy"/>,
/// <see cref="SlideSceneFitter"/>, and <see cref="SlidePaintRunPlanner"/> (I31, I32, I37, I38).
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class RenderProfileContractTests
{
    private static readonly PixelSize FourK = new(3840, 2160);
    private static readonly PixelSize FullHd = new(1920, 1080);

    [TestMethod]
    public void I31_live_intents_always_raster_at_factor_one_for_any_request()
    {
        foreach (RenderIntent intent in new[] { RenderIntent.AudienceOutput, RenderIntent.StagePreview, RenderIntent.Preview })
        {
            foreach (int requested in new[] { -1, 0, 1, 2, 4 })
                Assert.AreEqual(1, new RenderProfile(intent, FourK, FourK, vectorSupersampleFactor: requested).VectorSupersampleFactor, $"{intent} with a requested factor {requested}");
        }
    }

    [TestMethod]
    public void I31_live_intent_throws_for_an_offscreen_target_larger_than_content_and_others_never_throw()
    {
        PixelSize tooBig = new(FourK.Width + 1, FourK.Height);
        foreach (RenderIntent intent in Enum.GetValues<RenderIntent>())
        {
            Action act = () => LastMileRasterBudget.EnsureOffscreenWithinDestination(intent, tooBig, FourK, useVectorSupersamplePass: false);
            if (LastMileRasterBudget.ForcesDestinationPixelRaster(intent))
                Assert.Throws<InvalidOperationException>(act, $"{intent} is a live intent");
            else
                act(); // A non-live intent must not throw; an exception fails the test.
        }
    }

    [TestMethod]
    public void I32_cache_key_changes_with_content_size_or_any_stamp_field()
    {
        RenderProfile baseline = new(RenderIntent.AudienceOutput, FourK, FourK, resourceStamp: new ResourceStamp { ContentVersion = "1" });
        string key = baseline.ToCacheKey();

        Assert.AreNotEqual(key, new RenderProfile(RenderIntent.AudienceOutput, FourK, new PixelSize(2880, 2160), resourceStamp: baseline.ResourceStamp).ToCacheKey(), "content size is part of the key");
        foreach (ResourceStamp stamp in new[]
                 {
                     new ResourceStamp { ContentVersion = "2" },
                     new ResourceStamp { ContentVersion = "1", ThemeVersion = "t" },
                     new ResourceStamp { ContentVersion = "1", ResourceHash = "r" },
                     new ResourceStamp { ContentVersion = "1", OverridesHash = "o" },
                 })
        {
            Assert.AreNotEqual(key, new RenderProfile(RenderIntent.AudienceOutput, FourK, FourK, resourceStamp: stamp).ToCacheKey());
        }

        Assert.AreEqual(key, new RenderProfile(RenderIntent.AudienceOutput, FourK, FourK, resourceStamp: new ResourceStamp { ContentVersion = "1" }).ToCacheKey(), "equal inputs give equal keys");
    }

    [TestMethod]
    public void REQ_RND_017_decode_edge_is_at_least_each_of_the_four_edges()
    {
        RenderProfile profile = new(RenderIntent.AudienceOutput, FourK, new PixelSize(3000, 1688));
        Assert.AreEqual(3840, MediaDecodePolicy.ResolveMaxEdge(profile, FullHd));
        Assert.AreEqual(6000, MediaDecodePolicy.ResolveMaxEdge(profile, FullHd, new PixelSize(6000, 4000)), "source natural edge counts");
        Assert.AreEqual(1920, MediaDecodePolicy.ResolveMaxEdge(new RenderProfile(RenderIntent.Thumbnail, new PixelSize(320, 180), new PixelSize(320, 180)), FullHd), "scene native edge counts");
    }

    [TestMethod]
    public void I38_fitter_scales_group_children_once_and_keeps_line_height()
    {
        SlideScene scene = Compile(GroupWithTwoChildren()).Scene;
        (SlideScene fitted, _) = SlideSceneFitter.Uniform(scene, new PixelSize(960, 540));

        GroupSceneNode group = fitted.Nodes.OfType<GroupSceneNode>().Single();
        Assert.AreEqual<double>(100, group.Transform.X);
        Assert.AreEqual<double>(200, group.Children.Single(static child => child.Id == "child-right").Transform.X, "400 × 0.5, scaled once");
        Assert.AreEqual(new PixelSize(960, 540), fitted.RenderSize);

        SlideScene lyric = Compile(LyricOnly()).Scene;
        TextSceneNode before = lyric.Nodes.OfType<TextSceneNode>().Single();
        TextSceneNode after = SlideSceneFitter.Uniform(lyric, new PixelSize(960, 540)).Scene.Nodes.OfType<TextSceneNode>().Single();
        Assert.AreEqual(before.LineHeight, after.LineHeight);
        Assert.AreEqual(before.FontSize * 0.5, after.FontSize, 1e-9);
    }

    [TestMethod]
    public void REQ_RND_004_fitter_letterboxes_into_the_uniform_content_size()
    {
        (SlideScene fitted, UniformFitMetrics metrics) = SlideSceneFitter.Uniform(Compile(LyricOnly()).Scene, new PixelSize(1000, 1000));

        Assert.AreEqual(SlideSceneFitter.ResolveUniformContentSize(FullHd, new PixelSize(1000, 1000)), fitted.RenderSize);
        Assert.AreEqual(1000, fitted.RenderSize.Width);
        Assert.IsNotNull(metrics);
    }

    [TestMethod]
    [Ignore("Gap C207: the fitter does not scale object stroke width or text outline width on text nodes")]
    public void REQ_RND_004_fitter_scales_text_stroke_and_outline_widths()
    {
        TextLayer text = Text("outlined", "Outlined");
        text.Style!.Outline = new TextOutlineModel { Enabled = true, Width = 8, Color = "#000000" };
        text.Strokes = [new LayerStrokeModel { Id = "s", Kind = "solid", Color = "#FF0000", Width = 10, Enabled = true }];
        SlideScene scene = Compile(new PresentationSlide { Id = "slide-outline", Layers = [text] }).Scene;

        TextSceneNode fitted = SlideSceneFitter.Uniform(scene, new PixelSize(960, 540)).Scene.Nodes.OfType<TextSceneNode>().Single();

        Assert.AreEqual<double>(5, fitted.Strokes.Single().Width);
        Assert.AreEqual<double>(4, fitted.Outline.Width);
    }

    [TestMethod]
    public void I37_bound_live_and_dynamic_nodes_never_share_a_static_run()
    {
        SlideScene scene = Compile(TimerBinding()).Scene;
        IReadOnlyList<SlidePaintRun> runs = SlidePaintRunPlanner.Plan(scene);

        Assert.AreSequenceEqual(new SlidePaintRunKind[] { SlidePaintRunKind.StaticRaster, SlidePaintRunKind.DynamicGlyphs, SlidePaintRunKind.StaticRaster }, runs.Select(static run => run.Kind));
        Assert.DoesNotContain("timer", runs.Where(static run => run.Kind == SlidePaintRunKind.StaticRaster)
            .SelectMany(static run => run.NodeIds));
    }
}
