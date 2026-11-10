namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Pass/fail validation for Show deck thumbnails composited at card scale with hybrid vector+raster draw.
/// </summary>
public static class DeckThumbnailVectorCompositeMetrics
{
    public const string StrategyCardScaleHybrid = "card-scale-hybrid";

    /// <summary>Validation outcome for one deck thumbnail raster.</summary>
    public readonly record struct ValidationResult(
        bool Pass,
        bool HybridEnabled,
        bool CardScaleRaster,
        bool MediaDecodeFullQuality,
        bool TextUsesVectorPath,
        double VectorSupersample,
        string Strategy)
    {
        public string Summary =>
            $"pass={Pass} hybrid={HybridEnabled} cardScale={CardScaleRaster} " +
            $"mediaFullQ={MediaDecodeFullQuality} textVector={TextUsesVectorPath} " +
            $"vectorSupersample={VectorSupersample:F2}x strategy={Strategy}";
    }

    /// <summary>
    /// Validates hybrid vector text rasterized at the supersampled card surface with full-quality media decode.
    /// </summary>
    public static ValidationResult Validate(
        PixelSize expectedCardRasterSize,
        PixelSize rasterSize,
        int mediaDecodeEdge,
        int slotPixelWidth,
        int sceneNativeMaxEdge,
        SlideSceneNodeCounts nodeCounts,
        bool hybridEnabled)
    {
        bool cardScaleRaster =
            rasterSize.Width == expectedCardRasterSize.Width
            && rasterSize.Height == expectedCardRasterSize.Height;

        bool mediaFullQuality = !nodeCounts.HasRaster
            || mediaDecodeEdge >= sceneNativeMaxEdge;

        bool textUsesVectorPath = !nodeCounts.HasText
            || (hybridEnabled && cardScaleRaster);

        double vectorSupersample = slotPixelWidth > 0
            ? rasterSize.Width / (double)slotPixelWidth
            : 0;

        bool pass = hybridEnabled
            && cardScaleRaster
            && textUsesVectorPath
            && mediaFullQuality;

        return new ValidationResult(
            pass,
            hybridEnabled,
            cardScaleRaster,
            mediaFullQuality,
            textUsesVectorPath,
            vectorSupersample,
            StrategyCardScaleHybrid);
    }
}
