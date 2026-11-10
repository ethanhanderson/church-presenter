using System.Globalization;

namespace ChurchPresenter.Services.Editor;

/// <summary>
/// CSS <c>#RRGGBB</c> formatting for document paint fields (REQ-SEL-042 color preview hot path).
/// </summary>
public static class CssHexColor
{
    private const string HexDigits = "0123456789ABCDEF";

    public static string FormatRgb(byte r, byte g, byte b)
    {
        Span<char> chars = stackalloc char[7];
        chars[0] = '#';
        WriteByte(chars, 1, r);
        WriteByte(chars, 3, g);
        WriteByte(chars, 5, b);
        return new string(chars);
    }

    public static bool TryParseRgb(string? text, out byte r, out byte g, out byte b)
    {
        r = 0;
        g = 0;
        b = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var hex = text.Trim().TrimStart('#');
        if (hex.Length == 3)
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);
        else if (hex.Length == 8)
            hex = hex[2..];

        if (hex.Length != 6)
            return false;

        return byte.TryParse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
            && byte.TryParse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
            && byte.TryParse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    public static string LerpRgb(string from, string to, double t)
    {
        t = Math.Clamp(t, 0d, 1d);
        TryParseRgb(from, out byte r1, out byte g1, out byte b1);
        TryParseRgb(to, out byte r2, out byte g2, out byte b2);
        return FormatRgb(
            (byte)Math.Round(r1 + ((r2 - r1) * t)),
            (byte)Math.Round(g1 + ((g2 - g1) * t)),
            (byte)Math.Round(b1 + ((b2 - b1) * t)));
    }

    private static void WriteByte(Span<char> chars, int index, byte value)
    {
        chars[index] = HexDigits[value >> 4];
        chars[index + 1] = HexDigits[value & 0xF];
    }
}
