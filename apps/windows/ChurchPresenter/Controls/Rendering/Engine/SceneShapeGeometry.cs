#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;

using System.Numerics;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Builds Win2D geometry for compiled shape and vector nodes (REQ-OBJ-029/030).
/// </summary>
internal static class SceneShapeGeometry
{
    internal readonly record struct CornerRadii(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
    {
        public bool IsUniform =>
            Math.Abs(TopLeft - TopRight) < 0.01f
            && Math.Abs(TopLeft - BottomRight) < 0.01f
            && Math.Abs(TopLeft - BottomLeft) < 0.01f;

        public bool HasRounding =>
            TopLeft > 0.01f || TopRight > 0.01f || BottomRight > 0.01f || BottomLeft > 0.01f;
    }

    public static CanvasGeometry CreateShapeGeometry(
        CanvasDrawingSession session,
        ShapeSceneNode shape,
        SceneNodeTransform transform,
        Rect bounds)
    {
        string? customPath = SceneModelAccess.TryGetString(shape, "Path");
        if (!string.IsNullOrWhiteSpace(customPath))
            return TryCreatePathGeometry(session, customPath, bounds) ?? CreateRectangle(session, bounds);

        float x = (float)bounds.X;
        float y = (float)bounds.Y;
        float w = (float)Math.Max(1, bounds.Width);
        float h = (float)Math.Max(1, bounds.Height);
        CornerRadii radii = ResolveCornerRadii(shape, transform, w, h);

        return shape.ShapeType?.ToLowerInvariant() switch
        {
            "ellipse" or "circle" => CanvasGeometry.CreateEllipse(session, x + w / 2f, y + h / 2f, w / 2f, h / 2f),
            "rounded" or "roundedrectangle" => CreateRoundedRectangle(session, x, y, w, h, radii),
            "isoscelestriangle" or "triangle" => CreateIsoscelesTriangle(session, x, y, w, h),
            "righttriangle" => CreateRightTriangle(session, x, y, w, h),
            "rhombus" => CreateRhombus(session, x, y, w, h),
            "star" => CreateStar(session, shape, x, y, w, h),
            "polygon" => CreatePolygon(session, shape, x, y, w, h),
            "rightarrow" => CreateArrow(session, x, y, w, h, doubleHead: false),
            "doublearrow" => CreateArrow(session, x, y, w, h, doubleHead: true),
            "line" => CreateLine(session, x, y, w, h),
            "custom" => CreateRectangle(session, bounds),
            _ => radii.HasRounding
                ? CreateRoundedRectangle(session, x, y, w, h, radii)
                : CanvasGeometry.CreateRectangle(session, x, y, w, h),
        };
    }

    public static CanvasGeometry CreateClipGeometry(
        CanvasDrawingSession session,
        SceneNodeTransform transform,
        Rect bounds)
    {
        float x = (float)bounds.X;
        float y = (float)bounds.Y;
        float w = (float)Math.Max(1, bounds.Width);
        float h = (float)Math.Max(1, bounds.Height);
        CornerRadii radii = ResolveCornerRadii(transform: transform, shape: null, width: w, height: h);
        if (!radii.HasRounding)
            return CanvasGeometry.CreateRectangle(session, x, y, w, h);

        return CreateRoundedRectangle(session, x, y, w, h, radii);
    }

    public static CanvasGeometry? TryCreateVectorGeometry(
        CanvasDrawingSession session,
        VectorSceneNode vector,
        Rect bounds)
    {
        if (string.IsNullOrWhiteSpace(vector.Path))
            return null;

        return TryCreatePathGeometry(session, vector.Path, bounds);
    }

    private static CornerRadii ResolveCornerRadii(
        ShapeSceneNode? shape,
        SceneNodeTransform transform,
        float width,
        float height)
    {
        float? roundness = shape == null
            ? null
            : (float?)(shape.Roundness ?? SceneModelAccess.TryGetDouble(shape, "Roundness"));
        if (roundness is > 0)
        {
            float radius = (float)Math.Min(roundness.Value, Math.Min(width, height) / 2f);
            return new CornerRadii(radius, radius, radius, radius);
        }

        float? uniform = transform.CornerRadius is > 0
            ? (float)transform.CornerRadius.Value
            : null;
        float topLeft = (float)(SceneModelAccess.TryGetDouble(transform, "CornerRadiusTopLeft") ?? uniform ?? 0);
        float topRight = (float)(SceneModelAccess.TryGetDouble(transform, "CornerRadiusTopRight") ?? uniform ?? 0);
        float bottomRight = (float)(SceneModelAccess.TryGetDouble(transform, "CornerRadiusBottomRight") ?? uniform ?? 0);
        float bottomLeft = (float)(SceneModelAccess.TryGetDouble(transform, "CornerRadiusBottomLeft") ?? uniform ?? 0);

        if (!topLeft.Equals(0) || !topRight.Equals(0) || !bottomRight.Equals(0) || !bottomLeft.Equals(0))
            return new CornerRadii(topLeft, topRight, bottomRight, bottomLeft);

        if (shape != null
            && shape.ShapeType is { } shapeType
            && shapeType.Contains("round", StringComparison.OrdinalIgnoreCase))
        {
            float legacy = Math.Min(width, height) * 0.1f;
            return new CornerRadii(legacy, legacy, legacy, legacy);
        }

        return default;
    }

    private static CanvasGeometry CreateRoundedRectangle(
        CanvasDrawingSession session,
        float x,
        float y,
        float width,
        float height,
        CornerRadii radii)
    {
        if (!radii.HasRounding)
            return CanvasGeometry.CreateRectangle(session, x, y, width, height);

        if (radii.IsUniform)
        {
            return CanvasGeometry.CreateRoundedRectangle(
                session,
                x,
                y,
                width,
                height,
                radii.TopLeft,
                radii.TopLeft);
        }

        using CanvasPathBuilder builder = new(session);
        float maxRadius = Math.Min(width, height) / 2f;
        float tl = Math.Min(radii.TopLeft, maxRadius);
        float tr = Math.Min(radii.TopRight, maxRadius);
        float br = Math.Min(radii.BottomRight, maxRadius);
        float bl = Math.Min(radii.BottomLeft, maxRadius);

        builder.BeginFigure(x + tl, y);
        builder.AddLine(x + width - tr, y);
        if (tr > 0)
        {
            builder.AddArc(
                new Vector2(x + width, y + tr),
                tr,
                tr,
                0,
                CanvasSweepDirection.Clockwise,
                CanvasArcSize.Small);
        }
        else
        {
            builder.AddLine(x + width, y);
        }

        builder.AddLine(x + width, y + height - br);
        if (br > 0)
        {
            builder.AddArc(
                new Vector2(x + width - br, y + height),
                br,
                br,
                0,
                CanvasSweepDirection.Clockwise,
                CanvasArcSize.Small);
        }
        else
        {
            builder.AddLine(x + width, y + height);
        }

        builder.AddLine(x + bl, y + height);
        if (bl > 0)
        {
            builder.AddArc(
                new Vector2(x, y + height - bl),
                bl,
                bl,
                0,
                CanvasSweepDirection.Clockwise,
                CanvasArcSize.Small);
        }
        else
        {
            builder.AddLine(x, y + height);
        }

        builder.AddLine(x, y + tl);
        if (tl > 0)
        {
            builder.AddArc(
                new Vector2(x + tl, y),
                tl,
                tl,
                0,
                CanvasSweepDirection.Clockwise,
                CanvasArcSize.Small);
        }
        else
        {
            builder.AddLine(x, y);
        }

        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreateRectangle(CanvasDrawingSession session, Rect bounds) =>
        CanvasGeometry.CreateRectangle(
            session,
            (float)bounds.X,
            (float)bounds.Y,
            (float)Math.Max(1, bounds.Width),
            (float)Math.Max(1, bounds.Height));

    private static CanvasGeometry CreateIsoscelesTriangle(CanvasDrawingSession session, float x, float y, float w, float h)
    {
        using CanvasPathBuilder builder = new(session);
        builder.BeginFigure(x + w / 2f, y);
        builder.AddLine(x + w, y + h);
        builder.AddLine(x, y + h);
        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreateRightTriangle(CanvasDrawingSession session, float x, float y, float w, float h)
    {
        using CanvasPathBuilder builder = new(session);
        builder.BeginFigure(x, y);
        builder.AddLine(x + w, y + h);
        builder.AddLine(x, y + h);
        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreateRhombus(CanvasDrawingSession session, float x, float y, float w, float h)
    {
        using CanvasPathBuilder builder = new(session);
        builder.BeginFigure(x + w / 2f, y);
        builder.AddLine(x + w, y + h / 2f);
        builder.AddLine(x + w / 2f, y + h);
        builder.AddLine(x, y + h / 2f);
        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreateStar(
        CanvasDrawingSession session,
        ShapeSceneNode shape,
        float x,
        float y,
        float w,
        float h)
    {
        int pointCount = Math.Clamp(SceneModelAccess.TryGetInt(shape, "PointCount") ?? 5, 3, 64);
        double innerRadiusRatio = SceneModelAccess.TryGetDouble(shape, "InnerRadius") ?? 0.5;
        innerRadiusRatio = Math.Clamp(innerRadiusRatio, 0.05, 0.95);

        var center = new Vector2(x + w / 2f, y + h / 2f);
        float outerRadius = Math.Min(w, h) / 2f;
        float innerRadius = outerRadius * (float)innerRadiusRatio;

        using CanvasPathBuilder builder = new(session);
        for (int point = 0; point < pointCount * 2; point++)
        {
            double angle = (Math.PI / 2d) + point * Math.PI / pointCount;
            float radius = point % 2 == 0 ? outerRadius : innerRadius;
            var vertex = new Vector2(
                center.X + (float)(Math.Cos(angle) * radius),
                center.Y - (float)(Math.Sin(angle) * radius));
            if (point == 0)
                builder.BeginFigure(vertex);
            else
                builder.AddLine(vertex);
        }

        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreatePolygon(
        CanvasDrawingSession session,
        ShapeSceneNode shape,
        float x,
        float y,
        float w,
        float h)
    {
        int sideCount = Math.Clamp(SceneModelAccess.TryGetInt(shape, "SideCount") ?? 6, 3, 64);
        var center = new Vector2(x + w / 2f, y + h / 2f);
        float radius = Math.Min(w, h) / 2f;

        using CanvasPathBuilder builder = new(session);
        for (int side = 0; side < sideCount; side++)
        {
            double angle = (Math.PI / 2d) + side * 2d * Math.PI / sideCount;
            var vertex = new Vector2(
                center.X + (float)(Math.Cos(angle) * radius),
                center.Y - (float)(Math.Sin(angle) * radius));
            if (side == 0)
                builder.BeginFigure(vertex);
            else
                builder.AddLine(vertex);
        }

        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreateArrow(
        CanvasDrawingSession session,
        float x,
        float y,
        float w,
        float h,
        bool doubleHead)
    {
        float shaft = h * 0.35f;
        float head = w * 0.35f;
        float shaftTop = y + (h - shaft) / 2f;
        float shaftBottom = shaftTop + shaft;

        using CanvasPathBuilder builder = new(session);
        if (doubleHead)
        {
            builder.BeginFigure(x + head, y);
            builder.AddLine(x + w - head, y);
            builder.AddLine(x + w - head, shaftTop);
            builder.AddLine(x + w, shaftTop);
            builder.AddLine(x + w - head, y + h / 2f);
            builder.AddLine(x + w, shaftBottom);
            builder.AddLine(x + w - head, shaftBottom);
            builder.AddLine(x + w - head, y + h);
            builder.AddLine(x + head, y + h);
            builder.AddLine(x + head, shaftBottom);
            builder.AddLine(x, shaftBottom);
            builder.AddLine(x + head, y + h / 2f);
            builder.AddLine(x, shaftTop);
            builder.AddLine(x + head, shaftTop);
        }
        else
        {
            builder.BeginFigure(x, shaftTop);
            builder.AddLine(x + w - head, shaftTop);
            builder.AddLine(x + w - head, y);
            builder.AddLine(x + w, y + h / 2f);
            builder.AddLine(x + w - head, y + h);
            builder.AddLine(x + w - head, shaftBottom);
            builder.AddLine(x, shaftBottom);
        }

        builder.EndFigure(CanvasFigureLoop.Closed);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreateLine(CanvasDrawingSession session, float x, float y, float w, float h)
    {
        using CanvasPathBuilder builder = new(session);
        builder.BeginFigure(x, y + h / 2f);
        builder.AddLine(x + w, y + h / 2f);
        builder.EndFigure(CanvasFigureLoop.Open);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry? TryCreatePathGeometry(CanvasDrawingSession session, string pathData, Rect bounds)
    {
        try
        {
            using CanvasPathBuilder builder = new(session);
            float x = (float)bounds.X;
            float y = (float)bounds.Y;
            float w = (float)Math.Max(1, bounds.Width);
            float h = (float)Math.Max(1, bounds.Height);

            // Minimal SVG path subset: M/L/H/V/Z and relative variants scaled to bounds.
            string[] tokens = pathData.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
            int index = 0;
            bool relative = false;
            float cursorX = 0;
            float cursorY = 0;
            float startX = 0;
            float startY = 0;
            bool hasFigure = false;

            while (index < tokens.Length)
            {
                string token = tokens[index++];
                if (token.Length == 0)
                    continue;

                char command = token[0];
                if (char.IsLetter(command))
                {
                    relative = char.IsLower(command);
                    command = char.ToUpperInvariant(command);
                    if (command is 'M' or 'L' or 'H' or 'V' or 'Z')
                    {
                        if (command == 'Z')
                        {
                            if (hasFigure)
                            {
                                builder.AddLine(startX, startY);
                                builder.EndFigure(CanvasFigureLoop.Closed);
                                hasFigure = false;
                            }

                            continue;
                        }

                        if (!TryReadFloat(tokens, ref index, out float first))
                            break;

                        if (command == 'H')
                        {
                            cursorX = relative ? cursorX + first : first;
                            if (!hasFigure)
                            {
                                builder.BeginFigure(cursorX, cursorY);
                                startX = cursorX;
                                startY = cursorY;
                                hasFigure = true;
                            }
                            else
                            {
                                builder.AddLine(cursorX, cursorY);
                            }

                            continue;
                        }

                        if (command == 'V')
                        {
                            cursorY = relative ? cursorY + first : first;
                            if (!hasFigure)
                            {
                                builder.BeginFigure(cursorX, cursorY);
                                startX = cursorX;
                                startY = cursorY;
                                hasFigure = true;
                            }
                            else
                            {
                                builder.AddLine(cursorX, cursorY);
                            }

                            continue;
                        }

                        if (!TryReadFloat(tokens, ref index, out float second))
                            break;

                        float targetX = relative ? cursorX + first : first * w + x;
                        float targetY = relative ? cursorY + second : second * h + y;
                        if (!relative && first <= 1f && second <= 1f && (first > 0 || second > 0))
                        {
                            // Normalized coordinates when values look like 0..1 fractions.
                            targetX = x + first * w;
                            targetY = y + second * h;
                        }

                        if (!hasFigure || command == 'M')
                        {
                            builder.BeginFigure(targetX, targetY);
                            startX = targetX;
                            startY = targetY;
                            hasFigure = true;
                        }
                        else
                        {
                            builder.AddLine(targetX, targetY);
                        }

                        cursorX = targetX;
                        cursorY = targetY;
                    }

                    continue;
                }

                index--;
            }

            if (hasFigure)
                builder.EndFigure(CanvasFigureLoop.Closed);

            return CanvasGeometry.CreatePath(builder);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool TryReadFloat(string[] tokens, ref int index, out float value)
    {
        value = 0;
        if (index >= tokens.Length)
            return false;

        if (float.TryParse(tokens[index], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value))
        {
            index++;
            return true;
        }

        return false;
    }
}
