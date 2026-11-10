namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Inspector and canvas numeric rounding (REQ-EDT-023, REQ-SEL-046).
/// Application-owned so host NumberBox formatters and canvas transforms share one rule.
/// </summary>
public static class EditorNumericPrecision
{
    public const int InspectorDecimalPlaces = 2;

    /// <summary>
    /// Rounds to at most <paramref name="places"/> decimal places (nearest, ties away from zero).
    /// Inspector numeric fields use two places except whole-pixel geometry.
    /// </summary>
    public static double RoundInspectorDecimal(double value, int places = InspectorDecimalPlaces)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return value;

        places = Math.Clamp(places, 0, 6);
        return Math.Round(value, places, MidpointRounding.AwayFromZero);
    }

    /// <summary>Nearest whole presentation pixel (REQ-SEL-046).</summary>
    public static double RoundPresentationPixel(double value) =>
        RoundInspectorDecimal(value, 0);

    /// <summary>Opacity 0–1 matching a percent field with two decimal places.</summary>
    public static double RoundOpacityUnit(double value) =>
        Math.Clamp(RoundInspectorDecimal(value * 100d) / 100d, 0d, 1d);
}
