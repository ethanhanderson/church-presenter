using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Tests for scaling slide scenes to output surfaces.
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class SlideSceneFitterTests
{
    [TestMethod]
    public void Uniform_scales_text_metrics_for_high_dpi_output()
    {
        SlideScene scene = new()
        {
            Id = "scene:test",
            Version = "v1",
            RenderSize = PixelSize.FullHd,
            Nodes =
            [
                new TextSceneNode
                {
                    Id = "title",
                    FontSize = 72,
                    Padding = 12,
                    LineHeight = 1.2,
                    Transform = new SceneNodeTransform { X = 100, Y = 200, Width = 800, Height = 120 },
                },
            ],
        };

        var target = new PixelSize(3840, 2160);
        (SlideScene fitted, UniformFitMetrics metrics) = SlideSceneFitter.Uniform(scene, target);

        Assert.AreEqual(3840, metrics.ContentSize.Width);
        Assert.AreEqual(2160, metrics.ContentSize.Height);
        Assert.AreEqual<double>(0, metrics.OffsetX);
        Assert.AreEqual<double>(0, metrics.OffsetY);

        TextSceneNode text = Assert.IsExactInstanceOfType<TextSceneNode>(Assert.ContainsSingle(fitted.Nodes));
        Assert.AreEqual<double>(144, text.FontSize);
        Assert.AreEqual<double>(24, text.Padding);
        Assert.AreEqual<double?>(1.2, text.LineHeight);
        Assert.AreEqual<double>(200, text.Transform.X);
        Assert.AreEqual<double>(400, text.Transform.Y);
        Assert.AreEqual<double>(1600, text.Transform.Width);
    }

    [TestMethod]
    public void AC_RND_029_Uniform_PreservesLineHeightMultipleOnThumbnailDownscale()
    {
        SlideScene scene = new()
        {
            Id = "scene:lyric",
            Version = "v1",
            RenderSize = PixelSize.FullHd,
            Nodes =
            [
                new TextSceneNode
                {
                    Id = "lyric",
                    Text = "Line one\nLine two",
                    FontSize = 72,
                    LineHeight = 1.2,
                    Padding = 12,
                    Transform = new SceneNodeTransform { X = 100, Y = 200, Width = 1600, Height = 400 },
                },
                new DynamicTextSceneNode
                {
                    Id = "clock",
                    FontSize = 48,
                    LineHeight = 1.1,
                    Transform = new SceneNodeTransform { X = 0, Y = 0, Width = 400, Height = 80 },
                },
            ],
        };

        var thumbnail = new PixelSize(480, 270);
        (SlideScene fitted, UniformFitMetrics metrics) = SlideSceneFitter.Uniform(scene, thumbnail);

        Assert.AreEqual(thumbnail, metrics.ContentSize);
        TextSceneNode text = Assert.ContainsSingle(fitted.Nodes.OfType<TextSceneNode>());
        Assert.AreEqual<double>(18, text.FontSize);
        Assert.AreEqual<double>(3, text.Padding);
        Assert.AreEqual<double?>(1.2, text.LineHeight);
        Assert.AreEqual("Line one\nLine two", text.Text);

        DynamicTextSceneNode dynamic = Assert.ContainsSingle(fitted.Nodes.OfType<DynamicTextSceneNode>());
        Assert.AreEqual<double>(12, dynamic.FontSize);
        Assert.AreEqual<double?>(1.1, dynamic.LineHeight);
    }

    [TestMethod]
    public void Uniform_letterboxes_mismatched_aspect_ratios()
    {
        SlideScene scene = new()
        {
            Id = "scene:test",
            Version = "v1",
            RenderSize = PixelSize.FullHd,
            Nodes = [],
        };

        var target = new PixelSize(1920, 1200);
        (_, UniformFitMetrics metrics) = SlideSceneFitter.Uniform(scene, target);

        Assert.AreEqual(1920, metrics.ContentSize.Width);
        Assert.AreEqual(1080, metrics.ContentSize.Height);
        Assert.AreEqual<double>(60, metrics.OffsetY);
        Assert.IsFalse(metrics.IsFullBleed);
    }

    [TestMethod]
    public void AC_RND_001_PresentationFit_MapsHdSlideOntoFourKDestination()
    {
        (double scale, double offsetX, double offsetY) =
            SlideSceneFitter.ResolvePresentationFitTransform(PixelSize.FullHd, LastMileRasterBudget.FourK);

        Assert.AreEqual(2.0, scale);
        Assert.AreEqual<double>(0, offsetX);
        Assert.AreEqual<double>(0, offsetY);
        Assert.AreEqual(LastMileRasterBudget.FourK, SlideSceneFitter.ResolveUniformContentSize(PixelSize.FullHd, LastMileRasterBudget.FourK));
    }
}
