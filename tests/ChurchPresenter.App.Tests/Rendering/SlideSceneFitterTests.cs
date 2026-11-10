using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Tests for scaling slide scenes to output surfaces.
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
public sealed class SlideSceneFitterTests
{
    [Fact]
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

        metrics.ContentSize.Width.Should().Be(3840);
        metrics.ContentSize.Height.Should().Be(2160);
        metrics.OffsetX.Should().Be(0);
        metrics.OffsetY.Should().Be(0);

        TextSceneNode text = fitted.Nodes.Should().ContainSingle().Which.Should().BeOfType<TextSceneNode>().Subject;
        text.FontSize.Should().Be(144);
        text.Padding.Should().Be(24);
        text.LineHeight.Should().Be(1.2);
        text.Transform.X.Should().Be(200);
        text.Transform.Y.Should().Be(400);
        text.Transform.Width.Should().Be(1600);
    }

    [Fact]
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

        metrics.ContentSize.Should().Be(thumbnail);
        TextSceneNode text = fitted.Nodes.OfType<TextSceneNode>().Should().ContainSingle().Subject;
        text.FontSize.Should().Be(18);
        text.Padding.Should().Be(3);
        text.LineHeight.Should().Be(1.2);
        text.Text.Should().Be("Line one\nLine two");

        DynamicTextSceneNode dynamic = fitted.Nodes.OfType<DynamicTextSceneNode>().Should().ContainSingle().Subject;
        dynamic.FontSize.Should().Be(12);
        dynamic.LineHeight.Should().Be(1.1);
    }

    [Fact]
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

        metrics.ContentSize.Width.Should().Be(1920);
        metrics.ContentSize.Height.Should().Be(1080);
        metrics.OffsetY.Should().Be(60);
        metrics.IsFullBleed.Should().BeFalse();
    }

    [Fact]
    public void AC_RND_001_PresentationFit_MapsHdSlideOntoFourKDestination()
    {
        (double scale, double offsetX, double offsetY) =
            SlideSceneFitter.ResolvePresentationFitTransform(PixelSize.FullHd, LastMileRasterBudget.FourK);

        scale.Should().Be(2.0);
        offsetX.Should().Be(0);
        offsetY.Should().Be(0);
        SlideSceneFitter.ResolveUniformContentSize(PixelSize.FullHd, LastMileRasterBudget.FourK)
            .Should().Be(LastMileRasterBudget.FourK);
    }
}
