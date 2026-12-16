using ChurchPresenter.Backend.Pipeline.Cues;

namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Immutable scale and quality contract for a single raster pass. All surfaces resolve profiles
/// through <see cref="RenderProfileResolver"/> instead of scattered supersample constants (I46).
/// </summary>
public sealed record RenderProfile
{
    /// <summary>
    /// Initializes a render profile.
    /// Ensures: <c>VectorSupersampleFactor == 1</c> for AudienceOutput, StagePreview, and Preview whatever the request (I31); other intents keep a requested factor &gt; 0 (a non-positive request becomes 1).
    /// Ensures: <c>DisplayScale &gt; 0</c> (non-positive becomes 1); <c>ResourceStamp</c> is never null.
    /// </summary>
    public RenderProfile(
        RenderIntent intent,
        PixelSize targetPixelSize,
        PixelSize contentPixelSize,
        double displayScale = 1.0,
        int vectorSupersampleFactor = RenderProfileConstants.DefaultVectorSupersampleFactor,
        RenderFitMode fitMode = RenderFitMode.Uniform,
        ResourceStamp? resourceStamp = null)
    {
        Intent = intent;
        TargetPixelSize = targetPixelSize;
        ContentPixelSize = contentPixelSize;
        DisplayScale = displayScale > 0 ? displayScale : 1.0;
        VectorSupersampleFactor = ResolveVectorSupersampleFactor(intent, vectorSupersampleFactor);
        FitMode = fitMode;
        ResourceStamp = resourceStamp ?? new ResourceStamp();
    }

    /// <summary>Host surface intent (thumbnail, live output, preview, editor, export).</summary>
    public RenderIntent Intent { get; }

    /// <summary>Physical pixel dimensions of the raster surface.</summary>
    public PixelSize TargetPixelSize { get; }

    /// <summary>Uniform-fit content area inside <see cref="TargetPixelSize"/>.</summary>
    public PixelSize ContentPixelSize { get; }

    /// <summary>UI display scale (DIPs to physical pixels).</summary>
    public double DisplayScale { get; }

    /// <summary>
    /// Vector geometry supersample multiplier relative to <see cref="ContentPixelSize"/>.
    /// Audience/stage/preview default is 1 (destination pixels + Direct2D AA). Thumbnail MAY use 2.
    /// </summary>
    public int VectorSupersampleFactor { get; }

    /// <summary>How content is fitted into the target.</summary>
    public RenderFitMode FitMode { get; }

    /// <summary>Content/theme/resource stamp included in raster cache keys (REQ-RND-002, REQ-RND-019).</summary>
    public ResourceStamp ResourceStamp { get; }

    /// <summary>
    /// Pixel size for hybrid vector rasterization (content area × <see cref="VectorSupersampleFactor"/>).
    /// When factor is 1, equals <see cref="ContentPixelSize"/> and the host skips full-frame supersample.
    /// </summary>
    public PixelSize HybridVectorRasterSize
    {
        get
        {
            int width = Math.Max(1, ContentPixelSize.Width * VectorSupersampleFactor);
            int height = ContentPixelSize.Height > 0 && ContentPixelSize.Width > 0
                ? Math.Max(1, (int)Math.Round(width * ContentPixelSize.Height / (double)ContentPixelSize.Width))
                : Math.Max(1, ContentPixelSize.Height * VectorSupersampleFactor);
            return new PixelSize(width, height);
        }
    }

    /// <summary>
    /// True when vector and media nodes are z-ordered in one hybrid pass (not export).
    /// Does not imply full-frame supersampling; with factor 1, raster size is destination pixels.
    /// </summary>
    public bool UseHybridVectorRasterComposite => Intent != RenderIntent.Export;

    /// <summary>True when a full-frame supersample offscreen pass is requested (factor > 1).</summary>
    public bool UsesFullFrameSupersample => VectorSupersampleFactor > 1;

    /// <summary>
    /// Cache identity for static batches and display lists: intent, destination density, and stamp
    /// (REQ-RND-019, REQ-RND-028).
    /// Ensures: the key holds Intent, Target and Content pixel sizes, DisplayScale, factor, FitMode, and <c>ResourceStamp.ToCacheKey()</c>;
    /// two profiles that differ in ContentPixelSize or stamp give different keys (I32). Consumers append batch id, buildIndex, theme variant, and geometry hash (Gap: C235).
    /// </summary>
    public string ToCacheKey() =>
        string.Join(
            '|',
            Intent,
            TargetPixelSize.Width,
            TargetPixelSize.Height,
            ContentPixelSize.Width,
            ContentPixelSize.Height,
            DisplayScale.ToString("G9"),
            VectorSupersampleFactor,
            FitMode,
            ResourceStamp.ToCacheKey());

    /// <summary>
    /// Audience, stage, and preview last-mile raster is destination pixels (REQ-RND-016). Extra SSAA is
    /// ignored for those intents even if a caller passes factor 2.
    /// </summary>
    private static int ResolveVectorSupersampleFactor(RenderIntent intent, int requested)
    {
        int factor = requested > 0
            ? requested
            : RenderProfileConstants.DefaultVectorSupersampleFactor;
        if (LastMileRasterBudget.ForcesDestinationPixelRaster(intent))
            return RenderProfileConstants.DefaultVectorSupersampleFactor;
        return factor;
    }

    /// <summary>True when transparent slide areas may show an in-raster checkerboard.</summary>
    public bool ShowTransparencyPattern =>
        Intent is RenderIntent.Editor or RenderIntent.Preview;
}
