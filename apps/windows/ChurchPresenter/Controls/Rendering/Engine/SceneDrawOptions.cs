#nullable enable

using ChurchPresenter.Backend.Rendering;

using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Controls how transparent slide backgrounds are filled during rasterization.
/// Output surfaces keep real transparency; preview/thumbnail surfaces may show a
/// checkerboard or an optional solid preview fill.
/// </summary>
public readonly struct SceneDrawOptions
{
    /// <summary>Live audience/stage output and export: no checkerboard or preview fill.</summary>
    public static SceneDrawOptions Output { get; } = new(showTransparencyPattern: false, previewBackgroundFill: null);

    /// <summary>
    /// Initializes draw options.
    /// </summary>
    /// <param name="showTransparencyPattern">
    /// When true and the slide background is transparent, draw the design-tool checkerboard unless
    /// <paramref name="previewBackgroundFill"/> overrides it.
    /// </param>
    /// <param name="previewBackgroundFill">
    /// Optional solid fill behind transparent slide areas on preview surfaces.
    /// </param>
    /// <param name="isDarkTheme">
    /// When true, the checkerboard uses dark-mode tones; when false, light-mode tones are used.
    /// </param>
    /// <param name="checkerboardTileCount">
    /// Desired number of checkerboard tiles across the render width. Ignored when
    /// <paramref name="checkerboardCellSizePx"/> is set. Zero falls back to the
    /// <see cref="CheckerboardPatternBrush.LogicalCellSize"/> constant.
    /// </param>
    /// <param name="useHybridVectorRasterComposite">
    /// When true, text/shape/vector nodes and raster stills composite in z-order at the destination
    /// surface size while image media decodes at <see cref="MediaDecodeMaxEdge"/>.
    /// </param>
    /// <param name="useVectorSupersamplePass">
    /// When true, allocates a full-frame offscreen surface at <see cref="VectorOutputSize"/> and
    /// downsamples into the fitted content rect. Prohibited for audience/stage/preview; thumbnails
    /// MAY enable this when <c>VectorSupersampleFactor &gt; 1</c>.
    /// </param>
    /// <param name="mediaDecodeMaxEdge">
    /// Longest edge for raster media decode when hybrid compositing is enabled. Zero derives from
    /// the scene render size.
    /// </param>
    /// <param name="vectorOutputSize">
    /// Target pixel size for hybrid vector rasterization. For live output this equals fitted
    /// <c>ContentPixelSize</c>; thumbnails may request a larger size when
    /// <see cref="UseVectorSupersamplePass"/> is true.
    /// </param>
    /// <param name="checkerboardCellSizePx">
    /// Physical pixel cell size for the transparency grid. Preferred over tile count so tiles stay
    /// <see cref="CheckerboardPatternBrush.LogicalCellSize"/> DIPs on screen.
    /// </param>
    /// <param name="omitLiveNodes">
    /// When true, <see cref="ScenePaintClass.LiveSurface"/> nodes and live video backgrounds are
    /// omitted from the Win2D raster so they can be composited separately in the Slide slot.
    /// </param>
    /// <param name="useGrayscaleTextAntialiasing">
    /// When true, audience/stage/preview/editor text uses grayscale AA instead of ClearType.
    /// </param>
    /// <param name="includeNodeIds">
    /// When set, only nodes whose <see cref="SlideSceneNode.Id"/> is in this set are rasterized.
    /// Group nodes still recurse so included children paint.
    /// </param>
    /// <param name="drawSlideBackground">
    /// When false, the slide background is left transparent (upper static z-runs in layered composition).
    /// </param>
    /// <param name="checkerboardPatternFill">
    /// When set, pattern cells use this color (including alpha) and alternate cells stay transparent
    /// so a host theme brush can show through. When null, the opaque RGB pair is used.
    /// </param>
    public SceneDrawOptions(
        bool showTransparencyPattern,
        Color? previewBackgroundFill,
        bool isDarkTheme = false,
        int checkerboardTileCount = 0,
        bool useHybridVectorRasterComposite = false,
        bool useVectorSupersamplePass = false,
        int mediaDecodeMaxEdge = 0,
        PixelSize? vectorOutputSize = null,
        int checkerboardCellSizePx = 0,
        bool omitLiveNodes = false,
        bool useGrayscaleTextAntialiasing = false,
        IReadOnlySet<string>? includeNodeIds = null,
        bool drawSlideBackground = true,
        Color? checkerboardPatternFill = null)
    {
        ShowTransparencyPattern = showTransparencyPattern;
        PreviewBackgroundFill = previewBackgroundFill is { A: > 0 } fill ? fill : null;
        IsDarkTheme = isDarkTheme;
        CheckerboardTileCount = checkerboardTileCount > 0 ? checkerboardTileCount : 0;
        UseHybridVectorRasterComposite = useHybridVectorRasterComposite;
        UseVectorSupersamplePass = useVectorSupersamplePass;
        MediaDecodeMaxEdge = mediaDecodeMaxEdge > 0 ? mediaDecodeMaxEdge : 0;
        VectorOutputSize = vectorOutputSize is { Width: > 0, Height: > 0 } size ? size : null;
        CheckerboardCellSizePx = checkerboardCellSizePx > 0 ? checkerboardCellSizePx : 0;
        OmitLiveNodes = omitLiveNodes;
        UseGrayscaleTextAntialiasing = useGrayscaleTextAntialiasing;
        IncludeNodeIds = includeNodeIds;
        DrawSlideBackground = drawSlideBackground;
        CheckerboardPatternFill = checkerboardPatternFill is { A: > 0 } pattern ? pattern : null;
    }

    /// <summary>Whether a checkerboard may be drawn for transparent backgrounds.</summary>
    public bool ShowTransparencyPattern { get; }

    /// <summary>Optional fill over the checkerboard; 100% opacity replaces the pattern entirely.</summary>
    public Color? PreviewBackgroundFill { get; }

    /// <summary>
    /// When true, the Win2D checkerboard raster path draws dark-mode tones rather than
    /// the default light-mode palette. Set this from the host element's actual theme.
    /// </summary>
    public bool IsDarkTheme { get; }

    /// <summary>
    /// Desired number of checkerboard tiles across the render width. Used only when
    /// <see cref="CheckerboardCellSizePx"/> is zero. Zero means use
    /// <see cref="CheckerboardPatternBrush.LogicalCellSize"/>.
    /// </summary>
    public int CheckerboardTileCount { get; }

    /// <summary>
    /// Physical pixel cell size for the transparency grid. When set, this is used instead of
    /// <see cref="CheckerboardTileCount"/> so every surface shares the same logical DIP scale.
    /// </summary>
    public int CheckerboardCellSizePx { get; }

    /// <summary>
    /// When true, vector nodes rasterize at the destination surface size and raster media layers
    /// decode at full quality before compositing together in z-order.
    /// </summary>
    public bool UseHybridVectorRasterComposite { get; }

    /// <summary>
    /// When true, a full-frame offscreen pass at <see cref="VectorOutputSize"/> is downsampled into
    /// the fitted content rect. Live audience/stage/preview must leave this false.
    /// </summary>
    public bool UseVectorSupersamplePass { get; }

    /// <summary>Maximum decode edge for raster media when hybrid compositing is enabled.</summary>
    public int MediaDecodeMaxEdge { get; }

    /// <summary>Target pixel size for vector geometry when hybrid compositing is enabled.</summary>
    public PixelSize? VectorOutputSize { get; }

    /// <summary>
    /// When true, live video nodes and backgrounds are skipped in the Win2D pass so the Slide slot
    /// can composite them via <see cref="VideoSurfaceRenderer"/>.
    /// </summary>
    public bool OmitLiveNodes { get; }

    /// <summary>
    /// When true, text is rasterized with grayscale antialiasing (preferred for live output surfaces).
    /// </summary>
    public bool UseGrayscaleTextAntialiasing { get; }

    /// <summary>
    /// Optional node-id filter for partial static batches in layered Slide-slot composition.
    /// </summary>
    public IReadOnlySet<string>? IncludeNodeIds { get; }

    /// <summary>
    /// When false, slide background color/gradient/still is skipped so upper static runs composite transparently.
    /// </summary>
    public bool DrawSlideBackground { get; }

    /// <summary>
    /// Optional theme pattern-cell color. Alternate cells stay alpha so host <c>LayerFillColorDefaultBrush</c>
    /// paper shows through (REQ-EDT-022).
    /// </summary>
    public Color? CheckerboardPatternFill { get; }

    /// <summary>Returns a copy with hybrid vector/raster compositing enabled for the given output size.</summary>
    public SceneDrawOptions WithHybridVectorOutput(PixelSize vectorOutputSize, bool useVectorSupersamplePass = false) =>
        new(
            ShowTransparencyPattern,
            PreviewBackgroundFill,
            IsDarkTheme,
            CheckerboardTileCount,
            useHybridVectorRasterComposite: true,
            useVectorSupersamplePass: useVectorSupersamplePass,
            mediaDecodeMaxEdge: MediaDecodeMaxEdge,
            vectorOutputSize: vectorOutputSize,
            checkerboardCellSizePx: CheckerboardCellSizePx,
            omitLiveNodes: OmitLiveNodes,
            useGrayscaleTextAntialiasing: UseGrayscaleTextAntialiasing,
            includeNodeIds: IncludeNodeIds,
            drawSlideBackground: DrawSlideBackground,
            checkerboardPatternFill: CheckerboardPatternFill);

    /// <summary>Returns a copy that omits or includes live nodes in the Win2D raster pass.</summary>
    public SceneDrawOptions WithOmitLiveNodes(bool omitLiveNodes) =>
        new(
            ShowTransparencyPattern,
            PreviewBackgroundFill,
            IsDarkTheme,
            CheckerboardTileCount,
            UseHybridVectorRasterComposite,
            UseVectorSupersamplePass,
            MediaDecodeMaxEdge,
            VectorOutputSize,
            CheckerboardCellSizePx,
            omitLiveNodes,
            UseGrayscaleTextAntialiasing,
            IncludeNodeIds,
            DrawSlideBackground,
            CheckerboardPatternFill);

    /// <summary>Returns a copy restricted to the given node ids.</summary>
    public SceneDrawOptions WithIncludeNodeIds(IReadOnlySet<string>? includeNodeIds) =>
        new(
            ShowTransparencyPattern,
            PreviewBackgroundFill,
            IsDarkTheme,
            CheckerboardTileCount,
            UseHybridVectorRasterComposite,
            UseVectorSupersamplePass,
            MediaDecodeMaxEdge,
            VectorOutputSize,
            CheckerboardCellSizePx,
            OmitLiveNodes,
            UseGrayscaleTextAntialiasing,
            includeNodeIds,
            DrawSlideBackground,
            CheckerboardPatternFill);

    /// <summary>Returns a copy that enables or disables painting the slide background.</summary>
    public SceneDrawOptions WithDrawSlideBackground(bool drawSlideBackground) =>
        new(
            ShowTransparencyPattern,
            PreviewBackgroundFill,
            IsDarkTheme,
            CheckerboardTileCount,
            UseHybridVectorRasterComposite,
            UseVectorSupersamplePass,
            MediaDecodeMaxEdge,
            VectorOutputSize,
            CheckerboardCellSizePx,
            OmitLiveNodes,
            UseGrayscaleTextAntialiasing,
            IncludeNodeIds,
            drawSlideBackground,
            CheckerboardPatternFill);

    /// <summary>Returns a copy that enables or disables the transparency checkerboard.</summary>
    public SceneDrawOptions WithTransparencyPattern(bool showTransparencyPattern) =>
        new(
            showTransparencyPattern,
            PreviewBackgroundFill,
            IsDarkTheme,
            CheckerboardTileCount,
            UseHybridVectorRasterComposite,
            UseVectorSupersamplePass,
            MediaDecodeMaxEdge,
            VectorOutputSize,
            CheckerboardCellSizePx,
            OmitLiveNodes,
            UseGrayscaleTextAntialiasing,
            IncludeNodeIds,
            DrawSlideBackground,
            CheckerboardPatternFill);

    /// <summary>Returns a copy with a host theme color for checkerboard pattern cells.</summary>
    public SceneDrawOptions WithCheckerboardPatternFill(Color? checkerboardPatternFill) =>
        new(
            ShowTransparencyPattern,
            PreviewBackgroundFill,
            IsDarkTheme,
            CheckerboardTileCount,
            UseHybridVectorRasterComposite,
            UseVectorSupersamplePass,
            MediaDecodeMaxEdge,
            VectorOutputSize,
            CheckerboardCellSizePx,
            OmitLiveNodes,
            UseGrayscaleTextAntialiasing,
            IncludeNodeIds,
            DrawSlideBackground,
            checkerboardPatternFill);

    /// <summary>Preview/thumbnail/editor surfaces with optional custom fill behind transparency.</summary>
    /// <param name="previewBackgroundFill">Optional fill behind transparency; 100% opacity hides the checkerboard.</param>
    /// <param name="isDarkTheme">True when the host UI is in dark mode.</param>
    /// <param name="checkerboardTileCount">Desired tiles across the render width (0 = fixed fallback).</param>
    /// <param name="checkerboardCellSizePx">Physical pixel cell size (0 = derive from tile count or logical size).</param>
    public static SceneDrawOptions ForPreview(
        Color? previewBackgroundFill = null,
        bool isDarkTheme = false,
        int checkerboardTileCount = 0,
        int checkerboardCellSizePx = 0) =>
        new(showTransparencyPattern: true,
            previewBackgroundFill: previewBackgroundFill,
            isDarkTheme: isDarkTheme,
            checkerboardTileCount: checkerboardTileCount,
            checkerboardCellSizePx: checkerboardCellSizePx);
}
