using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ChurchPresenter.Converters;

/// <summary>Maps hex/CSS color strings to <see cref="SolidColorBrush"/>.</summary>
public sealed class HexToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush TransparentBrush = new(Colors.Transparent);
    private static readonly SolidColorBrush InvalidBrush = new(Color.FromArgb(255, 204, 204, 204));

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text))
            return TransparentBrush;

        if (!TryParseColor(text.Trim(), out var color))
            return InvalidBrush;

        return new SolidColorBrush(color);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => DependencyProperty.UnsetValue;

    private static bool TryParseColor(string text, out Color color)
    {
        color = default;

        if (text.StartsWith('#'))
            return TryParseHex(text, out color);

        if (text.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
            return TryParseRgb(text, out color);

        return false;
    }

    private static bool TryParseHex(string text, out Color color)
    {
        color = default;
        var hex = text[1..];

        if (hex.Length == 3)
        {
            if (!TryParseByte(hex[0].ToString() + hex[0], out var r)
                || !TryParseByte(hex[1].ToString() + hex[1], out var g)
                || !TryParseByte(hex[2].ToString() + hex[2], out var b))
                return false;

            color = Color.FromArgb(255, r, g, b);
            return true;
        }

        if (hex.Length == 6)
        {
            if (!TryParseByte(hex[..2], out var r)
                || !TryParseByte(hex[2..4], out var g)
                || !TryParseByte(hex[4..6], out var b))
                return false;

            color = Color.FromArgb(255, r, g, b);
            return true;
        }

        if (hex.Length == 8)
        {
            if (!TryParseByte(hex[..2], out var a)
                || !TryParseByte(hex[2..4], out var r)
                || !TryParseByte(hex[4..6], out var g)
                || !TryParseByte(hex[6..8], out var b))
                return false;

            color = Color.FromArgb(a, r, g, b);
            return true;
        }

        return false;
    }

    private static bool TryParseRgb(string text, out Color color)
    {
        color = default;
        var match = Regex.Match(
            text,
            @"rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})(?:\s*,\s*([\d.]+))?\s*\)",
            RegexOptions.IgnoreCase);

        if (!match.Success)
            return false;

        if (!byte.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r)
            || !byte.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var g)
            || !byte.TryParse(match.Groups[3].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var b))
            return false;

        byte a = 255;
        if (match.Groups[4].Success
            && double.TryParse(match.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var alpha))
        {
            a = alpha <= 1.0
                ? (byte)Math.Clamp(Math.Round(alpha * 255), 0, 255)
                : (byte)Math.Clamp(Math.Round(alpha), 0, 255);
        }

        color = Color.FromArgb(a, r, g, b);
        return true;
    }

    private static bool TryParseByte(string hex, out byte value)
        => byte.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
}
