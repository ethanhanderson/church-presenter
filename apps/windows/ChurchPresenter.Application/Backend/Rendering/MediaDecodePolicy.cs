namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Central media decode edge policy. Replaces scattered max-edge formulas in LayerStackHost,
/// OutputPreviewSlideSharpenLayer, SceneCompositor, ThumbnailEngine, and DeckThumbnailRasterMetrics.
/// </summary>
public static class MediaDecodePolicy
{
    /// <summary>
    /// Resolves the longest decode edge for raster media given the render profile and scene.
    /// Ensures: result = max(target edge, content edge, scene native edge, source natural edge when known) (REQ-RND-017); never an extra 4096 clamp.
    /// Gap: C206 (an extra fifth term <c>referenceMonitorMaxEdge</c> and a <c>MinRasterEdge</c> floor exist).
    /// </summary>
    /// <param name="profile">Active render profile for the surface.</param>
    /// <param name="sceneNativeSize">Compiled scene native dimensions.</param>
    /// <param name="sourceNaturalSize">Optional intrinsic media dimensions when known.</param>
    /// <param name="referenceMonitorMaxEdge">
    /// Optional audience monitor max edge for deck thumbnails (full-quality bar).
    /// </param>
    public static int ResolveMaxEdge(
        RenderProfile profile,
        PixelSize sceneNativeSize,
        PixelSize? sourceNaturalSize = null,
        int referenceMonitorMaxEdge = 0)
    {
        ArgumentNullException.ThrowIfNull(profile);

        int targetEdge = Math.Max(profile.TargetPixelSize.Width, profile.TargetPixelSize.Height);
        int contentEdge = Math.Max(profile.ContentPixelSize.Width, profile.ContentPixelSize.Height);
        int sceneEdge = Math.Max(sceneNativeSize.Width, sceneNativeSize.Height);
        int sourceEdge = sourceNaturalSize is { Width: > 0, Height: > 0 } natural
            ? Math.Max(natural.Width, natural.Height)
            : 0;

        int edge = Math.Max(
            Math.Max(targetEdge, contentEdge),
            Math.Max(sceneEdge, Math.Max(sourceEdge, referenceMonitorMaxEdge)));

        return Math.Max(RenderProfileConstants.MinRasterEdge, edge);
    }

    /// <summary>Backward-compatible helper for deck thumbnail layouts with monitor reference edge.</summary>
    public static int ResolveDeckThumbnailMaxEdge(
        RenderProfile profile,
        PixelSize sceneNativeSize,
        int monitorMaxEdge) =>
        ResolveMaxEdge(profile, sceneNativeSize, referenceMonitorMaxEdge: monitorMaxEdge);
}
