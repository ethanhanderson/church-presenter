namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Stroke join, miter, and width-profile contracts (REQ-OBJ-013).
/// </summary>
public static class StrokePaintOptions
{
    public const double DefaultMiterAngleDegrees = 28.96;

    public static IReadOnlyList<string> StyleValues { get; } =
        ["solid", "squareDash", "shortDash", "longDash"];

    public static IReadOnlyList<string> WidthProfileValues { get; } =
        ["uniform", "wedge", "taper", "quarterTaper", "eye", "mirroredTaper"];

    public static IReadOnlyList<string> JoinValues { get; } =
        ["miter", "round", "bevel"];

    public static string NormalizeStyle(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "squaredash" or "square-dash" or "square_dash" => "squareDash",
            "shortdash" or "short-dash" or "short_dash" or "dash" => "shortDash",
            "longdash" or "long-dash" or "long_dash" => "longDash",
            "dot" or "dotted" => "shortDash",
            _ => "solid",
        };

    public static string NormalizeJoin(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "miter" => "miter",
            "bevel" => "bevel",
            "round" or "rounded" => "round",
            _ => "round",
        };

    public static string NormalizeWidthProfile(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "wedge" => "wedge",
            "taper" => "taper",
            "quartertaper" or "quarter-taper" or "quarter_taper" => "quarterTaper",
            "eye" => "eye",
            "mirroredtaper" or "mirrored-taper" or "mirrored_taper" => "mirroredTaper",
            _ => "uniform",
        };

    public static double NormalizeMiterAngle(double? value)
    {
        if (value is not { } angle || double.IsNaN(angle) || angle <= 0)
            return DefaultMiterAngleDegrees;

        return Math.Clamp(angle, 0.1, 180);
    }

    public static bool IsDashed(string? style)
    {
        string normalized = NormalizeStyle(style);
        return !string.Equals(normalized, "solid", StringComparison.Ordinal);
    }

    public static bool IsUniformWidth(string? profile) =>
        string.Equals(NormalizeWidthProfile(profile), "uniform", StringComparison.Ordinal);

    public static string MirrorWidthProfile(string? profile) =>
        NormalizeWidthProfile(profile) switch
        {
            "wedge" => "eye",
            "eye" => "wedge",
            "taper" => "mirroredTaper",
            "mirroredTaper" => "taper",
            string current => current,
        };

    /// <summary>
    /// Direct2D/SVG miter limit from Figma-style miter angle in degrees:
    /// limit = 1 / sin(θ / 2). Default 28.96° → 4.
    /// </summary>
    public static float MiterLimitFromAngleDegrees(double angleDegrees)
    {
        double radians = NormalizeMiterAngle(angleDegrees) * Math.PI / 180.0;
        double sine = Math.Sin(radians / 2.0);
        if (sine <= 1e-6)
            return 100f;

        return (float)Math.Clamp(1.0 / sine, 1.0, 100.0);
    }

    /// <summary>
    /// Width as a fraction of stroke weight at path parameter t in [0, 1].
    /// </summary>
    public static float WidthFactor(string? profile, bool reversed, double t)
    {
        double sample = Math.Clamp(t, 0, 1);
        if (reversed)
            sample = 1 - sample;

        return NormalizeWidthProfile(profile) switch
        {
            "wedge" => (float)(1 - sample),
            "taper" => (float)Lerp(1, 0.25, sample),
            "quarterTaper" => sample <= 0.25
                ? (float)Lerp(0.25, 1, sample / 0.25)
                : (float)Lerp(1, 0.25, (sample - 0.25) / 0.75),
            "eye" => sample <= 0.5
                ? (float)Lerp(0, 1, sample / 0.5)
                : (float)Lerp(1, 0, (sample - 0.5) / 0.5),
            "mirroredTaper" => sample <= 0.5
                ? (float)Lerp(0.25, 1, sample / 0.5)
                : (float)Lerp(1, 0.25, (sample - 0.5) / 0.5),
            _ => 1f,
        };
    }

    private static double Lerp(double from, double to, double t) =>
        from + ((to - from) * Math.Clamp(t, 0, 1));
}
