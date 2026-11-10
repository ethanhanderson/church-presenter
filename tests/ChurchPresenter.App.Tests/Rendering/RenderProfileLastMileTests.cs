using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Destination-pixel last-mile raster contracts (REQ-RND-002, REQ-RND-016, REQ-RND-031–035).
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
public sealed class RenderProfileLastMileTests
{
    private static readonly PixelSize FourK = new(3840, 2160);
    private static readonly PixelSize FullHd = PixelSize.FullHd;

    [Fact]
    public void ForLiveOutput_AC_RND_001_REQ_RND_002_DestinationPixelsNot8K()
    {
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(FourK, FullHd);

        profile.VectorSupersampleFactor.Should().Be(RenderProfileConstants.DefaultVectorSupersampleFactor);
        profile.ContentPixelSize.Should().Be(FourK);
        profile.HybridVectorRasterSize.Should().Be(profile.ContentPixelSize);
        profile.UsesFullFrameSupersample.Should().BeFalse();
    }

    [Fact]
    public void ForStageOutput_REQ_RND_016_UsesDestinationPixelFactor1()
    {
        RenderProfile profile = RenderProfileResolver.ForStageOutput(FourK, FullHd);

        profile.VectorSupersampleFactor.Should().Be(1);
        profile.HybridVectorRasterSize.Should().Be(profile.ContentPixelSize);
        profile.UsesFullFrameSupersample.Should().BeFalse();
    }

    [Fact]
    public void ForPreviewSlot_REQ_RND_016_UsesDestinationPixelFactor1()
    {
        RenderProfile profile = RenderProfileResolver.ForPreviewSlot(1920, 1080, FullHd);

        profile.VectorSupersampleFactor.Should().Be(1);
        profile.TargetPixelSize.Should().Be(new PixelSize(1920, 1080));
        profile.HybridVectorRasterSize.Should().Be(profile.ContentPixelSize);
    }

    [Fact]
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

        profile.VectorSupersampleFactor.Should().Be(RenderProfileConstants.ThumbnailVectorSupersampleFactor);
        profile.TargetPixelSize.Width.Should().Be(slot.Width * RenderProfileConstants.ThumbnailVectorSupersampleFactor);
    }

    [Fact]
    public void ResolveCardRasterSize_DoublesSlotWidth()
    {
        var slot = new PixelSize(200, 112);

        PixelSize raster = RenderProfileResolver.ResolveCardRasterSize(slot, FullHd);

        raster.Width.Should().Be(slot.Width * RenderProfileConstants.ThumbnailVectorSupersampleFactor);
    }

    [Fact]
    public void ForEditorViewport_UsesLayoutDipsTimesRasterizationScaleOnly()
    {
        RenderProfile profile = RenderProfileResolver.ForEditorViewport(800, 450, 2.0, FullHd);

        profile.TargetPixelSize.Should().Be(new PixelSize(1600, 900));
        profile.VectorSupersampleFactor.Should().Be(1);
        profile.HybridVectorRasterSize.Should().Be(profile.ContentPixelSize);
    }

    [Fact]
    public void ForEditorViewport_WideHost_KeepsSlideAspect_REQ_RND_038()
    {
        RenderProfile profile = RenderProfileResolver.ForEditorViewport(
            layoutWidthDip: 2000,
            layoutHeightDip: 1000,
            rasterizationScale: 1.0,
            PixelSize.FullHd);

        double aspect = profile.TargetPixelSize.Width / (double)profile.TargetPixelSize.Height;
        aspect.Should().BeApproximately(16.0 / 9.0, 0.02);
        profile.TargetPixelSize.Should().Be(profile.ContentPixelSize);
        profile.TargetPixelSize.Height.Should().BeLessThanOrEqualTo(1000);
    }

    [Fact]
    public void AC_RND_023_EditorRaster_IncludesArtboardZoomNotDocumentViewbox()
    {
        const double dpi = 2.0;
        PixelSize at100 = LastMileRasterBudget.ResolveEditorRasterSize(1920, 1080, dpi);
        PixelSize at200 = LastMileRasterBudget.ResolveEditorRasterSize(3840, 2160, dpi);

        at100.Should().Be(new PixelSize(3840, 2160));
        at200.Should().Be(new PixelSize(7680, 4320));
        LastMileRasterBudget.ResolveNativeSlideDensityScale(FullHd, at200).Should().Be(4.0);
        LastMileRasterBudget.IsOneToOnePhysical(at100, 1920, 1080, dpi).Should().BeTrue();
        LastMileRasterBudget.IsOneToOnePhysical(at100, 1920, 1080, 1.0).Should().BeFalse();
        LastMileRasterBudget.ResolveCompositionSessionDpi(FullHd, at200).Should().Be(384f);
    }

    [Fact]
    public void ForEditorViewport_MaxZoom400_On200Dpi_IsOneToOneSquare_REQ_RND_037()
    {
        const double zoom = 4.0;
        const double dpi = 2.0;
        double layoutW = 1920 * zoom;
        double layoutH = 1080 * zoom;
        RenderProfile profile = RenderProfileResolver.ForEditorViewport(layoutW, layoutH, dpi, FullHd);

        profile.TargetPixelSize.Should().Be(new PixelSize(15360, 8640));
        profile.TargetPixelSize.Should().Be(profile.ContentPixelSize);
        (profile.TargetPixelSize.Width / (double)profile.TargetPixelSize.Height)
            .Should().BeApproximately(16.0 / 9.0, 0.0001);
        LastMileRasterBudget.IsOneToOnePhysical(profile.TargetPixelSize, layoutW, layoutH, dpi).Should().BeTrue();
        LastMileRasterBudget.ResolveCompositionSessionDpi(FullHd, profile.TargetPixelSize).Should().Be(768f);
    }

    [Fact]
    public void ForExport_UsesFactor1()
    {
        RenderProfile profile = RenderProfileResolver.ForExport(FullHd);

        profile.VectorSupersampleFactor.Should().Be(1);
        profile.TargetPixelSize.Should().Be(FullHd);
        profile.ContentPixelSize.Should().Be(FullHd);
        profile.UseHybridVectorRasterComposite.Should().BeFalse();
    }

    [Fact]
    public void DefaultConstructor_UsesDefaultVectorSupersampleFactor1()
    {
        var profile = new RenderProfile(RenderIntent.AudienceOutput, FourK, FourK);

        profile.VectorSupersampleFactor.Should().Be(RenderProfileConstants.DefaultVectorSupersampleFactor);
        profile.VectorSupersampleFactor.Should().Be(1);
    }

    [Fact]
    public void AudienceOutput_ClampsRequestedFactor2_ToDestinationPixels()
    {
        var profile = new RenderProfile(
            RenderIntent.AudienceOutput,
            FourK,
            FourK,
            vectorSupersampleFactor: 2);

        profile.VectorSupersampleFactor.Should().Be(1);
        profile.HybridVectorRasterSize.Should().Be(FourK);
        profile.UsesFullFrameSupersample.Should().BeFalse();
    }

    [Fact]
    public void Preview_ClampsRequestedFactor2_ToDestinationPixels()
    {
        var profile = new RenderProfile(
            RenderIntent.Preview,
            new PixelSize(1920, 1080),
            new PixelSize(1920, 1080),
            vectorSupersampleFactor: 2);

        profile.VectorSupersampleFactor.Should().Be(1);
        profile.UsesFullFrameSupersample.Should().BeFalse();
    }

    [Fact]
    public void Thumbnail_KeepsRequestedFactor2()
    {
        var profile = new RenderProfile(
            RenderIntent.Thumbnail,
            new PixelSize(400, 225),
            new PixelSize(400, 225),
            vectorSupersampleFactor: RenderProfileConstants.ThumbnailVectorSupersampleFactor);

        profile.VectorSupersampleFactor.Should().Be(2);
        profile.UsesFullFrameSupersample.Should().BeTrue();
    }

    [Fact]
    public void UseHybridVectorRasterComposite_IsTrueForLiveOutput_ButNotExport()
    {
        RenderProfile live = RenderProfileResolver.ForLiveOutput(FourK, FullHd);
        RenderProfile export = RenderProfileResolver.ForExport(FullHd);

        live.UseHybridVectorRasterComposite.Should().BeTrue();
        export.UseHybridVectorRasterComposite.Should().BeFalse();
    }
}
