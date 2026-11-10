namespace ChurchPresenter.Hosting;

using Microsoft.UI.Xaml.Media;

/// <summary>Scale and layout traces for deck thumbnail raster and card fit verification.</summary>
internal static class DeckThumbnailLayoutDiagnostics
{
    public static void LogRaster(
        string slideId,
        string moment,
        int rasterWidth,
        int rasterHeight,
        int slotPixelWidth,
        int slotPixelHeight)
    {
        double supersample = slotPixelWidth > 0 ? rasterWidth / (double)slotPixelWidth : 0;
        ShowNavigationDiagnostics.Log(
            "DeckThumb.Raster",
            $"moment={moment} slide={slideId} raster={rasterWidth}x{rasterHeight} " +
            $"slot={slotPixelWidth}x{slotPixelHeight} supersample={supersample:F2}x");
    }

    public static void LogSurfaceFit(
        string? slideId,
        double slotWidth,
        double slotHeight,
        double hostWidth,
        double hostHeight,
        double imageWidth,
        double imageHeight,
        Stretch stretch)
    {
        if (slotWidth <= 0 || slotHeight <= 0)
            return;

        double sourceWidth = imageWidth > 0 ? imageWidth : slotWidth;
        double sourceHeight = imageHeight > 0 ? imageHeight : slotHeight;
        double scale = stretch switch
        {
            Stretch.Uniform => Math.Min(slotWidth / sourceWidth, slotHeight / sourceHeight),
            Stretch.UniformToFill => Math.Max(slotWidth / sourceWidth, slotHeight / sourceHeight),
            Stretch.Fill => double.NaN,
            _ => 1,
        };

        double contentWidth = double.IsNaN(scale) ? slotWidth : sourceWidth * scale;
        double contentHeight = double.IsNaN(scale) ? slotHeight : sourceHeight * scale;
        double offsetX = (slotWidth - contentWidth) / 2.0;
        double offsetY = (slotHeight - contentHeight) / 2.0;
        bool centered = Math.Abs(offsetX) < 1.5 && Math.Abs(offsetY) < 1.5;
        bool fills = stretch == Stretch.Fill
            || (Math.Abs(contentWidth - slotWidth) < 1.5 && Math.Abs(contentHeight - slotHeight) < 1.5);

        string slide = string.IsNullOrWhiteSpace(slideId) ? "?" : slideId;
        ShowNavigationDiagnostics.Log(
            "DeckThumb.Fit",
            $"slide={slide} slot={slotWidth:F1}x{slotHeight:F1} host={hostWidth:F1}x{hostHeight:F1} " +
            $"image={imageWidth:F1}x{imageHeight:F1} stretch={stretch} scale={scale:F3} " +
            $"content={contentWidth:F1}x{contentHeight:F1} offset=({offsetX:F1},{offsetY:F1}) " +
            $"centered={centered} fills={fills}");
    }
}
