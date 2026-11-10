using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
public sealed class LastMileRasterBudgetTests
{
    [Fact]
    public void FourK_DestinationBgraBytes_AreOneQuarterOfProhibitedSupersample()
    {
        LastMileRasterBudget.BgraBytes(LastMileRasterBudget.FourK)
            .Should().Be(LastMileRasterBudget.FourKBgraBytes)
            .And.Be(33_177_600);
        LastMileRasterBudget.BgraBytes(LastMileRasterBudget.FourKSupersample2x)
            .Should().Be(LastMileRasterBudget.FourKSupersample2xBgraBytes)
            .And.Be(132_710_400);
        (LastMileRasterBudget.FourKSupersample2xBgraBytes / LastMileRasterBudget.FourKBgraBytes)
            .Should().Be(LastMileRasterBudget.UniformSupersample2xPixelRatio);
    }

    [Fact]
    public void AC_RND_001_LiveOutput_FitsHdSlideOntoFourKDestinationPixels()
    {
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(
            LastMileRasterBudget.FourK,
            PixelSize.FullHd);

        profile.ContentPixelSize.Should().Be(LastMileRasterBudget.FourK);
        profile.TargetPixelSize.Should().Be(LastMileRasterBudget.FourK);
        profile.HybridVectorRasterSize.Should().Be(LastMileRasterBudget.FourK);
        LastMileRasterBudget.MaxOffscreenVectorSize(profile).Should().Be(LastMileRasterBudget.FourK);
        LastMileRasterBudget.ExceedsDestinationContent(LastMileRasterBudget.FourKSupersample2x, profile.ContentPixelSize)
            .Should().BeTrue();
    }

    [Fact]
    public void AC_RND_018_LiveIntent_ThrowsWhenOffscreenExceedsContent()
    {
        Action act = () => LastMileRasterBudget.EnsureOffscreenWithinDestination(
            RenderIntent.AudienceOutput,
            LastMileRasterBudget.FourKSupersample2x,
            LastMileRasterBudget.FourK,
            useVectorSupersamplePass: false);

        act.Should().Throw<InvalidOperationException>().WithMessage("*3840*");
    }

    [Fact]
    public void ThumbnailSupersample_IsAllowedToExceedSlotContent()
    {
        Action act = () => LastMileRasterBudget.EnsureOffscreenWithinDestination(
            RenderIntent.Thumbnail,
            new PixelSize(800, 450),
            new PixelSize(400, 225),
            useVectorSupersamplePass: true);

        act.Should().NotThrow();
    }

    [Fact]
    public void CacheKey_IncludesResourceStampAndDestinationDensity()
    {
        var stamp = new ResourceStamp { ContentVersion = "slide-v2", ResourceHash = "abc" };
        RenderProfile first = RenderProfileResolver.ForLiveOutput(
            LastMileRasterBudget.FourK,
            PixelSize.FullHd,
            stamp);
        RenderProfile second = RenderProfileResolver.ForLiveOutput(
            LastMileRasterBudget.FourK,
            PixelSize.FullHd,
            new ResourceStamp { ContentVersion = "slide-v3", ResourceHash = "abc" });

        first.ResourceStamp.ContentVersion.Should().Be("slide-v2");
        first.ToCacheKey().Should().Contain("3840").And.Contain("slide-v2");
        first.ToCacheKey().Should().NotBe(second.ToCacheKey());
    }

    [Fact]
    public void StampFromScene_FeedsLiveOutputCacheKey()
    {
        var scene = new SlideScene { Id = "scene-a", Version = "v9", RenderSize = PixelSize.FullHd };
        ResourceStamp stamp = RenderProfileResolver.StampFromScene(scene);
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(LastMileRasterBudget.FourK, scene.RenderSize, stamp);

        stamp.ResourceHash.Should().Be("scene-a");
        stamp.ContentVersion.Should().Be("v9");
        profile.ToCacheKey().Should().Contain("scene-a").And.Contain("v9");
    }

    [Fact]
    public void AC_RND_023_DisplayedArtboard_FitsSlideIntoView()
    {
        (double width, double height) = LastMileRasterBudget.ResolveDisplayedArtboardSize(
            PixelSize.FullHd,
            viewWidthDip: 960,
            viewHeightDip: 540);

        width.Should().Be(960);
        height.Should().Be(540);
        LastMileRasterBudget.ResolveEditorRasterSize(width, height, rasterizationScale: 2.0)
            .Should().Be(new PixelSize(1920, 1080));
    }

    [Fact]
    public void Letterbox_WideHost_KeepsSlideAspect_REQ_RND_038()
    {
        (double width, double height, double offsetX, double offsetY) =
            LastMileRasterBudget.ResolveDisplayedArtboardLetterbox(
                PixelSize.FullHd,
                viewWidthDip: 2000,
                viewHeightDip: 1000);

        (width / height).Should().BeApproximately(16.0 / 9.0, 0.01);
        height.Should().BeApproximately(1000, 0.01);
        offsetX.Should().BeGreaterThan(0);
        offsetY.Should().BeApproximately(0, 0.01);
    }

    [Fact]
    public void Letterbox_TallHost_KeepsSlideAspect_REQ_RND_038()
    {
        (double width, double height, double offsetX, double offsetY) =
            LastMileRasterBudget.ResolveDisplayedArtboardLetterbox(
                PixelSize.FullHd,
                viewWidthDip: 1200,
                viewHeightDip: 900);

        (width / height).Should().BeApproximately(16.0 / 9.0, 0.01);
        width.Should().BeApproximately(1200, 0.01);
        offsetX.Should().BeApproximately(0, 0.01);
        offsetY.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Letterbox_CentersSlideAspectInsideHost_REQ_RND_038()
    {
        (double width, double height, double offsetX, double offsetY) =
            LastMileRasterBudget.ResolveDisplayedArtboardLetterbox(
                PixelSize.FullHd,
                viewWidthDip: 1000,
                viewHeightDip: 1000);

        width.Should().BeApproximately(1000, 0.001);
        height.Should().BeApproximately(1000 * 1080 / 1920.0, 0.001);
        offsetX.Should().BeApproximately(0, 0.001);
        offsetY.Should().BeApproximately((1000 - height) / 2.0, 0.01);
    }

    [Fact]
    public void CompositionSessionDpi_MatchesDestinationDensity_REQ_RND_038()
    {
        var at200Zoom200Dpi = new PixelSize(7680, 4320);
        LastMileRasterBudget.ResolveCompositionSessionDpi(PixelSize.FullHd, at200Zoom200Dpi)
            .Should().Be(384f);
        LastMileRasterBudget.ResolveCompositionSessionDpi(PixelSize.FullHd, PixelSize.FullHd)
            .Should().Be(96f);
    }

    [Fact]
    public void ScreenSpaceHairline_IsOnePhysicalPixel_REQ_EDT_021()
    {
        LastMileRasterBudget.ResolveScreenSpaceHairlineDip(1.0).Should().Be(1.0);
        LastMileRasterBudget.ResolveScreenSpaceHairlineDip(2.0).Should().Be(0.5);
    }

    [Fact]
    public void SnapDisplayedArtboard_PreservesAspect()
    {
        (double width, double height) = LastMileRasterBudget.SnapDisplayedArtboardSize(960.4, 540.225);
        width.Should().Be(960);
        height.Should().Be(540);
    }

    [Fact]
    public void EditorRaster_ClampsToMaxEdge()
    {
        PixelSize huge = LastMileRasterBudget.ResolveEditorRasterSize(
            layoutWidthDip: 1920 * 8,
            layoutHeightDip: 1080 * 8,
            rasterizationScale: 2.0);

        Math.Max(huge.Width, huge.Height).Should().Be(LastMileRasterBudget.MaxEditorRasterEdge);
        huge.Width.Should().BeGreaterThan(huge.Height);
        (huge.Width / (double)huge.Height).Should().BeApproximately(16.0 / 9.0, 0.01);
    }

    [Fact]
    public void EditorRaster_UsesUniformScaleForSquarePixels_REQ_RND_038()
    {
        PixelSize raster = LastMileRasterBudget.ResolveEditorRasterSize(1000.4, 562.725, 1.75);
        (raster.Width / (double)raster.Height).Should().BeApproximately(1000.4 / 562.725, 0.002);
    }

    [Fact]
    public void LayoutToSurfaceScale_AtMaxZoomStaysOnePhysicalPixel_REQ_RND_037()
    {
        const double zoom = 4.0;
        const double dpi = 2.0;
        double layoutW = 1920 * zoom;
        double layoutH = 1080 * zoom;
        PixelSize raster = LastMileRasterBudget.ResolveEditorRasterSize(layoutW, layoutH, dpi);
        float dipScale = LastMileRasterBudget.ResolveLayoutToSurfaceScale(layoutW, raster.Width);

        raster.Should().Be(new PixelSize(15360, 8640));
        (dipScale * dpi).Should().BeApproximately(1.0, 0.0001);
        LastMileRasterBudget.IsOneToOnePhysical(raster, layoutW, layoutH, dpi).Should().BeTrue();
    }

    [Fact]
    public void CheckerboardSessionCell_StaysConstantScreenSizeAcrossZoom()
    {
        LastMileRasterBudget.ResolveCheckerboardSessionCellDip(8, 96f).Should().Be(8);
        LastMileRasterBudget.ResolveCheckerboardSessionCellDip(16, 192f).Should().Be(8);
        LastMileRasterBudget.ResolveCheckerboardSessionCellDip(16, 768f).Should().Be(2);
    }

    [Fact]
    public void AC_RND_027_HostPaperCell_IgnoresDisplayScaleAndCompensatesViewbox()
    {
        LastMileRasterBudget.ResolveHostPaperCellDip(8, 1.0).Should().Be(8);
        LastMileRasterBudget.ResolveHostPaperCellDip(8, 1.5).Should().Be(5);
        LastMileRasterBudget.ResolveHostPaperCellDip(8, 2.0).Should().Be(4);
        LastMileRasterBudget.ResolveHostPaperCellDip(8, 0.5).Should().Be(16);
    }

    [Fact]
    public void IntersectArtboardWithViewport_HighZoom_ReturnsVisibleCrop()
    {
        DipRect visible = LastMileRasterBudget.IntersectArtboardWithViewport(
            artboardWidthDip: 7680,
            artboardHeightDip: 4320,
            artboardXInViewport: -2490,
            artboardYInViewport: -1360,
            viewportWidthDip: 2700,
            viewportHeightDip: 1600);

        visible.X.Should().Be(2490);
        visible.Y.Should().Be(1360);
        visible.Width.Should().Be(2700);
        visible.Height.Should().Be(1600);
    }

    [Fact]
    public void EditorVisibleTile_AtMaxZoom_IsViewportPhysical_NotFullArtboard_REQ_RND_037()
    {
        const double zoom = 4.0;
        const double dpi = 2.0;
        var visible = new DipRect(2490, 1360, 2700, 1600);
        EditorCanvasTile tile = LastMileRasterBudget.ResolveEditorCanvasTile(
            artboardWidthDip: 1920 * zoom,
            artboardHeightDip: 1080 * zoom,
            visible,
            dpi,
            PixelSize.FullHd);

        tile.RasterSize.Should().Be(new PixelSize(5400, 3200));
        tile.RasterSize.Width.Should().BeLessThan(15360);
        tile.SessionDpi.Should().Be(768f);
        tile.DocumentWidth.Should().BeApproximately(675, 0.01);
        tile.DocumentHeight.Should().BeApproximately(400, 0.01);
        (double sessionW, double sessionH) =
            LastMileRasterBudget.ResolveCompositionSessionSizeDip(tile.RasterSize, tile.SessionDpi);
        sessionW.Should().BeApproximately(tile.DocumentWidth, 0.01);
        sessionH.Should().BeApproximately(tile.DocumentHeight, 0.01);
        LastMileRasterBudget.IsOneToOnePhysical(tile.RasterSize, visible.Width, visible.Height, dpi)
            .Should().BeTrue();
        tile.DocumentOriginX.Should().BeApproximately(2490 / zoom, 0.01);
        tile.DocumentOriginY.Should().BeApproximately(1360 / zoom, 0.01);
    }

    [Fact]
    public void CompositionSessionSizeDip_IsPixelsTimes96OverDpi_REQ_RND_032()
    {
        (double width, double height) = LastMileRasterBudget.ResolveCompositionSessionSizeDip(
            new PixelSize(5400, 3200),
            sessionDpi: 768f);

        width.Should().BeApproximately(675, 0.01);
        height.Should().BeApproximately(400, 0.01);
        LastMileRasterBudget.ResolveCompositionSessionSizeDip(new PixelSize(15360, 8640), 768f)
            .WidthDip.Should().BeApproximately(1920, 0.01);
    }

    [Fact]
    public void EditorVisibleTile_FullyVisibleArtboard_MatchesFullRaster()
    {
        EditorCanvasTile tile = LastMileRasterBudget.ResolveEditorCanvasTile(
            1920,
            1080,
            new DipRect(0, 0, 1920, 1080),
            rasterizationScale: 2.0,
            PixelSize.FullHd);

        tile.RasterSize.Should().Be(new PixelSize(3840, 2160));
        tile.SessionDpi.Should().Be(192f);
        tile.DocumentOriginX.Should().Be(0);
        tile.OriginXDip.Should().Be(0);
        tile.DocumentWidth.Should().BeApproximately(1920, 0.01);
        tile.DocumentHeight.Should().BeApproximately(1080, 0.01);
    }

    [Fact]
    public void BenchmarkIntent_MayRequestFactor2()
    {
        RenderProfile profile = RenderProfileResolver.ForBenchmark(
            LastMileRasterBudget.FourK,
            PixelSize.FullHd,
            vectorSupersampleFactor: 2);

        profile.Intent.Should().Be(RenderIntent.Benchmark);
        profile.VectorSupersampleFactor.Should().Be(2);
        profile.UsesFullFrameSupersample.Should().BeTrue();
        LastMileRasterBudget.AllowsFullFrameSupersample(profile.Intent).Should().BeTrue();
    }
}
