using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ChurchPresenter.Services.Icons;

/// <summary>
/// Parses licensed Nucleo vanilla SVGs (ui outline) into host-agnostic primitives.
/// Does not interpret CSS variables; stroke width and <c>currentColor</c> stay for the native host.
/// </summary>
public static class NucleoUiSvgParser
{
    private static readonly Regex TransformCall = new(
        @"([A-Za-z]+)\s*\(([^)]*)\)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex SvgNumber = new(
        @"[+-]?(?:\d*\.\d+|\d+\.?)(?:[eE][+-]?\d+)?",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static NucleoUiSvgDocument Parse(string svgMarkup)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(svgMarkup);

        XDocument document = XDocument.Parse(svgMarkup, LoadOptions.None);
        XElement svg = document.Root
            ?? throw new InvalidOperationException("Nucleo SVG is missing a root element.");

        (float vbX, float vbY, float vbW, float vbH) = ParseViewBox(svg);
        List<NucleoUiSvgPrimitive> primitives = [];
        Walk(svg, Matrix3x2.Identity, primitives);

        return new NucleoUiSvgDocument
        {
            ViewBoxX = vbX,
            ViewBoxY = vbY,
            ViewBoxWidth = vbW,
            ViewBoxHeight = vbH,
            Primitives = primitives,
        };
    }

    public static Matrix3x2 ParseTransform(string? transform)
    {
        if (string.IsNullOrWhiteSpace(transform))
            return Matrix3x2.Identity;

        Matrix3x2 matrix = Matrix3x2.Identity;
        foreach (Match call in TransformCall.Matches(transform))
        {
            string name = call.Groups[1].Value;
            float[] args = ReadNumbers(call.Groups[2].Value);
            // SVG applies the right-most function first. System.Numerics uses row vectors,
            // so left-multiply as we scan left-to-right: p' = p * R * T for "translate rotate".
            matrix = FunctionMatrix(name, args) * matrix;
        }

        return matrix;
    }

    public static IReadOnlyList<NucleoUiSvgPathSegment> ParsePath(string data)
    {
        var sink = new RecordingPathSink();
        EmitPath(data, sink);
        return sink.Segments;
    }

    public static void EmitPath(string data, INucleoUiSvgPathSink sink)
    {
        if (string.IsNullOrWhiteSpace(data))
            return;

        List<string> tokens = TokenizePath(data);
        int index = 0;
        char command = 'M';
        float currentX = 0;
        float currentY = 0;
        float startX = 0;
        float startY = 0;
        float lastCubicX2 = 0;
        float lastCubicY2 = 0;
        float lastQuadX1 = 0;
        float lastQuadY1 = 0;
        bool hasFigure = false;
        bool lastWasCubic = false;
        bool lastWasQuad = false;

        while (index < tokens.Count)
        {
            string token = tokens[index];
            if (token.Length == 1 && char.IsLetter(token[0]) && token[0] is not ('e' or 'E'))
            {
                command = token[0];
                index++;
            }

            if (command is 'Z' or 'z')
            {
                if (hasFigure)
                {
                    sink.Close();
                    hasFigure = false;
                }

                currentX = startX;
                currentY = startY;
                lastWasCubic = false;
                lastWasQuad = false;
                command = 'M';
                continue;
            }

            bool relative = char.IsLower(command);
            char kind = char.ToUpperInvariant(command);

            switch (kind)
            {
                case 'M':
                {
                    (float x, float y) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    if (hasFigure)
                        sink.CloseOpenIfNeeded();
                    sink.BeginFigure(x, y);
                    hasFigure = true;
                    currentX = startX = x;
                    currentY = startY = y;
                    lastWasCubic = false;
                    lastWasQuad = false;
                    command = relative ? 'l' : 'L';
                    break;
                }
                case 'L':
                {
                    (float x, float y) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.LineTo(x, y);
                    currentX = x;
                    currentY = y;
                    lastWasCubic = false;
                    lastWasQuad = false;
                    break;
                }
                case 'H':
                {
                    float x = ReadNumber(tokens, ref index);
                    if (relative)
                        x += currentX;
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.LineTo(x, currentY);
                    currentX = x;
                    lastWasCubic = false;
                    lastWasQuad = false;
                    break;
                }
                case 'V':
                {
                    float y = ReadNumber(tokens, ref index);
                    if (relative)
                        y += currentY;
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.LineTo(currentX, y);
                    currentY = y;
                    lastWasCubic = false;
                    lastWasQuad = false;
                    break;
                }
                case 'C':
                {
                    (float x1, float y1) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    (float x2, float y2) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    (float x, float y) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.CubicTo(x1, y1, x2, y2, x, y);
                    currentX = x;
                    currentY = y;
                    lastCubicX2 = x2;
                    lastCubicY2 = y2;
                    lastWasCubic = true;
                    lastWasQuad = false;
                    break;
                }
                case 'S':
                {
                    float x1;
                    float y1;
                    if (lastWasCubic)
                    {
                        x1 = (2 * currentX) - lastCubicX2;
                        y1 = (2 * currentY) - lastCubicY2;
                    }
                    else
                    {
                        x1 = currentX;
                        y1 = currentY;
                    }

                    (float x2, float y2) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    (float x, float y) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.CubicTo(x1, y1, x2, y2, x, y);
                    currentX = x;
                    currentY = y;
                    lastCubicX2 = x2;
                    lastCubicY2 = y2;
                    lastWasCubic = true;
                    lastWasQuad = false;
                    break;
                }
                case 'Q':
                {
                    (float x1, float y1) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    (float x, float y) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.QuadTo(x1, y1, x, y);
                    currentX = x;
                    currentY = y;
                    lastQuadX1 = x1;
                    lastQuadY1 = y1;
                    lastWasQuad = true;
                    lastWasCubic = false;
                    break;
                }
                case 'T':
                {
                    float x1;
                    float y1;
                    if (lastWasQuad)
                    {
                        x1 = (2 * currentX) - lastQuadX1;
                        y1 = (2 * currentY) - lastQuadY1;
                    }
                    else
                    {
                        x1 = currentX;
                        y1 = currentY;
                    }

                    (float x, float y) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.QuadTo(x1, y1, x, y);
                    currentX = x;
                    currentY = y;
                    lastQuadX1 = x1;
                    lastQuadY1 = y1;
                    lastWasQuad = true;
                    lastWasCubic = false;
                    break;
                }
                case 'A':
                {
                    float rx = ReadNumber(tokens, ref index);
                    float ry = ReadNumber(tokens, ref index);
                    float rotation = ReadNumber(tokens, ref index);
                    float large = ReadNumber(tokens, ref index);
                    float sweep = ReadNumber(tokens, ref index);
                    (float x, float y) = ReadPoint(tokens, ref index, relative, currentX, currentY);
                    EnsureFigure(sink, ref hasFigure, currentX, currentY, startX, startY, out startX, out startY);
                    sink.ArcTo(rx, ry, rotation, large != 0, sweep != 0, x, y);
                    currentX = x;
                    currentY = y;
                    lastWasCubic = false;
                    lastWasQuad = false;
                    break;
                }
                default:
                    throw new InvalidOperationException($"Unsupported SVG path command '{command}'.");
            }
        }

        if (hasFigure)
            sink.CloseOpenIfNeeded();
    }

    private static void Walk(XElement element, Matrix3x2 parent, List<NucleoUiSvgPrimitive> primitives)
    {
        Matrix3x2 local = parent * ParseTransform(element.Attribute("transform")?.Value);
        bool secondary = string.Equals(element.Attribute("data-color")?.Value, "color-2", StringComparison.OrdinalIgnoreCase);
        string name = element.Name.LocalName;

        bool hasFill = HasPaint(element, "fill");
        bool hasStroke = HasStroke(element);

        switch (name)
        {
            case "line":
                primitives.Add(new NucleoUiSvgPrimitive
                {
                    Kind = NucleoUiSvgPrimitiveKind.Line,
                    Transform = local,
                    IsSecondary = secondary,
                    HasFill = hasFill,
                    HasStroke = hasStroke,
                    X1 = Attr(element, "x1"),
                    Y1 = Attr(element, "y1"),
                    X2 = Attr(element, "x2"),
                    Y2 = Attr(element, "y2"),
                });
                break;
            case "rect":
                primitives.Add(new NucleoUiSvgPrimitive
                {
                    Kind = NucleoUiSvgPrimitiveKind.Rect,
                    Transform = local,
                    IsSecondary = secondary,
                    HasFill = hasFill,
                    HasStroke = hasStroke,
                    X = Attr(element, "x"),
                    Y = Attr(element, "y"),
                    Width = Attr(element, "width"),
                    Height = Attr(element, "height"),
                    RadiusX = Attr(element, "rx"),
                    RadiusY = Attr(element, "ry", Attr(element, "rx")),
                });
                break;
            case "circle":
                float radius = Attr(element, "r");
                primitives.Add(new NucleoUiSvgPrimitive
                {
                    Kind = NucleoUiSvgPrimitiveKind.Circle,
                    Transform = local,
                    IsSecondary = secondary,
                    HasFill = hasFill,
                    HasStroke = hasStroke,
                    X = Attr(element, "cx"),
                    Y = Attr(element, "cy"),
                    RadiusX = radius,
                    RadiusY = radius,
                });
                break;
            case "path":
                primitives.Add(new NucleoUiSvgPrimitive
                {
                    Kind = NucleoUiSvgPrimitiveKind.Path,
                    Transform = local,
                    IsSecondary = secondary,
                    HasFill = hasFill,
                    HasStroke = hasStroke,
                    PathData = element.Attribute("d")?.Value ?? string.Empty,
                });
                break;
            case "polyline":
                primitives.Add(Polyline(local, secondary, hasFill, hasStroke, ReadPoints(element.Attribute("points")?.Value)));
                break;
            case "polygon":
                primitives.Add(Polyline(local, secondary, hasFill, hasStroke, Closed(ReadPoints(element.Attribute("points")?.Value))));
                break;
        }

        foreach (XElement child in element.Elements())
            Walk(child, local, primitives);
    }

    private static NucleoUiSvgPrimitive Polyline(Matrix3x2 transform, bool secondary, bool hasFill, bool hasStroke, IReadOnlyList<Vector2> points) => new()
    {
        Kind = NucleoUiSvgPrimitiveKind.Polyline,
        Transform = transform,
        IsSecondary = secondary,
        HasFill = hasFill,
        HasStroke = hasStroke,
        Points = points,
    };

    // A polygon is a polyline that returns to its first point (the star icon); the round line join hides the seam.
    private static IReadOnlyList<Vector2> Closed(IReadOnlyList<Vector2> points) =>
        points.Count > 1 && points[0] != points[^1] ? [.. points, points[0]] : points;

    private static (float X, float Y, float W, float H) ParseViewBox(XElement svg)
    {
        string? viewBox = svg.Attribute("viewBox")?.Value;
        if (!string.IsNullOrWhiteSpace(viewBox))
        {
            float[] numbers = ReadNumbers(viewBox);
            if (numbers.Length >= 4)
                return (numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        float width = Attr(svg, "width", 18f);
        float height = Attr(svg, "height", 18f);
        return (0, 0, width, height);
    }

    private static Matrix3x2 FunctionMatrix(string name, float[] args)
    {
        return name.ToLowerInvariant() switch
        {
            "translate" => Matrix3x2.CreateTranslation(
                args.Length > 0 ? args[0] : 0,
                args.Length > 1 ? args[1] : 0),
            "rotate" => Rotate(args),
            "scale" => Matrix3x2.CreateScale(
                args.Length > 0 ? args[0] : 1,
                args.Length > 1 ? args[1] : args.Length > 0 ? args[0] : 1),
            "matrix" when args.Length >= 6 => new Matrix3x2(args[0], args[1], args[2], args[3], args[4], args[5]),
            _ => Matrix3x2.Identity,
        };
    }

    private static Matrix3x2 Rotate(float[] args)
    {
        if (args.Length == 0)
            return Matrix3x2.Identity;

        float radians = args[0] * (MathF.PI / 180f);
        if (args.Length < 3)
            return Matrix3x2.CreateRotation(radians);

        var origin = new Vector2(args[1], args[2]);
        return Matrix3x2.CreateTranslation(-origin)
            * Matrix3x2.CreateRotation(radians)
            * Matrix3x2.CreateTranslation(origin);
    }

    private static bool HasStroke(XElement element)
    {
        if (string.Equals(element.Attribute("data-stroke")?.Value, "none", StringComparison.OrdinalIgnoreCase))
            return false;

        return HasPaint(element, "stroke");
    }

    private static bool HasPaint(XElement element, string attributeName)
    {
        string? value = element.Attribute(attributeName)?.Value;
        return !string.IsNullOrWhiteSpace(value)
            && !string.Equals(value, "none", StringComparison.OrdinalIgnoreCase);
    }

    private static float Attr(XElement element, string name, float fallback = 0)
    {
        string? value = element.Attribute(name)?.Value;
        return string.IsNullOrWhiteSpace(value) ? fallback : ParseNumber(value);
    }

    private static IReadOnlyList<Vector2> ReadPoints(string? points)
    {
        float[] numbers = ReadNumbers(points);
        List<Vector2> list = [];
        for (int i = 0; i + 1 < numbers.Length; i += 2)
            list.Add(new Vector2(numbers[i], numbers[i + 1]));
        return list;
    }

    internal static float[] ReadNumbers(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        List<float> numbers = [];
        foreach (Match match in SvgNumber.Matches(text))
            numbers.Add(ParseNumber(match.Value));
        return [.. numbers];
    }

    private static float ParseNumber(string value) =>
        float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static List<string> TokenizePath(string data)
    {
        List<string> tokens = [];
        int i = 0;
        while (i < data.Length)
        {
            char c = data[i];
            if (char.IsWhiteSpace(c) || c == ',')
            {
                i++;
                continue;
            }

            if (char.IsLetter(c) && c is not ('e' or 'E'))
            {
                tokens.Add(c.ToString());
                i++;
                continue;
            }

            Match number = SvgNumber.Match(data, i);
            if (!number.Success || number.Index != i)
                throw new InvalidOperationException($"Invalid SVG path number at index {i}.");

            tokens.Add(number.Value);
            i += number.Length;
        }

        return tokens;
    }

    private static (float X, float Y) ReadPoint(List<string> tokens, ref int index, bool relative, float currentX, float currentY)
    {
        float x = ReadNumber(tokens, ref index);
        float y = ReadNumber(tokens, ref index);
        if (relative)
        {
            x += currentX;
            y += currentY;
        }

        return (x, y);
    }

    private static float ReadNumber(List<string> tokens, ref int index)
    {
        if (index >= tokens.Count)
            throw new InvalidOperationException("SVG path ended before a number was read.");

        string token = tokens[index++];
        if (token.Length == 1 && char.IsLetter(token[0]))
            throw new InvalidOperationException($"Expected a path number, found command '{token}'.");

        return ParseNumber(token);
    }

    private static void EnsureFigure(
        INucleoUiSvgPathSink sink,
        ref bool hasFigure,
        float currentX,
        float currentY,
        float startX,
        float startY,
        out float nextStartX,
        out float nextStartY)
    {
        if (hasFigure)
        {
            nextStartX = startX;
            nextStartY = startY;
            return;
        }

        sink.BeginFigure(currentX, currentY);
        hasFigure = true;
        nextStartX = currentX;
        nextStartY = currentY;
    }

    private sealed class RecordingPathSink : INucleoUiSvgPathSink
    {
        public List<NucleoUiSvgPathSegment> Segments { get; } = [];

        public void BeginFigure(float x, float y) =>
            Segments.Add(new NucleoUiSvgPathSegment(NucleoUiSvgPathOp.Move, [x, y]));

        public void LineTo(float x, float y) =>
            Segments.Add(new NucleoUiSvgPathSegment(NucleoUiSvgPathOp.Line, [x, y]));

        public void CubicTo(float x1, float y1, float x2, float y2, float x, float y) =>
            Segments.Add(new NucleoUiSvgPathSegment(NucleoUiSvgPathOp.Cubic, [x1, y1, x2, y2, x, y]));

        public void QuadTo(float x1, float y1, float x, float y) =>
            Segments.Add(new NucleoUiSvgPathSegment(NucleoUiSvgPathOp.Quad, [x1, y1, x, y]));

        public void ArcTo(float radiusX, float radiusY, float rotationDegrees, bool largeArc, bool sweep, float x, float y) =>
            Segments.Add(new NucleoUiSvgPathSegment(
                NucleoUiSvgPathOp.Arc,
                [radiusX, radiusY, rotationDegrees, largeArc ? 1 : 0, sweep ? 1 : 0, x, y]));

        public void Close() =>
            Segments.Add(new NucleoUiSvgPathSegment(NucleoUiSvgPathOp.Close, []));
    }
}

public static class NucleoUiSvgPathSinkExtensions
{
    public static void CloseOpenIfNeeded(this INucleoUiSvgPathSink sink)
    {
        // Recording sink treats an implicit open end as nothing extra; hosts that need
        // an explicit EndFigure(Open) override this in their sink implementation.
        if (sink is INucleoUiSvgPathFigureSink figureSink)
            figureSink.EndOpenFigure();
    }
}

public interface INucleoUiSvgPathFigureSink : INucleoUiSvgPathSink
{
    void EndOpenFigure();
}
