using Microsoft.UI.Xaml.Media;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Views;

/// <summary>Builds the black fade overlays that edge-blend one projector image into its neighbour (I151).</summary>
internal static class EdgeBlendBrushes
{
    private const int StopCount = 12;
    private const double DisplayGamma = 2.2;

    /// <summary>Creates a horizontal fade: transparent at the inner start of the overlap, opaque black at the panel edge.</summary>
    /// <param name="edgeOnLeft">True when the panel edge is the left edge of the overlay (left overlap).</param>
    internal static LinearGradientBrush Create(bool edgeOnLeft)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
        };

        for (int i = 0; i < StopCount; i++)
        {
            double offset = (double)i / (StopCount - 1);
            double towardEdge = edgeOnLeft ? 1 - offset : offset;
            byte alpha = (byte)Math.Round(255 * Alpha(towardEdge));
            brush.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Offset = offset, Color = Color.FromArgb(alpha, 0, 0, 0) });
        }

        return brush;
    }

    /// <summary>Overlay alpha at <paramref name="t"/> (0 at the inner start, 1 at the panel edge).</summary>
    /// <remarks>Ensures: brightness follows a smoothstep in linear light, then display gamma, so the two overlapping images sum to constant light.</remarks>
    internal static double Alpha(double t)
    {
        double clamped = Math.Clamp(t, 0, 1);
        double linear = 1 - (clamped * clamped * (3 - (2 * clamped)));
        return 1 - Math.Pow(linear, 1 / DisplayGamma);
    }
}
