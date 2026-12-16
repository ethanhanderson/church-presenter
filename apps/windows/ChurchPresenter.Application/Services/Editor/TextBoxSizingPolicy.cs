namespace ChurchPresenter.Services.Editor;

/// <summary>
/// How a text layer's box follows its text (AUTH-086).
/// Distinct from font scale (<c>textFit</c>).
/// </summary>
public enum TextBoxSizing
{
    /// <summary>Width stays. Text wraps. Height hugs the block. Top edge stays put.</summary>
    AutoHeight,

    /// <summary>No wrap except explicit breaks. Width hugs the longest line. Height hugs the stack.</summary>
    AutoWidth,

    /// <summary>Width and height stay. Text wraps inside the box.</summary>
    Fixed,
}

/// <summary>
/// Maps <c>textBoxSizing</c> and applies a measured text block to a layer box (AUTH-086).
/// Mode switches (target): setting the width of an auto-width box makes it auto height; setting the height of any auto box
/// makes it fixed; canvas resize follows the same rule. <c>textFit</c> applies only to fixed boxes. New text is fixed + shrinkToFit.
/// Gap: C441 (the switch rules are host code without tests).
/// </summary>
public static class TextBoxSizingPolicy
{
    public const string AutoHeightDocument = "autoHeight";
    public const string AutoWidthDocument = "autoWidth";
    public const string FixedDocument = "fixed";

    public const string AutoHeightLabel = "Auto height";
    public const string AutoWidthLabel = "Auto width";
    public const string FixedLabel = "Fixed";

    public static readonly string[] Labels = [AutoHeightLabel, AutoWidthLabel, FixedLabel];

    public readonly record struct FittedBox(double X, double Y, double Width, double Height);

    /// <summary>Missing values read as a fixed presentation box. Unknown values do too.</summary>
    public static TextBoxSizing Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return TextBoxSizing.Fixed;

        return value.Trim().ToLowerInvariant() switch
        {
            "autoheight" or "auto-height" or "auto_height" => TextBoxSizing.AutoHeight,
            "autowidth" or "auto-width" or "auto_width" => TextBoxSizing.AutoWidth,
            _ => TextBoxSizing.Fixed,
        };
    }

    public static string ToDocument(TextBoxSizing sizing) => sizing switch
    {
        TextBoxSizing.AutoWidth => AutoWidthDocument,
        TextBoxSizing.Fixed => FixedDocument,
        _ => AutoHeightDocument,
    };

    public static string Label(TextBoxSizing sizing) => sizing switch
    {
        TextBoxSizing.AutoWidth => AutoWidthLabel,
        TextBoxSizing.Fixed => FixedLabel,
        _ => AutoHeightLabel,
    };

    public static bool TryParseLabel(string? label, out TextBoxSizing sizing)
    {
        if (string.Equals(label, AutoWidthLabel, StringComparison.Ordinal))
        {
            sizing = TextBoxSizing.AutoWidth;
            return true;
        }

        if (string.Equals(label, FixedLabel, StringComparison.Ordinal))
        {
            sizing = TextBoxSizing.Fixed;
            return true;
        }

        if (string.Equals(label, AutoHeightLabel, StringComparison.Ordinal))
        {
            sizing = TextBoxSizing.AutoHeight;
            return true;
        }

        sizing = TextBoxSizing.AutoHeight;
        return false;
    }

    /// <summary>
    /// Fits a measured text block into the layer box. Auto height keeps x, y, and width.
    /// Auto width pins the alignment edge and hugs both axes. Fixed returns the current box.
    /// </summary>
    public static FittedBox Fit(
        TextBoxSizing sizing,
        string? horizontalAlignment,
        double x,
        double y,
        double width,
        double height,
        double padding,
        double blockWidth,
        double blockHeight)
    {
        double currentX = EditorNumericPrecision.RoundPresentationPixel(x);
        double currentY = EditorNumericPrecision.RoundPresentationPixel(y);
        double currentWidth = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(width));
        double currentHeight = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(height));
        if (sizing == TextBoxSizing.Fixed)
            return new FittedBox(currentX, currentY, currentWidth, currentHeight);

        padding = Math.Max(0, padding);
        double fittedWidth = CeilPixel(blockWidth + (padding * 2d));
        double fittedHeight = CeilPixel(blockHeight + (padding * 2d));
        if (sizing == TextBoxSizing.AutoHeight)
            return new FittedBox(currentX, currentY, currentWidth, fittedHeight);

        double nextX = (horizontalAlignment ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "right" or "end" => currentX + currentWidth - fittedWidth,
            "center" or "middle" => currentX + ((currentWidth - fittedWidth) / 2d),
            _ => currentX,
        };

        return new FittedBox(
            EditorNumericPrecision.RoundPresentationPixel(nextX),
            currentY,
            fittedWidth,
            fittedHeight);
    }

    /// <summary>Whole pixels that still contain the measured block.</summary>
    private static double CeilPixel(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return 1;

        return Math.Max(1, Math.Ceiling(value - 0.001d));
    }
}
