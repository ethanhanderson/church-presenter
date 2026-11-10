namespace ChurchPresenter.Services.Editor;

public sealed partial class EditorCanvasGeometryService
{
    private static readonly EditorTransformHandle[] CornerHandleOrder =
    [
        EditorTransformHandle.TopLeft,
        EditorTransformHandle.TopRight,
        EditorTransformHandle.BottomRight,
        EditorTransformHandle.BottomLeft,
    ];
    /// <inheritdoc />
    public OrientedBox GetOrientedBox(EditorLayerTransform transform) =>
        EditorSelectionGeometry.BuildOrientedBox(transform);

    /// <inheritdoc />
    public OrientedBox MapPresentationObbToArtboardLocal(OrientedBox presentationObb, EditorCanvasTransform transform) =>
        new(
            MapPresentationPointToArtboardLocal(presentationObb.TopLeft.X, presentationObb.TopLeft.Y, transform),
            MapPresentationPointToArtboardLocal(presentationObb.TopRight.X, presentationObb.TopRight.Y, transform),
            MapPresentationPointToArtboardLocal(presentationObb.BottomRight.X, presentationObb.BottomRight.Y, transform),
            MapPresentationPointToArtboardLocal(presentationObb.BottomLeft.X, presentationObb.BottomLeft.Y, transform));

    /// <inheritdoc />
    public (double X, double Y) MapPresentationPointToArtboardLocal(
        double presentationX,
        double presentationY,
        EditorCanvasTransform transform)
    {
        (double viewportX, double viewportY) = PresentationToViewport(presentationX, presentationY, transform);
        double artboardViewportX = (transform.SlideOriginX - transform.ViewOffsetX) * transform.Zoom;
        double artboardViewportY = (transform.SlideOriginY - transform.ViewOffsetY) * transform.Zoom;
        return (viewportX - artboardViewportX, viewportY - artboardViewportY);
    }

    /// <inheritdoc />
    public (double X, double Y) MapLocalPointToPresentation(
        EditorLayerTransform transform,
        double unrotatedX,
        double unrotatedY,
        bool flipX,
        bool flipY) =>
        EditorSelectionGeometry.MapLocalPointToPresentation(transform, unrotatedX, unrotatedY, flipX, flipY);

    /// <inheritdoc />
    public OrientedBox InflateOrientedBox(OrientedBox box, double dip) =>
        EditorSelectionGeometry.InflateOrientedBox(box, dip);

    /// <inheritdoc />
    public EditorHandleLayout ComputeHandleLayout(
        EditorLayerTransform transform,
        EditorCanvasTransform viewport,
        EditorTransformHandleMode mode,
        bool isLineShape,
        LayerBounds? unionAabb = null)
    {
        OrientedBox presentationObb = GetOrientedBox(transform);
        OrientedBox artboardObb = MapPresentationObbToArtboardLocal(presentationObb, viewport);
        LayerBounds? artboardUnion = unionAabb == null
            ? null
            : MapUnionAabbToArtboardLocal(unionAabb, viewport);
        EditorDimensionBadgePlacement badge = mode == EditorTransformHandleMode.MultiUnion && artboardUnion != null
            ? EditorSelectionGeometry.ComputeDimensionBadgePlacement(artboardUnion)
            : EditorSelectionGeometry.ComputeDimensionBadgePlacement(artboardObb);

        if (mode is EditorTransformHandleMode.HoverOnly or EditorTransformHandleMode.DisabledLocked)
        {
            return new EditorHandleLayout
            {
                OutlineObb = artboardObb,
                UnionAabb = mode == EditorTransformHandleMode.MultiUnion ? artboardUnion : null,
                DimensionBadge = badge,
            };
        }

        if (mode == EditorTransformHandleMode.MultiUnion && artboardUnion != null)
        {
            return new EditorHandleLayout
            {
                OutlineObb = artboardObb,
                UnionAabb = artboardUnion,
                ResizeHandles = BuildAxisAlignedCornerHandles(artboardUnion),
                DimensionBadge = badge,
            };
        }

        if (isLineShape || mode == EditorTransformHandleMode.LineEndpoints)
        {
            var leftEndpoint = Midpoint(artboardObb.BottomLeft, artboardObb.TopLeft);
            var rightEndpoint = Midpoint(artboardObb.TopRight, artboardObb.BottomRight);
            return new EditorHandleLayout
            {
                OutlineObb = artboardObb,
                LineEndpoints = [leftEndpoint, rightEndpoint],
                DimensionBadge = badge,
            };
        }

        return new EditorHandleLayout
        {
            OutlineObb = artboardObb,
            ResizeHandles = BuildObbCornerHandles(artboardObb),
            DimensionBadge = badge,
        };
    }

    /// <inheritdoc />
    public EditorDimensionBadgePlacement ComputeDimensionBadgePlacement(OrientedBox artboardObb) =>
        EditorSelectionGeometry.ComputeDimensionBadgePlacement(artboardObb);

    /// <inheritdoc />
    public bool HitTestOrientedLayer(EditorLayerTransform transform, double presentationX, double presentationY)
    {
        LayerBounds aabb = GetLayerBounds(
            transform.X,
            transform.Y,
            transform.Width,
            transform.Height,
            transform.RotationDegrees);
        if (!HitTestLayer(aabb, presentationX, presentationY))
            return false;

        return EditorSelectionGeometry.PointInOrientedLayer(transform, presentationX, presentationY);
    }

    /// <inheritdoc />
    public bool OrientedBoxIntersectsAabb(EditorLayerTransform transform, LayerBounds presentationAabb)
    {
        OrientedBox obb = GetOrientedBox(transform);
        return EditorSelectionGeometry.OrientedBoxIntersectsAabb(obb, presentationAabb);
    }

    /// <inheritdoc />
    public EditorLayerTransform ApplyOrientedResize(
        EditorLayerTransform start,
        EditorTransformHandle handle,
        double deltaPresentationX,
        double deltaPresentationY,
        bool maintainAspect,
        bool fromCenter) =>
        EditorSelectionGeometry.ApplyOrientedResize(
            start,
            handle,
            deltaPresentationX,
            deltaPresentationY,
            maintainAspect,
            fromCenter);

    /// <inheritdoc />
    public EditorLayerTransform ApplyRotation(
        EditorLayerTransform start,
        double startPointerAngleDegrees,
        double currentPointerAngleDegrees,
        bool snap15)
    {
        double rotation = start.RotationDegrees + (currentPointerAngleDegrees - startPointerAngleDegrees);
        if (snap15)
            rotation = Math.Round(rotation / 15d) * 15d;

        return start with { RotationDegrees = rotation };
    }

    /// <inheritdoc />
    public (double DeltaX, double DeltaY) ConstrainAxisMove(double deltaX, double deltaY, bool shiftHeld)
    {
        if (!shiftHeld)
            return (deltaX, deltaY);

        if (Math.Abs(deltaX) >= Math.Abs(deltaY))
            return (deltaX, 0);

        return (0, deltaY);
    }

    /// <inheritdoc />
    public IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> ApplyUnionScale(
        IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> layers,
        LayerBounds unionAabb,
        EditorTransformHandle handle,
        double scaleX,
        double scaleY,
        bool fromCenter)
    {
        if (layers.Count == 0)
            return Array.Empty<(string, EditorLayerTransform)>();

        (double originX, double originY) = EditorSelectionGeometry.GetUnionScaleOrigin(unionAabb, handle, fromCenter);
        var results = new List<(string LayerId, EditorLayerTransform Transform)>(layers.Count);
        foreach ((string layerId, EditorLayerTransform layer) in layers)
        {
            double newX = originX + (layer.X - originX) * scaleX;
            double newY = originY + (layer.Y - originY) * scaleY;
            double newWidth = Math.Max(EditorSelectionGeometry.MinLayerSize, layer.Width * Math.Abs(scaleX));
            double newHeight = Math.Max(EditorSelectionGeometry.MinLayerSize, layer.Height * Math.Abs(scaleY));
            results.Add((layerId, layer with { X = newX, Y = newY, Width = newWidth, Height = newHeight }));
        }

        return results;
    }

    /// <inheritdoc />
    public IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> ApplyUnionRotate(
        IReadOnlyList<(string LayerId, EditorLayerTransform Transform)> layers,
        LayerBounds unionAabb,
        double deltaDegrees,
        bool snap15)
    {
        if (layers.Count == 0)
            return Array.Empty<(string, EditorLayerTransform)>();

        if (snap15)
            deltaDegrees = Math.Round(deltaDegrees / 15d) * 15d;

        double unionCenterX = unionAabb.X + unionAabb.Width / 2;
        double unionCenterY = unionAabb.Y + unionAabb.Height / 2;
        (double cos, double sin) = EditorSelectionGeometry.GetRotationTrig(deltaDegrees);

        var results = new List<(string LayerId, EditorLayerTransform Transform)>(layers.Count);
        foreach ((string layerId, EditorLayerTransform layer) in layers)
        {
            (double layerCenterX, double layerCenterY) = EditorSelectionGeometry.GetLocalCenter(layer);
            double offsetX = layerCenterX - unionCenterX;
            double offsetY = layerCenterY - unionCenterY;
            (double rotatedX, double rotatedY) = EditorSelectionGeometry.RotateOffset(offsetX, offsetY, cos, sin);
            double newCenterX = unionCenterX + rotatedX;
            double newCenterY = unionCenterY + rotatedY;
            results.Add((layerId, layer with
            {
                X = newCenterX - layer.Width / 2,
                Y = newCenterY - layer.Height / 2,
                RotationDegrees = layer.RotationDegrees + deltaDegrees,
            }));
        }

        return results;
    }

    private static (double X, double Y) Midpoint((double X, double Y) a, (double X, double Y) b) =>
        ((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static IReadOnlyList<(double X, double Y)> BuildObbCornerHandles(OrientedBox obb) =>
    [
        obb.TopLeft,
        obb.TopRight,
        obb.BottomRight,
        obb.BottomLeft,
    ];

    private static IReadOnlyList<(double X, double Y)> BuildAxisAlignedCornerHandles(LayerBounds bounds)
    {
        double left = bounds.X;
        double top = bounds.Y;
        double right = bounds.X + bounds.Width;
        double bottom = bounds.Y + bounds.Height;
        return
        [
            (left, top),
            (right, top),
            (right, bottom),
            (left, bottom),
        ];
    }

    private LayerBounds MapUnionAabbToArtboardLocal(LayerBounds? unionAabb, EditorCanvasTransform viewport)
    {
        if (unionAabb == null)
            return new LayerBounds();

        return MapPresentationBoundsToArtboardLocal(unionAabb, viewport);
    }

    /// <inheritdoc />
    public EditorTransformHandle HitTestHandleLayout(
        EditorHandleLayout layout,
        double artboardLocalX,
        double artboardLocalY,
        double handleHitRadiusDip,
        bool altHeld,
        double rotationZoneOuterDip,
        bool isMultiUnion = false,
        double outlineEdgeHitHalfWidthDip = 6)
    {
        _ = altHeld;
        double handleRadiusSquared = handleHitRadiusDip * handleHitRadiusDip;
        double rotationZoneSquared = rotationZoneOuterDip * rotationZoneOuterDip;
        double edgeBandSquared = outlineEdgeHitHalfWidthDip * outlineEdgeHitHalfWidthDip;

        for (int i = 0; i < layout.ResizeHandles.Count && i < CornerHandleOrder.Length; i++)
        {
            (double handleX, double handleY) = layout.ResizeHandles[i];
            if (EditorSelectionGeometry.DistanceSquared(artboardLocalX, artboardLocalY, handleX, handleY) <= handleRadiusSquared)
                return CornerHandleOrder[i];
        }

        if (layout.LineEndpoints.Count >= 2)
        {
            (double leftX, double leftY) = layout.LineEndpoints[0];
            (double rightX, double rightY) = layout.LineEndpoints[1];
            if (EditorSelectionGeometry.DistanceSquared(artboardLocalX, artboardLocalY, leftX, leftY) <= handleRadiusSquared)
                return EditorTransformHandle.Left;
            if (EditorSelectionGeometry.DistanceSquared(artboardLocalX, artboardLocalY, rightX, rightY) <= handleRadiusSquared)
                return EditorTransformHandle.Right;
        }

        if (!IsInsideSelection(layout, artboardLocalX, artboardLocalY, isMultiUnion))
        {
            foreach (EditorTransformHandle corner in CornerHandleOrder)
            {
                (double cornerX, double cornerY) = GetCornerPoint(layout, corner, isMultiUnion);
                double distanceSquared = EditorSelectionGeometry.DistanceSquared(
                    artboardLocalX,
                    artboardLocalY,
                    cornerX,
                    cornerY);
                if (distanceSquared <= rotationZoneSquared && distanceSquared > handleRadiusSquared)
                    return EditorTransformHandle.Rotate;
            }
        }

        EditorTransformHandle edge = HitTestOutlineSides(
            layout,
            artboardLocalX,
            artboardLocalY,
            handleRadiusSquared,
            edgeBandSquared,
            isMultiUnion);
        if (edge != EditorTransformHandle.None)
            return edge;

        if (IsInsideSelection(layout, artboardLocalX, artboardLocalY, isMultiUnion))
            return EditorTransformHandle.Move;

        return EditorTransformHandle.None;
    }

    private static bool IsInsideSelection(
        EditorHandleLayout layout,
        double x,
        double y,
        bool isMultiUnion)
    {
        if (isMultiUnion && layout.UnionAabb is LayerBounds union)
            return EditorSelectionGeometry.PointInAxisAlignedRect(union, x, y);

        return EditorSelectionGeometry.PointInOrientedBox(layout.OutlineObb, x, y);
    }

    private static EditorTransformHandle HitTestOutlineSides(
        EditorHandleLayout layout,
        double x,
        double y,
        double handleRadiusSquared,
        double edgeBandSquared,
        bool isMultiUnion)
    {
        (EditorTransformHandle Handle, (double X, double Y) Start, (double X, double Y) End)[] edges =
            isMultiUnion && layout.UnionAabb is LayerBounds union
                ? GetAxisAlignedEdges(union)
                : GetOrientedEdges(layout.OutlineObb);

        foreach ((EditorTransformHandle handle, (double X, double Y) start, (double X, double Y) end) in edges)
        {
            if (EditorSelectionGeometry.DistanceSquared(x, y, start.X, start.Y) <= handleRadiusSquared
                || EditorSelectionGeometry.DistanceSquared(x, y, end.X, end.Y) <= handleRadiusSquared)
            {
                continue;
            }

            if (EditorSelectionGeometry.DistanceToSegmentSquared(x, y, start.X, start.Y, end.X, end.Y) <= edgeBandSquared)
                return handle;
        }

        return EditorTransformHandle.None;
    }

    private static (EditorTransformHandle Handle, (double X, double Y) Start, (double X, double Y) End)[] GetOrientedEdges(
        OrientedBox obb) =>
    [
        (EditorTransformHandle.Top, obb.TopLeft, obb.TopRight),
        (EditorTransformHandle.Right, obb.TopRight, obb.BottomRight),
        (EditorTransformHandle.Bottom, obb.BottomRight, obb.BottomLeft),
        (EditorTransformHandle.Left, obb.BottomLeft, obb.TopLeft),
    ];

    private static (EditorTransformHandle Handle, (double X, double Y) Start, (double X, double Y) End)[] GetAxisAlignedEdges(
        LayerBounds bounds)
    {
        double left = bounds.X;
        double top = bounds.Y;
        double right = bounds.X + bounds.Width;
        double bottom = bounds.Y + bounds.Height;
        return
        [
            (EditorTransformHandle.Top, (left, top), (right, top)),
            (EditorTransformHandle.Right, (right, top), (right, bottom)),
            (EditorTransformHandle.Bottom, (right, bottom), (left, bottom)),
            (EditorTransformHandle.Left, (left, bottom), (left, top)),
        ];
    }

    private static (double X, double Y) GetCornerPoint(
        EditorHandleLayout layout,
        EditorTransformHandle corner,
        bool isMultiUnion)
    {
        if (isMultiUnion && layout.UnionAabb is LayerBounds union)
        {
            double left = union.X;
            double top = union.Y;
            double right = union.X + union.Width;
            double bottom = union.Y + union.Height;
            return corner switch
            {
                EditorTransformHandle.TopLeft => (left, top),
                EditorTransformHandle.TopRight => (right, top),
                EditorTransformHandle.BottomRight => (right, bottom),
                EditorTransformHandle.BottomLeft => (left, bottom),
                _ => (left, top),
            };
        }

        return corner switch
        {
            EditorTransformHandle.TopLeft => layout.OutlineObb.TopLeft,
            EditorTransformHandle.TopRight => layout.OutlineObb.TopRight,
            EditorTransformHandle.BottomRight => layout.OutlineObb.BottomRight,
            EditorTransformHandle.BottomLeft => layout.OutlineObb.BottomLeft,
            _ => layout.OutlineObb.TopLeft,
        };
    }
}
