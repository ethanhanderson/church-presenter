using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Rendering;

[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class LastMileRasterBudgetTests
{
    [TestMethod]
    public void AC_RND_001_LiveOutput_FitsHdSlideOntoFourKDestinationPixels()
    {
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(
            LastMileRasterBudget.FourK,
            PixelSize.FullHd);

        Assert.AreEqual(LastMileRasterBudget.FourK, profile.ContentPixelSize);
        Assert.AreEqual(LastMileRasterBudget.FourK, profile.TargetPixelSize);
        Assert.AreEqual(LastMileRasterBudget.FourK, profile.HybridVectorRasterSize);
        Assert.AreEqual(LastMileRasterBudget.FourK, LastMileRasterBudget.MaxOffscreenVectorSize(profile));
        Assert.IsTrue(LastMileRasterBudget.ExceedsDestinationContent(LastMileRasterBudget.FourKSupersample2x, profile.ContentPixelSize));
    }

    [TestMethod]
    public void AC_RND_018_LiveIntent_ThrowsWhenOffscreenExceedsContent()
    {
        Action act = () => LastMileRasterBudget.EnsureOffscreenWithinDestination(
            RenderIntent.AudienceOutput,
            LastMileRasterBudget.FourKSupersample2x,
            LastMileRasterBudget.FourK,
            useVectorSupersamplePass: false);

        var exception = Assert.Throws<InvalidOperationException>(act);
        Assert.Contains("3840", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void ThumbnailSupersample_IsAllowedToExceedSlotContent()
    {
        Action act = () => LastMileRasterBudget.EnsureOffscreenWithinDestination(
            RenderIntent.Thumbnail,
            new PixelSize(800, 450),
            new PixelSize(400, 225),
            useVectorSupersamplePass: true);

        act();
    }

    [TestMethod]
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

        Assert.AreEqual("slide-v2", first.ResourceStamp.ContentVersion);
        Assert.Contains("3840", first.ToCacheKey());
        Assert.Contains("slide-v2", first.ToCacheKey());
        Assert.AreNotEqual(second.ToCacheKey(), first.ToCacheKey());
    }

    [TestMethod]
    public void StampFromScene_FeedsLiveOutputCacheKey()
    {
        var scene = new SlideScene { Id = "scene-a", Version = "v9", RenderSize = PixelSize.FullHd };
        ResourceStamp stamp = RenderProfileResolver.StampFromScene(scene);
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(LastMileRasterBudget.FourK, scene.RenderSize, stamp);

        Assert.AreEqual("scene-a", stamp.ResourceHash);
        Assert.AreEqual("v9", stamp.ContentVersion);
        Assert.Contains("scene-a", profile.ToCacheKey());
        Assert.Contains("v9", profile.ToCacheKey());
    }

    [TestMethod]
    public void AC_RND_023_DisplayedArtboard_FitsSlideIntoView()
    {
        (double width, double height) = LastMileRasterBudget.ResolveDisplayedArtboardSize(
            PixelSize.FullHd,
            viewWidthDip: 960,
            viewHeightDip: 540);

        Assert.AreEqual<double>(960, width);
        Assert.AreEqual<double>(540, height);
        Assert.AreEqual(new PixelSize(1920, 1080), LastMileRasterBudget.ResolveEditorRasterSize(width, height, rasterizationScale: 2.0));
    }

    [TestMethod]
    public void CompositionSessionDpi_MatchesDestinationDensity_REQ_RND_038()
    {
        var at200Zoom200Dpi = new PixelSize(7680, 4320);
        Assert.AreEqual(384f, LastMileRasterBudget.ResolveCompositionSessionDpi(PixelSize.FullHd, at200Zoom200Dpi));
        Assert.AreEqual(96f, LastMileRasterBudget.ResolveCompositionSessionDpi(PixelSize.FullHd, PixelSize.FullHd));
    }

    [TestMethod]
    public void SnapDisplayedArtboard_PreservesAspect()
    {
        (double width, double height) = LastMileRasterBudget.SnapDisplayedArtboardSize(960.4, 540.225);
        Assert.AreEqual<double>(960, width);
        Assert.AreEqual<double>(540, height);
    }

    [TestMethod]
    public void EditorRaster_ClampsToMaxEdge()
    {
        PixelSize huge = LastMileRasterBudget.ResolveEditorRasterSize(
            layoutWidthDip: 1920 * 8,
            layoutHeightDip: 1080 * 8,
            rasterizationScale: 2.0);

        Assert.AreEqual(LastMileRasterBudget.MaxEditorRasterEdge, Math.Max(huge.Width, huge.Height));
        Assert.IsGreaterThan(huge.Height, huge.Width);
        Assert.AreEqual(16.0 / 9.0, (huge.Width / (double)huge.Height), 0.01);
    }

    [TestMethod]
    public void EditorRaster_UsesUniformScaleForSquarePixels_REQ_RND_038()
    {
        PixelSize raster = LastMileRasterBudget.ResolveEditorRasterSize(1000.4, 562.725, 1.75);
        Assert.AreEqual(1000.4 / 562.725, (raster.Width / (double)raster.Height), 0.002);
    }

    [TestMethod]
    public void IntersectArtboardWithViewport_HighZoom_ReturnsVisibleCrop()
    {
        DipRect visible = LastMileRasterBudget.IntersectArtboardWithViewport(
            artboardWidthDip: 7680,
            artboardHeightDip: 4320,
            artboardXInViewport: -2490,
            artboardYInViewport: -1360,
            viewportWidthDip: 2700,
            viewportHeightDip: 1600);

        Assert.AreEqual<double>(2490, visible.X);
        Assert.AreEqual<double>(1360, visible.Y);
        Assert.AreEqual<double>(2700, visible.Width);
        Assert.AreEqual<double>(1600, visible.Height);
    }

    [TestMethod]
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

        Assert.AreEqual(new PixelSize(5400, 3200), tile.RasterSize);
        Assert.IsLessThan(15360, tile.RasterSize.Width);
        Assert.AreEqual(768f, tile.SessionDpi);
        Assert.AreEqual(675, tile.DocumentWidth, 0.01);
        Assert.AreEqual(400, tile.DocumentHeight, 0.01);
        (double sessionW, double sessionH) =
            LastMileRasterBudget.ResolveCompositionSessionSizeDip(tile.RasterSize, tile.SessionDpi);
        Assert.AreEqual(tile.DocumentWidth, sessionW, 0.01);
        Assert.AreEqual(tile.DocumentHeight, sessionH, 0.01);
        Assert.IsTrue(LastMileRasterBudget.IsOneToOnePhysical(tile.RasterSize, visible.Width, visible.Height, dpi));
        Assert.AreEqual(2490 / zoom, tile.DocumentOriginX, 0.01);
        Assert.AreEqual(1360 / zoom, tile.DocumentOriginY, 0.01);
    }

    [TestMethod]
    public void CompositionSessionSizeDip_IsPixelsTimes96OverDpi_REQ_RND_032()
    {
        (double width, double height) = LastMileRasterBudget.ResolveCompositionSessionSizeDip(
            new PixelSize(5400, 3200),
            sessionDpi: 768f);

        Assert.AreEqual(675, width, 0.01);
        Assert.AreEqual(400, height, 0.01);
        Assert.AreEqual(1920, LastMileRasterBudget.ResolveCompositionSessionSizeDip(new PixelSize(15360, 8640), 768f)
            .WidthDip, 0.01);
    }

    [TestMethod]
    public void EditorVisibleTile_FullyVisibleArtboard_MatchesFullRaster()
    {
        EditorCanvasTile tile = LastMileRasterBudget.ResolveEditorCanvasTile(
            1920,
            1080,
            new DipRect(0, 0, 1920, 1080),
            rasterizationScale: 2.0,
            PixelSize.FullHd);

        Assert.AreEqual(new PixelSize(3840, 2160), tile.RasterSize);
        Assert.AreEqual(192f, tile.SessionDpi);
        Assert.AreEqual<double>(0, tile.DocumentOriginX);
        Assert.AreEqual<double>(0, tile.OriginXDip);
        Assert.AreEqual(1920, tile.DocumentWidth, 0.01);
        Assert.AreEqual(1080, tile.DocumentHeight, 0.01);
    }
}
