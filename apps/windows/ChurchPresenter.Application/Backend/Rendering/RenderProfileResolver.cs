using ChurchPresenter.Backend.Pipeline.Cues;

namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Central factory for <see cref="RenderProfile"/> instances. Replaces scattered supersample and
/// card-raster math in LayerStackHost, OutputPreviewSlideSharpenLayer, DeckThumbnailCardRaster,
/// SceneCompositor, and ThumbnailEngine.
/// </summary>
public static class RenderProfileResolver
{
    /// <summary>Canonical live audience/stage compositor slot at screen native resolution.</summary>
    public static RenderProfile ForLiveOutput(
        PixelSize screenRenderSize,
        PixelSize sceneNativeSize,
        ResourceStamp? resourceStamp = null) =>
        CreateUniformProfile(
            RenderIntent.AudienceOutput,
            screenRenderSize,
            sceneNativeSize,
            displayScale: 1.0,
            vectorSupersampleFactor: RenderProfileConstants.DefaultVectorSupersampleFactor,
            resourceStamp: resourceStamp);

    /// <summary>Stage confidence display uses the same scale contract as audience output.</summary>
    public static RenderProfile ForStageOutput(
        PixelSize screenRenderSize,
        PixelSize sceneNativeSize,
        ResourceStamp? resourceStamp = null) =>
        CreateUniformProfile(
            RenderIntent.StagePreview,
            screenRenderSize,
            sceneNativeSize,
            displayScale: 1.0,
            vectorSupersampleFactor: RenderProfileConstants.DefaultVectorSupersampleFactor,
            resourceStamp: resourceStamp);

    /// <summary>Operator preview sharpen path at preview-slot physical pixels.</summary>
    public static RenderProfile ForPreviewSlot(
        int contentPixelWidth,
        int contentPixelHeight,
        PixelSize sceneNativeSize) =>
        CreateUniformProfile(
            RenderIntent.Preview,
            new PixelSize(Math.Max(1, contentPixelWidth), Math.Max(1, contentPixelHeight)),
            sceneNativeSize,
            displayScale: 1.0,
            vectorSupersampleFactor: RenderProfileConstants.DefaultVectorSupersampleFactor,
            resourceStamp: null);

    /// <summary>
    /// Show deck card raster: monitor-scaled slot × thumbnail supersample (2×) with slide aspect preserved.
    /// </summary>
    public static RenderProfile ForDeckThumbnail(
        double logicalSlotWidth,
        double logicalSlotHeight,
        double displayScale,
        PixelSize sceneNativeSize)
    {
        PixelSize slot = ResolveSlotPixels(logicalSlotWidth, logicalSlotHeight, displayScale);
        PixelSize raster = ResolveCardRasterSize(slot, sceneNativeSize);
        PixelSize content = SlideSceneFitter.ResolveUniformContentSize(sceneNativeSize, raster);
        return new RenderProfile(
            RenderIntent.Thumbnail,
            raster,
            content,
            displayScale,
            RenderProfileConstants.ThumbnailVectorSupersampleFactor,
            RenderFitMode.Uniform);
    }

    /// <summary>
    /// Interactive editor/reflow/themes canvas at on-screen artboard density (layout DIP already
    /// includes zoom; multiplied by rasterization scale). Target pixels are the Uniform-fitted
    /// slide rectangle, never a non-matching host slot that would Fill-stretch 16:9 content.
    /// Not document pixels inside a Viewbox.
    /// </summary>
    public static RenderProfile ForEditorViewport(
        double layoutWidthDip,
        double layoutHeightDip,
        double rasterizationScale,
        PixelSize sceneNativeSize)
    {
        double scale = rasterizationScale > 0 ? rasterizationScale : 1.0;
        PixelSize slot = LastMileRasterBudget.ResolveEditorRasterSize(
            layoutWidthDip,
            layoutHeightDip,
            scale);
        PixelSize artboard = sceneNativeSize.IsConfigured
            ? SlideSceneFitter.ResolveUniformContentSize(sceneNativeSize, slot)
            : slot;
        return new RenderProfile(
            RenderIntent.Editor,
            artboard,
            artboard,
            scale,
            RenderProfileConstants.DefaultVectorSupersampleFactor);
    }

    /// <summary>Lossless export at native slide resolution without supersampling.</summary>
    public static RenderProfile ForExport(PixelSize sceneNativeSize) =>
        new(
            RenderIntent.Export,
            sceneNativeSize,
            sceneNativeSize,
            displayScale: 1.0,
            vectorSupersampleFactor: 1);

    /// <summary>Cache stamp from a compiled scene identity (REQ-RND-019).</summary>
    public static ResourceStamp StampFromScene(SlideScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return new ResourceStamp
        {
            ContentVersion = scene.Version,
            ResourceHash = scene.Id,
        };
    }

    /// <summary>Explicit raster job for compiler/raster benchmarks (factor may exceed 1).</summary>
    public static RenderProfile ForBenchmark(PixelSize targetPixelSize, PixelSize sceneNativeSize, int vectorSupersampleFactor = 1) =>
        CreateUniformProfile(
            RenderIntent.Benchmark,
            targetPixelSize,
            sceneNativeSize,
            displayScale: 1.0,
            vectorSupersampleFactor: vectorSupersampleFactor);

    /// <summary>Card preview slot converted to physical pixels using monitor scale.</summary>
    public static PixelSize ResolveSlotPixels(double logicalWidth, double logicalHeight, double displayScale)
    {
        double scale = displayScale > 0 ? displayScale : 1.0;
        int width = Math.Max(1, (int)Math.Round(logicalWidth * scale));
        int height = Math.Max(1, (int)Math.Round(logicalHeight * scale));
        return new PixelSize(width, height);
    }

    /// <summary>Card-scale hybrid raster surface with slide aspect preserved.</summary>
    public static PixelSize ResolveCardRasterSize(PixelSize slotPixels, PixelSize sceneNativeSize)
    {
        int rasterWidth = Math.Max(1, slotPixels.Width * RenderProfileConstants.ThumbnailVectorSupersampleFactor);
        int rasterHeight = sceneNativeSize.Width > 0 && sceneNativeSize.Height > 0
            ? Math.Max(1, (int)Math.Round(rasterWidth * sceneNativeSize.Height / (double)sceneNativeSize.Width))
            : Math.Max(1, slotPixels.Height * RenderProfileConstants.ThumbnailVectorSupersampleFactor);
        return new PixelSize(rasterWidth, rasterHeight);
    }

    private static RenderProfile CreateUniformProfile(
        RenderIntent intent,
        PixelSize targetPixelSize,
        PixelSize sceneNativeSize,
        double displayScale,
        int vectorSupersampleFactor,
        ResourceStamp? resourceStamp = null)
    {
        PixelSize content = SlideSceneFitter.ResolveUniformContentSize(sceneNativeSize, targetPixelSize);
        return new RenderProfile(
            intent,
            targetPixelSize,
            content,
            displayScale,
            vectorSupersampleFactor,
            RenderFitMode.Uniform,
            resourceStamp);
    }
}
