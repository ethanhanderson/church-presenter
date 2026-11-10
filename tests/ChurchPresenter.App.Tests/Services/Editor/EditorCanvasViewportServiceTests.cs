using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor")]
public sealed class EditorCanvasViewportServiceTests
{
    [Fact]
    public void CreateLayout_ArtboardScreenSize_MatchesSlideAspect_REQ_RND_038()
    {
        var service = new EditorCanvasViewportService();
        EditorViewportLayout layout = service.CreateLayout(
            viewportWidth: 2400,
            viewportHeight: 1100,
            slideWidth: 1920,
            slideHeight: 1080,
            zoomPercent: 50,
            viewOffsetX: 0,
            viewOffsetY: 0);

        layout.ArtboardScreenWidth.Should().Be(960);
        layout.ArtboardScreenHeight.Should().Be(540);
        (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight).Should().BeApproximately(16.0 / 9.0, 0.0001);
    }

    [Fact]
    public void ComputeFitZoomPercent_UsesUniformFit_NotWidthOnly()
    {
        var service = new EditorCanvasViewportService();
        double zoom = service.ComputeFitZoomPercent(
            viewportWidth: 2400,
            viewportHeight: 900,
            slideWidth: 1920,
            slideHeight: 1080);

        double widthFit = (2400 - 64) / 1920.0 * 100;
        double heightFit = (900 - 64) / 1080.0 * 100;
        zoom.Should().BeApproximately(Math.Min(widthFit, heightFit), 0.01);
        zoom.Should().BeLessThan(widthFit);
    }

    [Fact]
    public void ComputeFitZoomPercent_TallViewport_KeepsSlideAspect_REQ_RND_038()
    {
        var service = new EditorCanvasViewportService();
        double zoomPercent = service.ComputeFitZoomPercent(
            viewportWidth: 1200,
            viewportHeight: 900,
            slideWidth: 1920,
            slideHeight: 1080);
        EditorViewportLayout layout = service.CreateLayout(
            viewportWidth: 1200,
            viewportHeight: 900,
            slideWidth: 1920,
            slideHeight: 1080,
            zoomPercent,
            viewOffsetX: 0,
            viewOffsetY: 0);

        (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight).Should().BeApproximately(16.0 / 9.0, 0.0001);
        layout.ArtboardScreenWidth.Should().BeLessThan(1200);
        layout.ArtboardScreenHeight.Should().BeLessThan(900);
    }

    [Fact]
    public void MapArtboardOrigin_ContentViewport_UsesSlideTimesZoomNotHostSize()
    {
        var service = new EditorCanvasViewportService();
        EditorViewportLayout layout = service.CreateLayout(
            viewportWidth: 1200,
            viewportHeight: 900,
            slideWidth: 1920,
            slideHeight: 1080,
            zoomPercent: 50,
            viewOffsetX: 0,
            viewOffsetY: 0);
        (double x, double y) = EditorCanvasCoordinateMapper.MapArtboardOrigin(
            layout,
            EditorCanvasSurfaceKind.ContentViewport);

        (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight).Should().BeApproximately(16.0 / 9.0, 0.0001);
        x.Should().Be(layout.ArtboardScreenX);
        y.Should().Be(layout.ArtboardScreenY);
    }

    [Fact]
    public void FitSlide_AtMaxZoom_ArtboardIntersectsViewport_REQ_RND_037()
    {
        var service = new EditorCanvasViewportService();
        const double viewportWidth = 1200;
        const double viewportHeight = 800;
        (double offsetX, double offsetY) = service.FitSlide(
            viewportWidth,
            viewportHeight,
            slideWidth: 1920,
            slideHeight: 1080,
            zoomPercent: EditorCanvasViewportService.MaxZoomPercent);
        EditorViewportLayout layout = service.CreateLayout(
            viewportWidth,
            viewportHeight,
            slideWidth: 1920,
            slideHeight: 1080,
            zoomPercent: EditorCanvasViewportService.MaxZoomPercent,
            viewOffsetX: offsetX,
            viewOffsetY: offsetY);

        layout.ArtboardScreenX.Should().BeLessThan(viewportWidth);
        (layout.ArtboardScreenX + layout.ArtboardScreenWidth).Should().BeGreaterThan(0);
        layout.ArtboardScreenY.Should().BeLessThan(viewportHeight);
        (layout.ArtboardScreenY + layout.ArtboardScreenHeight).Should().BeGreaterThan(0);
        (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight).Should().BeApproximately(16.0 / 9.0, 0.0001);
    }
}
