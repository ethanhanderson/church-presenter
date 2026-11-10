namespace ChurchPresenter.Services.Show;

/// <summary>
/// Sizes the Show operator preview card to the selected screen's aspect so the canonical
/// frame can fill the paint host without a second letterbox inset.
/// </summary>
internal static class OutputPreviewCardLayout
{
    internal static double HeightForWidth(double widthDip, double framePixelWidth, double framePixelHeight)
    {
        if (widthDip <= 0 || framePixelWidth <= 0 || framePixelHeight <= 0)
            return 0;

        return widthDip * framePixelHeight / framePixelWidth;
    }
}
