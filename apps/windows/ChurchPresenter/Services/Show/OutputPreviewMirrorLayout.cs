using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// Letterbox math for audience and stage output windows. The operator preview card is sized to
/// the selected screen aspect and paints the canonical screen surface mirror full-bleed;
/// this type sizes a window host in DIPs and reports the physical pixel footprint for diagnostics.
/// </summary>
internal static class OutputPreviewMirrorLayout
{
    /// <summary>Letterboxed mirror slot inside an output window host.</summary>
    internal readonly struct SlotMetrics
    {
        public double ContentWidthDip { get; init; }

        public double ContentHeightDip { get; init; }

        public int ContentPixelWidth { get; init; }

        public int ContentPixelHeight { get; init; }

        public double DisplayScale { get; init; }
    }

    internal static SlotMetrics ComputeSlot(
        double innerWidthDip,
        double innerHeightDip,
        double framePixelWidth,
        double framePixelHeight,
        Stretch stretch,
        double displayScale)
    {
        if (innerWidthDip <= 0 || innerHeightDip <= 0 || framePixelWidth <= 0 || framePixelHeight <= 0)
            return default;

        double scale = displayScale > 0 ? displayScale : 1.0;
        (double contentWidthDip, double contentHeightDip) = ComputeContentSizeDip(
            innerWidthDip,
            innerHeightDip,
            framePixelWidth,
            framePixelHeight,
            stretch);

        return new SlotMetrics
        {
            ContentWidthDip = contentWidthDip,
            ContentHeightDip = contentHeightDip,
            ContentPixelWidth = Math.Max(1, (int)Math.Round(contentWidthDip * scale)),
            ContentPixelHeight = Math.Max(1, (int)Math.Round(contentHeightDip * scale)),
            DisplayScale = scale,
        };
    }

    internal static (double WidthDip, double HeightDip) ComputeContentSizeDip(
        double availableWidthDip,
        double availableHeightDip,
        double framePixelWidth,
        double framePixelHeight,
        Stretch stretch)
    {
        if (availableWidthDip <= 0 || availableHeightDip <= 0 || framePixelWidth <= 0 || framePixelHeight <= 0)
            return (0, 0);

        return stretch switch
        {
            Stretch.Fill => (availableWidthDip, availableHeightDip),
            Stretch.UniformToFill => ScaleToFill(availableWidthDip, availableHeightDip, framePixelWidth, framePixelHeight),
            Stretch.None => (Math.Min(availableWidthDip, framePixelWidth), Math.Min(availableHeightDip, framePixelHeight)),
            _ => LetterboxUniform(availableWidthDip, availableHeightDip, framePixelWidth, framePixelHeight),
        };
    }

    private static (double WidthDip, double HeightDip) LetterboxUniform(
        double availableWidthDip,
        double availableHeightDip,
        double framePixelWidth,
        double framePixelHeight)
    {
        double scale = Math.Min(availableWidthDip / framePixelWidth, availableHeightDip / framePixelHeight);
        return (framePixelWidth * scale, framePixelHeight * scale);
    }

    private static (double WidthDip, double HeightDip) ScaleToFill(
        double availableWidthDip,
        double availableHeightDip,
        double framePixelWidth,
        double framePixelHeight)
    {
        double scale = Math.Max(availableWidthDip / framePixelWidth, availableHeightDip / framePixelHeight);
        return (framePixelWidth * scale, framePixelHeight * scale);
    }
}
