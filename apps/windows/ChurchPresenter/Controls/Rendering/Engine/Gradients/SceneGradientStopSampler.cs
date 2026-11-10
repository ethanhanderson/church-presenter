#nullable enable

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;

using Microsoft.Graphics.Canvas.Brushes;

using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine.Gradients;

/// <summary>
/// Maps document gradient stops (position 0–100) onto Win2D stops (0–1).
/// </summary>
internal static class SceneGradientStopSampler
{
    public static CanvasGradientStop[] Build(IReadOnlyList<SceneGradientStop> stops, double opacity) =>
        stops
            .OrderBy(static stop => stop.Position)
            .Select(stop => new CanvasGradientStop
            {
                Position = (float)Math.Clamp(stop.Position / 100d, 0d, 1d),
                Color = SceneColor.WithOpacity(
                    SceneColor.Parse(stop.Color, SceneColor.Black),
                    opacity * Math.Clamp(stop.Opacity, 0d, 1d)),
            })
            .ToArray();

    public static Color Sample(CanvasGradientStop[] stops, float position)
    {
        if (stops.Length == 0)
            return SceneColor.Black;

        if (stops.Length == 1)
            return stops[0].Color;

        for (int index = 1; index < stops.Length; index++)
        {
            CanvasGradientStop previous = stops[index - 1];
            CanvasGradientStop current = stops[index];
            if (position > current.Position)
                continue;

            float range = Math.Max(1e-5f, current.Position - previous.Position);
            float t = (position - previous.Position) / range;
            return Lerp(previous.Color, current.Color, t);
        }

        return stops[^1].Color;
    }

    private static Color Lerp(Color from, Color to, float t)
    {
        byte a = (byte)(from.A + (to.A - from.A) * t);
        byte r = (byte)(from.R + (to.R - from.R) * t);
        byte g = (byte)(from.G + (to.G - from.G) * t);
        byte b = (byte)(from.B + (to.B - from.B) * t);
        return Color.FromArgb(a, r, g, b);
    }
}
