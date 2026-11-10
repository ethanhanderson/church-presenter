namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Host-neutral last-mile raster budgets (REQ-RND-016, AC-RND-001, AC-RND-018).
/// Destination-pixel rasters stay at <see cref="RenderProfile.ContentPixelSize"/>; full-frame
/// 2× SSAA of a 4K IMAG slot is four times the BGRA working set and is prohibited for live intents.
/// </summary>
public static class LastMileRasterBudget
{
    /// <summary>Uncompressed BGRA bytes per pixel.</summary>
    public const int BgraBytesPerPixel = 4;

    /// <summary>Canonical 16:9 4K audience slot used by AC-RND-001 / AC-RND-018.</summary>
    public static PixelSize FourK { get; } = new(3840, 2160);

    /// <summary>Prohibited 2× supersample of <see cref="FourK"/> (7680×4320).</summary>
    public static PixelSize FourKSupersample2x { get; } = new(7680, 4320);

    /// <summary>BGRA bytes for a 3840×2160 destination surface (33,177,600).</summary>
    public const long FourKBgraBytes = 3840L * 2160L * BgraBytesPerPixel;

    /// <summary>BGRA bytes for a prohibited 7680×4320 supersample (132,710,400 = 4× destination).</summary>
    public const long FourKSupersample2xBgraBytes = 7680L * 4320L * BgraBytesPerPixel;

    /// <summary>Pixel-count ratio of 2× full-frame SSAA versus destination (always 4 for uniform scale).</summary>
    public const int UniformSupersample2xPixelRatio = 4;

    /// <summary>Uncompressed BGRA bytes for <paramref name="size"/>.</summary>
    public static long BgraBytes(PixelSize size) => size.PixelCount * BgraBytesPerPixel;

    /// <summary>True when <paramref name="intent"/> must raster at destination pixels (no full-frame SSAA).</summary>
    public static bool ForcesDestinationPixelRaster(RenderIntent intent) =>
        intent is RenderIntent.AudienceOutput or RenderIntent.StagePreview or RenderIntent.Preview;

    /// <summary>
    /// True when a full-frame offscreen pass larger than <see cref="RenderProfile.ContentPixelSize"/>
    /// is allowed. Thumbnail MAY; explicit benchmark/export jobs MAY when they request factor &gt; 1.
    /// </summary>
    public static bool AllowsFullFrameSupersample(RenderIntent intent) =>
        !ForcesDestinationPixelRaster(intent);

    /// <summary>
    /// Maximum offscreen vector raster for this profile. Live audience/stage/preview always return
    /// <see cref="RenderProfile.ContentPixelSize"/> even if a caller requested factor 2.
    /// </summary>
    public static PixelSize MaxOffscreenVectorSize(RenderProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return ForcesDestinationPixelRaster(profile.Intent)
            ? profile.ContentPixelSize
            : profile.HybridVectorRasterSize;
    }

    /// <summary>
    /// True when <paramref name="allocated"/> is larger than the destination content area.
    /// The slot <see cref="RenderProfile.TargetPixelSize"/> framebuffer is allowed; this flags
    /// extra supersample/isolation targets, not the letterboxed slot itself.
    /// </summary>
    public static bool ExceedsDestinationContent(PixelSize allocated, PixelSize contentPixelSize) =>
        allocated.Width > contentPixelSize.Width || allocated.Height > contentPixelSize.Height;

    /// <summary>
    /// Direct3D 11 maximum 2D texture edge. Visible editor tiles stay well under this; it is a
    /// safety clamp if a host still asks for a full zoomed artboard.
    /// </summary>
    public const int Direct3D11MaxTextureEdge = 16384;

    /// <summary>
    /// Largest editor/reflow composition edge (REQ-RND-037). Visible-tile rasters are viewport × DPI
    /// so Figma-style zoom never allocates a 15360-wide full artboard. Clamp is uniform.
    /// </summary>
    public const int MaxEditorRasterEdge = Direct3D11MaxTextureEdge;

    /// <summary>Win2D/Direct2D identity DPI (1 DIP = 1 pixel).</summary>
    public const float DefaultCompositionDpi = 96f;

    /// <summary>
    /// On-screen artboard size with Uniform letterbox (slide aspect fitted into the host).
    /// Zoom is already included when <paramref name="viewWidthDip"/> is the artboard screen width.
    /// Do not bitmap-stretch this rectangle with a Viewbox (REQ-RND-037, REQ-RND-038).
    /// </summary>
    public static (double WidthDip, double HeightDip) ResolveDisplayedArtboardSize(
        PixelSize sceneNativeSize,
        double viewWidthDip,
        double viewHeightDip)
    {
        double viewW = Math.Max(1e-6, viewWidthDip);
        double viewH = Math.Max(1e-6, viewHeightDip);
        if (sceneNativeSize.Width <= 0 || sceneNativeSize.Height <= 0)
            return (Math.Max(1, viewW), Math.Max(1, viewH));

        double fit = Math.Min(viewW / sceneNativeSize.Width, viewH / sceneNativeSize.Height);
        return (sceneNativeSize.Width * fit, sceneNativeSize.Height * fit);
    }

    /// <summary>
    /// Uniform-fitted artboard plus the offsets that center it in the host (Figma/Sketch pasteboard
    /// letterbox). Hosts position the composition visual with these offsets instead of a Viewbox.
    /// </summary>
    public static (double WidthDip, double HeightDip, double OffsetX, double OffsetY) ResolveDisplayedArtboardLetterbox(
        PixelSize sceneNativeSize,
        double viewWidthDip,
        double viewHeightDip)
    {
        (double width, double height) = ResolveDisplayedArtboardSize(sceneNativeSize, viewWidthDip, viewHeightDip);
        double viewW = Math.Max(1, viewWidthDip);
        double viewH = Math.Max(1, viewHeightDip);
        return (width, height, (viewW - width) / 2.0, (viewH - height) / 2.0);
    }

    /// <summary>
    /// Snaps a Uniform-fitted artboard to whole DIPs without changing aspect by more than one pixel
    /// so selection outlines and the raster share one origin (REQ-EDT-021).
    /// </summary>
    public static (double WidthDip, double HeightDip) SnapDisplayedArtboardSize(double widthDip, double heightDip)
    {
        double width = Math.Max(1, widthDip);
        double height = Math.Max(1, heightDip);
        double snappedWidth = Math.Max(1, Math.Round(width));
        double snappedHeight = Math.Max(1, Math.Round(snappedWidth * (height / width)));
        return (snappedWidth, snappedHeight);
    }

    /// <summary>
    /// Editor last-mile pixels: displayed artboard DIPs × rasterization scale, clamped to
    /// <see cref="MaxEditorRasterEdge"/> (REQ-RND-037, AC-RND-023).
    /// </summary>
    public static PixelSize ResolveEditorRasterSize(
        double layoutWidthDip,
        double layoutHeightDip,
        double rasterizationScale)
    {
        double scale = rasterizationScale > 0 ? rasterizationScale : 1.0;
        double widthDip = Math.Max(1, layoutWidthDip);
        double heightDip = Math.Max(1, layoutHeightDip);
        int width = Math.Max(1, (int)Math.Round(widthDip * scale));
        int height = Math.Max(1, (int)Math.Round(width * (heightDip / widthDip)));
        return ClampMaxEdge(new PixelSize(width, height), MaxEditorRasterEdge);
    }

    /// <summary>
    /// Uniform DIP scale that maps a surface sized in pixels onto the on-screen artboard.
    /// Combined with monitor DPI this is 1.0 physical (square pixels) whenever the surface is 1:1.
    /// </summary>
    public static float ResolveLayoutToSurfaceScale(double layoutWidthDip, int surfaceWidthPx)
    {
        float surfaceW = Math.Max(1, surfaceWidthPx);
        return (float)(Math.Max(1, layoutWidthDip) / surfaceW);
    }

    /// <summary>
    /// Document-to-pixel scale for a native-slide-canvas pass. Uses the destination raster, not
    /// monitor DPI alone, so zoom is included when the layout DIP is the on-screen artboard.
    /// </summary>
    public static double ResolveNativeSlideDensityScale(PixelSize sceneNativeSize, PixelSize rasterSize)
    {
        if (sceneNativeSize.Width <= 0)
            return 1.0;
        return rasterSize.Width / (double)sceneNativeSize.Width;
    }

    /// <summary>
    /// Win2D composition-session DPI so document slide units rasterize at destination pixels
    /// (REQ-RND-032 option b, REQ-RND-038). <c>96 × rasterWidth / sceneWidth</c> when the surface
    /// is the full slide. Prefer <see cref="ResolveCompositionSessionDpi(double,double)"/> for tiles.
    /// </summary>
    public static float ResolveCompositionSessionDpi(PixelSize sceneNativeSize, PixelSize rasterSize)
    {
        double density = ResolveNativeSlideDensityScale(sceneNativeSize, rasterSize);
        if (density <= 0 || double.IsNaN(density) || double.IsInfinity(density))
            return DefaultCompositionDpi;
        return (float)(DefaultCompositionDpi * density);
    }

    /// <summary>
    /// Session DPI for a visible editor tile: <c>96 × zoom × rasterizationScale</c>. Zoom is
    /// artboard DIP / scene width. Independent of tile pixel size so a cropped 400% view still
    /// tessellates vectors at zoom density (Figma canvas tiles).
    /// </summary>
    public static float ResolveCompositionSessionDpi(double zoom, double rasterizationScale)
    {
        double density = Math.Max(1e-6, zoom) * (rasterizationScale > 0 ? rasterizationScale : 1.0);
        if (double.IsNaN(density) || double.IsInfinity(density))
            return DefaultCompositionDpi;
        return (float)(DefaultCompositionDpi * density);
    }

    /// <summary>
    /// Intersection of the zoomed artboard with the host viewport, in artboard-local DIPs.
    /// Negative artboard origin (high zoom) yields a crop whose size is the visible viewport.
    /// </summary>
    public static DipRect IntersectArtboardWithViewport(
        double artboardWidthDip,
        double artboardHeightDip,
        double artboardXInViewport,
        double artboardYInViewport,
        double viewportWidthDip,
        double viewportHeightDip)
    {
        double artboardW = Math.Max(1, artboardWidthDip);
        double artboardH = Math.Max(1, artboardHeightDip);
        double viewW = Math.Max(1, viewportWidthDip);
        double viewH = Math.Max(1, viewportHeightDip);
        double left = Math.Max(0, artboardXInViewport);
        double top = Math.Max(0, artboardYInViewport);
        double right = Math.Min(viewW, artboardXInViewport + artboardW);
        double bottom = Math.Min(viewH, artboardYInViewport + artboardH);
        double width = right - left;
        double height = bottom - top;
        if (width < 1 || height < 1)
            return new DipRect(0, 0, artboardW, artboardH);

        double originX = Math.Max(0, Math.Floor(left - artboardXInViewport));
        double originY = Math.Max(0, Math.Floor(top - artboardYInViewport));
        double tileW = Math.Min(artboardW - originX, Math.Ceiling(width));
        double tileH = Math.Min(artboardH - originY, Math.Ceiling(height));
        return new DipRect(originX, originY, Math.Max(1, tileW), Math.Max(1, tileH));
    }

    /// <summary>
    /// Visible Figma-style editor tile: raster = visible DIP × DPI (square pixels), session DPI =
    /// zoom × DPI so vectors tessellate at the pixels the operator is looking at (REQ-RND-037).
    /// </summary>
    public static EditorCanvasTile ResolveEditorCanvasTile(
        double artboardWidthDip,
        double artboardHeightDip,
        DipRect visible,
        double rasterizationScale,
        PixelSize sceneNative)
    {
        double artboardW = Math.Max(1, artboardWidthDip);
        double visW = Math.Max(1, visible.Width);
        double visH = Math.Max(1, visible.Height);
        PixelSize raster = ResolveEditorRasterSize(visW, visH, rasterizationScale);
        double zoom = sceneNative.Width > 0 ? artboardW / sceneNative.Width : 1.0;
        float sessionDpi = ResolveCompositionSessionDpi(zoom, rasterizationScale);
        double documentOriginX = zoom > 0 ? visible.X / zoom : 0;
        double documentOriginY = zoom > 0 ? visible.Y / zoom : 0;
        double documentWidth = zoom > 0 ? visW / zoom : visW;
        double documentHeight = zoom > 0 ? visH / zoom : visH;
        return new EditorCanvasTile(
            visible.X,
            visible.Y,
            visW,
            visH,
            raster,
            sessionDpi,
            documentOriginX,
            documentOriginY,
            documentWidth,
            documentHeight);
    }

    /// <summary>
    /// Drawing-session DIP size for a composition surface after <c>SetDpi</c>:
    /// <c>pixels × 96 / dpi</c>. Win2D <c>CreateDrawingSession(surface, rect, dpi)</c> takes the
    /// Rect in <b>pixels</b> (the surface size); session coordinates are then document DIPs.
    /// </summary>
    public static (double WidthDip, double HeightDip) ResolveCompositionSessionSizeDip(
        PixelSize rasterSize,
        float sessionDpi)
    {
        double dpi = sessionDpi > 0 ? sessionDpi : DefaultCompositionDpi;
        return (
            rasterSize.Width * DefaultCompositionDpi / dpi,
            rasterSize.Height * DefaultCompositionDpi / dpi);
    }

    /// <summary>
    /// Screen-space hairline in DIPs (Figma/Sketch selection chrome): one physical pixel.
    /// Object strokes stay in document units; adorners must not thicken with zoom.
    /// </summary>
    public static double ResolveScreenSpaceHairlineDip(double rasterizationScale)
    {
        double scale = rasterizationScale > 0 ? rasterizationScale : 1.0;
        return 1.0 / scale;
    }

    /// <summary>
    /// Local DIP cell size for host XAML transparency paper. Do not multiply by display
    /// rasterization scale. Divide by parent Viewbox (or similar) <paramref name="visualScale"/>
    /// so cells stay <paramref name="logicalCellDip"/> on screen (REQ-RND-040, AC-RND-027).
    /// </summary>
    public static int ResolveHostPaperCellDip(int logicalCellDip, double visualScale)
    {
        int logical = Math.Max(1, logicalCellDip);
        double viewScale = visualScale > 1e-3 ? visualScale : 1.0;
        int cell = (int)Math.Round(logical / viewScale, MidpointRounding.AwayFromZero);
        return Math.Clamp(cell, 2, 256);
    }

    /// <summary>
    /// Checkerboard cell in a Win2D session: physical tile size converted to session DIPs so cells
    /// stay square and a constant on-screen size as zoom changes session DPI (REQ-RND-038).
    /// </summary>
    public static int ResolveCheckerboardSessionCellDip(int physicalCellPx, float sessionDpi)
    {
        int pixels = Math.Max(1, physicalCellPx);
        double dpi = sessionDpi > 0 ? sessionDpi : DefaultCompositionDpi;
        int cell = (int)Math.Round(pixels * DefaultCompositionDpi / dpi, MidpointRounding.AwayFromZero);
        return Math.Clamp(cell, 1, 256);
    }

    /// <summary>
    /// True when a composition surface already matches the visual's physical pixels, so the brush
    /// can use nearest-neighbor 1:1 instead of linear upscaling.
    /// </summary>
    public static bool IsOneToOnePhysical(
        PixelSize surfacePixels,
        double visualWidthDip,
        double visualHeightDip,
        double rasterizationScale)
    {
        double scale = rasterizationScale > 0 ? rasterizationScale : 1.0;
        int physicalWidth = Math.Max(1, (int)Math.Round(visualWidthDip * scale));
        int physicalHeight = Math.Max(1, (int)Math.Round(visualHeightDip * scale));
        return Math.Abs(surfacePixels.Width - physicalWidth) <= 1
            && Math.Abs(surfacePixels.Height - physicalHeight) <= 1;
    }

    /// <summary>Uniformly shrinks <paramref name="size"/> so neither edge exceeds <paramref name="maxEdge"/>.</summary>
    public static PixelSize ClampMaxEdge(PixelSize size, int maxEdge)
    {
        int width = Math.Max(1, size.Width);
        int height = Math.Max(1, size.Height);
        int limit = Math.Max(1, maxEdge);
        int edge = Math.Max(width, height);
        if (edge <= limit)
            return new PixelSize(width, height);

        double factor = limit / (double)edge;
        return new PixelSize(
            Math.Max(1, (int)Math.Round(width * factor)),
            Math.Max(1, (int)Math.Round(height * factor)));
    }

    /// <summary>
    /// Throws when a live intent would allocate an offscreen target larger than destination content
    /// (AC-RND-018). Thumbnails with supersample enabled skip the check.
    /// </summary>
    public static void EnsureOffscreenWithinDestination(
        RenderIntent intent,
        PixelSize allocated,
        PixelSize contentPixelSize,
        bool useVectorSupersamplePass)
    {
        if (useVectorSupersamplePass && AllowsFullFrameSupersample(intent))
            return;

        if (ForcesDestinationPixelRaster(intent) && ExceedsDestinationContent(allocated, contentPixelSize))
        {
            throw new InvalidOperationException(
                $"Last-mile raster for {intent} allocated {allocated.Width}×{allocated.Height}, " +
                $"which exceeds destination ContentPixelSize {contentPixelSize.Width}×{contentPixelSize.Height} (REQ-RND-016, AC-RND-018).");
        }
    }
}

/// <summary>Axis-aligned rectangle in layout DIPs (host-neutral; no WinUI types).</summary>
public readonly record struct DipRect(double X, double Y, double Width, double Height);

/// <summary>
/// Visible editor canvas tile: the intersection of the zoomed artboard with the host viewport,
/// rasterized at display density so vectors tessellate like Figma canvas tiles (REQ-RND-037).
/// </summary>
public readonly record struct EditorCanvasTile(
    double OriginXDip,
    double OriginYDip,
    double WidthDip,
    double HeightDip,
    PixelSize RasterSize,
    float SessionDpi,
    double DocumentOriginX,
    double DocumentOriginY,
    double DocumentWidth,
    double DocumentHeight);
