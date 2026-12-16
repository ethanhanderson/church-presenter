using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls;

using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Maps a host-neutral <see cref="RenderProfile"/> to Win2D <see cref="SceneDrawOptions"/>.
/// </summary>
public static class SceneDrawOptionsFactory
{
    /// <summary>Builds draw options from a render profile and media decode edge.</summary>
    public static SceneDrawOptions FromProfile(
        RenderProfile profile,
        PixelSize sceneNativeSize,
        bool isDarkTheme = false,
        Color? previewBackgroundFill = null,
        int checkerboardTileCount = 0,
        int referenceMonitorMaxEdge = 0,
        int checkerboardCellSizePx = 0,
        bool omitLiveNodes = false)
    {
        ArgumentNullException.ThrowIfNull(profile);

        int mediaDecodeMaxEdge = MediaDecodePolicy.ResolveMaxEdge(
            profile,
            sceneNativeSize,
            referenceMonitorMaxEdge: referenceMonitorMaxEdge);
        int cellSizePx = checkerboardCellSizePx > 0
            ? checkerboardCellSizePx
            : CheckerboardPatternBrush.ResolvePixelCellSize(
                profile.DisplayScale,
                profile.VectorSupersampleFactor);

        if (!profile.UseHybridVectorRasterComposite)
        {
            return new SceneDrawOptions(
                showTransparencyPattern: profile.ShowTransparencyPattern,
                previewBackgroundFill: previewBackgroundFill,
                isDarkTheme: isDarkTheme,
                checkerboardTileCount: checkerboardTileCount,
                checkerboardCellSizePx: cellSizePx,
                omitLiveNodes: omitLiveNodes,
                useGrayscaleTextAntialiasing: UseGrayscaleTextForIntent(profile.Intent));
        }

        (PixelSize vectorOutputSize, bool useVectorSupersamplePass) = ResolveHybridVectorRaster(profile);

        return new SceneDrawOptions(
            showTransparencyPattern: profile.ShowTransparencyPattern,
            previewBackgroundFill: previewBackgroundFill,
            isDarkTheme: isDarkTheme,
            checkerboardTileCount: checkerboardTileCount,
            useHybridVectorRasterComposite: true,
            useVectorSupersamplePass: useVectorSupersamplePass,
            mediaDecodeMaxEdge: mediaDecodeMaxEdge,
            vectorOutputSize: vectorOutputSize,
            checkerboardCellSizePx: cellSizePx,
            omitLiveNodes: omitLiveNodes,
            useGrayscaleTextAntialiasing: UseGrayscaleTextForIntent(profile.Intent));
    }

    // REQ-RND-030 (newer than REQ-OBJ-057): grayscale text antialiasing keeps layer fill colors intact on premultiplied
    // surfaces, so audience, stage, preview, and the Editor artboard all use it. See C237.
    private static bool UseGrayscaleTextForIntent(RenderIntent intent) =>
        intent is RenderIntent.AudienceOutput
            or RenderIntent.StagePreview
            or RenderIntent.Preview
            or RenderIntent.Editor
            or RenderIntent.Benchmark;

    /// <summary>
    /// Live audience/stage/preview: hybrid z-order compositing at fitted destination pixels, no
    /// full-frame supersample offscreen pass (REQ-RND-016, REQ-RND-032).
    /// </summary>
    public static SceneDrawOptions ForLiveOutput(RenderProfile profile, PixelSize sceneNativeSize, bool omitLiveNodes = false) =>
        FromProfile(profile, sceneNativeSize, omitLiveNodes: omitLiveNodes);

    /// <summary>
    /// Deck thumbnail with in-bitmap checkerboard for reliable ClearType text.
    /// Ensures (target, REQ-RND-040): the thumbnail raster stays alpha with no baked grid; the card host paper draws the grid (I45).
    /// Gap: C205 (in-bitmap checkerboard with a content-luminance palette today).
    /// </summary>
    public static SceneDrawOptions ForDeckThumbnail(
        RenderProfile profile,
        PixelSize sceneNativeSize,
        bool isDarkTheme,
        int referenceMonitorMaxEdge) =>
        FromProfile(
            profile,
            sceneNativeSize,
            isDarkTheme: isDarkTheme,
            referenceMonitorMaxEdge: referenceMonitorMaxEdge,
            checkerboardCellSizePx: CheckerboardPatternBrush.ResolvePixelCellSize(
                profile.DisplayScale,
                profile.VectorSupersampleFactor));

    /// <summary>
    /// Audience/stage/preview always rasterize at <see cref="RenderProfile.ContentPixelSize"/> even
    /// when a caller passes <c>VectorSupersampleFactor &gt; 1</c>. Thumbnails/editor may request a
    /// larger vector surface when the profile enables full-frame supersample.
    /// </summary>
    internal static (PixelSize VectorOutputSize, bool UseVectorSupersamplePass) ResolveHybridVectorRaster(RenderProfile profile)
    {
        if (ForcesDestinationPixelRaster(profile.Intent))
        {
            return (profile.ContentPixelSize, UseVectorSupersamplePass: false);
        }

        PixelSize vectorOutputSize = profile.HybridVectorRasterSize;
        bool useSupersamplePass = profile.UsesFullFrameSupersample
            && (vectorOutputSize.Width > profile.ContentPixelSize.Width
                || vectorOutputSize.Height > profile.ContentPixelSize.Height);
        return (vectorOutputSize, useSupersamplePass);
    }

    internal static bool ForcesDestinationPixelRaster(RenderIntent intent) =>
        LastMileRasterBudget.ForcesDestinationPixelRaster(intent);
}
