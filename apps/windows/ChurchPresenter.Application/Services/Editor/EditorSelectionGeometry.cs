namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Unrotated local transform used by editor selection geometry. W and H are local (unrotated); positive degrees are clockwise
/// (REQ-SEL-010). Gap: C410 (target is the 8-field record with <c>FlipX</c>, <c>FlipY</c>, <c>LockAspectRatio</c>).
/// </summary>
public readonly record struct EditorLayerTransform(
    double X,
    double Y,
    double Width,
    double Height,
    double RotationDegrees);

/// <summary>Four corners of an oriented box in presentation pixels, order: TL, TR, BR, BL.</summary>
public sealed record OrientedBox(
    (double X, double Y) TopLeft,
    (double X, double Y) TopRight,
    (double X, double Y) BottomRight,
    (double X, double Y) BottomLeft)
{
    /// <summary>Approximate center from diagonal corners.</summary>
    public (double X, double Y) Center =>
        ((TopLeft.X + BottomRight.X) / 2, (TopLeft.Y + BottomRight.Y) / 2);
}

/// <summary>One hover underline in artboard-local DIPs (text objects) or presentation space before mapping.</summary>
public readonly record struct EditorHoverUnderline(
    (double X, double Y) Start,
    (double X, double Y) End);

/// <summary>Screen-constant handle layout in artboard-local DIPs.</summary>
public sealed record EditorHandleLayout
{
    /// <summary>Four OBB (or union) corners in TL, TR, BR, BL order. Edge midpoints are not included.</summary>
    public IReadOnlyList<(double X, double Y)> ResizeHandles { get; init; } = [];

    /// <summary>Unused. Rotation uses the corner proximity zone (REQ-SEL-038).</summary>
    public (double X, double Y)? RotationHandle { get; init; }

    /// <summary>Line endpoint handles in artboard-local DIPs.</summary>
    public IReadOnlyList<(double X, double Y)> LineEndpoints { get; init; } = [];

    /// <summary>Outline OBB mapped to artboard-local DIPs.</summary>
    public OrientedBox OutlineObb { get; init; } = new((0, 0), (0, 0), (0, 0), (0, 0));

    /// <summary>Union AABB for multi-select chrome (artboard-local DIPs).</summary>
    public LayerBounds? UnionAabb { get; init; }

    /// <summary>Dimension badge edge (artboard-local). Host offsets by half chip height plus gap.</summary>
    public EditorDimensionBadgePlacement? DimensionBadge { get; init; }
}

/// <summary>Anchor for the W×H dimension badge on an OBB edge (REQ-SEL-045).</summary>
public readonly record struct EditorDimensionBadgePlacement(
    (double X, double Y) EdgeMidpoint,
    (double X, double Y) OutwardUnit,
    double RotationDegrees);

/// <summary>Which canvas gestures keep the selection outline on screen (REQ-SEL-042).</summary>
public static class EditorSelectionChrome
{
    /// <summary>
    /// Corner handles, outline sides, and line endpoints keep the outline, handles, and
    /// dimension badge visible so the operator can see the live container. Move and rotate hide it.
    /// </summary>
    public static bool KeepsOutlineDuringCanvasGesture(EditorTransformHandle handle) =>
        handle is not (EditorTransformHandle.None or EditorTransformHandle.Move or EditorTransformHandle.Rotate);
}

/// <summary>Selection chrome handle layout mode.</summary>
public enum EditorTransformHandleMode
{
    SingleObject,
    MultiUnion,
    LineEndpoints,
    HoverOnly,
    DisabledLocked,
}

/// <summary>Static oriented-box math shared by editor geometry services.</summary>
internal static class EditorSelectionGeometry
{
    internal const double MinLayerSize = 8;
    internal const double HitTestEpsilon = 0.001;
    internal const double OutlineEdgeHitHalfWidthDip = 6;

    internal static (double Cos, double Sin) GetRotationTrig(double rotationDegrees)
    {
        double radians = rotationDegrees * (Math.PI / 180d);
        return (Math.Cos(radians), Math.Sin(radians));
    }

    internal static (double X, double Y) RotateOffset(double offsetX, double offsetY, double cos, double sin) =>
        (offsetX * cos - offsetY * sin, offsetX * sin + offsetY * cos);

    internal static (double X, double Y) InverseRotateOffset(double offsetX, double offsetY, double cos, double sin) =>
        (offsetX * cos + offsetY * sin, -offsetX * sin + offsetY * cos);

    internal static (double CenterX, double CenterY) GetLocalCenter(EditorLayerTransform transform) =>
        (transform.X + transform.Width / 2, transform.Y + transform.Height / 2);

    /// <summary>
    /// Maps a point in the unrotated local box (presentation pixels, top-left origin) through
    /// optional flip and clockwise rotation about the local center.
    /// </summary>
    internal static (double X, double Y) MapLocalPointToPresentation(
        EditorLayerTransform transform,
        double unrotatedX,
        double unrotatedY,
        bool flipX,
        bool flipY)
    {
        (double centerX, double centerY) = GetLocalCenter(transform);
        double offsetX = unrotatedX - centerX;
        double offsetY = unrotatedY - centerY;
        if (flipX)
            offsetX = -offsetX;
        if (flipY)
            offsetY = -offsetY;

        (double cos, double sin) = GetRotationTrig(transform.RotationDegrees);
        (double rotatedX, double rotatedY) = RotateOffset(offsetX, offsetY, cos, sin);
        return (centerX + rotatedX, centerY + rotatedY);
    }

    internal static OrientedBox BuildOrientedBox(EditorLayerTransform transform)
    {
        double width = Math.Max(0, transform.Width);
        double height = Math.Max(0, transform.Height);
        if (width <= 0 || height <= 0)
            return new OrientedBox(
                (transform.X, transform.Y),
                (transform.X, transform.Y),
                (transform.X, transform.Y),
                (transform.X, transform.Y));

        (double centerX, double centerY) = GetLocalCenter(transform);
        (double cos, double sin) = GetRotationTrig(transform.RotationDegrees);

        (double X, double Y) Corner(double localOffsetX, double localOffsetY)
        {
            (double rotatedX, double rotatedY) = RotateOffset(localOffsetX, localOffsetY, cos, sin);
            return (centerX + rotatedX, centerY + rotatedY);
        }

        double halfWidth = width / 2;
        double halfHeight = height / 2;
        return new OrientedBox(
            Corner(-halfWidth, -halfHeight),
            Corner(halfWidth, -halfHeight),
            Corner(halfWidth, halfHeight),
            Corner(-halfWidth, halfHeight));
    }

    /// <summary>Inflates a clockwise TL-TR-BR-BL box outward by <paramref name="dip"/> along edge normals.</summary>
    internal static OrientedBox InflateOrientedBox(OrientedBox box, double dip)
    {
        if (Math.Abs(dip) < HitTestEpsilon)
            return box;

        return new OrientedBox(
            OffsetCorner(box.TopLeft, box.BottomLeft, box.TopRight, dip),
            OffsetCorner(box.TopRight, box.TopLeft, box.BottomRight, dip),
            OffsetCorner(box.BottomRight, box.TopRight, box.BottomLeft, dip),
            OffsetCorner(box.BottomLeft, box.BottomRight, box.TopLeft, dip));
    }

    private static (double X, double Y) OffsetCorner(
        (double X, double Y) corner,
        (double X, double Y) previous,
        (double X, double Y) next,
        double dip)
    {
        (double incomingX, double incomingY) = OutwardNormal(previous, corner);
        (double outgoingX, double outgoingY) = OutwardNormal(corner, next);
        return (corner.X + (incomingX + outgoingX) * dip, corner.Y + (incomingY + outgoingY) * dip);
    }

    private static (double X, double Y) OutwardNormal((double X, double Y) from, (double X, double Y) to)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length < HitTestEpsilon)
            return (0, 0);

        // Clockwise winding in Y-down space: rotate the edge 90° clockwise for the outward normal.
        return (dy / length, -dx / length);
    }

    internal static bool PointInOrientedLayer(
        EditorLayerTransform transform,
        double presentationX,
        double presentationY)
    {
        if (transform.Width <= 0 || transform.Height <= 0)
            return false;

        (double centerX, double centerY) = GetLocalCenter(transform);
        (double cos, double sin) = GetRotationTrig(transform.RotationDegrees);
        (double localX, double localY) = InverseRotateOffset(
            presentationX - centerX,
            presentationY - centerY,
            cos,
            sin);

        double halfWidth = transform.Width / 2 + HitTestEpsilon;
        double halfHeight = transform.Height / 2 + HitTestEpsilon;
        return Math.Abs(localX) <= halfWidth && Math.Abs(localY) <= halfHeight;
    }

    internal static bool OrientedBoxIntersectsAabb(OrientedBox obb, LayerBounds aabb)
    {
        ReadOnlySpan<(double X, double Y)> obbCorners =
        [
            obb.TopLeft,
            obb.TopRight,
            obb.BottomRight,
            obb.BottomLeft,
        ];

        var aabbCorners = new (double X, double Y)[]
        {
            (aabb.X, aabb.Y),
            (aabb.X + aabb.Width, aabb.Y),
            (aabb.X + aabb.Width, aabb.Y + aabb.Height),
            (aabb.X, aabb.Y + aabb.Height),
        };

        ReadOnlySpan<(double X, double Y)> axes =
        [
            (obb.TopRight.X - obb.TopLeft.X, obb.TopRight.Y - obb.TopLeft.Y),
            (obb.BottomLeft.X - obb.TopLeft.X, obb.BottomLeft.Y - obb.TopLeft.Y),
            (1, 0),
            (0, 1),
        ];

        foreach ((double axisX, double axisY) in axes)
        {
            double length = Math.Sqrt(axisX * axisX + axisY * axisY);
            if (length < HitTestEpsilon)
                continue;

            double normalizedX = axisX / length;
            double normalizedY = axisY / length;
            (double obbMin, double obbMax) = ProjectCorners(obbCorners, normalizedX, normalizedY);
            (double aabbMin, double aabbMax) = ProjectCorners(aabbCorners, normalizedX, normalizedY);
            if (obbMax < aabbMin - HitTestEpsilon || aabbMax < obbMin - HitTestEpsilon)
                return false;
        }

        return true;
    }

    internal static (double LocalDx, double LocalDy) MapPresentationDeltaToLocal(
        double deltaPresentationX,
        double deltaPresentationY,
        double rotationDegrees)
    {
        (double cos, double sin) = GetRotationTrig(rotationDegrees);
        return InverseRotateOffset(deltaPresentationX, deltaPresentationY, cos, sin);
    }

    internal static (double Width, double Height, double LocalCenterShiftX, double LocalCenterShiftY) ApplyLocalResize(
        double width,
        double height,
        EditorTransformHandle handle,
        double localDx,
        double localDy,
        bool maintainAspect,
        bool fromCenter)
    {
        double startWidth = width;
        double startHeight = height;
        double aspect = startWidth > 0 ? startHeight / startWidth : 1;
        double localLeft = 0;
        double localTop = 0;
        double localRight = width;
        double localBottom = height;

        switch (handle)
        {
            case EditorTransformHandle.TopLeft:
                if (fromCenter)
                {
                    width = Math.Max(MinLayerSize, width - (2 * localDx));
                    height = Math.Max(MinLayerSize, height - (2 * localDy));
                }
                else
                {
                    localLeft += localDx;
                    localTop += localDy;
                    width = localRight - localLeft;
                    height = localBottom - localTop;
                }

                break;
            case EditorTransformHandle.Top:
                if (fromCenter)
                    height = Math.Max(MinLayerSize, height - (2 * localDy));
                else
                {
                    localTop += localDy;
                    height = localBottom - localTop;
                }

                break;
            case EditorTransformHandle.TopRight:
                if (fromCenter)
                {
                    width = Math.Max(MinLayerSize, width + (2 * localDx));
                    height = Math.Max(MinLayerSize, height - (2 * localDy));
                }
                else
                {
                    localTop += localDy;
                    width += localDx;
                    height = localBottom - localTop;
                }

                break;
            case EditorTransformHandle.Right:
                if (fromCenter)
                    width = Math.Max(MinLayerSize, width + (2 * localDx));
                else
                    width += localDx;

                break;
            case EditorTransformHandle.BottomRight:
                if (fromCenter)
                {
                    width = Math.Max(MinLayerSize, width + (2 * localDx));
                    height = Math.Max(MinLayerSize, height + (2 * localDy));
                }
                else
                {
                    width += localDx;
                    height += localDy;
                }

                break;
            case EditorTransformHandle.Bottom:
                if (fromCenter)
                    height = Math.Max(MinLayerSize, height + (2 * localDy));
                else
                    height += localDy;

                break;
            case EditorTransformHandle.BottomLeft:
                if (fromCenter)
                {
                    width = Math.Max(MinLayerSize, width - (2 * localDx));
                    height = Math.Max(MinLayerSize, height + (2 * localDy));
                }
                else
                {
                    localLeft += localDx;
                    width = localRight - localLeft;
                    height += localDy;
                }

                break;
            case EditorTransformHandle.Left:
                if (fromCenter)
                    width = Math.Max(MinLayerSize, width - (2 * localDx));
                else
                {
                    localLeft += localDx;
                    width = localRight - localLeft;
                }

                break;
            default:
                return (width, height, 0, 0);
        }

        if (maintainAspect && width > 0)
            height = width * aspect;

        width = Math.Max(MinLayerSize, width);
        height = Math.Max(MinLayerSize, height);

        double deltaWidth = width - startWidth;
        double deltaHeight = height - startHeight;
        (double localCenterShiftX, double localCenterShiftY) = ComputeLocalCenterShift(
            handle,
            deltaWidth,
            deltaHeight,
            fromCenter);
        return (width, height, localCenterShiftX, localCenterShiftY);
    }

    internal static EditorLayerTransform ApplyOrientedResize(
        EditorLayerTransform start,
        EditorTransformHandle handle,
        double deltaPresentationX,
        double deltaPresentationY,
        bool maintainAspect,
        bool fromCenter)
    {
        (double localDx, double localDy) = MapPresentationDeltaToLocal(
            deltaPresentationX,
            deltaPresentationY,
            start.RotationDegrees);
        (double width, double height, double localCenterShiftX, double localCenterShiftY) = ApplyLocalResize(
            start.Width,
            start.Height,
            handle,
            localDx,
            localDy,
            maintainAspect,
            fromCenter);

        (double startCenterX, double startCenterY) = GetLocalCenter(start);
        (double cos, double sin) = GetRotationTrig(start.RotationDegrees);
        (double presentationShiftX, double presentationShiftY) = RotateOffset(
            localCenterShiftX,
            localCenterShiftY,
            cos,
            sin);
        double newCenterX = startCenterX + presentationShiftX;
        double newCenterY = startCenterY + presentationShiftY;

        return start with
        {
            X = newCenterX - width / 2,
            Y = newCenterY - height / 2,
            Width = width,
            Height = height,
        };
    }

    internal static (double OriginX, double OriginY) GetUnionScaleOrigin(
        LayerBounds unionAabb,
        EditorTransformHandle handle,
        bool fromCenter)
    {
        if (fromCenter)
            return (unionAabb.X + unionAabb.Width / 2, unionAabb.Y + unionAabb.Height / 2);

        return handle switch
        {
            EditorTransformHandle.TopLeft => (unionAabb.X + unionAabb.Width, unionAabb.Y + unionAabb.Height),
            EditorTransformHandle.Top => (unionAabb.X, unionAabb.Y + unionAabb.Height),
            EditorTransformHandle.TopRight => (unionAabb.X, unionAabb.Y + unionAabb.Height),
            EditorTransformHandle.Right => (unionAabb.X, unionAabb.Y),
            EditorTransformHandle.BottomRight => (unionAabb.X, unionAabb.Y),
            EditorTransformHandle.Bottom => (unionAabb.X, unionAabb.Y),
            EditorTransformHandle.BottomLeft => (unionAabb.X + unionAabb.Width, unionAabb.Y),
            EditorTransformHandle.Left => (unionAabb.X + unionAabb.Width, unionAabb.Y),
            _ => (unionAabb.X, unionAabb.Y),
        };
    }

    private static (double Min, double Max) ProjectCorners(
        ReadOnlySpan<(double X, double Y)> corners,
        double axisX,
        double axisY)
    {
        double min = double.PositiveInfinity;
        double max = double.NegativeInfinity;
        foreach ((double x, double y) in corners)
        {
            double projection = x * axisX + y * axisY;
            min = Math.Min(min, projection);
            max = Math.Max(max, projection);
        }

        return (min, max);
    }

    internal static bool PointInOrientedBox(OrientedBox obb, double x, double y)
    {
        ReadOnlySpan<(double X, double Y)> corners =
        [
            obb.TopLeft,
            obb.TopRight,
            obb.BottomRight,
            obb.BottomLeft,
        ];

        bool allPositive = true;
        bool allNegative = true;
        for (int i = 0; i < 4; i++)
        {
            (double ax, double ay) = corners[i];
            (double bx, double by) = corners[(i + 1) % 4];
            double cross = ((bx - ax) * (y - ay)) - ((by - ay) * (x - ax));
            if (cross < -HitTestEpsilon)
                allPositive = false;
            if (cross > HitTestEpsilon)
                allNegative = false;
        }

        return allPositive || allNegative;
    }

    internal static bool PointInAxisAlignedRect(LayerBounds bounds, double x, double y) =>
        x >= bounds.X
        && y >= bounds.Y
        && x <= bounds.X + bounds.Width
        && y <= bounds.Y + bounds.Height;

    internal static double DistanceSquared(double x1, double y1, double x2, double y2)
    {
        double dx = x1 - x2;
        double dy = y1 - y2;
        return dx * dx + dy * dy;
    }

    internal static double DistanceToSegmentSquared(
        double px,
        double py,
        double ax,
        double ay,
        double bx,
        double by)
    {
        double dx = bx - ax;
        double dy = by - ay;
        double lengthSquared = (dx * dx) + (dy * dy);
        if (lengthSquared < HitTestEpsilon)
            return DistanceSquared(px, py, ax, ay);

        double t = ((px - ax) * dx + (py - ay) * dy) / lengthSquared;
        t = Math.Clamp(t, 0d, 1d);
        return DistanceSquared(px, py, ax + (t * dx), ay + (t * dy));
    }

    /// <summary>
    /// Places the dimension badge on the OBB edge whose readable orientation is closest to
    /// horizontal (REQ-SEL-045). Parallel ties pick the lower midpoint.
    /// </summary>
    internal static EditorDimensionBadgePlacement ComputeDimensionBadgePlacement(OrientedBox obb)
    {
        BadgeEdge[] edges =
        [
            CreateEdge(obb.TopLeft, obb.TopRight),
            CreateEdge(obb.TopRight, obb.BottomRight),
            CreateEdge(obb.BottomRight, obb.BottomLeft),
            CreateEdge(obb.BottomLeft, obb.TopLeft),
        ];

        BadgeEdge chosen = ChooseMostReadableEdge(edges);
        return new EditorDimensionBadgePlacement(chosen.Midpoint, chosen.Outward, chosen.ReadableDegrees);
    }

    internal static EditorDimensionBadgePlacement ComputeDimensionBadgePlacement(LayerBounds artboardAabb) =>
        ComputeDimensionBadgePlacement(new OrientedBox(
            (artboardAabb.X, artboardAabb.Y),
            (artboardAabb.X + artboardAabb.Width, artboardAabb.Y),
            (artboardAabb.X + artboardAabb.Width, artboardAabb.Y + artboardAabb.Height),
            (artboardAabb.X, artboardAabb.Y + artboardAabb.Height)));

    private static BadgeEdge ChooseMostReadableEdge(IReadOnlyList<BadgeEdge> edges)
    {
        BadgeEdge chosen = edges[0];
        for (int i = 1; i < edges.Count; i++)
        {
            BadgeEdge candidate = edges[i];
            double tiltDelta = Math.Abs(candidate.ReadableDegrees) - Math.Abs(chosen.ReadableDegrees);
            if (tiltDelta < -HitTestEpsilon)
            {
                chosen = candidate;
                continue;
            }

            if (tiltDelta > HitTestEpsilon)
                continue;

            double yDelta = candidate.Midpoint.Y - chosen.Midpoint.Y;
            if (Math.Abs(yDelta) > HitTestEpsilon)
            {
                if (yDelta > 0)
                    chosen = candidate;
                continue;
            }

            if (candidate.Outward.Y > chosen.Outward.Y + HitTestEpsilon)
                chosen = candidate;
        }

        return chosen;
    }

    private static BadgeEdge CreateEdge((double X, double Y) start, (double X, double Y) end)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        (double nx, double ny) = length < HitTestEpsilon
            ? (0d, 1d)
            : (dy / length, -dx / length);
        return new BadgeEdge(
            ((start.X + end.X) / 2, (start.Y + end.Y) / 2),
            (nx, ny),
            ToReadableRotationDegrees(dx, dy));
    }

    private static double ToReadableRotationDegrees(double dx, double dy)
    {
        double angle = NormalizeSignedDegrees(Math.Atan2(dy, dx) * (180d / Math.PI));
        if (angle > 90d || angle <= -90d)
            angle = NormalizeSignedDegrees(angle + 180d);
        return angle;
    }

    private static double NormalizeSignedDegrees(double degrees)
    {
        double wrapped = ((degrees + 180d) % 360d + 360d) % 360d - 180d;
        return wrapped == -180d ? 180d : wrapped;
    }

    private readonly record struct BadgeEdge(
        (double X, double Y) Midpoint,
        (double X, double Y) Outward,
        double ReadableDegrees);

    private static (double X, double Y) ComputeLocalCenterShift(
        EditorTransformHandle handle,
        double deltaWidth,
        double deltaHeight,
        bool fromCenter)
    {
        if (fromCenter)
            return (0, 0);

        return handle switch
        {
            EditorTransformHandle.TopLeft => (-deltaWidth / 2, -deltaHeight / 2),
            EditorTransformHandle.Top => (deltaWidth / 2, -deltaHeight / 2),
            EditorTransformHandle.TopRight => (deltaWidth / 2, -deltaHeight / 2),
            EditorTransformHandle.Right => (deltaWidth / 2, deltaHeight / 2),
            EditorTransformHandle.BottomRight => (deltaWidth / 2, deltaHeight / 2),
            EditorTransformHandle.Bottom => (deltaWidth / 2, deltaHeight / 2),
            EditorTransformHandle.BottomLeft => (-deltaWidth / 2, deltaHeight / 2),
            EditorTransformHandle.Left => (-deltaWidth / 2, deltaHeight / 2),
            _ => (0, 0),
        };
    }
}
