namespace ChurchPresenter.Services.Editor;

/// <summary>Align targets for selected layers.</summary>
public enum EditorAlignKind
{
    Left,
    Center,
    Right,
    Top,
    Middle,
    Bottom,
}

/// <summary>Distribute targets for selected layers.</summary>
public enum EditorDistributeKind
{
    Horizontal,
    Vertical,
}

/// <summary>Transform handle kinds for resize/rotate/move.</summary>
public enum EditorTransformHandle
{
    None,
    Move,
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
    Rotate,
}

/// <summary>
/// Presentation/viewport coordinate transforms and hit-testing for the editor canvas (SEL §4.2).
/// Pure math: no member changes a document, the session, or the viewport (I77). Selection chrome is the OBB of the
/// local box rotated about its center; flip affects only rendered content, never the OBB (REQ-SEL-011, SEL §9).
/// </summary>
public interface IEditorCanvasGeometryService
{
    (double X, double Y) ViewportToPresentation(double viewportX, double viewportY, EditorCanvasTransform transform);

    (double X, double Y) PresentationToViewport(double presentationX, double presentationY, EditorCanvasTransform transform);

    bool HitTestLayer(LayerBounds bounds, double presentationX, double presentationY);

    /// <summary>
    /// Axis-aligned envelope of the rotated local box (REQ-SEL-017, AC-SEL-017).
    /// Ensures: contains all four OBB corners; equals the local box at 0°.
    /// Use only for union bounds, rulers, snap peers, and output intersection; never for handle layout or body hit-test.
    /// </summary>
    LayerBounds GetLayerBounds(double x, double y, double width, double height, double rotationDegrees);

    LayerBounds GetUnionBounds(IReadOnlyList<LayerBounds> bounds);

    /// <summary>Maps a presentation-space axis-aligned bounds rect to artboard-local screen DIPs.</summary>
    LayerBounds MapPresentationBoundsToArtboardLocal(LayerBounds presentationBounds, EditorCanvasTransform transform);

    /// <summary>
    /// Aligns layers to a reference bounds. With two or more layers the reference is their union;
    /// with one layer and a <paramref name="frame"/>, aligns to that frame (e.g. slide artboard).
    /// </summary>
    IReadOnlyList<(string LayerId, double X, double Y)> AlignLayers(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers,
        EditorAlignKind kind,
        LayerBounds? frame = null);

    /// <summary>Equalizes spacing along an axis while keeping the outermost edges fixed. Requires three or more layers.</summary>
    IReadOnlyList<(string LayerId, double X, double Y)> DistributeLayers(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers,
        EditorDistributeKind kind);

    /// <summary>Clusters and packs selected layers into a tidy grid. Requires two or more layers.</summary>
    IReadOnlyList<(string LayerId, double X, double Y)> TidyUpLayers(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers);

    /// <summary>
    /// Legacy axis-aligned resize. REQ-SEL-013 forbids AABB resize of a rotated layer; use <see cref="ApplyOrientedResize"/>.
    /// Gap: C411 (target removes this member).
    /// </summary>
    (double X, double Y, double Width, double Height) ApplyResize(
        double x,
        double y,
        double width,
        double height,
        EditorTransformHandle handle,
        double deltaPresentationX,
        double deltaPresentationY,
        bool maintainAspect = false);

    double SnapToGrid(double value, double gridSize, bool enabled);

    double ComputeRulerTickStep(double zoom, double preferredPresentationStep = 100);

    EditorRulerHighlights ComputeRulerHighlights(
        LayerBounds? selectionUnion,
        double slideWidth,
        double slideHeight);

    /// <summary>
    /// Arrow nudge: 1 px, Shift 10 px (REQ-SEL-060).
    /// Ensures: X and Y move by the deltas; W and H unchanged; no clamp to the artboard even when a slide size is passed
    /// (REQ-SEL-020). Gap: C442 (the slide size parameters are unused and misleading).
    /// </summary>
    LayerBounds NudgeBounds(LayerBounds bounds, double deltaX, double deltaY, double? slideWidth = null, double? slideHeight = null);

    /// <summary>Builds OBB corners from local x,y,w,h,rotation about local center.</summary>
    OrientedBox GetOrientedBox(EditorLayerTransform transform);

    /// <summary>OBB corners mapped to artboard-local DIPs for adorner drawing.</summary>
    OrientedBox MapPresentationObbToArtboardLocal(OrientedBox presentationObb, EditorCanvasTransform transform);

    /// <summary>Maps one presentation-space point to artboard-local screen DIPs.</summary>
    (double X, double Y) MapPresentationPointToArtboardLocal(
        double presentationX,
        double presentationY,
        EditorCanvasTransform transform);

    /// <summary>
    /// Maps a point in the unrotated local box through flip and rotation about the object center.
    /// </summary>
    (double X, double Y) MapLocalPointToPresentation(
        EditorLayerTransform transform,
        double unrotatedX,
        double unrotatedY,
        bool flipX,
        bool flipY);

    /// <summary>Inflates an OBB outward along edge normals (utility; hover chrome does not inflate).</summary>
    OrientedBox InflateOrientedBox(OrientedBox box, double dip);

    /// <summary>
    /// Handle positions (resize, rotate, line endpoints) in artboard-local DIPs.
    /// Ensures: four corner <c>ResizeHandles</c> (TL, TR, BR, BL; no midpoints) or two <c>LineEndpoints</c> for a line;
    /// <c>RotationHandle</c> is null (REQ-SEL-012, REQ-SEL-030, REQ-SEL-037); multi-select uses <paramref name="unionAabb"/>
    /// corners and the union badge (REQ-SEL-031); <c>DimensionBadge</c> follows <see cref="ComputeDimensionBadgePlacement"/>.
    /// Ensures: points scale with zoom; handle size and stroke stay screen-constant in the host (REQ-EDT-021).
    /// </summary>
    EditorHandleLayout ComputeHandleLayout(
        EditorLayerTransform transform,
        EditorCanvasTransform viewport,
        EditorTransformHandleMode mode,
        bool isLineShape,
        LayerBounds? unionAabb = null);

    /// <summary>
    /// Dimension badge edge on the most readable OBB side (REQ-SEL-045).
    /// Ensures: the chosen edge has effective rotation in (−90°, 90°] closest to 0°; ties go to the edge nearer the artboard
    /// bottom; the anchor is the edge midpoint with the outward unit normal (badge sits outside the OBB).
    /// </summary>
    EditorDimensionBadgePlacement ComputeDimensionBadgePlacement(OrientedBox artboardObb);

    /// <summary>
    /// Oriented body hit-test in presentation space (REQ-SEL-018).
    /// Ensures: true iff the point is inside or on the OBB; an AABB is only a broad-phase reject.
    /// The caller filters locked and <c>editorHidden</c> layers first (I82).
    /// </summary>
    bool HitTestOrientedLayer(EditorLayerTransform transform, double presentationX, double presentationY);

    /// <summary>
    /// Marquee intersection test between a layer OBB and a presentation-space AABB (REQ-SEL-019).
    /// Ensures: touch-inclusive intersection, not containment. Shift+marquee adding is the caller's rule.
    /// </summary>
    bool OrientedBoxIntersectsAabb(EditorLayerTransform transform, LayerBounds presentationAabb);

    /// <summary>
    /// Maps pointer delta through inverse rotation; returns new local transform (REQ-SEL-013, REQ-SEL-016, REQ-SEL-056, REQ-SEL-057).
    /// Requires: start W and H &gt; 0.
    /// Ensures: <c>RotationDegrees</c> unchanged; W and H ≥ 8 (drag past the opposite edge clamps, never flips or goes negative);
    /// the opposite edge or corner stays fixed in presentation space unless <paramref name="fromCenter"/>, then the center stays;
    /// <paramref name="maintainAspect"/> keeps W/H.
    /// </summary>
    EditorLayerTransform ApplyOrientedResize(
        EditorLayerTransform start,
        EditorTransformHandle handle,
        double deltaPresentationX,
        double deltaPresentationY,
        bool maintainAspect,
        bool fromCenter);

    /// <summary>
    /// Rotates about local center; updates rotationDegrees only (REQ-SEL-014, REQ-SEL-059).
    /// Ensures: X, Y, W, H unchanged; with <paramref name="snap15"/> the result is a multiple of 15°.
    /// </summary>
    EditorLayerTransform ApplyRotation(
        EditorLayerTransform start,
        double startPointerAngleDegrees,
        double currentPointerAngleDegrees,
        bool snap15);

    /// <summary>
    /// Shift axis-lock for move deltas in presentation space (REQ-SEL-051).
    /// Ensures: without Shift returns the deltas; with Shift zeroes the smaller-magnitude axis.
    /// </summary>
    (double DeltaX, double DeltaY) ConstrainAxisMove(double deltaX, double deltaY, bool shiftHeld);

    /// <summary>
    /// Scales each layer relative to union origin (multi-select bulk resize, REQ-SEL-032).
    /// Ensures: same ids in the same order; each position and local size scales from the union origin of the handle
    /// (center with <paramref name="fromCenter"/>); rotations unchanged.
    /// </summary>
    IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> ApplyUnionScale(
        IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> layers,
        LayerBounds unionAabb,
        EditorTransformHandle handle,
        double scaleX,
        double scaleY,
        bool fromCenter);

    /// <summary>
    /// Rotates each layer around union center by deltaDegrees (REQ-SEL-033).
    /// Ensures: same ids; each layer center rotates about the union center and its rotation grows by the delta; W, H unchanged.
    /// </summary>
    IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> ApplyUnionRotate(
        IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> layers,
        LayerBounds unionAabb,
        double deltaDegrees,
        bool snap15);

    /// <summary>
    /// Hit-tests selection chrome in artboard-local DIPs.
    /// Corner handles first, then corner rotation zone, then outline sides, then body move.
    /// Ensures: priority corner handle → rotation zone (outside the handle, within <paramref name="rotationZoneOuterDip"/>) →
    /// outline side (corridor excludes corners) → body <see cref="EditorTransformHandle.Move"/> → <see cref="EditorTransformHandle.None"/>
    /// (REQ-SEL-038, REQ-SEL-044, REQ-SEL-055). Alt is never needed to rotate.
    /// Gap: C412 (the <paramref name="altHeld"/> parameter is obsolete).
    /// </summary>
    EditorTransformHandle HitTestHandleLayout(
        EditorHandleLayout layout,
        double artboardLocalX,
        double artboardLocalY,
        double handleHitRadiusDip,
        bool altHeld,
        double rotationZoneOuterDip,
        bool isMultiUnion = false,
        double outlineEdgeHitHalfWidthDip = 6);
}

/// <summary>Figma-style highlight bands on rulers (presentation pixel spans).</summary>
public sealed class EditorRulerHighlights
{
    public (double Start, double End)? SelectionX { get; init; }

    public (double Start, double End)? SelectionY { get; init; }
}

/// <summary>Viewport transform inputs for geometry calculations.</summary>
public sealed class EditorCanvasTransform
{
    /// <summary>Screen DIPs per pasteboard unit.</summary>
    public double Zoom { get; init; } = 1.0;

    /// <summary>Pasteboard coordinate at the viewport left edge.</summary>
    public double ViewOffsetX { get; init; }

    /// <summary>Pasteboard coordinate at the viewport top edge.</summary>
    public double ViewOffsetY { get; init; }

    /// <summary>Pasteboard position of the slide presentation origin.</summary>
    public double SlideOriginX { get; init; }

    /// <summary>Pasteboard position of the slide presentation origin.</summary>
    public double SlideOriginY { get; init; }
}

/// <summary>Axis-aligned layer bounds in presentation space.</summary>
public sealed class LayerBounds
{
    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }
}

/// <inheritdoc />
public sealed partial class EditorCanvasGeometryService : IEditorCanvasGeometryService
{
    private const double MinLayerSize = 8;

    /// <inheritdoc />
    public (double X, double Y) ViewportToPresentation(double viewportX, double viewportY, EditorCanvasTransform transform)
    {
        if (transform.Zoom <= 0)
            return (0, 0);

        double pasteboardX = (viewportX / transform.Zoom) + transform.ViewOffsetX;
        double pasteboardY = (viewportY / transform.Zoom) + transform.ViewOffsetY;
        return (pasteboardX - transform.SlideOriginX, pasteboardY - transform.SlideOriginY);
    }

    /// <inheritdoc />
    public (double X, double Y) PresentationToViewport(double presentationX, double presentationY, EditorCanvasTransform transform)
    {
        double x = ((presentationX + transform.SlideOriginX) - transform.ViewOffsetX) * transform.Zoom;
        double y = ((presentationY + transform.SlideOriginY) - transform.ViewOffsetY) * transform.Zoom;
        return (x, y);
    }

    /// <inheritdoc />
    public bool HitTestLayer(LayerBounds bounds, double presentationX, double presentationY) =>
        presentationX >= bounds.X
        && presentationY >= bounds.Y
        && presentationX <= bounds.X + bounds.Width
        && presentationY <= bounds.Y + bounds.Height;

    /// <inheritdoc />
    public LayerBounds GetLayerBounds(double x, double y, double width, double height, double rotationDegrees)
    {
        width = Math.Max(0, width);
        height = Math.Max(0, height);
        if (width <= 0 || height <= 0 || Math.Abs(rotationDegrees) < 0.001)
            return new LayerBounds { X = x, Y = y, Width = Math.Max(MinLayerSize, width), Height = Math.Max(MinLayerSize, height) };

        double centerX = x + (width / 2);
        double centerY = y + (height / 2);
        double radians = rotationDegrees * (Math.PI / 180d);
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);

        (double rotatedX, double rotatedY) Rotate(double pointX, double pointY)
        {
            double offsetX = pointX - centerX;
            double offsetY = pointY - centerY;
            return (
                centerX + (offsetX * cos) - (offsetY * sin),
                centerY + (offsetX * sin) + (offsetY * cos));
        }

        (double x1, double y1) = Rotate(x, y);
        (double x2, double y2) = Rotate(x + width, y);
        (double x3, double y3) = Rotate(x + width, y + height);
        (double x4, double y4) = Rotate(x, y + height);

        double minX = Math.Min(Math.Min(x1, x2), Math.Min(x3, x4));
        double minY = Math.Min(Math.Min(y1, y2), Math.Min(y3, y4));
        double maxX = Math.Max(Math.Max(x1, x2), Math.Max(x3, x4));
        double maxY = Math.Max(Math.Max(y1, y2), Math.Max(y3, y4));

        return new LayerBounds
        {
            X = minX,
            Y = minY,
            Width = Math.Max(MinLayerSize, maxX - minX),
            Height = Math.Max(MinLayerSize, maxY - minY),
        };
    }

    /// <inheritdoc />
    public LayerBounds MapPresentationBoundsToArtboardLocal(LayerBounds presentationBounds, EditorCanvasTransform transform)
    {
        (double leftViewport, double topViewport) = PresentationToViewport(
            presentationBounds.X,
            presentationBounds.Y,
            transform);
        (double rightViewport, double bottomViewport) = PresentationToViewport(
            presentationBounds.X + presentationBounds.Width,
            presentationBounds.Y + presentationBounds.Height,
            transform);

        double artboardViewportX = (transform.SlideOriginX - transform.ViewOffsetX) * transform.Zoom;
        double artboardViewportY = (transform.SlideOriginY - transform.ViewOffsetY) * transform.Zoom;

        return new LayerBounds
        {
            X = leftViewport - artboardViewportX,
            Y = topViewport - artboardViewportY,
            Width = Math.Max(MinLayerSize, rightViewport - leftViewport),
            Height = Math.Max(MinLayerSize, bottomViewport - topViewport),
        };
    }

    /// <inheritdoc />
    public LayerBounds GetUnionBounds(IReadOnlyList<LayerBounds> bounds)
    {
        if (bounds.Count == 0)
            return new LayerBounds();

        double minX = bounds.Min(b => b.X);
        double minY = bounds.Min(b => b.Y);
        double maxX = bounds.Max(b => b.X + b.Width);
        double maxY = bounds.Max(b => b.Y + b.Height);
        return new LayerBounds
        {
            X = minX,
            Y = minY,
            Width = Math.Max(MinLayerSize, maxX - minX),
            Height = Math.Max(MinLayerSize, maxY - minY),
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<(string LayerId, double X, double Y)> AlignLayers(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers,
        EditorAlignKind kind,
        LayerBounds? frame = null)
    {
        if (layers.Count == 0)
            return Array.Empty<(string, double, double)>();

        if (layers.Count == 1 && frame == null)
            return layers.Select(layer => (layer.LayerId, layer.X, layer.Y)).ToList();

        LayerBounds reference = layers.Count == 1 && frame != null
            ? frame
            : GetUnionBounds(layers.Select(layer =>
                new LayerBounds { X = layer.X, Y = layer.Y, Width = layer.Width, Height = layer.Height }).ToList());

        var results = new List<(string LayerId, double X, double Y)>(layers.Count);
        foreach (var layer in layers)
        {
            double x = layer.X;
            double y = layer.Y;
            switch (kind)
            {
                case EditorAlignKind.Left:
                    x = reference.X;
                    break;
                case EditorAlignKind.Center:
                    x = reference.X + (reference.Width - layer.Width) / 2.0;
                    break;
                case EditorAlignKind.Right:
                    x = reference.X + reference.Width - layer.Width;
                    break;
                case EditorAlignKind.Top:
                    y = reference.Y;
                    break;
                case EditorAlignKind.Middle:
                    y = reference.Y + (reference.Height - layer.Height) / 2.0;
                    break;
                case EditorAlignKind.Bottom:
                    y = reference.Y + reference.Height - layer.Height;
                    break;
            }

            results.Add((layer.LayerId, x, y));
        }

        return results;
    }

    /// <inheritdoc />
    public IReadOnlyList<(string LayerId, double X, double Y)> DistributeLayers(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers,
        EditorDistributeKind kind)
    {
        if (layers.Count < 3)
            return layers.Select(layer => (layer.LayerId, layer.X, layer.Y)).ToList();

        var ordered = kind == EditorDistributeKind.Horizontal
            ? layers.OrderBy(layer => layer.X).ToList()
            : layers.OrderBy(layer => layer.Y).ToList();

        var union = GetUnionBounds(ordered.Select(layer =>
            new LayerBounds { X = layer.X, Y = layer.Y, Width = layer.Width, Height = layer.Height }).ToList());

        var results = new List<(string LayerId, double X, double Y)>(ordered.Count);
        if (kind == EditorDistributeKind.Horizontal)
        {
            double totalWidth = ordered.Sum(layer => layer.Width);
            double gap = (union.Width - totalWidth) / (ordered.Count - 1);
            double cursor = union.X;
            foreach (var layer in ordered)
            {
                results.Add((layer.LayerId, cursor, layer.Y));
                cursor += layer.Width + gap;
            }
        }
        else
        {
            double totalHeight = ordered.Sum(layer => layer.Height);
            double gap = (union.Height - totalHeight) / (ordered.Count - 1);
            double cursor = union.Y;
            foreach (var layer in ordered)
            {
                results.Add((layer.LayerId, layer.X, cursor));
                cursor += layer.Height + gap;
            }
        }

        return results;
    }

    /// <inheritdoc />
    public IReadOnlyList<(string LayerId, double X, double Y)> TidyUpLayers(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers)
    {
        if (layers.Count < 2)
            return layers.Select(layer => (layer.LayerId, layer.X, layer.Y)).ToList();

        var rows = ClusterIntoRows(layers);
        var columns = ClusterIntoColumns(layers);

        if (rows.Count == 1)
            return TidySingleRow(layers);

        if (columns.Count == 1)
            return TidySingleColumn(layers);

        return TidyGrid(layers, rows);
    }

    private static List<List<(string LayerId, double X, double Y, double Width, double Height)>> ClusterIntoRows(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers)
    {
        var ordered = layers.OrderBy(layer => layer.Y).ToList();
        var rows = new List<List<(string LayerId, double X, double Y, double Width, double Height)>>();
        var currentRow = new List<(string LayerId, double X, double Y, double Width, double Height)> { ordered[0] };
        double rowMinY = ordered[0].Y;
        double rowMaxBottom = ordered[0].Y + ordered[0].Height;

        for (int i = 1; i < ordered.Count; i++)
        {
            var layer = ordered[i];
            double layerBottom = layer.Y + layer.Height;
            if (layer.Y < rowMaxBottom && layerBottom > rowMinY)
            {
                currentRow.Add(layer);
                rowMinY = Math.Min(rowMinY, layer.Y);
                rowMaxBottom = Math.Max(rowMaxBottom, layerBottom);
            }
            else
            {
                rows.Add(currentRow);
                currentRow = [layer];
                rowMinY = layer.Y;
                rowMaxBottom = layerBottom;
            }
        }

        rows.Add(currentRow);
        return rows;
    }

    private static List<List<(string LayerId, double X, double Y, double Width, double Height)>> ClusterIntoColumns(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers)
    {
        var ordered = layers.OrderBy(layer => layer.X).ToList();
        var columns = new List<List<(string LayerId, double X, double Y, double Width, double Height)>>();
        var currentColumn = new List<(string LayerId, double X, double Y, double Width, double Height)> { ordered[0] };
        double columnMinX = ordered[0].X;
        double columnMaxRight = ordered[0].X + ordered[0].Width;

        for (int i = 1; i < ordered.Count; i++)
        {
            var layer = ordered[i];
            double layerRight = layer.X + layer.Width;
            if (layer.X < columnMaxRight && layerRight > columnMinX)
            {
                currentColumn.Add(layer);
                columnMinX = Math.Min(columnMinX, layer.X);
                columnMaxRight = Math.Max(columnMaxRight, layerRight);
            }
            else
            {
                columns.Add(currentColumn);
                currentColumn = [layer];
                columnMinX = layer.X;
                columnMaxRight = layerRight;
            }
        }

        columns.Add(currentColumn);
        return columns;
    }

    private IReadOnlyList<(string LayerId, double X, double Y)> TidySingleRow(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers)
    {
        var packed = PackAlongAxis(layers, horizontal: true);
        double topY = layers.Min(layer => layer.Y);
        return packed.Select(result => (result.LayerId, result.X, topY)).ToList();
    }

    private IReadOnlyList<(string LayerId, double X, double Y)> TidySingleColumn(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers)
    {
        var packed = PackAlongAxis(layers, horizontal: false);
        double leftX = layers.Min(layer => layer.X);
        return packed.Select(result => (result.LayerId, leftX, result.Y)).ToList();
    }

    private static IReadOnlyList<(string LayerId, double X, double Y)> PackAlongAxis(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers,
        bool horizontal)
    {
        var ordered = horizontal
            ? layers.OrderBy(layer => layer.X).ToList()
            : layers.OrderBy(layer => layer.Y).ToList();

        if (ordered.Count < 2)
            return ordered.Select(layer => (layer.LayerId, layer.X, layer.Y)).ToList();

        var gaps = new List<double>();
        for (int i = 1; i < ordered.Count; i++)
        {
            var previous = ordered[i - 1];
            var current = ordered[i];
            double gap = horizontal
                ? current.X - (previous.X + previous.Width)
                : current.Y - (previous.Y + previous.Height);
            if (gap > 0)
                gaps.Add(gap);
        }

        double spacing = gaps.Count == 0 ? 0 : gaps.Average();
        double cursor = horizontal ? ordered[0].X : ordered[0].Y;
        var results = new List<(string LayerId, double X, double Y)>(ordered.Count);
        foreach (var layer in ordered)
        {
            if (horizontal)
                results.Add((layer.LayerId, cursor, layer.Y));
            else
                results.Add((layer.LayerId, layer.X, cursor));

            cursor += (horizontal ? layer.Width : layer.Height) + spacing;
        }

        return results;
    }

    private IReadOnlyList<(string LayerId, double X, double Y)> TidyGrid(
        IReadOnlyList<(string LayerId, double X, double Y, double Width, double Height)> layers,
        List<List<(string LayerId, double X, double Y, double Width, double Height)>> rows)
    {
        double originX = layers.Min(layer => layer.X);
        double originY = layers.Min(layer => layer.Y);

        var sortedRows = rows
            .Select(row => row.OrderBy(layer => layer.X).ToList())
            .OrderBy(row => row.Min(layer => layer.Y))
            .ToList();

        double gapX = ComputeAveragePositiveHorizontalGap(sortedRows);
        double gapY = ComputeAveragePositiveVerticalGap(sortedRows);

        var results = new Dictionary<string, (double X, double Y)>(StringComparer.OrdinalIgnoreCase);
        double yCursor = originY;
        foreach (var row in sortedRows)
        {
            double xCursor = originX;
            double maxHeightInRow = row.Max(layer => layer.Height);
            foreach (var layer in row)
            {
                results[layer.LayerId] = (xCursor, yCursor);
                xCursor += layer.Width + gapX;
            }

            yCursor += maxHeightInRow + gapY;
        }

        return layers.Select(layer => (layer.LayerId, results[layer.LayerId].X, results[layer.LayerId].Y)).ToList();
    }

    private static double ComputeAveragePositiveHorizontalGap(
        IReadOnlyList<List<(string LayerId, double X, double Y, double Width, double Height)>> rows)
    {
        var gaps = new List<double>();
        foreach (var row in rows)
        {
            for (int i = 1; i < row.Count; i++)
            {
                var previous = row[i - 1];
                var current = row[i];
                double gap = current.X - (previous.X + previous.Width);
                if (gap > 0)
                    gaps.Add(gap);
            }
        }

        return gaps.Count == 0 ? 0 : gaps.Average();
    }

    private static double ComputeAveragePositiveVerticalGap(
        IReadOnlyList<List<(string LayerId, double X, double Y, double Width, double Height)>> rows)
    {
        var gaps = new List<double>();
        for (int i = 1; i < rows.Count; i++)
        {
            var previousRow = rows[i - 1];
            var currentRow = rows[i];
            double previousBottom = previousRow.Max(layer => layer.Y + layer.Height);
            double currentTop = currentRow.Min(layer => layer.Y);
            double gap = currentTop - previousBottom;
            if (gap > 0)
                gaps.Add(gap);
        }

        return gaps.Count == 0 ? 0 : gaps.Average();
    }

    /// <inheritdoc />
    public (double X, double Y, double Width, double Height) ApplyResize(
        double x,
        double y,
        double width,
        double height,
        EditorTransformHandle handle,
        double deltaPresentationX,
        double deltaPresentationY,
        bool maintainAspect = false)
    {
        double right = x + width;
        double bottom = y + height;
        double aspect = width > 0 ? height / width : 1;

        switch (handle)
        {
            case EditorTransformHandle.TopLeft:
                x += deltaPresentationX;
                y += deltaPresentationY;
                width = right - x;
                height = bottom - y;
                break;
            case EditorTransformHandle.Top:
                y += deltaPresentationY;
                height = bottom - y;
                break;
            case EditorTransformHandle.TopRight:
                y += deltaPresentationY;
                width += deltaPresentationX;
                height = bottom - y;
                break;
            case EditorTransformHandle.Right:
                width += deltaPresentationX;
                break;
            case EditorTransformHandle.BottomRight:
                width += deltaPresentationX;
                height += deltaPresentationY;
                break;
            case EditorTransformHandle.Bottom:
                height += deltaPresentationY;
                break;
            case EditorTransformHandle.BottomLeft:
                x += deltaPresentationX;
                width = right - x;
                height += deltaPresentationY;
                break;
            case EditorTransformHandle.Left:
                x += deltaPresentationX;
                width = right - x;
                break;
            default:
                return (x, y, width, height);
        }

        if (maintainAspect && width > 0)
            height = width * aspect;

        width = Math.Max(MinLayerSize, width);
        height = Math.Max(MinLayerSize, height);
        return (x, y, width, height);
    }

    /// <inheritdoc />
    public double SnapToGrid(double value, double gridSize, bool enabled)
    {
        if (!enabled || gridSize <= 0)
            return value;

        return Math.Round(value / gridSize) * gridSize;
    }

    /// <inheritdoc />
    public double ComputeRulerTickStep(double zoom, double preferredPresentationStep = 100)
    {
        if (zoom <= 0)
            return preferredPresentationStep;

        double minScreenSpacing = 48;
        double[] candidates = [1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000];
        foreach (double step in candidates)
        {
            if (step * zoom >= minScreenSpacing)
                return step;
        }

        return preferredPresentationStep;
    }

    /// <inheritdoc />
    public EditorRulerHighlights ComputeRulerHighlights(
        LayerBounds? selectionUnion,
        double slideWidth,
        double slideHeight)
    {
        (double Start, double End)? selectionX = selectionUnion is { Width: > 0 }
            ? (selectionUnion.X, selectionUnion.X + selectionUnion.Width)
            : null;
        (double Start, double End)? selectionY = selectionUnion is { Height: > 0 }
            ? (selectionUnion.Y, selectionUnion.Y + selectionUnion.Height)
            : null;

        return new EditorRulerHighlights
        {
            SelectionX = selectionX,
            SelectionY = selectionY,
        };
    }

    /// <inheritdoc />
    public LayerBounds NudgeBounds(
        LayerBounds bounds,
        double deltaX,
        double deltaY,
        double? slideWidth = null,
        double? slideHeight = null)
    {
        _ = slideWidth;
        _ = slideHeight;
        return new LayerBounds
        {
            X = bounds.X + deltaX,
            Y = bounds.Y + deltaY,
            Width = bounds.Width,
            Height = bounds.Height,
        };
    }
}
