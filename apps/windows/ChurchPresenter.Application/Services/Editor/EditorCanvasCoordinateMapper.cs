namespace ChurchPresenter.Services.Editor;

/// <summary>Target surface for editor canvas layout coordinates.</summary>
public enum EditorCanvasSurfaceKind
{
    /// <summary>Pasteboard canvas inside ScrollViewer content (pasteboard origin at 0,0).</summary>
    Pasteboard,

    /// <summary>Scroll client / input layer (origin below ruler gutter).</summary>
    ContentViewport,

    /// <summary>Full viewport host including ruler overlay gutter.</summary>
    Host,

    /// <summary>Artboard-local screen DIPs (presentation units × zoom).</summary>
    ArtboardLocal,
}

/// <summary>
/// Unified coordinate mapping for rulers, scroll canvas, adorners, and layer overlays.
/// All surfaces derive from <see cref="EditorViewportLayout"/> and <see cref="EditorCanvasTransform"/>.
/// </summary>
public static class EditorCanvasCoordinateMapper
{
    /// <summary>Maps the slide presentation origin (0,0) to the requested surface.</summary>
    public static (double X, double Y) MapArtboardOrigin(
        EditorViewportLayout layout,
        EditorCanvasSurfaceKind surface,
        double rulerInset = 0) =>
        surface switch
        {
            EditorCanvasSurfaceKind.Pasteboard => (
                layout.SlideOriginX * layout.Zoom,
                layout.SlideOriginY * layout.Zoom),
            EditorCanvasSurfaceKind.ContentViewport => (
                layout.ArtboardScreenX,
                layout.ArtboardScreenY),
            EditorCanvasSurfaceKind.Host => (
                rulerInset + layout.ArtboardScreenX,
                rulerInset + layout.ArtboardScreenY),
            EditorCanvasSurfaceKind.ArtboardLocal => (0, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(surface)),
        };

    /// <summary>Maps a presentation-space point to the requested surface.</summary>
    public static (double X, double Y) MapPresentationPoint(
        double presentationX,
        double presentationY,
        EditorViewportLayout layout,
        EditorCanvasSurfaceKind surface,
        double rulerInset = 0)
    {
        EditorCanvasTransform transform = layout.ToTransform();
        (double contentX, double contentY) = MapPresentationPointToContentViewport(
            presentationX,
            presentationY,
            transform);

        return surface switch
        {
            EditorCanvasSurfaceKind.ContentViewport => (contentX, contentY),
            EditorCanvasSurfaceKind.Host => (rulerInset + contentX, rulerInset + contentY),
            EditorCanvasSurfaceKind.Pasteboard => (
                (transform.SlideOriginX + presentationX) * transform.Zoom,
                (transform.SlideOriginY + presentationY) * transform.Zoom),
            EditorCanvasSurfaceKind.ArtboardLocal => (
                presentationX * transform.Zoom,
                presentationY * transform.Zoom),
            _ => throw new ArgumentOutOfRangeException(nameof(surface)),
        };
    }

    /// <summary>Maps a presentation-space axis span to host horizontal ruler coordinates.</summary>
    public static (double Left, double Width) MapPresentationSpanToHostHorizontal(
        double presentationStart,
        double presentationEnd,
        EditorViewportLayout layout,
        double rulerInset)
    {
        (double artboardLeft, _) = MapArtboardOrigin(layout, EditorCanvasSurfaceKind.Host, rulerInset);
        double leftPresentation = Math.Min(presentationStart, presentationEnd);
        double rightPresentation = Math.Max(presentationStart, presentationEnd);
        double left = artboardLeft + (leftPresentation * layout.Zoom);
        double width = Math.Max(0, rightPresentation - leftPresentation) * layout.Zoom;
        return (left, width);
    }

    /// <summary>Maps a presentation-space axis span to host vertical ruler coordinates.</summary>
    public static (double Top, double Height) MapPresentationSpanToHostVertical(
        double presentationStart,
        double presentationEnd,
        EditorViewportLayout layout,
        double rulerInset)
    {
        (_, double artboardTop) = MapArtboardOrigin(layout, EditorCanvasSurfaceKind.Host, rulerInset);
        double topPresentation = Math.Min(presentationStart, presentationEnd);
        double bottomPresentation = Math.Max(presentationStart, presentationEnd);
        double top = artboardTop + (topPresentation * layout.Zoom);
        double height = Math.Max(0, bottomPresentation - topPresentation) * layout.Zoom;
        return (top, height);
    }

    /// <summary>Maps a presentation axis coordinate to a host ruler tick position.</summary>
    public static double MapPresentationAxisToHost(
        double presentationCoord,
        double slideOrigin,
        double viewOffset,
        double zoom,
        double rulerInset) =>
        rulerInset + MapPresentationAxisToContentViewport(presentationCoord, slideOrigin, viewOffset, zoom);

    /// <summary>Maps a content-viewport axis coordinate to presentation space.</summary>
    public static double MapContentViewportAxisToPresentation(
        double contentViewportCoord,
        double slideOrigin,
        double viewOffset,
        double zoom) =>
        zoom <= 0 ? 0 : (contentViewportCoord / zoom) + viewOffset - slideOrigin;

    /// <summary>Maps a presentation axis coordinate to content-viewport space.</summary>
    public static double MapPresentationAxisToContentViewport(
        double presentationCoord,
        double slideOrigin,
        double viewOffset,
        double zoom) =>
        ((presentationCoord + slideOrigin) - viewOffset) * zoom;

    private static (double X, double Y) MapPresentationPointToContentViewport(
        double presentationX,
        double presentationY,
        EditorCanvasTransform transform)
    {
        double x = ((presentationX + transform.SlideOriginX) - transform.ViewOffsetX) * transform.Zoom;
        double y = ((presentationY + transform.SlideOriginY) - transform.ViewOffsetY) * transform.Zoom;
        return (x, y);
    }
}
