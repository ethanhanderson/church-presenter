using ChurchPresenter.Backend.Output;

using ChurchPresenter.Backend.Rendering;

using ChurchPresenter.Models.Output;

using ChurchPresenter.Services.Output;



using Microsoft.Extensions.DependencyInjection;



namespace ChurchPresenter.Services.Show;



/// <summary>
/// Resolves deck thumbnail card-slot pixels, card-scale raster size, and monitor metadata for cache keys.
/// </summary>

internal static class DeckThumbnailRasterMetrics
{
    /// <summary>
    /// Returns the connected audience monitor and its configured render surface when output is ready.
    /// </summary>
    public static bool TryResolveAudienceRasterTarget(out MonitorInfoDto monitor, out PixelSize audienceSurfaceSize)

    {

        monitor = null!;

        audienceSurfaceSize = PixelSize.Unconfigured;



        OutputTopologySnapshot? snapshot = App.Services?.GetService<IOutputTopologyService>()?.GetSnapshot();
        if (snapshot is null)
            return false;

        if (!snapshot.Screens.TryGetValue(OutputScreenIds.Main, out OutputScreen? screen)
            || !screen.RenderSize.IsConfigured)
        {
            return false;
        }

        MonitorInfoDto? reference = snapshot.ResolveHighestDpiMonitor(OutputScreenIds.Main);
        if (reference is null)
        {
            reference = snapshot.ConnectedDisplays.Values
                .OrderByDescending(static m => m.DpiX)
                .ThenByDescending(static m => m.Width * m.Height)
                .FirstOrDefault(static m => m.IsPrimary)
                ?? snapshot.ConnectedDisplays.Values
                    .OrderByDescending(static m => m.DpiX)
                    .ThenByDescending(static m => m.Width * m.Height)
                    .FirstOrDefault();
        }

        if (reference is null)
            return false;

        monitor = reference;
        audienceSurfaceSize = screen.RenderSize;
        return true;

    }



    /// <summary>
    /// Returns the connected audience monitor with the highest effective DPI, if configured.
    /// </summary>

    public static bool TryResolveAudienceReferenceMonitor(out MonitorInfoDto monitor) =>

        TryResolveAudienceRasterTarget(out monitor, out _);



    public static int DisplayScaleBucket(MonitorInfoDto referenceMonitor) =>

        (int)Math.Round(referenceMonitor.EffectiveDpiScale * 100, MidpointRounding.AwayFromZero);



    public static DeckThumbnailRasterLayout CreateLayout(

        double displayLogicalWidth,

        double displayLogicalHeight,

        PixelSize slideNativeSize,

        PixelSize audienceSurfaceSize,

        MonitorInfoDto referenceMonitor)

    {

        ArgumentNullException.ThrowIfNull(referenceMonitor);



        PixelSize contentPixels = SlideSceneFitter.ResolveUniformContentSize(slideNativeSize, audienceSurfaceSize);

        return new DeckThumbnailRasterLayout

        {

            LogicalWidth = displayLogicalWidth,

            LogicalHeight = displayLogicalHeight,

            DpiX = referenceMonitor.DpiX,

            DpiY = referenceMonitor.DpiY,

            ReferenceMonitorIndex = referenceMonitor.Index,

            AudienceSurfaceSize = audienceSurfaceSize,

            MediaDecodeMaxEdge = referenceMonitor.MaxEdge,

            PixelSize = contentPixels,

        };

    }



    public static int ResolveFullQualityMediaDecodeSize(PixelSize sceneRenderSize, int monitorMaxEdge = 0)
    {
        var profile = new RenderProfile(
            RenderIntent.Thumbnail,
            sceneRenderSize,
            sceneRenderSize);
        return MediaDecodePolicy.ResolveMaxEdge(
            profile,
            sceneRenderSize,
            referenceMonitorMaxEdge: monitorMaxEdge);
    }



    /// <summary>Physical deck card slot pixels from logical layout and monitor scale.</summary>

    public static PixelSize ResolveSlotPixelSize(DeckThumbnailRasterLayout layout)

    {

        ArgumentNullException.ThrowIfNull(layout);

        return DeckThumbnailCardRaster.ResolveSlotPixels(

            layout.LogicalWidth,

            layout.LogicalHeight,

            layout.DisplayScale);

    }



    /// <summary>Card-scale hybrid raster surface (2× slot pixels, slide aspect preserved).</summary>

    public static PixelSize ResolveDeckThumbnailCardRasterSize(

        DeckThumbnailRasterLayout layout,

        PixelSize sceneRenderSize)

    {

        ArgumentNullException.ThrowIfNull(layout);

        return DeckThumbnailCardRaster.ResolveCardRasterSize(

            layout.LogicalWidth,

            layout.LogicalHeight,

            layout.DisplayScale,

            sceneRenderSize);

    }

}


