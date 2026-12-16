namespace ChurchPresenter.Services.Editor;

/// <summary>Resolved layout for the editor pasteboard viewport (slide-centered work area).</summary>
public sealed class EditorViewportLayout
{
    public required double ViewportWidth { get; init; }

    public required double ViewportHeight { get; init; }

    public required double SlideWidth { get; init; }

    public required double SlideHeight { get; init; }

    public required double PasteboardWidth { get; init; }

    public required double PasteboardHeight { get; init; }

    /// <summary>Pasteboard X of the slide's presentation origin (0,0).</summary>
    public required double SlideOriginX { get; init; }

    /// <summary>Pasteboard Y of the slide's presentation origin (0,0).</summary>
    public required double SlideOriginY { get; init; }

    /// <summary>Screen DIPs per pasteboard unit.</summary>
    public required double Zoom { get; init; }

    /// <summary>Pasteboard coordinate at the left edge of the viewport.</summary>
    public required double ViewOffsetX { get; init; }

    /// <summary>Pasteboard coordinate at the top edge of the viewport.</summary>
    public required double ViewOffsetY { get; init; }

    public double ArtboardScreenX => (SlideOriginX - ViewOffsetX) * Zoom;

    public double ArtboardScreenY => (SlideOriginY - ViewOffsetY) * Zoom;

    public double ArtboardScreenWidth => SlideWidth * Zoom;

    public double ArtboardScreenHeight => SlideHeight * Zoom;

    public double ArtboardScale => Zoom;

    public double PasteboardScreenX => -ViewOffsetX * Zoom;

    public double PasteboardScreenY => -ViewOffsetY * Zoom;

    public double PasteboardScreenWidth => PasteboardWidth * Zoom;

    public double PasteboardScreenHeight => PasteboardHeight * Zoom;

    public double ScrollableWidth => Math.Max(0, PasteboardWidth - ViewportWidth / Zoom);

    public double ScrollableHeight => Math.Max(0, PasteboardHeight - ViewportHeight / Zoom);

    public bool CanScrollHorizontally => ScrollableWidth > 0.5;

    public bool CanScrollVertically => ScrollableHeight > 0.5;

    public EditorCanvasTransform ToTransform() => new()
    {
        Zoom = Zoom,
        ViewOffsetX = ViewOffsetX,
        ViewOffsetY = ViewOffsetY,
        SlideOriginX = SlideOriginX,
        SlideOriginY = SlideOriginY,
    };
}

/// <summary>
/// Pasteboard viewport math for the editor canvas (zoom, pan, fit, scroll). Two-level canvas: pasteboard + artboard
/// (document px, origin top-left); uniform letterbox, never stretch (REQ-EDT-005, AUTH-030).
/// <c>screenX = (pasteboardX − ViewOffsetX) × Zoom</c>; <c>pasteboardX = presentationX + SlideOriginX</c>.
/// Ensures: no member takes or changes a document, slide, layer, or transform (I77).
/// Gap: C409 (target member names: <c>ComputeLayout</c>, <c>ZoomAtPoint</c>, <c>Pan</c>, <c>ComputeFitZoomPercent</c>).
/// </summary>
public interface IEditorCanvasViewportService
{
    double PasteboardPaddingFactor { get; }

    (double PasteboardWidth, double PasteboardHeight, double SlideOriginX, double SlideOriginY) ComputePasteboard(
        double slideWidth,
        double slideHeight);

    EditorViewportLayout CreateLayout(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double zoomPercent,
        double viewOffsetX,
        double viewOffsetY);

    (double ViewOffsetX, double ViewOffsetY) FitSlide(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double zoomPercent,
        double marginDips = 32);

    double ComputeFitZoomPercent(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double marginDips = 32);

    (double ViewOffsetX, double ViewOffsetY, double ZoomPercent) ZoomAtPoint(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double currentZoomPercent,
        double viewOffsetX,
        double viewOffsetY,
        double viewportPointX,
        double viewportPointY,
        double zoomDeltaPercent);

    (double ViewOffsetX, double ViewOffsetY, double ZoomPercent) ZoomAtPointWithMultiplier(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double currentZoomPercent,
        double viewOffsetX,
        double viewOffsetY,
        double viewportPointX,
        double viewportPointY,
        double zoomMultiplier);

    (double ViewOffsetX, double ViewOffsetY) Pan(
        double viewOffsetX,
        double viewOffsetY,
        double zoom,
        double deltaViewportX,
        double deltaViewportY);

    (double ViewOffsetX, double ViewOffsetY) ClampViewOffset(EditorViewportLayout layout);

    double PresentationToViewportAxis(double presentationCoord, double slideOrigin, double viewOffset, double zoom);

    double ViewportToPresentationAxis(double viewportCoord, double slideOrigin, double viewOffset, double zoom);
}

/// <inheritdoc />
public sealed class EditorCanvasViewportService : IEditorCanvasViewportService
{
    public const double MinZoomPercent = 10;

    public const double MaxZoomPercent = 400;

    public double PasteboardPaddingFactor => 1.0;

    /// <inheritdoc />
    public (double PasteboardWidth, double PasteboardHeight, double SlideOriginX, double SlideOriginY) ComputePasteboard(
        double slideWidth,
        double slideHeight)
    {
        if (slideWidth <= 0 || slideHeight <= 0)
            return (0, 0, 0, 0);

        double padX = slideWidth * PasteboardPaddingFactor;
        double padY = slideHeight * PasteboardPaddingFactor;
        return (slideWidth + (2 * padX), slideHeight + (2 * padY), padX, padY);
    }

    /// <inheritdoc />
    public EditorViewportLayout CreateLayout(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double zoomPercent,
        double viewOffsetX,
        double viewOffsetY)
    {
        (double pasteboardWidth, double pasteboardHeight, double slideOriginX, double slideOriginY) =
            ComputePasteboard(slideWidth, slideHeight);

        double zoom = Math.Clamp(zoomPercent, MinZoomPercent, MaxZoomPercent) / 100.0;
        var layout = new EditorViewportLayout
        {
            ViewportWidth = Math.Max(1, viewportWidth),
            ViewportHeight = Math.Max(1, viewportHeight),
            SlideWidth = slideWidth,
            SlideHeight = slideHeight,
            PasteboardWidth = pasteboardWidth,
            PasteboardHeight = pasteboardHeight,
            SlideOriginX = slideOriginX,
            SlideOriginY = slideOriginY,
            Zoom = zoom,
            ViewOffsetX = viewOffsetX,
            ViewOffsetY = viewOffsetY,
        };

        (double resolvedX, double resolvedY) = ClampViewOffset(layout);
        if (Math.Abs(resolvedX - viewOffsetX) > 0.01 || Math.Abs(resolvedY - viewOffsetY) > 0.01)
        {
            return new EditorViewportLayout
            {
                ViewportWidth = layout.ViewportWidth,
                ViewportHeight = layout.ViewportHeight,
                SlideWidth = layout.SlideWidth,
                SlideHeight = layout.SlideHeight,
                PasteboardWidth = layout.PasteboardWidth,
                PasteboardHeight = layout.PasteboardHeight,
                SlideOriginX = layout.SlideOriginX,
                SlideOriginY = layout.SlideOriginY,
                Zoom = layout.Zoom,
                ViewOffsetX = resolvedX,
                ViewOffsetY = resolvedY,
            };
        }

        return layout;
    }

    /// <inheritdoc />
    public double ComputeFitZoomPercent(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double marginDips = 32)
    {
        if (slideWidth <= 0 || slideHeight <= 0 || viewportWidth <= 0 || viewportHeight <= 0)
            return 100;

        double availableWidth = Math.Max(1, viewportWidth - (2 * marginDips));
        double availableHeight = Math.Max(1, viewportHeight - (2 * marginDips));
        double fitZoom = Math.Min(availableWidth / slideWidth, availableHeight / slideHeight) * 100;
        return Math.Clamp(fitZoom, MinZoomPercent, MaxZoomPercent);
    }

    /// <inheritdoc />
    public (double ViewOffsetX, double ViewOffsetY) FitSlide(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double zoomPercent,
        double marginDips = 32)
    {
        (double _, double _, double slideOriginX, double slideOriginY) = ComputePasteboard(slideWidth, slideHeight);
        double zoom = Math.Clamp(zoomPercent, MinZoomPercent, MaxZoomPercent) / 100.0;
        double viewOffsetX = slideOriginX - ((viewportWidth / zoom) - slideWidth) / 2.0;
        double viewOffsetY = slideOriginY - ((viewportHeight / zoom) - slideHeight) / 2.0;
        var layout = CreateLayout(viewportWidth, viewportHeight, slideWidth, slideHeight, zoomPercent, viewOffsetX, viewOffsetY);
        return (layout.ViewOffsetX, layout.ViewOffsetY);
    }

    /// <inheritdoc />
    public (double ViewOffsetX, double ViewOffsetY, double ZoomPercent) ZoomAtPoint(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double currentZoomPercent,
        double viewOffsetX,
        double viewOffsetY,
        double viewportPointX,
        double viewportPointY,
        double zoomDeltaPercent)
    {
        double oldZoom = Math.Clamp(currentZoomPercent, MinZoomPercent, MaxZoomPercent) / 100.0;
        double newZoomPercent = Math.Clamp(currentZoomPercent + zoomDeltaPercent, MinZoomPercent, MaxZoomPercent);
        double newZoom = newZoomPercent / 100.0;

        if (Math.Abs(newZoom - oldZoom) < 0.0001)
            return (viewOffsetX, viewOffsetY, currentZoomPercent);

        double pasteboardX = (viewportPointX / oldZoom) + viewOffsetX;
        double pasteboardY = (viewportPointY / oldZoom) + viewOffsetY;
        double newOffsetX = pasteboardX - (viewportPointX / newZoom);
        double newOffsetY = pasteboardY - (viewportPointY / newZoom);

        var layout = CreateLayout(
            viewportWidth,
            viewportHeight,
            slideWidth,
            slideHeight,
            newZoomPercent,
            newOffsetX,
            newOffsetY);
        return (layout.ViewOffsetX, layout.ViewOffsetY, newZoomPercent);
    }

    /// <inheritdoc />
    public (double ViewOffsetX, double ViewOffsetY, double ZoomPercent) ZoomAtPointWithMultiplier(
        double viewportWidth,
        double viewportHeight,
        double slideWidth,
        double slideHeight,
        double currentZoomPercent,
        double viewOffsetX,
        double viewOffsetY,
        double viewportPointX,
        double viewportPointY,
        double zoomMultiplier)
    {
        if (zoomMultiplier <= 0)
            return (viewOffsetX, viewOffsetY, currentZoomPercent);

        double oldZoom = Math.Clamp(currentZoomPercent, MinZoomPercent, MaxZoomPercent) / 100.0;
        double newZoomPercent = Math.Clamp(currentZoomPercent * zoomMultiplier, MinZoomPercent, MaxZoomPercent);
        double newZoom = newZoomPercent / 100.0;

        if (Math.Abs(newZoom - oldZoom) < 0.0001)
            return (viewOffsetX, viewOffsetY, currentZoomPercent);

        double pasteboardX = (viewportPointX / oldZoom) + viewOffsetX;
        double pasteboardY = (viewportPointY / oldZoom) + viewOffsetY;
        double newOffsetX = pasteboardX - (viewportPointX / newZoom);
        double newOffsetY = pasteboardY - (viewportPointY / newZoom);

        var layout = CreateLayout(
            viewportWidth,
            viewportHeight,
            slideWidth,
            slideHeight,
            newZoomPercent,
            newOffsetX,
            newOffsetY);
        return (layout.ViewOffsetX, layout.ViewOffsetY, newZoomPercent);
    }

    /// <inheritdoc />
    public (double ViewOffsetX, double ViewOffsetY) Pan(
        double viewOffsetX,
        double viewOffsetY,
        double zoom,
        double deltaViewportX,
        double deltaViewportY)
    {
        if (zoom <= 0)
            return (viewOffsetX, viewOffsetY);

        return (viewOffsetX - (deltaViewportX / zoom), viewOffsetY - (deltaViewportY / zoom));
    }

    /// <inheritdoc />
    public (double ViewOffsetX, double ViewOffsetY) ClampViewOffset(EditorViewportLayout layout)
    {
        if (layout.Zoom <= 0)
            return (layout.ViewOffsetX, layout.ViewOffsetY);

        double visibleW = layout.ViewportWidth / layout.Zoom;
        double visibleH = layout.ViewportHeight / layout.Zoom;

        double offsetX = layout.ScrollableWidth > 0.5
            ? Math.Clamp(layout.ViewOffsetX, 0, layout.ScrollableWidth)
            : layout.SlideWidth <= visibleW + 0.001
                ? layout.SlideOriginX - (visibleW - layout.SlideWidth) / 2.0
                : Math.Clamp(layout.ViewOffsetX, 0, layout.ScrollableWidth);

        double offsetY = layout.ScrollableHeight > 0.5
            ? Math.Clamp(layout.ViewOffsetY, 0, layout.ScrollableHeight)
            : layout.SlideHeight <= visibleH + 0.001
                ? layout.SlideOriginY - (visibleH - layout.SlideHeight) / 2.0
                : Math.Clamp(layout.ViewOffsetY, 0, layout.ScrollableHeight);

        return (offsetX, offsetY);
    }

    /// <inheritdoc />
    public double PresentationToViewportAxis(double presentationCoord, double slideOrigin, double viewOffset, double zoom) =>
        (presentationCoord + slideOrigin - viewOffset) * zoom;

    /// <inheritdoc />
    public double ViewportToPresentationAxis(double viewportCoord, double slideOrigin, double viewOffset, double zoom) =>
        zoom <= 0 ? 0 : (viewportCoord / zoom) + viewOffset - slideOrigin;
}
