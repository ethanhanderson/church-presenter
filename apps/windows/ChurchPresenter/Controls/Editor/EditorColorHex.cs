using System.Globalization;

using ChurchPresenter.Services.Editor;

using Microsoft.UI;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Hex/RGB and HSV helpers for the Editor inspector color flyout.
/// </summary>
internal static class EditorColorHex
{
    public static bool TryParse(string? text, out Color color)
    {
        color = Colors.Black;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var hex = text.Trim().TrimStart('#');
        if (hex.Length == 3)
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);

        if (hex.Length == 8)
            hex = hex[2..];

        if (hex.Length != 6)
            return false;

        if (!byte.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)
            || !byte.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)
            || !byte.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            return false;

        color = Color.FromArgb(255, r, g, b);
        return true;
    }

    public static Color ParseOrBlack(string? text)
        => TryParse(text, out var color) ? color : Colors.Black;

    public static string FormatRgb(Color color)
        => CssHexColor.FormatRgb(color.R, color.G, color.B);

    public static string FormatDisplay(string? text)
        => TryParse(text, out var color) ? $"{color.R:X2}{color.G:X2}{color.B:X2}" : string.Empty;

    public static string FormatRgbCsv(Color color)
        => $"{color.R}, {color.G}, {color.B}";

    public static bool TryParseRgbCsv(string? text, out Color color)
    {
        color = Colors.Black;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3)
            return false;

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var r)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var g)
            || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var b))
            return false;

        if (r is < 0 or > 255 || g is < 0 or > 255 || b is < 0 or > 255)
            return false;

        color = Color.FromArgb(255, (byte)r, (byte)g, (byte)b);
        return true;
    }

    public static (double H, double S, double V) ToHsv(Color color)
    {
        var r = color.R / 255d;
        var g = color.G / 255d;
        var b = color.B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        double h = 0;
        if (delta > 0)
        {
            if (max == r)
                h = 60d * (((g - b) / delta + 6d) % 6d);
            else if (max == g)
                h = 60d * (((b - r) / delta) + 2d);
            else
                h = 60d * (((r - g) / delta) + 4d);
        }

        var s = max <= 0 ? 0 : delta / max;
        return (h, s, max);
    }

    public static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360d) + 360d) % 360d;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);

        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60d) % 2d - 1));
        var m = v - c;

        double r1, g1, b1;
        if (h < 60) { r1 = c; g1 = x; b1 = 0; }
        else if (h < 120) { r1 = x; g1 = c; b1 = 0; }
        else if (h < 180) { r1 = 0; g1 = c; b1 = x; }
        else if (h < 240) { r1 = 0; g1 = x; b1 = c; }
        else if (h < 300) { r1 = x; g1 = 0; b1 = c; }
        else { r1 = c; g1 = 0; b1 = x; }

        return Color.FromArgb(
            255,
            (byte)Math.Round((r1 + m) * 255),
            (byte)Math.Round((g1 + m) * 255),
            (byte)Math.Round((b1 + m) * 255));
    }
}
