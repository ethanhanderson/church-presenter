using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// Logical thumbnail card size and audience-monitor DPI used to raster with the same fitted-scene
/// path as audience output (DIP-sized target + assigned display DPI).
/// </summary>
public sealed class DeckThumbnailRasterLayout
{
    public required double LogicalWidth { get; init; }

    public required double LogicalHeight { get; init; }

    public required float DpiX { get; init; }

    public float DpiY { get; init; } = 96f;

    public int ReferenceMonitorIndex { get; init; } = -1;

    /// <summary>Full audience output surface the slide is fitted against.</summary>
    public PixelSize AudienceSurfaceSize { get; init; } = PixelSize.Unconfigured;

    public int MediaDecodeMaxEdge { get; init; }

    public double DisplayScale => DpiX / 96.0;

    public float Dpi => DpiX;

    public PixelSize PixelSize { get; init; } = PixelSize.Unconfigured;
}
