using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// Sizes the centered presentation host inside fullscreen audience/stage output windows
/// so the canonical mirror fills the slot and stays letterboxed when the monitor aspect
/// differs from the logical screen render size. Operator preview does not use this path:
/// the Show card is sized to the selected screen aspect and paints full-bleed.
/// </summary>
internal static class OutputHostFrameLayout
{
    /// <summary>Default fit for live output windows: uniform scale, centered letterboxing.</summary>
    internal const Stretch DefaultOutputStretch = Stretch.Uniform;

    internal static void Apply(
        Grid frame,
        Grid contentHost,
        double framePixelWidth,
        double framePixelHeight,
        Stretch stretch = DefaultOutputStretch)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(contentHost);

        if (frame.ActualWidth <= 0 || frame.ActualHeight <= 0 || framePixelWidth <= 0 || framePixelHeight <= 0)
            return;

        double displayScale = frame.XamlRoot?.RasterizationScale ?? 1.0;
        ApplyToContentHost(
            contentHost,
            frame.ActualWidth,
            frame.ActualHeight,
            framePixelWidth,
            framePixelHeight,
            stretch,
            displayScale);
    }

    /// <summary>
    /// Letterboxes <paramref name="contentHost"/> inside explicit available DIPs using the same math
    /// as audience/stage output windows.
    /// </summary>
    internal static OutputPreviewMirrorLayout.SlotMetrics ApplyToContentHost(
        Grid contentHost,
        double availableWidthDip,
        double availableHeightDip,
        double framePixelWidth,
        double framePixelHeight,
        Stretch stretch,
        double displayScale)
    {
        ArgumentNullException.ThrowIfNull(contentHost);

        OutputPreviewMirrorLayout.SlotMetrics slot = OutputPreviewMirrorLayout.ComputeSlot(
            availableWidthDip,
            availableHeightDip,
            framePixelWidth,
            framePixelHeight,
            stretch,
            displayScale);

        contentHost.Width = slot.ContentWidthDip;
        contentHost.Height = slot.ContentHeightDip;
        return slot;
    }
}
