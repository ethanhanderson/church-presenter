using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Services.Show;

namespace ChurchPresenter.Hosting;

/// <summary>Runtime logging for deck thumbnail vector-composite validation.</summary>
public static class DeckThumbnailVectorCompositeDiagnostics
{
    /// <summary>Logs composite metrics and validation for agent and runtime verification.</summary>
    public static DeckThumbnailVectorCompositeMetrics.ValidationResult LogComposite(
        string slideId,
        string moment,
        SlideScene scene,
        DeckThumbnailRasterLayout layout,
        SceneDrawOptions options,
        int rasterWidth,
        int rasterHeight,
        int mediaDecodeEdge)
    {
        PixelSize sceneNative = scene.RenderSize;
        PixelSize expectedCardRaster = DeckThumbnailRasterMetrics.ResolveDeckThumbnailCardRasterSize(
            layout,
            sceneNative);
        SlideSceneNodeCounts nodeCounts = SlideSceneNodeCounts.Count(scene);
        PixelSize slotPixels = DeckThumbnailRasterMetrics.ResolveSlotPixelSize(layout);
        int sceneNativeMaxEdge = Math.Max(sceneNative.Width, sceneNative.Height);

        DeckThumbnailVectorCompositeMetrics.ValidationResult validation =
            DeckThumbnailVectorCompositeMetrics.Validate(
                expectedCardRaster,
                new PixelSize(rasterWidth, rasterHeight),
                mediaDecodeEdge,
                slotPixels.Width,
                sceneNativeMaxEdge,
                nodeCounts,
                options.UseHybridVectorRasterComposite);

        ShowNavigationDiagnostics.Log(
            "DeckThumb.VectorComposite",
            $"moment={moment} slide={slideId} strategy={DeckThumbnailVectorCompositeMetrics.StrategyCardScaleHybrid} " +
            $"scene={sceneNative.Width}x{sceneNative.Height} expected={expectedCardRaster.Width}x{expectedCardRaster.Height} " +
            $"raster={rasterWidth}x{rasterHeight} mediaDecode={mediaDecodeEdge} slot={slotPixels.Width}x{slotPixels.Height} " +
            $"nodes=text:{nodeCounts.Text} shape:{nodeCounts.Shape} vector:{nodeCounts.Vector} media:{nodeCounts.Media} " +
            validation.Summary);

        if (!validation.Pass)
        {
            ShowNavigationDiagnostics.Log(
                "DeckThumb.VectorComposite.Fail",
                $"moment={moment} slide={slideId} {validation.Summary}");
        }

        return validation;
    }
}
