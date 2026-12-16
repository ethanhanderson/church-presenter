#nullable enable

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls;
using ChurchPresenter.Hosting;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;

using System.Numerics;

using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// The single canonical Win2D rasterizer for a <see cref="SlideScene"/>. Live audience/stage
/// output rasterizes vectors and text at destination pixels (<see cref="RenderProfile.TargetPixelSize"/>)
/// with Direct2D antialiasing — not via a full-frame 2× offscreen pass scaled down into the slot.
/// Draws the retained scene graph through <see cref="SlideSceneFitter"/> presentation-fit transforms
/// onto a composition drawing surface and exposes it as a <see cref="CompositionSurfaceBrush"/>.
/// Video and live-input layers are composited separately; this renderer handles background
/// color/gradient/image plus Text, Shape, Vector, image Media, and Group nodes.
/// </summary>
public sealed class SceneSurfaceRenderer
{
    private readonly GpuDeviceContext _device;
    private readonly CompositionSurfacePool _surfacePool;
    private readonly SceneDisplayListCache _displayLists = new();
    private static readonly SceneTextLayoutCache SharedTextLayoutCache = new();

    private readonly SceneTextLayoutCache _textLayoutCache = new();

    /// <summary>Initializes a scene renderer over a shared GPU device context.</summary>
    public SceneSurfaceRenderer(GpuDeviceContext device)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _surfacePool = new CompositionSurfacePool(_device);
    }

    /// <summary>Clears cached drawing surfaces and text layouts after GPU device replacement.</summary>
    public void ClearDeviceCaches()
    {
        _surfacePool.Clear();
        _textLayoutCache.Clear();
        SharedTextLayoutCache.Clear();
        _displayLists.Clear();
    }

    /// <summary>
    /// Renders a slide at native presentation coordinates in a layout-sized canvas (editor slide
    /// canvas parity). Raster density is <paramref name="rasterizationScale"/> ×
    /// <paramref name="supersampleFactor"/> relative to document size. Prefer the
    /// <see cref="RenderProfile"/> overload so zoom is included via on-screen artboard DIPs.
    /// </summary>
    public CompositionSurfaceBrush RenderSceneToBrushNativeSlideCanvas(
        SlideScene scene,
        SpriteVisual targetVisual,
        Vector2 layoutSizeDip,
        double rasterizationScale,
        int supersampleFactor = 1,
        ISceneImageSource? images = null,
        SceneDrawOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(targetVisual);
        options = NormalizeOptions(options);
        supersampleFactor = Math.Max(1, supersampleFactor);
        rasterizationScale = Math.Max(1e-3, rasterizationScale);

        double densityScale = rasterizationScale * supersampleFactor;
        PixelSize rasterSize = LastMileRasterBudget.ResolveEditorRasterSize(
            scene.RenderSize.Width,
            scene.RenderSize.Height,
            densityScale);
        return RenderNativeSlideCanvasCore(
            scene,
            targetVisual,
            layoutSizeDip,
            rasterSize,
            densityScale,
            rasterizationScale,
            images,
            options,
            tile: LastMileRasterBudget.ResolveEditorCanvasTile(
                layoutSizeDip.X,
                layoutSizeDip.Y,
                new DipRect(0, 0, layoutSizeDip.X, layoutSizeDip.Y),
                rasterizationScale,
                scene.RenderSize));
    }

    /// <summary>
    /// Renders a slide in native presentation coordinates, uniformly scaled and centered into
    /// <paramref name="displayPixelSize"/> (output slot / preview parity). Letterboxing is baked
    /// into the raster; the brush maps 1:1 to the slot visual when pixel sizes match (REQ-RND-032).
    /// </summary>
    public CompositionSurfaceBrush RenderSceneToBrushPresentationFit(
        SlideScene scene,
        SpriteVisual targetVisual,
        PixelSize displayPixelSize,
        Vector2 displayVisualSize,
        int supersampleFactor,
        ISceneImageSource? images = null,
        SceneDrawOptions options = default) =>
        RenderSceneToBrushPresentationFitCore(
            scene,
            targetVisual,
            displayPixelSize,
            displayVisualSize,
            supersampleFactor,
            images,
            options,
            displayLists: null);

    private CompositionSurfaceBrush RenderSceneToBrushPresentationFitCore(
        SlideScene scene,
        SpriteVisual targetVisual,
        PixelSize displayPixelSize,
        Vector2 displayVisualSize,
        int supersampleFactor,
        ISceneImageSource? images,
        SceneDrawOptions options,
        SceneDisplayListCache? displayLists)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(targetVisual);
        options = NormalizeOptions(options);
        supersampleFactor = Math.Max(1, supersampleFactor);

        var rasterSize = new PixelSize(
            Math.Max(1, displayPixelSize.Width * supersampleFactor),
            Math.Max(1, displayPixelSize.Height * supersampleFactor));

        CompositionDrawingSurface surface = _surfacePool.Acquire(
            targetVisual,
            new Size(rasterSize.Width, rasterSize.Height));

        using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(surface))
        {
            ConfigureDrawingSession(session, options);
            DrawPresentationFitSceneCore(session, scene, rasterSize, images, options, displayLists);
        }

        CompositionSurfaceBrush brush = _device.Compositor.CreateSurfaceBrush(surface);
        ConfigureCompositionSurfaceBrush(brush, rasterSize, displayVisualSize, rasterizationScale: 1.0);
        targetVisual.Brush = brush;
        targetVisual.Size = displayVisualSize;
        return brush;
    }

    /// <summary>
    /// Profile-driven presentation-fit raster for live output, preview sharpen, and thumbnails.
    /// Live intents always allocate the outer surface at <see cref="RenderProfile.TargetPixelSize"/>.
    /// </summary>
    public CompositionSurfaceBrush RenderSceneToBrushPresentationFit(
        SlideScene scene,
        SpriteVisual targetVisual,
        Vector2 displayVisualSizeDip,
        RenderProfile profile,
        ISceneImageSource? images = null,
        SceneDrawOptions? options = null)
    {
        SceneDrawOptions resolved = options ?? SceneDrawOptionsFactory.ForLiveOutput(profile, scene.RenderSize);
        LastMileRasterBudget.EnsureOffscreenWithinDestination(
            profile.Intent,
            resolved.VectorOutputSize ?? profile.ContentPixelSize,
            profile.ContentPixelSize,
            resolved.UseVectorSupersamplePass);
        // Outer surface is always TargetPixelSize. Thumbnail 2× is already baked into that size;
        // extra SSAA is an inner pass gated by UseVectorSupersamplePass, never an 8K outer surface.
        return RenderSceneToBrushPresentationFitCore(
            scene,
            targetVisual,
            profile.TargetPixelSize,
            displayVisualSizeDip,
            supersampleFactor: 1,
            images,
            resolved,
            displayLists: LastMileRasterBudget.ForcesDestinationPixelRaster(profile.Intent) ? _displayLists : null);
    }

    /// <summary>
    /// Live-output raster into a surface of the shared cache (I159): draws into <paramref name="hold"/> only when no other screen drew it, then makes this screen's
    /// brush over it and sets the brush on <paramref name="targetVisual"/>. The brush is stored in <see cref="SurfaceHold.Brush"/>.
    /// Requires: <paramref name="hold"/> was acquired at <c>profile.TargetPixelSize</c>.
    /// Ensures: when drawing throws, the hold is released (the exception is rethrown), so the next holder draws again.
    /// </summary>
    internal CompositionSurfaceBrush RenderLiveToSharedSurface(
        SharedSurfaceCache cache,
        SurfaceHold hold,
        SlideScene scene,
        SpriteVisual targetVisual,
        Vector2 displayVisualSizeDip,
        RenderProfile profile,
        ISceneImageSource? images,
        SceneDrawOptions? options)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(targetVisual);
        SceneDrawOptions resolved = NormalizeOptions(options ?? SceneDrawOptionsFactory.ForLiveOutput(profile, scene.RenderSize));
        LastMileRasterBudget.EnsureOffscreenWithinDestination(
            profile.Intent,
            resolved.VectorOutputSize ?? profile.ContentPixelSize,
            profile.ContentPixelSize,
            resolved.UseVectorSupersamplePass);
        PixelSize rasterSize = profile.TargetPixelSize;
        try
        {
            if (hold.NeedsDraw)
            {
                using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(hold.Surface))
                {
                    ConfigureDrawingSession(session, resolved);
                    DrawPresentationFitSceneCore(
                        session,
                        scene,
                        rasterSize,
                        images,
                        resolved,
                        LastMileRasterBudget.ForcesDestinationPixelRaster(profile.Intent) ? _displayLists : null);
                }

                cache.MarkDrawn(hold);
            }

            CompositionSurfaceBrush brush = _device.Compositor.CreateSurfaceBrush(hold.Surface);
            ConfigureCompositionSurfaceBrush(brush, rasterSize, displayVisualSizeDip, rasterizationScale: 1.0);
            targetVisual.Brush = brush;
            targetVisual.Size = displayVisualSizeDip;
            hold.Brush = brush;
            return brush;
        }
        catch
        {
            cache.ReleaseDeferred(hold);
            throw;
        }
    }

    /// <summary>
    /// Profile-driven native-slide-canvas raster. When <paramref name="tile"/> is supplied, the
    /// surface is the visible Figma-style crop (viewport × DPI) and session DPI is zoom × DPI so
    /// vectors tessellate at the pixels the operator is looking at (REQ-RND-037).
    /// </summary>
    public CompositionSurfaceBrush RenderSceneToBrushNativeSlideCanvas(
        SlideScene scene,
        SpriteVisual targetVisual,
        Vector2 layoutSizeDip,
        RenderProfile profile,
        ISceneImageSource? images = null,
        SceneDrawOptions? options = null,
        EditorCanvasTile? tile = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        SceneDrawOptions resolved = options ?? SceneDrawOptionsFactory.FromProfile(profile, scene.RenderSize);
        EditorCanvasTile resolvedTile = tile ?? LastMileRasterBudget.ResolveEditorCanvasTile(
            layoutSizeDip.X,
            layoutSizeDip.Y,
            new DipRect(0, 0, layoutSizeDip.X, layoutSizeDip.Y),
            profile.DisplayScale,
            scene.RenderSize);
        double densityScale = LastMileRasterBudget.ResolveNativeSlideDensityScale(
            scene.RenderSize,
            LastMileRasterBudget.ResolveEditorRasterSize(layoutSizeDip.X, layoutSizeDip.Y, profile.DisplayScale));
        return RenderNativeSlideCanvasCore(
            scene,
            targetVisual,
            layoutSizeDip,
            resolvedTile.RasterSize,
            densityScale,
            profile.DisplayScale,
            images,
            resolved,
            resolvedTile);
    }

    private CompositionSurfaceBrush RenderNativeSlideCanvasCore(
        SlideScene scene,
        SpriteVisual targetVisual,
        Vector2 layoutSizeDip,
        PixelSize rasterSize,
        double densityScale,
        double rasterizationScale,
        ISceneImageSource? images,
        SceneDrawOptions options,
        EditorCanvasTile tile)
    {
        _ = densityScale;
        _ = layoutSizeDip;
        CompositionDrawingSurface surface = _surfacePool.Acquire(
            targetVisual,
            new Size(rasterSize.Width, rasterSize.Height));

        float sessionDpi = tile.SessionDpi > 0
            ? tile.SessionDpi
            : LastMileRasterBudget.ResolveCompositionSessionDpi(scene.RenderSize, rasterSize);
        // Win2D BeginDraw is pixel-bounded. Passing pixel size here matches the surface; session
        // DPI then maps those pixels to document DIPs (rasterPixels × 96 / dpi). A DIP-sized Rect
        // at zoom DPI can round past the surface and throw, leaving an empty sprite.
        var updateRect = new Rect(0, 0, rasterSize.Width, rasterSize.Height);
        var patternBounds = new Rect(
            tile.DocumentOriginX,
            tile.DocumentOriginY,
            Math.Max(1, tile.DocumentWidth > 0 ? tile.DocumentWidth : scene.RenderSize.Width),
            Math.Max(1, tile.DocumentHeight > 0 ? tile.DocumentHeight : scene.RenderSize.Height));
        using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(surface, updateRect, sessionDpi))
        {
            ConfigureDrawingSession(session, options);
            Matrix3x2 previous = session.Transform;
            session.Transform = Matrix3x2.CreateTranslation(
                (float)(-tile.DocumentOriginX),
                (float)(-tile.DocumentOriginY)) * previous;
            try
            {
                // Session DPI maps document DIPs onto destination pixels (REQ-RND-032 option b).
                DrawNativeSlideScene(
                    session,
                    scene,
                    densityScale: 1.0,
                    images,
                    options,
                    transparencyPatternBounds: patternBounds);
            }
            finally
            {
                session.Transform = previous;
            }
        }

        CompositionSurfaceBrush brush = _device.Compositor.CreateSurfaceBrush(surface);
        MapEditorTileVisual(targetVisual, tile);
        ConfigureCompositionSurfaceBrush(
            brush,
            rasterSize,
            new Vector2((float)Math.Max(1, tile.WidthDip), (float)Math.Max(1, tile.HeightDip)),
            rasterizationScale);
        targetVisual.Brush = brush;
        return brush;
    }

    /// <summary>
    /// Draws a scene onto an arbitrary Win2D drawing session (composition surface or offscreen
    /// <c>CanvasRenderTarget</c>). Shared by the live composition path and the offscreen
    /// <c>ThumbnailEngine</c> so thumbnails and exports use the exact same rasterizer as output.
    /// </summary>
    public static void Draw(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images = null,
        SceneDrawOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scene);
        DrawScene(session, scene, images, NormalizeOptions(options));
    }

    /// <summary>
    /// Applies the same text and geometry quality settings used for audience/stage scene layers.
    /// </summary>
    public static void ConfigureOutputDrawingSession(CanvasDrawingSession session) =>
        ConfigureDrawingSession(session, SceneDrawOptions.Output);

    /// <summary>Configures a drawing session from <see cref="SceneDrawOptions"/>.</summary>
    public static void ConfigureDrawingSession(CanvasDrawingSession session, SceneDrawOptions options)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.TextAntialiasing = options.UseGrayscaleTextAntialiasing
            ? CanvasTextAntialiasing.Grayscale
            : CanvasTextAntialiasing.ClearType;
        session.Antialiasing = CanvasAntialiasing.Antialiased;
    }

    /// <summary>
    /// Offscreen deck-thumbnail raster: grayscale text AA is reliable on bitmap targets; ClearType may not paint.
    /// </summary>
    public static void ConfigureOffscreenRasterDrawingSession(CanvasDrawingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
        session.Antialiasing = CanvasAntialiasing.Antialiased;
    }

    /// <summary>
    /// Draws a fitted scene with letterboxing, matching <c>RenderSceneToBrushPresentationFit</c>.
    /// </summary>
    public static void DrawFittedScene(
        CanvasDrawingSession session,
        SlideScene fittedScene,
        UniformFitMetrics fit,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(fittedScene);
        options = NormalizeOptions(options);

        // CanvasRenderTarget drawing sessions are not auto-cleared. Full-bleed thumbnail
        // refreshes must wipe the previous pose or alpha layers stamp in place.
        session.Clear(SceneColor.Transparent);

        if (!fit.IsFullBleed)
        {
            if (options.ShowTransparencyPattern)
            {
                var fullBounds = new Rect(0, 0, fit.SurfaceSize.Width, fit.SurfaceSize.Height);
                DrawCheckerboard(session, fullBounds, options);
            }

            if (TryDrawFittedSupersamplePass(session, fittedScene, fit, images, options))
                return;

            Matrix3x2 previous = session.Transform;
            session.Transform = Matrix3x2.CreateTranslation((float)fit.OffsetX, (float)fit.OffsetY) * previous;
            try
            {
                DrawScene(session, fittedScene, images, options);
            }
            finally
            {
                session.Transform = previous;
            }

            return;
        }

        if (TryDrawFittedSupersamplePass(session, fittedScene, fit, images, options))
            return;

        DrawScene(session, fittedScene, images, options);
    }

    /// <summary>
    /// Draws a scene in native presentation coordinates scaled only for raster density (no slot fit).
    /// </summary>
    public static void DrawNativeSlideScene(
        CanvasDrawingSession session,
        SlideScene scene,
        double densityScale,
        ISceneImageSource? images,
        SceneDrawOptions options,
        Rect? transparencyPatternBounds = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scene);
        options = NormalizeOptions(options);

        if (scene.RenderSize.Width <= 0 || scene.RenderSize.Height <= 0 || densityScale <= 0)
        {
            session.Clear(SceneColor.Transparent);
            return;
        }

        Matrix3x2 previous = session.Transform;
        session.Transform = Matrix3x2.CreateScale((float)densityScale, (float)densityScale) * previous;
        try
        {
            // Checkerboard and layers share this document-space transform so the grid stays under
            // transparent pixels at every zoom (REQ-RND-038). Do not draw the pattern in pixel
            // space before Scale — that shears cells off the slide. Clear first so theme-pattern
            // alternate cells stay alpha for host paper (REQ-EDT-022).
            session.Clear(SceneColor.Transparent);
            if (options.ShowTransparencyPattern)
            {
                Rect patternBounds = transparencyPatternBounds ?? new Rect(
                    0,
                    0,
                    scene.RenderSize.Width,
                    scene.RenderSize.Height);
                DrawCheckerboard(session, patternBounds, options);
            }

            DrawScene(session, scene, images, options);
        }
        finally
        {
            session.Transform = previous;
        }
    }

    /// <summary>
    /// Draws a scene in native presentation coordinates with uniform scale and centering into
    /// <paramref name="rasterSize"/> pixels (output slot / preview semantics).
    /// </summary>
    public static void DrawPresentationFitScene(
        CanvasDrawingSession session,
        SlideScene scene,
        PixelSize rasterSize,
        ISceneImageSource? images,
        SceneDrawOptions options) =>
        DrawPresentationFitSceneCore(session, scene, rasterSize, images, options, displayLists: null);

    private static void DrawPresentationFitSceneCore(
        CanvasDrawingSession session,
        SlideScene scene,
        PixelSize rasterSize,
        ISceneImageSource? images,
        SceneDrawOptions options,
        SceneDisplayListCache? displayLists)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scene);
        options = NormalizeOptions(options);

        if (scene.RenderSize.Width <= 0 || scene.RenderSize.Height <= 0)
        {
            session.Clear(SceneColor.Transparent);
            return;
        }

        (double scale, double offsetX, double offsetY) =
            SlideSceneFitter.ResolvePresentationFitTransform(scene.RenderSize, rasterSize);

        session.Clear(SceneColor.Transparent);
        if (options.ShowTransparencyPattern)
        {
            var fullBounds = new Rect(0, 0, rasterSize.Width, rasterSize.Height);
            DrawCheckerboard(session, fullBounds, options);
        }

        if (TryDrawPresentationFitSupersamplePass(session, scene, rasterSize, images, options, scale, offsetX, offsetY))
            return;

        if (TryReplayOrRecordDisplayList(session, scene, images, options, displayLists, scale, offsetX, offsetY, rasterSize))
            return;

        ScenePresentationFitDiagnostics.LogPresentationFit(
            "destination-pixels",
            scene,
            rasterSize,
            scale,
            offsetX,
            offsetY,
            supersamplePass: false);

        Matrix3x2 previous = session.Transform;
        session.Transform = Matrix3x2.CreateScale((float)scale, (float)scale)
            * Matrix3x2.CreateTranslation((float)offsetX, (float)offsetY)
            * previous;
        try
        {
            DrawScene(session, scene, images, options);
        }
        finally
        {
            session.Transform = previous;
        }
    }

    /// <summary>
    /// Records a DPI-independent display list in document coordinates and replays it with the
    /// destination-pixel fit transform (REQ-RND-034). RenderSize changes replay without recompile.
    /// </summary>
    private static bool TryReplayOrRecordDisplayList(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options,
        SceneDisplayListCache? displayLists,
        double scale,
        double offsetX,
        double offsetY,
        PixelSize rasterSize)
    {
        if (displayLists is null
            || options.UseVectorSupersamplePass
            || session.Device is not CanvasDevice device)
        {
            return false;
        }

        string key = BuildDisplayListKey(scene, options, images);
        if (!displayLists.TryGet(key, out CanvasCommandList list))
        {
            list = displayLists.Record(device, key, commandSession =>
            {
                ConfigureDrawingSession(commandSession, options);
                DrawScene(commandSession, scene, images, options);
            });
        }

        ScenePresentationFitDiagnostics.LogPresentationFit(
            "display-list",
            scene,
            rasterSize,
            scale,
            offsetX,
            offsetY,
            supersamplePass: false);

        Matrix3x2 previous = session.Transform;
        session.Transform = Matrix3x2.CreateScale((float)scale, (float)scale)
            * Matrix3x2.CreateTranslation((float)offsetX, (float)offsetY)
            * previous;
        try
        {
            session.DrawImage(list);
        }
        finally
        {
            session.Transform = previous;
        }

        return true;
    }

    private static string BuildDisplayListKey(SlideScene scene, SceneDrawOptions options, ISceneImageSource? images)
    {
        string nodes = options.IncludeNodeIds is { Count: > 0 } ids
            ? string.Join(',', ids.OrderBy(static id => id, StringComparer.OrdinalIgnoreCase))
            : "*";
        return string.Join(
            '|',
            scene.Id,
            scene.Version,
            scene.RenderSize.Width,
            scene.RenderSize.Height,
            options.OmitLiveNodes,
            options.DrawSlideBackground,
            options.UseHybridVectorRasterComposite,
            nodes,
            images is null ? 0 : images.GetHashCode());
    }

    /// <summary>
    /// Thumbnail-only full-frame supersample: raster at <see cref="SceneDrawOptions.VectorOutputSize"/>
    /// then downsample into the uniform-fit content rect. Live audience/stage/preview never take this path.
    /// </summary>
    private static bool TryDrawPresentationFitSupersamplePass(
        CanvasDrawingSession session,
        SlideScene scene,
        PixelSize targetRasterSize,
        ISceneImageSource? images,
        SceneDrawOptions options,
        double fitScale,
        double offsetX,
        double offsetY)
    {
        if (!options.UseVectorSupersamplePass
            || !options.UseHybridVectorRasterComposite
            || options.VectorOutputSize is not PixelSize vectorRasterSize
            || !RequiresSupersampleDownsample(vectorRasterSize, scene.RenderSize, targetRasterSize))
        {
            return false;
        }

        PixelSize contentSize = SlideSceneFitter.ResolveUniformContentSize(scene.RenderSize, targetRasterSize);
        ScenePresentationFitDiagnostics.LogPresentationFit(
            "supersample",
            scene,
            targetRasterSize,
            fitScale,
            offsetX,
            offsetY,
            supersamplePass: true,
            vectorRasterSize);

        using CanvasRenderTarget supersampleTarget = CreateSupersamplePresentationTarget(session, scene, vectorRasterSize, images, options);
        var contentRect = new Rect(offsetX, offsetY, contentSize.Width, contentSize.Height);
        session.DrawImage(
            supersampleTarget,
            contentRect,
            new Rect(0, 0, vectorRasterSize.Width, vectorRasterSize.Height),
            1f,
            CanvasImageInterpolation.HighQualityCubic);
        return true;
    }

    private static bool TryDrawFittedSupersamplePass(
        CanvasDrawingSession session,
        SlideScene fittedScene,
        UniformFitMetrics fit,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        if (!options.UseVectorSupersamplePass
            || !options.UseHybridVectorRasterComposite
            || options.VectorOutputSize is not PixelSize vectorRasterSize
            || !RequiresSupersampleDownsample(vectorRasterSize, fittedScene.RenderSize, fit.SurfaceSize))
        {
            return false;
        }

        double densityScale = vectorRasterSize.Width / (double)Math.Max(1, fit.ContentSize.Width);
        using CanvasRenderTarget supersampleTarget = CreateSupersampleFittedTarget(session, fittedScene, vectorRasterSize, densityScale, images, options);
        var contentRect = new Rect(fit.OffsetX, fit.OffsetY, fit.ContentSize.Width, fit.ContentSize.Height);
        session.DrawImage(
            supersampleTarget,
            contentRect,
            new Rect(0, 0, vectorRasterSize.Width, vectorRasterSize.Height),
            1f,
            CanvasImageInterpolation.HighQualityCubic);
        return true;
    }

    private static bool RequiresSupersampleDownsample(
        PixelSize vectorRasterSize,
        PixelSize sceneNativeSize,
        PixelSize targetRasterSize)
    {
        PixelSize contentSize = SlideSceneFitter.ResolveUniformContentSize(sceneNativeSize, targetRasterSize);
        return vectorRasterSize.Width > contentSize.Width || vectorRasterSize.Height > contentSize.Height;
    }

    private static CanvasRenderTarget CreateSupersamplePresentationTarget(
        CanvasDrawingSession session,
        SlideScene scene,
        PixelSize vectorRasterSize,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        CanvasDevice device = session.Device ?? throw new InvalidOperationException("CanvasDrawingSession.Device is required for supersample compositing.");
        var supersampleTarget = new CanvasRenderTarget(device, vectorRasterSize.Width, vectorRasterSize.Height, 96f);
        using (CanvasDrawingSession supersampleSession = supersampleTarget.CreateDrawingSession())
        {
            ConfigureDrawingSession(supersampleSession, options);
            supersampleSession.Clear(SceneColor.Transparent);
            (double scale, double offsetX, double offsetY) =
                SlideSceneFitter.ResolvePresentationFitTransform(scene.RenderSize, vectorRasterSize);
            Matrix3x2 previous = supersampleSession.Transform;
            supersampleSession.Transform = Matrix3x2.CreateScale((float)scale, (float)scale)
                * Matrix3x2.CreateTranslation((float)offsetX, (float)offsetY)
                * previous;
            try
            {
                DrawHybridScene(supersampleSession, scene, images, options);
            }
            finally
            {
                supersampleSession.Transform = previous;
            }
        }

        return supersampleTarget;
    }

    private static CanvasRenderTarget CreateSupersampleFittedTarget(
        CanvasDrawingSession session,
        SlideScene fittedScene,
        PixelSize vectorRasterSize,
        double densityScale,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        CanvasDevice device = session.Device ?? throw new InvalidOperationException("CanvasDrawingSession.Device is required for supersample compositing.");
        var supersampleTarget = new CanvasRenderTarget(device, vectorRasterSize.Width, vectorRasterSize.Height, 96f);
        using (CanvasDrawingSession supersampleSession = supersampleTarget.CreateDrawingSession())
        {
            ConfigureOffscreenRasterDrawingSession(supersampleSession);
            supersampleSession.Clear(SceneColor.Transparent);
            DrawNativeSlideScene(supersampleSession, fittedScene, densityScale, images, options);
        }

        return supersampleTarget;
    }

    /// <summary>
    /// Places the tile sprite in artboard DIP space with Scale = 1. Stretch + nearest-neighbor
    /// maps surface pixels onto the visual's physical pixels (REQ-RND-032). Visual.Scale of a
    /// full-artboard bitmap is prohibited — Composition interpolates that transform and vectors
    /// look like a zoomed bitmap (REQ-RND-037).
    /// </summary>
    private static void MapEditorTileVisual(SpriteVisual visual, EditorCanvasTile tile)
    {
        visual.Size = new Vector2(
            (float)Math.Max(1, tile.WidthDip),
            (float)Math.Max(1, tile.HeightDip));
        visual.CenterPoint = Vector3.Zero;
        visual.Scale = Vector3.One;
        visual.Offset = new Vector3((float)tile.OriginXDip, (float)tile.OriginYDip, 0f);
    }

    /// <summary>
    /// Maps a composition surface brush to its target visual per REQ-RND-032 / REQ-RND-037: 1:1
    /// nearest-neighbor when surface pixels equal the visual's physical pixels (DIP × scale).
    /// Comparing surface pixels to DIP size alone forces linear stretch on any display above 100%.
    /// </summary>
    private static void ConfigureCompositionSurfaceBrush(
        CompositionSurfaceBrush brush,
        PixelSize surfacePixelSize,
        Vector2 visualSizeDip,
        double rasterizationScale = 1.0)
    {
        bool visualMatchesSurfaceDips = LastMileRasterBudget.IsOneToOnePhysical(
            surfacePixelSize,
            visualSizeDip.X,
            visualSizeDip.Y,
            rasterizationScale: 1.0);
        bool visualMatchesSurfacePhysical = LastMileRasterBudget.IsOneToOnePhysical(
            surfacePixelSize,
            visualSizeDip.X,
            visualSizeDip.Y,
            rasterizationScale);

        // Live visuals sized in surface pixels → Stretch.None.
        // Editor tiles are sized in layout DIPs; Uniform + nearest-neighbor maps the tile
        // 1:1 physical when surface = DIP × rasterization scale (no Visual.Scale upsample).
        brush.Stretch = visualMatchesSurfaceDips
            ? CompositionStretch.None
            : CompositionStretch.Uniform;
        brush.BitmapInterpolationMode = visualMatchesSurfacePhysical
            ? CompositionBitmapInterpolationMode.NearestNeighbor
            : CompositionBitmapInterpolationMode.MagLinearMinLinearMipLinear;
        brush.SnapToPixels = true;
        brush.HorizontalAlignmentRatio = 0.5f;
        brush.VerticalAlignmentRatio = 0.5f;
    }

    /// <summary>
    /// Offscreen audience-parity raster at <paramref name="surfacePixelSize"/> pixels. Scene fitting
    /// and drawing use pixel coordinates, so the render target is always created at 96 DPI with
    /// width/height equal to the pixel size (monitor DPI must not shrink the DIP canvas).
    /// </summary>
    public static CanvasRenderTarget RenderFittedSceneToCanvasRenderTarget(
        CanvasDevice device,
        SlideScene scene,
        PixelSize surfacePixelSize,
        float dpi,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(scene);
        _ = dpi;

        (SlideScene contentScene, UniformFitMetrics fit) = SlideSceneFitter.Uniform(scene, surfacePixelSize);
        var target = new CanvasRenderTarget(
            device,
            Math.Max(1, surfacePixelSize.Width),
            Math.Max(1, surfacePixelSize.Height),
            96f);

        using (CanvasDrawingSession session = target.CreateDrawingSession())
        {
            ConfigureOffscreenRasterDrawingSession(session);
            DrawFittedScene(session, contentScene, fit, images, options);
        }

        return target;
    }

    /// <summary>Offscreen raster at the profile's <see cref="RenderProfile.TargetPixelSize"/>.</summary>
    public static CanvasRenderTarget RenderFittedSceneToCanvasRenderTarget(
        CanvasDevice device,
        SlideScene scene,
        RenderProfile profile,
        ISceneImageSource? images,
        SceneDrawOptions options) =>
        RenderFittedSceneToCanvasRenderTarget(
            device,
            scene,
            profile.TargetPixelSize,
            96f,
            images,
            options);

    private static void DrawScene(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        Matrix3x2 contentTransform = session.Transform;

        if (options.UseHybridVectorRasterComposite)
        {
            DrawHybridScene(session, scene, images, options);
            return;
        }

        DrawSceneContents(session, scene, images, options, contentTransform, hybrid: false);
    }

    /// <summary>
    /// Composites vector geometry at the output surface size with full-quality raster media in z-order.
    /// The caller must pass a scene already fitted to the target content pixel size.
    /// </summary>
    private static void DrawHybridScene(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        Matrix3x2 contentTransform = session.Transform;
        DrawSceneContents(session, scene, images, options, contentTransform, hybrid: true);
    }

    private static void DrawSceneContents(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options,
        Matrix3x2 contentTransform,
        bool hybrid)
    {
        SlideSceneNode[] nodes = scene.Nodes.OrderBy(static n => n.ZOrder).ToArray();
        if (!DrawnNodeNeedsBackdrop(nodes, options))
        {
            DrawSceneBackground(session, scene, images, options, contentTransform, hybrid);
            foreach (SlideSceneNode node in nodes)
                DrawNode(session, scene, node, images, contentTransform, options, SharedTextLayoutCache);
            return;
        }

        // Snapshot only when a drawn node samples the backdrop. Other nodes stay in the open list.
        var retained = new List<CanvasCommandList>();
        CanvasDrawingSession? batchSession = null;
        try
        {
            var batch = new CanvasCommandList(session);
            retained.Add(batch);
            batchSession = batch.CreateDrawingSession();
            batchSession.Clear(SceneColor.Transparent);
            DrawSceneBackground(batchSession, scene, images, options, contentTransform, hybrid);

            foreach (SlideSceneNode node in nodes)
            {
                if (!ShouldDrawNode(node, options))
                    continue;

                if (!SceneNeedsBackdrop(node))
                {
                    DrawNode(batchSession, scene, node, images, contentTransform, options, SharedTextLayoutCache);
                    continue;
                }

                batchSession.Dispose();
                batchSession = null;

                var nodeList = new CanvasCommandList(session);
                retained.Add(nodeList);
                using (CanvasDrawingSession nodeSession = nodeList.CreateDrawingSession())
                {
                    nodeSession.Clear(SceneColor.Transparent);
                    nodeSession.DrawImage(batch);
                    using (SceneLayerEffectDrawing.UseBackdrop(batch))
                        DrawNode(nodeSession, scene, node, images, contentTransform, options, SharedTextLayoutCache);
                }

                batch = new CanvasCommandList(session);
                retained.Add(batch);
                batchSession = batch.CreateDrawingSession();
                batchSession.Clear(SceneColor.Transparent);
                batchSession.DrawImage(nodeList);
            }

            batchSession?.Dispose();
            batchSession = null;

            Matrix3x2 previous = session.Transform;
            session.Transform = Matrix3x2.Identity;
            try
            {
                session.DrawImage(batch);
            }
            finally
            {
                session.Transform = previous;
            }
        }
        finally
        {
            batchSession?.Dispose();
            for (int i = retained.Count - 1; i >= 0; i--)
                retained[i].Dispose();
        }
    }

    private static bool DrawnNodeNeedsBackdrop(SlideSceneNode[] nodes, SceneDrawOptions options)
    {
        foreach (SlideSceneNode node in nodes)
        {
            if (ShouldDrawNode(node, options) && SceneNeedsBackdrop(node))
                return true;
        }

        return false;
    }

    private static void DrawSceneBackground(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options,
        Matrix3x2 contentTransform,
        bool hybrid)
    {
        if (!options.DrawSlideBackground)
        {
            session.Clear(SceneColor.Transparent);
            return;
        }

        if (hybrid)
        {
            DrawBackgroundBase(session, scene, options, contentTransform);
            DrawBackgroundMedia(session, scene, images, contentTransform, options);
            return;
        }

        DrawBackground(session, scene, images, options, contentTransform);
    }

    /// <summary>
    /// Drop shadow, layer blur, noise, and unclipped texture extend past the layer box (REQ-OBJ-014).
    /// </summary>
    private static bool HasUnclippedEffectOverflow(SlideSceneNode node)
    {
        foreach (SceneLayerEffect effect in node.Effects)
        {
            if (!effect.Enabled)
                continue;

            if (effect.Kind is SceneEffectKind.DropShadow or SceneEffectKind.LayerBlur or SceneEffectKind.Noise)
                return true;

            if (effect.Kind == SceneEffectKind.Texture && !effect.ClipToShape)
                return true;
        }

        if (node is GroupSceneNode group)
        {
            foreach (SlideSceneNode child in group.Children)
            {
                if (HasUnclippedEffectOverflow(child))
                    return true;
            }
        }

        return false;
    }

    private static bool SceneNeedsBackdrop(SlideSceneNode node)
    {
        foreach (SceneLayerEffect effect in node.Effects)
        {
            if (effect.Enabled && effect.Kind is SceneEffectKind.BackgroundBlur or SceneEffectKind.Glass)
                return true;
        }

        if (node is GroupSceneNode group)
        {
            foreach (SlideSceneNode child in group.Children)
            {
                if (SceneNeedsBackdrop(child))
                    return true;
            }
        }

        return false;
    }

    private static SceneDrawOptions NormalizeOptions(SceneDrawOptions options)
    {
        if (options.UseHybridVectorRasterComposite
            || options.ShowTransparencyPattern
            || options.PreviewBackgroundFill != null
            || options.OmitLiveNodes
            || options.IncludeNodeIds is not null
            || !options.DrawSlideBackground)
        {
            return options;
        }

        return new SceneDrawOptions(
            showTransparencyPattern: false,
            previewBackgroundFill: null,
            isDarkTheme: options.IsDarkTheme,
            checkerboardTileCount: options.CheckerboardTileCount,
            useHybridVectorRasterComposite: false,
            useVectorSupersamplePass: false,
            mediaDecodeMaxEdge: options.MediaDecodeMaxEdge,
            vectorOutputSize: options.VectorOutputSize,
            checkerboardCellSizePx: options.CheckerboardCellSizePx,
            omitLiveNodes: options.OmitLiveNodes,
            useGrayscaleTextAntialiasing: options.UseGrayscaleTextAntialiasing,
            includeNodeIds: options.IncludeNodeIds,
            drawSlideBackground: options.DrawSlideBackground,
            checkerboardPatternFill: options.CheckerboardPatternFill);
    }

    private static void DrawBackground(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options,
        Matrix3x2 contentTransform)
    {
        DrawBackgroundBase(session, scene, options, contentTransform);
        DrawBackgroundMedia(session, scene, images, contentTransform, options);
    }

    private static void DrawBackgroundBase(
        CanvasDrawingSession session,
        SlideScene scene,
        SceneDrawOptions options,
        Matrix3x2 contentTransform)
    {
        SceneBackground background = scene.Background;

        var bounds = new Rect(0, 0, scene.RenderSize.Width, scene.RenderSize.Height);
        Matrix3x2 previous = session.Transform;
        session.Transform = contentTransform;
        try
        {
            if (IsTransparentBackground(background))
            {
                if (options.PreviewBackgroundFill is Color fill)
                {
                    if (fill.A == 255)
                        session.Clear(fill);
                    else
                        session.FillRectangle(bounds, fill);
                }
                else if (!options.ShowTransparencyPattern)
                    session.Clear(SceneColor.Transparent);
            }
            else
            {
                session.FillRectangle(bounds, SceneColor.Parse(background.Color, SceneColor.Black));
            }

            if (background.GradientStops.Count > 0)
                DrawGradient(session, bounds, background.GradientAngle ?? 0, background.GradientStops, background.Opacity);
        }
        finally
        {
            session.Transform = previous;
        }
    }

    private static void DrawBackgroundMedia(
        CanvasDrawingSession session,
        SlideScene scene,
        ISceneImageSource? images,
        Matrix3x2 contentTransform,
        SceneDrawOptions options)
    {
        SceneBackground background = scene.Background;
        if (options.OmitLiveNodes && ScenePaintClassification.IsLiveVideoBackground(background))
            return;

        if (string.IsNullOrWhiteSpace(background.MediaId) || images?.TryGetBitmap(background.MediaId!) is not { } bitmap)
            return;

        var bounds = new Rect(0, 0, scene.RenderSize.Width, scene.RenderSize.Height);
        Matrix3x2 previous = session.Transform;
        session.Transform = contentTransform;
        try
        {
            DrawBitmap(session, bitmap, bounds, background.Fit ?? "cover", background.Opacity);
        }
        finally
        {
            session.Transform = previous;
        }
    }

    private static void DrawNode(
        CanvasDrawingSession session,
        SlideScene scene,
        SlideSceneNode node,
        ISceneImageSource? images,
        Matrix3x2 parent,
        SceneDrawOptions options,
        SceneTextLayoutCache textLayouts)
    {
        if (!node.IsVisible)
            return;

        if (node is GroupSceneNode group)
        {
            DrawGroupNode(session, scene, group, images, parent, options, textLayouts);
            return;
        }

        if (!ShouldDrawNode(node, options))
            return;

        if (options.OmitLiveNodes && ScenePaintClassification.ShouldOmitFromStaticRaster(node, scene))
            return;

        DrawLeafNode(session, node, images, parent, options, textLayouts);
    }

    private static void DrawGroupNode(
        CanvasDrawingSession session,
        SlideScene scene,
        GroupSceneNode group,
        ISceneImageSource? images,
        Matrix3x2 parent,
        SceneDrawOptions options,
        SceneTextLayoutCache textLayouts)
    {
        SceneNodeTransform transform = group.Transform;
        Matrix3x2 frame = BuildFrameTransform(transform) * parent;
        Matrix3x2 previous = session.Transform;
        session.Transform = frame;

        var bounds = new Rect(transform.X, transform.Y, Math.Max(0, transform.Width), Math.Max(0, transform.Height));
        if (group.Effects.Count > 0)
        {
            try
            {
                DrawGroupEffects(session, scene, group, images, frame, bounds, options, textLayouts);
            }
            finally
            {
                session.Transform = previous;
            }

            return;
        }

        bool needsLayer = IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(group);
        CanvasActiveLayer? layer = null;
        if (needsLayer)
        {
            float opacity = (float)Math.Clamp(transform.Opacity, 0d, 1d);
            if (transform.ClipContent && !HasUnclippedEffectOverflow(group))
            {
                using CanvasGeometry clip = SceneShapeGeometry.CreateClipGeometry(session, transform, bounds);
                layer = session.CreateLayer(opacity, clip);
            }
            else
            {
                layer = session.CreateLayer(opacity);
            }
        }

        try
        {
            foreach (SlideSceneNode child in group.Children.OrderBy(static n => n.ZOrder))
                DrawNode(session, scene, child, images, frame, options, textLayouts);
        }
        finally
        {
            layer?.Dispose();
            session.Transform = previous;
        }
    }

    private static void DrawGroupEffects(
        CanvasDrawingSession session,
        SlideScene scene,
        GroupSceneNode group,
        ISceneImageSource? images,
        Matrix3x2 frame,
        Rect bounds,
        SceneDrawOptions options,
        SceneTextLayoutCache textLayouts)
    {
        using CanvasCommandList children = new(session);
        using (CanvasDrawingSession childSession = children.CreateDrawingSession())
        {
            childSession.Clear(SceneColor.Transparent);
            foreach (SlideSceneNode child in group.Children.OrderBy(static n => n.ZOrder))
                DrawNode(childSession, scene, child, images, frame, options, textLayouts);
        }

        Matrix3x2 saved = session.Transform;
        session.Transform = Matrix3x2.Identity;
        try
        {
            using CanvasGeometry local = CanvasGeometry.CreateRectangle(session, bounds);
            using CanvasGeometry world = local.Transform(frame);
            float opacity = (float)Math.Clamp(group.Transform.Opacity, 0d, 1d);
            using CanvasActiveLayer layer = session.CreateLayer(opacity);
            SceneLayerEffectDrawing.DrawImage(
                session,
                world,
                world.ComputeBounds(),
                group,
                SceneLayerEffectDrawing.Backdrop,
                children);
        }
        finally
        {
            session.Transform = saved;
        }
    }

    private static void DrawLeafNode(
        CanvasDrawingSession session,
        SlideSceneNode node,
        ISceneImageSource? images,
        Matrix3x2 parent,
        SceneDrawOptions options,
        SceneTextLayoutCache textLayouts)
    {
        SceneNodeTransform transform = node.Transform;
        Matrix3x2 frame = BuildFrameTransform(transform) * parent;
        Matrix3x2 previous = session.Transform;
        session.Transform = frame;

        var bounds = new Rect(transform.X, transform.Y, Math.Max(0, transform.Width), Math.Max(0, transform.Height));
        bool needsLayer = IsolationSurfacePlanner.NeedsDirect2DOpacityLayer(node);
        CanvasActiveLayer? layer = null;
        if (needsLayer)
        {
            float opacity = (float)Math.Clamp(transform.Opacity, 0d, 1d);
            if (transform.ClipContent && !HasUnclippedEffectOverflow(node))
            {
                using CanvasGeometry clip = SceneShapeGeometry.CreateClipGeometry(session, transform, bounds);
                layer = session.CreateLayer(opacity, clip);
            }
            else
            {
                layer = session.CreateLayer(opacity);
            }
        }

        try
        {
            switch (node)
            {
                case TextSceneNode text:
                    SceneTextPaint.DrawTextNode(session, text, bounds, textLayouts, images, options);
                    break;
                case DynamicTextSceneNode dynamicText:
                    SceneTextPaint.DrawDynamicTextNode(session, dynamicText, bounds, textLayouts, images, options);
                    break;
                case ShapeSceneNode shape:
                    SceneObjectPaint.DrawShape(session, shape, bounds, images, options);
                    break;
                case VectorSceneNode vector:
                    SceneObjectPaint.DrawVector(session, vector, bounds, images, options);
                    break;
                case RasterImageSceneNode raster when images?.TryGetBitmap(ResolveMediaKey(raster.MediaId, raster.SourceReference)) is { } rasterBitmap:
                    DrawBitmap(session, rasterBitmap, bounds, raster.Fit, 1d);
                    break;
                case MediaSceneNode media when !options.OmitLiveNodes || !IsVideoMediaType(media.MediaType):
                    if (images?.TryGetBitmap(ResolveMediaKey(media.MediaId, media.SourceReference)) is { } bitmap)
                        DrawBitmap(session, bitmap, bounds, media.Fit, 1d);
                    break;
            }
        }
        finally
        {
            layer?.Dispose();
            session.Transform = previous;
        }
    }

    private static bool ShouldDrawNode(SlideSceneNode node, SceneDrawOptions options) =>
        options.IncludeNodeIds is not { } include
        || include.Contains(node.Id);

    private static Matrix3x2 BuildFrameTransform(SceneNodeTransform transform)
    {
        var center = new Vector2(
            (float)(transform.X + transform.Width / 2),
            (float)(transform.Y + transform.Height / 2));
        Matrix3x2 matrix = Matrix3x2.Identity;

        if (transform.FlipX || transform.FlipY)
            matrix *= Matrix3x2.CreateScale(transform.FlipX ? -1f : 1f, transform.FlipY ? -1f : 1f, center);

        if (Math.Abs(transform.Rotation) > double.Epsilon)
            matrix *= Matrix3x2.CreateRotation((float)(transform.Rotation * Math.PI / 180d), center);

        return matrix;
    }

    internal static CanvasTextFormat CreateTextFormat(TextSceneNode text) =>
        CreateTextFormat(
            text.FontFamily,
            text.FontSize,
            text.FontWeight,
            text.IsItalic,
            text.Alignment,
            text.VerticalAlignment,
            text.LineHeight,
            text.LetterSpacing);

    internal static CanvasTextFormat CreateTextFormat(DynamicTextSceneNode text) =>
        CreateTextFormat(
            text.FontFamily,
            text.FontSize,
            text.FontWeight,
            text.IsItalic,
            text.Alignment,
            text.VerticalAlignment,
            text.LineHeight,
            text.LetterSpacing);

    internal static CanvasTextFormat CreateTextFormat(
        string fontFamily,
        double fontSize,
        int fontWeight,
        bool isItalic,
        string alignment,
        string verticalAlignment,
        double? lineHeight,
        double letterSpacing)
    {
        var format = new CanvasTextFormat
        {
            FontFamily = string.IsNullOrWhiteSpace(fontFamily) ? "Segoe UI" : fontFamily,
            FontSize = (float)Math.Max(1, fontSize),
            FontWeight = new FontWeight { Weight = (ushort)Math.Clamp(fontWeight, 1, 999) },
            FontStyle = isItalic ? FontStyle.Italic : FontStyle.Normal,
            HorizontalAlignment = ParseHorizontalAlignment(alignment),
            VerticalAlignment = ParseVerticalAlignment(verticalAlignment),
            WordWrapping = CanvasWordWrapping.Wrap,
            LineSpacingMode = CanvasLineSpacingMode.Proportional,
        };

        if (lineHeight is { } resolvedLineHeight && resolvedLineHeight > 0)
            format.LineSpacing = (float)resolvedLineHeight;

        return format;
    }

    private static void DrawBitmap(CanvasDrawingSession session, CanvasBitmap bitmap, Rect bounds, string fit, double opacity)
    {
        Rect dest = ComputeFitRect(bitmap.Size, bounds, fit);
        session.DrawImage(bitmap, dest, new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height), (float)Math.Clamp(opacity, 0d, 1d));
    }

    internal static Rect ComputeFitRect(Size source, Rect bounds, string fit)
    {
        if (source.Width <= 0 || source.Height <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
            return bounds;

        double scaleX = bounds.Width / source.Width;
        double scaleY = bounds.Height / source.Height;

        double scale = fit?.ToLowerInvariant() switch
        {
            "fill" or "stretch" => 0, // handled below as exact bounds
            "contain" or "uniform" => Math.Min(scaleX, scaleY),
            "none" => 1,
            _ => Math.Max(scaleX, scaleY), // cover / uniformtofill
        };

        if (scale == 0)
            return bounds;

        double width = source.Width * scale;
        double height = source.Height * scale;
        double left = bounds.X + (bounds.Width - width) / 2;
        double top = bounds.Y + (bounds.Height - height) / 2;
        return new Rect(left, top, width, height);
    }

    private static void DrawGradient(
        CanvasDrawingSession session,
        Rect bounds,
        double angleDegrees,
        IReadOnlyList<SceneGradientStop> stops,
        double opacity)
    {
        CanvasGradientStop[] gradientStops = stops
            .OrderBy(static s => s.Position)
            .Select(s => new CanvasGradientStop
            {
                Position = (float)Math.Clamp(s.Position / 100d, 0d, 1d),
                Color = SceneColor.WithOpacity(SceneColor.Parse(s.Color, SceneColor.Black), opacity),
            })
            .ToArray();

        if (gradientStops.Length == 0)
            return;

        double radians = angleDegrees * Math.PI / 180d;
        var center = new Vector2((float)(bounds.X + bounds.Width / 2), (float)(bounds.Y + bounds.Height / 2));
        float halfLength = (float)(Math.Abs(Math.Cos(radians)) * bounds.Width + Math.Abs(Math.Sin(radians)) * bounds.Height) / 2f;
        var direction = new Vector2((float)Math.Cos(radians), (float)Math.Sin(radians));

        using var brush = new CanvasLinearGradientBrush(session, gradientStops)
        {
            StartPoint = center - direction * halfLength,
            EndPoint = center + direction * halfLength,
        };
        session.FillRectangle(bounds, brush);
    }

    private static bool IsTransparentBackground(SceneBackground background)
    {
        if (background.AlphaMode == RenderAlphaMode.Opaque)
            return false;

        if (background.GradientStops.Count > 0 || !string.IsNullOrWhiteSpace(background.MediaId))
            return false;

        if (string.IsNullOrWhiteSpace(background.Color))
            return true;

        return SceneColor.Parse(background.Color, SceneColor.Black).A == 0;
    }

    private static void DrawCheckerboard(CanvasDrawingSession session, Rect bounds, SceneDrawOptions options)
    {
        int cellSize = Math.Max(1, ResolveCheckerboardCellSize(session, bounds.Width, options));
        CanvasAntialiasing previousAntialiasing = session.Antialiasing;
        session.Antialiasing = CanvasAntialiasing.Aliased;

        int startX = (int)(Math.Floor(bounds.X / cellSize) * cellSize);
        int startY = (int)(Math.Floor(bounds.Y / cellSize) * cellSize);
        int endX = (int)(Math.Ceiling(bounds.Right / cellSize) * cellSize);
        int endY = (int)(Math.Ceiling(bounds.Bottom / cellSize) * cellSize);

        try
        {
            if (options.CheckerboardPatternFill is Color patternFill)
            {
                for (int y = startY; y < endY; y += cellSize)
                {
                    for (int x = startX; x < endX; x += cellSize)
                    {
                        if ((((x / cellSize) + (y / cellSize)) & 1) != 0)
                            continue;

                        session.FillRectangle(x, y, cellSize, cellSize, patternFill);
                    }
                }

                return;
            }

            byte rLight, gLight, bLight, rDark, gDark, bDark;
            CheckerboardPatternBrush.ResolveCellRgb(
                options.IsDarkTheme,
                out rLight,
                out gLight,
                out bLight,
                out rDark,
                out gDark,
                out bDark);

            // Opaque cover of the visible document rect (BeginDraw leaves random pixels).
            session.FillRectangle(bounds, Color.FromArgb(255, rLight, gLight, bLight));
            for (int y = startY; y < endY; y += cellSize)
            {
                for (int x = startX; x < endX; x += cellSize)
                {
                    if ((((x / cellSize) + (y / cellSize)) & 1) != 0)
                        continue;

                    session.FillRectangle(x, y, cellSize, cellSize, Color.FromArgb(255, rDark, gDark, bDark));
                }
            }
        }
        finally
        {
            session.Antialiasing = previousAntialiasing;
        }
    }

    private static int ResolveCheckerboardCellSize(
        CanvasDrawingSession session,
        double boundsWidth,
        SceneDrawOptions options)
    {
        if (options.CheckerboardCellSizePx > 0)
            return LastMileRasterBudget.ResolveCheckerboardSessionCellDip(
                options.CheckerboardCellSizePx,
                session.Dpi);

        if (options.CheckerboardTileCount > 0)
            return (int)Math.Max(3, Math.Round(boundsWidth / options.CheckerboardTileCount));

        return CheckerboardPatternBrush.LogicalCellSize;
    }

    private static string ResolveMediaKey(string mediaId, string? sourceReference) =>
        string.IsNullOrWhiteSpace(mediaId) ? sourceReference ?? string.Empty : mediaId;

    private static bool IsVideoMediaType(string? mediaType) =>
        string.Equals(mediaType, "video", StringComparison.OrdinalIgnoreCase);

    private static CanvasHorizontalAlignment ParseHorizontalAlignment(string? value) =>
        value?.ToLowerInvariant() switch
        {
            "left" or "start" => CanvasHorizontalAlignment.Left,
            "right" or "end" => CanvasHorizontalAlignment.Right,
            "justify" or "justified" => CanvasHorizontalAlignment.Justified,
            _ => CanvasHorizontalAlignment.Center,
        };

    private static CanvasVerticalAlignment ParseVerticalAlignment(string? value) =>
        value?.ToLowerInvariant() switch
        {
            "top" => CanvasVerticalAlignment.Top,
            "bottom" => CanvasVerticalAlignment.Bottom,
            _ => CanvasVerticalAlignment.Center,
        };
}
