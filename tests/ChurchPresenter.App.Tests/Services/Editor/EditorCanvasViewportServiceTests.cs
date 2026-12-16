using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class EditorCanvasViewportServiceTests
{
    [TestMethod]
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

        Assert.AreEqual<double>(960, layout.ArtboardScreenWidth);
        Assert.AreEqual<double>(540, layout.ArtboardScreenHeight);
        Assert.AreEqual(16.0 / 9.0, (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight), 0.0001);
    }

    [TestMethod]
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
        Assert.AreEqual(Math.Min(widthFit, heightFit), zoom, 0.01);
        Assert.IsLessThan(widthFit, zoom);
    }

    [TestMethod]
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

        Assert.AreEqual(16.0 / 9.0, (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight), 0.0001);
        Assert.IsLessThan(1200, layout.ArtboardScreenWidth);
        Assert.IsLessThan(900, layout.ArtboardScreenHeight);
    }

    [TestMethod]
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

        Assert.AreEqual(16.0 / 9.0, (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight), 0.0001);
        Assert.AreEqual(layout.ArtboardScreenX, x);
        Assert.AreEqual(layout.ArtboardScreenY, y);
    }

    [TestMethod]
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

        Assert.IsLessThan(viewportWidth, layout.ArtboardScreenX);
        Assert.IsGreaterThan(0, (layout.ArtboardScreenX + layout.ArtboardScreenWidth));
        Assert.IsLessThan(viewportHeight, layout.ArtboardScreenY);
        Assert.IsGreaterThan(0, (layout.ArtboardScreenY + layout.ArtboardScreenHeight));
        Assert.AreEqual(16.0 / 9.0, (layout.ArtboardScreenWidth / layout.ArtboardScreenHeight), 0.0001);
    }
}
