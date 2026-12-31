using System.Numerics;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Data;

/// <summary>How a picture goes on a display that is not 16:9.</summary>
public enum PictureFit
{
    /// <summary>The background fills the display, and the words keep their shape in the middle.</summary>
    Fill,
    /// <summary>The whole picture is 16:9, with black bars beside it.</summary>
    Bars,
    /// <summary>The picture is pulled to the shape of the display.</summary>
    Stretch,
}

/// <summary>
/// How a screen uses its displays. IsWide false: each display shows the same picture. IsWide true: the displays make one large
/// picture. They fill its Rows in the order of the outputs, from left to right and from the top down. Overlap is the part of a
/// display that its neighbor also covers, 0 to 0.5; there the two pictures fade into each other. Curve is the gamma of the
/// projectors: a higher value makes the overlap brighter.
/// </summary>
public sealed record Arrangement(PictureFit Fit = PictureFit.Fill, bool IsWide = false, double Overlap = 0, double Curve = 2.2, int Rows = 1)
{
    public const double MaxOverlap = 0.5, MinCurve = 1, MaxCurve = 4;
    public const int MaxRows = 4;

    /// <summary>
    /// How many displays each row has. Ensures: no row is empty, and a row has at most one more than the next. So 5 displays in 2
    /// rows are 3 and 2.
    /// </summary>
    public int[] Split(int displays)
    {
        int rows = Math.Clamp(Rows, 1, Math.Max(1, displays));
        return Enumerable.Range(0, rows).Select(r => displays / rows + (r < displays % rows ? 1 : 0)).ToArray();
    }
}

/// <summary>How far a corner moves from the corner of the display, as a part of its width and height. Right and down are positive.</summary>
public readonly record struct Pin(double X, double Y);

/// <summary>
/// The four corners of the picture on one display, to make it straight when a projector stands at an angle. Requires: each corner
/// moves at most <see cref="Out"/> away from the middle and <see cref="In"/> to it. So the corners cannot cross, and there is
/// always a transform.
/// </summary>
public sealed record CornerPin
{
    public Pin TopLeft { get; init; }
    public Pin TopRight { get; init; }
    public Pin BottomRight { get; init; }
    public Pin BottomLeft { get; init; }

    public const double In = 0.25, Out = 0.1;
    /// <summary>The directions to the middle, in the order of <see cref="All"/>.</summary>
    static readonly (int X, int Y)[] ToMiddle = [(1, 1), (-1, 1), (-1, -1), (1, -1)];

    /// <summary>Clockwise from the top left.</summary>
    [JsonIgnore] public Pin[] All => [TopLeft, TopRight, BottomRight, BottomLeft];
    [JsonIgnore] public bool IsStraight => All.All(p => p == default);
    [JsonIgnore] public bool IsValid => All.Zip(ToMiddle).All(x => Inside(x.First.X * x.Second.X) && Inside(x.First.Y * x.Second.Y));
    static bool Inside(double v) => v is >= -Out - 1e-9 and <= In + 1e-9;

    /// <summary>Moves one corner, and stops it at the limit.</summary>
    public CornerPin With(int corner, double x, double y)
    {
        var (mx, my) = ToMiddle[corner];
        var pin = new Pin(Math.Clamp(x * mx, -Out, In) * mx, Math.Clamp(y * my, -Out, In) * my);
        return corner switch { 0 => this with { TopLeft = pin }, 1 => this with { TopRight = pin }, 2 => this with { BottomRight = pin }, _ => this with { BottomLeft = pin } };
    }

    /// <summary>The perspective that takes a w×h picture to these corners.</summary>
    public Matrix4x4 Matrix(double w, double h)
    {
        double x0 = TopLeft.X * w, y0 = TopLeft.Y * h, x1 = w + TopRight.X * w, y1 = TopRight.Y * h;
        double x2 = w + BottomRight.X * w, y2 = h + BottomRight.Y * h, x3 = BottomLeft.X * w, y3 = h + BottomLeft.Y * h;
        double dx1 = x1 - x2, dx2 = x3 - x2, dy1 = y1 - y2, dy2 = y3 - y2, sx = x0 - x1 + x2 - x3, sy = y0 - y1 + y2 - y3;
        double d = dx1 * dy2 - dx2 * dy1, g = (sx * dy2 - dx2 * sy) / d, k = (dx1 * sy - sx * dy1) / d;
        return new(
            (float)((x1 - x0 + g * x1) / w), (float)((y1 - y0 + g * y1) / w), 0, (float)(g / w),
            (float)((x3 - x0 + k * x3) / h), (float)((y3 - y0 + k * y3) / h), 0, (float)(k / h),
            0, 0, 1, 0,
            (float)x0, (float)y0, 0, 1);
    }
}

/// <summary>
/// The color of one display, to make two projectors look the same. Red, Green and Blue are 0 to 1; Gamma above 1 makes the middle
/// tones brighter; Black lifts the darkest tone, 0 to 0.25.
/// </summary>
public sealed record OutputColor(double Red = 1, double Green = 1, double Blue = 1, double Gamma = 1, double Black = 0)
{
    public const double MinGamma = 0.5, MaxGamma = 2, MaxBlack = 0.25;
    public static readonly OutputColor None = new();
    [JsonIgnore] public bool IsValid => Red is >= 0 and <= 1 && Green is >= 0 and <= 1 && Blue is >= 0 and <= 1 && Gamma is >= MinGamma and <= MaxGamma && Black is >= 0 and <= MaxBlack;
}

/// <summary>
/// The part of a screen's picture that one display shows. Shape is the width of the whole picture divided by its height. The other
/// values use the height of the display as 1: X and Y are where the display starts, FadeLeft, FadeRight, FadeTop and FadeBottom are
/// how wide the overlaps are, and High is the height of the whole picture.
/// </summary>
public sealed record PictureSlice(double Shape, double X = 0, double FadeLeft = 0, double FadeRight = 0, double Y = 0, double FadeTop = 0, double FadeBottom = 0, double High = 1)
{
    public const double Normal = 16 / 9.0;
}
