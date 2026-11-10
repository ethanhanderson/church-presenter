namespace ChurchPresenter.Backend.Rendering;

/// <summary>Shared rendering scale and quality constants.</summary>
public static class RenderProfileConstants
{
    /// <summary>
    /// Default vector supersample factor for audience, stage, preview, and editor surfaces.
    /// Vectors rasterize at destination <c>ContentPixelSize</c> with Direct2D antialiasing — not
    /// a retina-2× full-frame offscreen pass scaled down from 8K on a 4K output.
    /// </summary>
    public const int DefaultVectorSupersampleFactor = 1;

    /// <summary>
    /// Thumbnail-only supersample factor. Small deck cards MAY rasterize at 2× slot pixels for
    /// sharper text at card scale; IMAG paths must not use this factor.
    /// </summary>
    public const int ThumbnailVectorSupersampleFactor = 2;

    /// <summary>Minimum decode or raster edge for any surface.</summary>
    public const int MinRasterEdge = 64;
}
