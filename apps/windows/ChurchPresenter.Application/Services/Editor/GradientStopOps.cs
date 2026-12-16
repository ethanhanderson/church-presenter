using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Document gradient-stop mutations for the Inspector Gradient family (AUTH-083).
/// </summary>
/// <remarks>
/// Ensures for every operation: stop positions stay in 0–100 (2 decimals) and a list keeps at least
/// <see cref="MinStopCount"/> stops. Flip = <c>100 − position</c>; Rotate = <c>(angle + 90) mod 360</c>.
/// </remarks>
public static class GradientStopOps
{
    public const int MinStopCount = 2;

    public static void ReversePositions(IList<GradientStop> stops)
    {
        foreach (GradientStop stop in stops)
            stop.Position = EditorNumericPrecision.RoundInspectorDecimal(100d - stop.Position);
    }

    public static double RotateAngle(double? angle)
    {
        double next = ((angle ?? 90d) + 90d) % 360d;
        if (next < 0)
            next += 360d;

        return EditorNumericPrecision.RoundInspectorDecimal(next);
    }

    public static bool TryRemoveAt(IList<GradientStop> stops, int index)
    {
        if (stops.Count <= MinStopCount || index < 0 || index >= stops.Count)
            return false;

        stops.RemoveAt(index);
        return true;
    }

    public static int InsertAt(IList<GradientStop> stops, double position, string fallbackColor)
    {
        position = Math.Clamp(EditorNumericPrecision.RoundInspectorDecimal(position), 0d, 100d);
        Sample(stops, position, fallbackColor, out string color, out double opacity);
        var stop = new GradientStop
        {
            Color = color,
            Position = position,
            Opacity = opacity,
        };

        int insertAt = 0;
        while (insertAt < stops.Count && stops[insertAt].Position <= position)
            insertAt++;

        stops.Insert(insertAt, stop);
        return insertAt;
    }

    public static double LargestGapMidpoint(IReadOnlyList<GradientStop> stops)
    {
        if (stops.Count == 0)
            return 50d;

        GradientStop[] ordered = stops.OrderBy(static stop => stop.Position).ToArray();
        double bestFrom = 0d;
        double bestTo = ordered[0].Position;
        double bestGap = ordered[0].Position;

        for (int index = 1; index < ordered.Length; index++)
        {
            double gap = ordered[index].Position - ordered[index - 1].Position;
            if (gap <= bestGap)
                continue;

            bestGap = gap;
            bestFrom = ordered[index - 1].Position;
            bestTo = ordered[index].Position;
        }

        double tail = 100d - ordered[^1].Position;
        if (tail > bestGap)
        {
            bestFrom = ordered[^1].Position;
            bestTo = 100d;
        }

        return EditorNumericPrecision.RoundInspectorDecimal((bestFrom + bestTo) / 2d);
    }

    public static void Sample(
        IEnumerable<GradientStop> stops,
        double position,
        string fallbackColor,
        out string color,
        out double opacity)
    {
        color = string.IsNullOrWhiteSpace(fallbackColor) ? "#FFFFFF" : fallbackColor;
        opacity = 1d;
        GradientStop[] ordered = stops.OrderBy(static stop => stop.Position).ToArray();
        if (ordered.Length == 0)
            return;
        if (position <= ordered[0].Position)
        {
            color = ordered[0].Color;
            opacity = ClampOpacity(ordered[0].Opacity);
            return;
        }

        if (position >= ordered[^1].Position)
        {
            color = ordered[^1].Color;
            opacity = ClampOpacity(ordered[^1].Opacity);
            return;
        }

        for (int index = 1; index < ordered.Length; index++)
        {
            GradientStop previous = ordered[index - 1];
            GradientStop current = ordered[index];
            if (position > current.Position)
                continue;

            double range = Math.Max(1e-6, current.Position - previous.Position);
            double t = (position - previous.Position) / range;
            color = CssHexColor.LerpRgb(previous.Color, current.Color, t);
            opacity = EditorNumericPrecision.RoundOpacityUnit(
                ClampOpacity(previous.Opacity) + ((ClampOpacity(current.Opacity) - ClampOpacity(previous.Opacity)) * t));
            return;
        }
    }

    public static double ClampOpacity(double opacity) =>
        Math.Clamp(opacity, 0d, 1d);
}
