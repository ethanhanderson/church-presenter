#nullable enable

using System.Numerics;

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Builds a filled variable-width stroke strip (REQ-OBJ-013).
/// </summary>
internal static class SceneStrokeWidthGeometry
{
    private const int CurveSteps = 16;
    private const float MinHalfWidth = 0.25f;

    public static CanvasGeometry? TryCreate(
        ICanvasResourceCreator resourceCreator,
        CanvasGeometry source,
        SceneStroke stroke,
        float width)
    {
        if (StrokePaintOptions.IsDashed(stroke.Style)
            || StrokePaintOptions.IsUniformWidth(stroke.WidthProfile)
            || width <= 0)
        {
            return null;
        }

        var receiver = new FlatteningPathReceiver();
        source.SendPathTo(receiver);
        if (receiver.Figures.Count == 0)
            return null;

        using var builder = new CanvasPathBuilder(resourceCreator);
        bool any = false;
        foreach (FlattenedFigure figure in receiver.Figures)
        {
            if (TryAddRibbon(builder, figure, stroke, width))
                any = true;
        }

        return any ? CanvasGeometry.CreatePath(builder) : null;
    }

    private static bool TryAddRibbon(
        CanvasPathBuilder builder,
        FlattenedFigure figure,
        SceneStroke stroke,
        float width)
    {
        IReadOnlyList<Vector2> points = figure.Points;
        if (points.Count < 2)
            return false;

        float[] distances = new float[points.Count];
        for (int i = 1; i < points.Count; i++)
            distances[i] = distances[i - 1] + Vector2.Distance(points[i - 1], points[i]);

        float length = distances[^1];
        if (length < 0.5f)
            return false;

        var left = new Vector2[points.Count];
        var right = new Vector2[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 tangent = TangentAt(points, i, figure.Closed);
            Vector2 normal = new(-tangent.Y, tangent.X);
            float t = distances[i] / length;
            float half = Math.Max(
                MinHalfWidth,
                width * 0.5f * StrokePaintOptions.WidthFactor(stroke.WidthProfile, stroke.WidthProfileReversed, t));
            left[i] = points[i] + (normal * half);
            right[i] = points[i] - (normal * half);
        }

        builder.BeginFigure(left[0]);
        for (int i = 1; i < left.Length; i++)
            builder.AddLine(left[i]);

        if (figure.Closed)
        {
            builder.EndFigure(CanvasFigureLoop.Closed);
            builder.BeginFigure(right[^1]);
            for (int i = right.Length - 2; i >= 0; i--)
                builder.AddLine(right[i]);
            builder.EndFigure(CanvasFigureLoop.Closed);
        }
        else
        {
            for (int i = right.Length - 1; i >= 0; i--)
                builder.AddLine(right[i]);
            builder.EndFigure(CanvasFigureLoop.Closed);
        }

        return true;
    }

    private static Vector2 TangentAt(IReadOnlyList<Vector2> points, int index, bool closed)
    {
        Vector2 before;
        Vector2 after;
        if (index == 0)
        {
            before = closed ? points[^1] : points[0];
            after = points[Math.Min(1, points.Count - 1)];
        }
        else if (index == points.Count - 1)
        {
            before = points[index - 1];
            after = closed ? points[0] : points[index];
        }
        else
        {
            before = points[index - 1];
            after = points[index + 1];
        }

        Vector2 tangent = after - before;
        return tangent.LengthSquared() < 0.0001f ? Vector2.UnitX : Vector2.Normalize(tangent);
    }

    private sealed class FlatteningPathReceiver : ICanvasPathReceiver
    {
        private readonly List<Vector2> _current = [];
        private Vector2 _start;
        private Vector2 _currentPoint;
        private bool _hasFigure;

        public List<FlattenedFigure> Figures { get; } = [];

        public void BeginFigure(Vector2 startPoint, CanvasFigureFill figureFill)
        {
            _current.Clear();
            _start = startPoint;
            _currentPoint = startPoint;
            _current.Add(startPoint);
            _hasFigure = true;
        }

        public void AddLine(Vector2 endPoint)
        {
            Append(endPoint);
        }

        public void AddCubicBezier(Vector2 controlPoint1, Vector2 controlPoint2, Vector2 endPoint)
        {
            Vector2 from = _currentPoint;
            for (int i = 1; i <= CurveSteps; i++)
            {
                float t = i / (float)CurveSteps;
                Append(Cubic(from, controlPoint1, controlPoint2, endPoint, t));
            }
        }

        public void AddQuadraticBezier(Vector2 controlPoint, Vector2 endPoint)
        {
            Vector2 from = _currentPoint;
            for (int i = 1; i <= CurveSteps; i++)
            {
                float t = i / (float)CurveSteps;
                Append(Quadratic(from, controlPoint, endPoint, t));
            }
        }

        public void AddArc(
            Vector2 point,
            float radiusX,
            float radiusY,
            float rotationAngle,
            CanvasSweepDirection sweepDirection,
            CanvasArcSize arcSize)
        {
            Append(point);
        }

        public void SetFilledRegionDetermination(CanvasFilledRegionDetermination filledRegionDetermination)
        {
        }

        public void SetSegmentOptions(CanvasFigureSegmentOptions figureSegmentOptions)
        {
        }

        public void EndFigure(CanvasFigureLoop figureLoop)
        {
            if (!_hasFigure || _current.Count < 2)
            {
                _current.Clear();
                _hasFigure = false;
                return;
            }

            bool closed = figureLoop == CanvasFigureLoop.Closed;
            if (closed && Vector2.DistanceSquared(_current[^1], _start) > 0.25f)
                _current.Add(_start);

            Figures.Add(new FlattenedFigure(_current.ToArray(), closed));
            _current.Clear();
            _hasFigure = false;
        }

        private void Append(Vector2 point)
        {
            if (!_hasFigure)
                return;

            if (_current.Count > 0 && Vector2.DistanceSquared(_current[^1], point) < 0.04f)
            {
                _currentPoint = point;
                return;
            }

            _current.Add(point);
            _currentPoint = point;
        }

        private static Vector2 Cubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1 - t;
            return (u * u * u * p0)
                + (3 * u * u * t * p1)
                + (3 * u * t * t * p2)
                + (t * t * t * p3);
        }

        private static Vector2 Quadratic(Vector2 p0, Vector2 p1, Vector2 p2, float t)
        {
            float u = 1 - t;
            return (u * u * p0) + (2 * u * t * p1) + (t * t * p2);
        }
    }

    private readonly record struct FlattenedFigure(IReadOnlyList<Vector2> Points, bool Closed);
}
