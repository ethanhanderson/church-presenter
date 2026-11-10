using System.Numerics;

namespace ChurchPresenter.Services.Icons;

/// <summary>
/// Vanilla Nucleo UI outline SVG after XML parse. Geometry stays in the SVG
/// viewBox; hosts apply <c>--nucleo-stroke-width</c> and <c>currentColor</c> at draw time.
/// </summary>
public sealed class NucleoUiSvgDocument
{
    public float ViewBoxX { get; init; }
    public float ViewBoxY { get; init; }
    public float ViewBoxWidth { get; init; } = 18f;
    public float ViewBoxHeight { get; init; } = 18f;
    public IReadOnlyList<NucleoUiSvgPrimitive> Primitives { get; init; } = [];
}

public enum NucleoUiSvgPrimitiveKind
{
    Line,
    Rect,
    Path,
    Polyline,
    Circle,
}

public sealed class NucleoUiSvgPrimitive
{
    public required NucleoUiSvgPrimitiveKind Kind { get; init; }
    public Matrix3x2 Transform { get; init; } = Matrix3x2.Identity;
    public bool IsSecondary { get; init; }
    public bool HasFill { get; init; }
    public bool HasStroke { get; init; }

    public float X1 { get; init; }
    public float Y1 { get; init; }
    public float X2 { get; init; }
    public float Y2 { get; init; }

    public float X { get; init; }
    public float Y { get; init; }
    public float Width { get; init; }
    public float Height { get; init; }
    public float RadiusX { get; init; }
    public float RadiusY { get; init; }

    public string PathData { get; init; } = string.Empty;
    public IReadOnlyList<Vector2> Points { get; init; } = [];
}

public enum NucleoUiSvgPathOp
{
    Move,
    Line,
    Cubic,
    Quad,
    Arc,
    Close,
}

public readonly struct NucleoUiSvgPathSegment
{
    public NucleoUiSvgPathSegment(NucleoUiSvgPathOp op, float[] values)
    {
        Op = op;
        Values = values;
    }

    public NucleoUiSvgPathOp Op { get; }
    public float[] Values { get; }
}

public interface INucleoUiSvgPathSink
{
    void BeginFigure(float x, float y);
    void LineTo(float x, float y);
    void CubicTo(float x1, float y1, float x2, float y2, float x, float y);
    void QuadTo(float x1, float y1, float x, float y);
    void ArcTo(float radiusX, float radiusY, float rotationDegrees, bool largeArc, bool sweep, float x, float y);
    void Close();
}
