namespace ChurchPresenter.Services.Editor;

/// <summary>Ephemeral smart-guide segment in presentation space.</summary>
public sealed class EditorSnapGuideSegment
{
    public required bool IsHorizontal { get; init; }

    public required double FixedCoord { get; init; }

    public required double Start { get; init; }

    public required double End { get; init; }
}

/// <summary>Distance label between aligned edges during drag.</summary>
public sealed class EditorDistanceMarker
{
    public required double LabelX { get; init; }

    public required double LabelY { get; init; }

    public required string Label { get; init; }
}

/// <summary>Result of a snap pass while moving/resizing a layer.</summary>
public sealed class EditorSnapResult
{
    public required double SnappedX { get; init; }

    public required double SnappedY { get; init; }

    public IReadOnlyList<EditorSnapGuideSegment> GuideSegments { get; init; } = Array.Empty<EditorSnapGuideSegment>();

    public IReadOnlyList<EditorDistanceMarker> DistanceMarkers { get; init; } = Array.Empty<EditorDistanceMarker>();
}

public sealed class EditorSnapSettings
{
    public bool SnapToGrid { get; init; }

    public double GridSize { get; init; } = 8;

    public bool SnapToObjects { get; init; }

    public bool ShowDistanceMarkers { get; init; }

    public double SnapThresholdPresentation { get; init; } = 8;
}

public interface IEditorCanvasSnapService
{
    EditorSnapResult SnapMove(
        LayerBounds movingBounds,
        IReadOnlyList<LayerBounds> peerBounds,
        LayerBounds slideBounds,
        IReadOnlyList<(bool IsHorizontal, double Position)> slideGuides,
        EditorSnapSettings settings);
}

/// <inheritdoc />
public sealed class EditorCanvasSnapService : IEditorCanvasSnapService
{
    public EditorSnapResult SnapMove(
        LayerBounds movingBounds,
        IReadOnlyList<LayerBounds> peerBounds,
        LayerBounds slideBounds,
        IReadOnlyList<(bool IsHorizontal, double Position)> slideGuides,
        EditorSnapSettings settings)
    {
        double x = movingBounds.X;
        double y = movingBounds.Y;
        var segments = new List<EditorSnapGuideSegment>();
        var markers = new List<EditorDistanceMarker>();

        if (settings.SnapToGrid && settings.GridSize > 0)
        {
            x = Math.Round(x / settings.GridSize) * settings.GridSize;
            y = Math.Round(y / settings.GridSize) * settings.GridSize;
        }

        if (settings.SnapToObjects)
        {
            (x, var xs, var xm) = SnapAxis(
                x,
                movingBounds.Width,
                isHorizontal: false,
                movingBounds,
                peerBounds,
                slideBounds,
                slideGuides.Where(g => !g.IsHorizontal).Select(g => g.Position),
                settings.SnapThresholdPresentation,
                settings.ShowDistanceMarkers);
            segments.AddRange(xs);
            markers.AddRange(xm);

            (y, var ys, var ym) = SnapAxis(
                y,
                movingBounds.Height,
                isHorizontal: true,
                movingBounds,
                peerBounds,
                slideBounds,
                slideGuides.Where(g => g.IsHorizontal).Select(g => g.Position),
                settings.SnapThresholdPresentation,
                settings.ShowDistanceMarkers);
            segments.AddRange(ys);
            markers.AddRange(ym);
        }

        return new EditorSnapResult
        {
            SnappedX = x,
            SnappedY = y,
            GuideSegments = segments,
            DistanceMarkers = markers,
        };
    }

    private static (double Snapped, List<EditorSnapGuideSegment> Segments, List<EditorDistanceMarker> Markers) SnapAxis(
        double origin,
        double size,
        bool isHorizontal,
        LayerBounds moving,
        IReadOnlyList<LayerBounds> peers,
        LayerBounds slide,
        IEnumerable<double> guidePositions,
        double threshold,
        bool showDistanceMarkers)
    {
        double start = origin;
        double end = origin + size;
        double center = origin + (size / 2);
        var targets = new List<double>(guidePositions);
        targets.Add(isHorizontal ? slide.Y : slide.X);
        targets.Add(isHorizontal ? slide.Y + slide.Height : slide.X + slide.Width);
        targets.Add(isHorizontal ? slide.Y + (slide.Height / 2) : slide.X + (slide.Width / 2));

        foreach (LayerBounds peer in peers)
        {
            double peerStart = isHorizontal ? peer.Y : peer.X;
            double peerEnd = isHorizontal ? peer.Y + peer.Height : peer.X + peer.Width;
            targets.Add(peerStart);
            targets.Add(peerEnd);
            targets.Add(peerStart + ((peerEnd - peerStart) / 2));
        }

        double bestDelta = double.MaxValue;
        double bestOrigin = origin;
        double bestGuideLine = 0;

        foreach (double target in targets.Distinct())
        {
            foreach (var (edge, _) in new[] { (start, 0), (center, 1), (end, 2) })
            {
                double delta = target - edge;
                if (Math.Abs(delta) > threshold || Math.Abs(delta) >= Math.Abs(bestDelta))
                    continue;

                bestDelta = delta;
                bestOrigin = origin + delta;
                bestGuideLine = target;
            }
        }

        var segments = new List<EditorSnapGuideSegment>();
        var markers = new List<EditorDistanceMarker>();

        if (Math.Abs(bestDelta) <= threshold)
        {
            segments.Add(new EditorSnapGuideSegment
            {
                IsHorizontal = isHorizontal,
                FixedCoord = bestGuideLine,
                Start = isHorizontal ? slide.X : slide.Y,
                End = isHorizontal ? slide.X + slide.Width : slide.Y + slide.Height,
            });

            if (showDistanceMarkers && Math.Abs(bestDelta) > 0.5)
            {
                markers.Add(new EditorDistanceMarker
                {
                    LabelX = isHorizontal ? moving.X + moving.Width + 6 : bestGuideLine,
                    LabelY = isHorizontal ? bestGuideLine : moving.Y + moving.Height + 6,
                    Label = $"{Math.Abs(bestDelta):F0}",
                });
            }

            return (bestOrigin, segments, markers);
        }

        return (origin, segments, markers);
    }
}
