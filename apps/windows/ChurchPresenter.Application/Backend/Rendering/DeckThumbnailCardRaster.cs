namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Resolves deck thumbnail raster dimensions at card scale: hybrid vector+raster compositing
/// fits the slide into supersampled card-slot pixels (no native-size raster or display DPI tricks).
/// </summary>
public static class DeckThumbnailCardRaster
{
    /// <summary>
    /// Vector supersample factor relative to the monitor-scaled card slot.
    /// Matches <see cref="RenderProfileConstants.ThumbnailVectorSupersampleFactor"/>.
    /// </summary>
    public const int VectorSupersampleFactor = RenderProfileConstants.ThumbnailVectorSupersampleFactor;

    /// <summary>Card preview slot converted to physical pixels using monitor scale.</summary>
    public static PixelSize ResolveSlotPixels(double logicalWidth, double logicalHeight, double displayScale)
    {
        int width = Math.Max(1, (int)Math.Round(logicalWidth * displayScale));
        int height = Math.Max(1, (int)Math.Round(logicalHeight * displayScale));
        return new PixelSize(width, height);
    }

    /// <summary>
    /// Card-scale hybrid raster surface: supersampled slot pixels with slide aspect preserved.
    /// </summary>
    public static PixelSize ResolveCardRasterSize(
        double logicalSlotWidth,
        double logicalSlotHeight,
        double displayScale,
        PixelSize sceneNativeSize)
    {
        PixelSize slot = ResolveSlotPixels(logicalSlotWidth, logicalSlotHeight, displayScale);
        int rasterWidth = Math.Max(1, slot.Width * VectorSupersampleFactor);
        int rasterHeight = sceneNativeSize.Width > 0 && sceneNativeSize.Height > 0
            ? Math.Max(1, (int)Math.Round(rasterWidth * sceneNativeSize.Height / (double)sceneNativeSize.Width))
            : Math.Max(1, slot.Height * VectorSupersampleFactor);
        return new PixelSize(rasterWidth, rasterHeight);
    }
}
