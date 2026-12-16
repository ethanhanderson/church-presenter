using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Destination-pixel last-mile raster contracts (REQ-RND-002, REQ-RND-016, REQ-RND-031–035).
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class RenderProfileLastMileTests
{
    private static readonly PixelSize FourK = new(3840, 2160);
    private static readonly PixelSize FullHd = PixelSize.FullHd;

    [TestMethod]
    public void ForStageOutput_REQ_RND_016_UsesDestinationPixelFactor1()
    {
        RenderProfile profile = RenderProfileResolver.ForStageOutput(FourK, FullHd);

        Assert.AreEqual(1, profile.VectorSupersampleFactor);
        Assert.AreEqual(profile.ContentPixelSize, profile.HybridVectorRasterSize);
        Assert.IsFalse(profile.UsesFullFrameSupersample);
    }

    [TestMethod]
    public void ForPreviewSlot_REQ_RND_016_UsesDestinationPixelFactor1()
    {
        RenderProfile profile = RenderProfileResolver.ForPreviewSlot(1920, 1080, FullHd);

        Assert.AreEqual(1, profile.VectorSupersampleFactor);
        Assert.AreEqual(new PixelSize(1920, 1080), profile.TargetPixelSize);
        Assert.AreEqual(profile.ContentPixelSize, profile.HybridVectorRasterSize);
    }

    [TestMethod]
    public void ForDeckThumbnail_StillUses2xSlotPixels()
    {
        const double logicalSlotWidth = 200;
        const double logicalSlotHeight = 112;
        const double displayScale = 1.0;

        RenderProfile profile = RenderProfileResolver.ForDeckThumbnail(
            logicalSlotWidth,
            logicalSlotHeight,
            displayScale,
            FullHd);

        PixelSize slot = RenderProfileResolver.ResolveSlotPixels(logicalSlotWidth, logicalSlotHeight, displayScale);

        Assert.AreEqual(RenderProfileConstants.ThumbnailVectorSupersampleFactor, profile.VectorSupersampleFactor);
        Assert.AreEqual(slot.Width * RenderProfileConstants.ThumbnailVectorSupersampleFactor, profile.TargetPixelSize.Width);
    }

    [TestMethod]
    public void ResolveCardRasterSize_DoublesSlotWidth()
    {
        var slot = new PixelSize(200, 112);

        PixelSize raster = RenderProfileResolver.ResolveCardRasterSize(slot, FullHd);

        Assert.AreEqual(slot.Width * RenderProfileConstants.ThumbnailVectorSupersampleFactor, raster.Width);
    }

    [TestMethod]
    public void ForEditorViewport_UsesLayoutDipsTimesRasterizationScaleOnly()
    {
        RenderProfile profile = RenderProfileResolver.ForEditorViewport(800, 450, 2.0, FullHd);

        Assert.AreEqual(new PixelSize(1600, 900), profile.TargetPixelSize);
        Assert.AreEqual(1, profile.VectorSupersampleFactor);
        Assert.AreEqual(profile.ContentPixelSize, profile.HybridVectorRasterSize);
    }

    [TestMethod]
    public void ForEditorViewport_WideHost_KeepsSlideAspect_REQ_RND_038()
    {
        RenderProfile profile = RenderProfileResolver.ForEditorViewport(
            layoutWidthDip: 2000,
            layoutHeightDip: 1000,
            rasterizationScale: 1.0,
            PixelSize.FullHd);

        double aspect = profile.TargetPixelSize.Width / (double)profile.TargetPixelSize.Height;
        Assert.AreEqual(16.0 / 9.0, aspect, 0.02);
        Assert.AreEqual(profile.ContentPixelSize, profile.TargetPixelSize);
        Assert.IsLessThanOrEqualTo(1000, profile.TargetPixelSize.Height);
    }

    [TestMethod]
    public void AC_RND_023_EditorRaster_IncludesArtboardZoomNotDocumentViewbox()
    {
        const double dpi = 2.0;
        PixelSize at100 = LastMileRasterBudget.ResolveEditorRasterSize(1920, 1080, dpi);
        PixelSize at200 = LastMileRasterBudget.ResolveEditorRasterSize(3840, 2160, dpi);

        Assert.AreEqual(new PixelSize(3840, 2160), at100);
        Assert.AreEqual(new PixelSize(7680, 4320), at200);
        Assert.AreEqual(4.0, LastMileRasterBudget.ResolveNativeSlideDensityScale(FullHd, at200));
        Assert.IsTrue(LastMileRasterBudget.IsOneToOnePhysical(at100, 1920, 1080, dpi));
        Assert.IsFalse(LastMileRasterBudget.IsOneToOnePhysical(at100, 1920, 1080, 1.0));
        Assert.AreEqual(384f, LastMileRasterBudget.ResolveCompositionSessionDpi(FullHd, at200));
    }

    [TestMethod]
    public void ForEditorViewport_MaxZoom400_On200Dpi_IsOneToOneSquare_REQ_RND_037()
    {
        const double zoom = 4.0;
        const double dpi = 2.0;
        double layoutW = 1920 * zoom;
        double layoutH = 1080 * zoom;
        RenderProfile profile = RenderProfileResolver.ForEditorViewport(layoutW, layoutH, dpi, FullHd);

        Assert.AreEqual(new PixelSize(15360, 8640), profile.TargetPixelSize);
        Assert.AreEqual(profile.ContentPixelSize, profile.TargetPixelSize);
        Assert.AreEqual(16.0 / 9.0, (profile.TargetPixelSize.Width / (double)profile.TargetPixelSize.Height), 0.0001);
        Assert.IsTrue(LastMileRasterBudget.IsOneToOnePhysical(profile.TargetPixelSize, layoutW, layoutH, dpi));
        Assert.AreEqual(768f, LastMileRasterBudget.ResolveCompositionSessionDpi(FullHd, profile.TargetPixelSize));
    }

    [TestMethod]
    public void ForExport_UsesFactor1()
    {
        RenderProfile profile = RenderProfileResolver.ForExport(FullHd);

        Assert.AreEqual(1, profile.VectorSupersampleFactor);
        Assert.AreEqual(FullHd, profile.TargetPixelSize);
        Assert.AreEqual(FullHd, profile.ContentPixelSize);
        Assert.IsFalse(profile.UseHybridVectorRasterComposite);
    }

    [TestMethod]
    public void AudienceOutput_ClampsRequestedFactor2_ToDestinationPixels()
    {
        var profile = new RenderProfile(
            RenderIntent.AudienceOutput,
            FourK,
            FourK,
            vectorSupersampleFactor: 2);

        Assert.AreEqual(1, profile.VectorSupersampleFactor);
        Assert.AreEqual(FourK, profile.HybridVectorRasterSize);
        Assert.IsFalse(profile.UsesFullFrameSupersample);
    }

    [TestMethod]
    public void Thumbnail_KeepsRequestedFactor2()
    {
        var profile = new RenderProfile(
            RenderIntent.Thumbnail,
            new PixelSize(400, 225),
            new PixelSize(400, 225),
            vectorSupersampleFactor: RenderProfileConstants.ThumbnailVectorSupersampleFactor);

        Assert.AreEqual(2, profile.VectorSupersampleFactor);
        Assert.IsTrue(profile.UsesFullFrameSupersample);
    }

    [TestMethod]
    public void UseHybridVectorRasterComposite_IsTrueForLiveOutput_ButNotExport()
    {
        RenderProfile live = RenderProfileResolver.ForLiveOutput(FourK, FullHd);
        RenderProfile export = RenderProfileResolver.ForExport(FullHd);

        Assert.IsTrue(live.UseHybridVectorRasterComposite);
        Assert.IsFalse(export.UseHybridVectorRasterComposite);
    }
}
