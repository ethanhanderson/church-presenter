using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor-selection")]
[TestClass]
public sealed class EditorOrientedGeometryTests
{
    private readonly EditorCanvasGeometryService _service = new();

    private static EditorLayerTransform Transform(
        double x,
        double y,
        double width,
        double height,
        double rotationDegrees = 0) =>
        new(x, y, width, height, rotationDegrees);

    [TestMethod]
    public void HitTestOrientedLayer_ObbHit_45deg_REQ_SEL_018()
    {
        var layer = Transform(0, 0, 100, 50, 45);

        Assert.IsTrue(_service.HitTestOrientedLayer(layer, 50, 25));
        Assert.IsFalse(_service.HitTestOrientedLayer(layer, 200, 200));
    }

    [TestMethod]
    public void ApplyOrientedResize_At90deg_RightHandle_ChangesLocalWidth_REQ_SEL_002()
    {
        var start = Transform(100, 50, 100, 50, 90);

        EditorLayerTransform result = _service.ApplyOrientedResize(
            start,
            EditorTransformHandle.Right,
            0,
            20,
            maintainAspect: false,
            fromCenter: false);

        Assert.AreEqual(120, result.Width, 0.001);
        Assert.AreEqual(50, result.Height, 0.001);
        Assert.AreEqual(90, result.RotationDegrees, 0.001);
        Assert.AreEqual(90, result.X, 0.001);
        Assert.AreEqual(60, result.Y, 0.001);
    }

    [TestMethod]
    public void ApplyOrientedResize_At0deg_RightHandle_KeepsTopLeft_REQ_SEL_002()
    {
        var start = Transform(100, 50, 100, 50, 0);

        EditorLayerTransform result = _service.ApplyOrientedResize(
            start,
            EditorTransformHandle.Right,
            20,
            0,
            maintainAspect: false,
            fromCenter: false);

        Assert.AreEqual(120, result.Width, 0.001);
        Assert.AreEqual(100, result.X, 0.001);
        Assert.AreEqual(50, result.Y, 0.001);
    }

    [TestMethod]
    public void ApplyOrientedResize_MinSizeClamp_DoesNotFlip()
    {
        var start = Transform(100, 50, 20, 30, 0);

        EditorLayerTransform result = _service.ApplyOrientedResize(
            start,
            EditorTransformHandle.Left,
            20,
            0,
            maintainAspect: false,
            fromCenter: false);

        Assert.AreEqual<double>(8, result.Width);
        Assert.AreEqual(30, result.Height, 0.001);
        Assert.IsGreaterThan(0, result.Width);
        Assert.IsGreaterThan(0, result.Height);
    }

    [TestMethod]
    public void ApplyRotation_ShiftSnap15_CommitsSnappedDegrees_REQ_SEL_059()
    {
        var start = Transform(0, 0, 100, 50, 10);

        EditorLayerTransform result = _service.ApplyRotation(start, 0, 22, snap15: true);

        Assert.AreEqual<double>(30, result.RotationDegrees);
        Assert.AreEqual(start.X, result.X);
        Assert.AreEqual(start.Y, result.Y);
        Assert.AreEqual(start.Width, result.Width);
        Assert.AreEqual(start.Height, result.Height);
    }

    [TestMethod]
    public void NudgeBounds_OffArtboard_DoesNotClamp_REQ_SEL_020()
    {
        var bounds = new LayerBounds { X = 10, Y = -20, Width = 100, Height = 50 };

        LayerBounds nudged = _service.NudgeBounds(bounds, 0, 5, slideWidth: 1920, slideHeight: 1080);

        Assert.AreEqual<double>(10, nudged.X);
        Assert.AreEqual<double>(-15, nudged.Y);
    }

    [TestMethod]
    [DataRow(0.5)]
    [DataRow(1.0)]
    [DataRow(2.0)]
    public void MapPresentationObbToArtboardLocal_ScalesWithZoom_REQ_EDT_021(double zoom)
    {
        var viewport = new EditorCanvasTransform
        {
            Zoom = zoom,
            ViewOffsetX = 10,
            ViewOffsetY = 20,
            SlideOriginX = 100,
            SlideOriginY = 50,
        };
        var presentationObb = _service.GetOrientedBox(Transform(80, 40, 200, 100, 0));

        OrientedBox artboard = _service.MapPresentationObbToArtboardLocal(presentationObb, viewport);

        Assert.AreEqual(80 * zoom, artboard.TopLeft.X, 0.001);
        Assert.AreEqual(40 * zoom, artboard.TopLeft.Y, 0.001);
        Assert.AreEqual(280 * zoom, artboard.BottomRight.X, 0.001);
        Assert.AreEqual(140 * zoom, artboard.BottomRight.Y, 0.001);
    }

    [TestMethod]
    public void MapLocalPointToPresentation_At90deg_RotatesAboutCenter_REQ_SEL_034()
    {
        var layer = Transform(100, 50, 100, 50, 90);

        (double x, double y) = _service.MapLocalPointToPresentation(layer, 100, 50, flipX: false, flipY: false);

        Assert.AreEqual(175, x, 0.001);
        Assert.AreEqual(25, y, 0.001);
    }

    [TestMethod]
    public void MapPresentationPointToArtboardLocal_ScalesWithZoom_REQ_SEL_034()
    {
        var viewport = new EditorCanvasTransform { Zoom = 2 };

        (double x, double y) = _service.MapPresentationPointToArtboardLocal(80, 40, viewport);

        Assert.AreEqual(160, x, 0.001);
        Assert.AreEqual(80, y, 0.001);
    }

    [TestMethod]
    public void MapLocalPointToPresentation_At0deg_Identity_REQ_SEL_034()
    {
        var layer = Transform(100, 50, 100, 50, 0);

        (double x, double y) = _service.MapLocalPointToPresentation(layer, 120, 70, flipX: false, flipY: false);

        Assert.AreEqual(120, x, 0.001);
        Assert.AreEqual(70, y, 0.001);
    }

    [TestMethod]
    public void Marquee_IntersectsObb_SelectsTouchInclusive_REQ_SEL_019()
    {
        var layer = Transform(100, 50, 100, 50, 90);
        var marquee = new LayerBounds { X = 140, Y = 120, Width = 20, Height = 20 };

        Assert.IsTrue(_service.OrientedBoxIntersectsAabb(layer, marquee));

        var separated = new LayerBounds { X = 0, Y = 0, Width = 10, Height = 10 };
        Assert.IsFalse(_service.OrientedBoxIntersectsAabb(layer, separated));
    }

    [TestMethod]
    public void ConstrainAxisMove_ShiftHeld_LocksDominantAxis()
    {
        Assert.AreEqual<(double DeltaX, double DeltaY)>((12, 0), _service.ConstrainAxisMove(12, 3, shiftHeld: true));
        Assert.AreEqual<(double DeltaX, double DeltaY)>((0, 12), _service.ConstrainAxisMove(3, 12, shiftHeld: true));
        Assert.AreEqual<(double DeltaX, double DeltaY)>((3, 12), _service.ConstrainAxisMove(3, 12, shiftHeld: false));
    }

    [TestMethod]
    public void ApplyUnionRotate_RotatesLayerCentersAroundUnionCenter()
    {
        var layers = new List<(string LayerId, EditorLayerTransform Transform)>
        {
            ("a", Transform(0, 0, 100, 100, 0)),
            ("b", Transform(200, 0, 100, 100, 0)),
        };
        var union = new LayerBounds { X = 0, Y = 0, Width = 300, Height = 100 };

        var rotated = _service.ApplyUnionRotate(layers, union, 90, snap15: false);

        Assert.AreEqual(90, rotated.Single(r => r.LayerId == "a").Transform.RotationDegrees, 0.001);
        Assert.AreEqual(90, rotated.Single(r => r.LayerId == "b").Transform.RotationDegrees, 0.001);
        Assert.AreEqual(100, rotated.Single(r => r.LayerId == "a").Transform.X, 0.001);
        Assert.AreEqual(-100, rotated.Single(r => r.LayerId == "a").Transform.Y, 0.001);
        Assert.AreEqual(100, rotated.Single(r => r.LayerId == "b").Transform.X, 0.001);
        Assert.AreEqual(100, rotated.Single(r => r.LayerId == "b").Transform.Y, 0.001);
    }

    [TestMethod]
    public void HitTestHandleLayout_At0deg_RightHandle_ReturnsRight()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        var viewport = new EditorCanvasTransform { Zoom = 1 };
        EditorHandleLayout layout = _service.ComputeHandleLayout(
            layer,
            viewport,
            EditorTransformHandleMode.SingleObject,
            isLineShape: false);

        double rightX = layout.OutlineObb.TopRight.X;
        double rightY = (layout.OutlineObb.TopRight.Y + layout.OutlineObb.BottomRight.Y) / 2;
        Assert.AreEqual(EditorTransformHandle.Right, _service.HitTestHandleLayout(layout, rightX, rightY, 8, false, 28));
        Assert.AreEqual(EditorTransformHandle.None, _service.HitTestHandleLayout(layout, 0, 0, 8, false, 28));
    }

    [TestMethod]
    public void ComputeHandleLayout_FourCornersNoRotationHandle_REQ_SEL_030()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        var viewport = new EditorCanvasTransform { Zoom = 1 };

        EditorHandleLayout layout = _service.ComputeHandleLayout(
            layer,
            viewport,
            EditorTransformHandleMode.SingleObject,
            isLineShape: false);

        Assert.HasCount(4, layout.ResizeHandles);
        Assert.AreEqual(layout.OutlineObb.TopLeft, layout.ResizeHandles[0]);
        Assert.AreEqual(layout.OutlineObb.TopRight, layout.ResizeHandles[1]);
        Assert.AreEqual(layout.OutlineObb.BottomRight, layout.ResizeHandles[2]);
        Assert.AreEqual(layout.OutlineObb.BottomLeft, layout.ResizeHandles[3]);
        Assert.IsNull(layout.RotationHandle);
    }

    [TestMethod]
    public void HitTestHandleLayout_OutlineRightEdge_ReturnsRight_REQ_SEL_044()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        var viewport = new EditorCanvasTransform { Zoom = 1 };
        EditorHandleLayout layout = _service.ComputeHandleLayout(
            layer,
            viewport,
            EditorTransformHandleMode.SingleObject,
            isLineShape: false);

        double midRightX = (layout.OutlineObb.TopRight.X + layout.OutlineObb.BottomRight.X) / 2;
        double midRightY = (layout.OutlineObb.TopRight.Y + layout.OutlineObb.BottomRight.Y) / 2;

        Assert.AreEqual(EditorTransformHandle.Right, _service.HitTestHandleLayout(layout, midRightX, midRightY, 8, false, 28));
        Assert.AreEqual(EditorTransformHandle.Move, _service.HitTestHandleLayout(layout, layout.OutlineObb.Center.X, layout.OutlineObb.Center.Y, 8, false, 28));
    }

    [TestMethod]
    public void InflateOrientedBox_OutwardOffset()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        OrientedBox obb = _service.GetOrientedBox(layer);

        OrientedBox inflated = _service.InflateOrientedBox(obb, 4);

        Assert.AreEqual(obb.TopLeft.X - 4, inflated.TopLeft.X, 0.001);
        Assert.AreEqual(obb.TopLeft.Y - 4, inflated.TopLeft.Y, 0.001);
        Assert.AreEqual(obb.TopRight.X + 4, inflated.TopRight.X, 0.001);
        Assert.AreEqual(obb.TopRight.Y - 4, inflated.TopRight.Y, 0.001);
        Assert.AreEqual(obb.BottomRight.X + 4, inflated.BottomRight.X, 0.001);
        Assert.AreEqual(obb.BottomRight.Y + 4, inflated.BottomRight.Y, 0.001);
        Assert.AreEqual(obb.BottomLeft.X - 4, inflated.BottomLeft.X, 0.001);
        Assert.AreEqual(obb.BottomLeft.Y + 4, inflated.BottomLeft.Y, 0.001);
    }

    [TestMethod]
    public void HitTestHandleLayout_NearCorner_ReturnsRotate_REQ_SEL_038()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        var viewport = new EditorCanvasTransform { Zoom = 1 };
        EditorHandleLayout layout = _service.ComputeHandleLayout(
            layer,
            viewport,
            EditorTransformHandleMode.SingleObject,
            isLineShape: false);

        (double cornerX, double cornerY) = layout.ResizeHandles[0];
        Assert.AreEqual(EditorTransformHandle.Rotate, _service.HitTestHandleLayout(layout, cornerX - 12, cornerY - 12, 8, altHeld: false, 28));
        Assert.AreEqual(EditorTransformHandle.TopLeft, _service.HitTestHandleLayout(layout, cornerX, cornerY, 8, altHeld: false, 28));
    }

    [TestMethod]
    public void ApplyOrientedResize_FromCenter_GrowsWidthAroundCenter_REQ_SEL_057()
    {
        var start = Transform(100, 50, 100, 50, 0);

        EditorLayerTransform result = _service.ApplyOrientedResize(
            start,
            EditorTransformHandle.Right,
            20,
            0,
            maintainAspect: false,
            fromCenter: true);

        Assert.AreEqual(140, result.Width, 0.001);
        Assert.AreEqual(50, result.Height, 0.001);
        Assert.AreEqual(80, result.X, 0.001);
        Assert.AreEqual(50, result.Y, 0.001);
    }

    [TestMethod]
    public void ComputeHandleLayout_LineShape_ExposesEndpointsNotEightHandles_REQ_SEL_037()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        var viewport = new EditorCanvasTransform { Zoom = 1 };

        EditorHandleLayout layout = _service.ComputeHandleLayout(
            layer,
            viewport,
            EditorTransformHandleMode.LineEndpoints,
            isLineShape: true);

        Assert.HasCount(2, layout.LineEndpoints);
        Assert.IsEmpty(layout.ResizeHandles);
        Assert.IsNull(layout.RotationHandle);
        Assert.AreEqual(EditorTransformHandle.Right, _service.HitTestHandleLayout(layout, layout.LineEndpoints[1].X, layout.LineEndpoints[1].Y, 8, false, 28));
    }

    [TestMethod]
    public void GetOrientedBox_At90deg_MatchesLayerAabbEnvelope()
    {
        var layer = Transform(100, 50, 100, 50, 90);
        OrientedBox obb = _service.GetOrientedBox(layer);
        LayerBounds aabb = _service.GetLayerBounds(layer.X, layer.Y, layer.Width, layer.Height, layer.RotationDegrees);

        Assert.AreEqual(175, obb.TopLeft.X, 0.001);
        Assert.AreEqual(25, obb.TopLeft.Y, 0.001);
        Assert.AreEqual(125, obb.BottomRight.X, 0.001);
        Assert.AreEqual(125, obb.BottomRight.Y, 0.001);
        Assert.AreEqual(125, aabb.X, 0.001);
        Assert.AreEqual(25, aabb.Y, 0.001);
        Assert.AreEqual(50, aabb.Width, 0.001);
        Assert.AreEqual(100, aabb.Height, 0.001);
    }

    [TestMethod]
    public void ComputeDimensionBadgePlacement_Unrotated_UsesBottomEdge_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        Assert.AreEqual(150, badge.EdgeMidpoint.X, 0.001);
        Assert.AreEqual(100, badge.EdgeMidpoint.Y, 0.001);
        Assert.AreEqual(0, badge.OutwardUnit.X, 0.001);
        Assert.AreEqual(1, badge.OutwardUnit.Y, 0.001);
        Assert.AreEqual(0, badge.RotationDegrees, 0.001);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [TestMethod]
    public void ComputeDimensionBadgePlacement_UpsideDown_SnapsToLocalTop_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 100, 50, 180);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        Assert.AreEqual(150, badge.EdgeMidpoint.X, 0.001);
        Assert.AreEqual(100, badge.EdgeMidpoint.Y, 0.001);
        Assert.AreEqual(0, badge.OutwardUnit.X, 0.001);
        Assert.AreEqual(1, badge.OutwardUnit.Y, 0.001);
        Assert.AreEqual(0, badge.RotationDegrees, 0.001);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [TestMethod]
    public void ComputeDimensionBadgePlacement_RotatedPast45_UsesMoreHorizontalSide_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 200, 40, 55);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        (double rightMidX, double rightMidY) = Midpoint(obb.TopRight, obb.BottomRight);
        (double leftMidX, double leftMidY) = Midpoint(obb.BottomLeft, obb.TopLeft);
        (double bottomMidX, double bottomMidY) = Midpoint(obb.BottomRight, obb.BottomLeft);
        Assert.IsGreaterThan(1, DistanceSquared(badge.EdgeMidpoint, (bottomMidX, bottomMidY)));
        bool onRight = DistanceSquared(badge.EdgeMidpoint, (rightMidX, rightMidY)) < 0.01;
        bool onLeft = DistanceSquared(badge.EdgeMidpoint, (leftMidX, leftMidY)) < 0.01;
        Assert.IsTrue((onRight || onLeft));
        Assert.AreEqual(Math.Max(rightMidY, leftMidY), badge.EdgeMidpoint.Y, 0.001);
        Assert.AreEqual(35, Math.Abs(badge.RotationDegrees), 0.01);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [TestMethod]
    public void ComputeDimensionBadgePlacement_At90deg_UsesNowHorizontalSide_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 100, 50, 90);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        (double rightMidX, double rightMidY) = Midpoint(obb.TopRight, obb.BottomRight);
        Assert.AreEqual(rightMidX, badge.EdgeMidpoint.X, 0.001);
        Assert.AreEqual(rightMidY, badge.EdgeMidpoint.Y, 0.001);
        Assert.AreEqual(0, badge.RotationDegrees, 0.01);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [TestMethod]
    [DataRow(EditorTransformHandle.TopLeft, true)]
    [DataRow(EditorTransformHandle.Top, true)]
    [DataRow(EditorTransformHandle.TopRight, true)]
    [DataRow(EditorTransformHandle.Right, true)]
    [DataRow(EditorTransformHandle.BottomRight, true)]
    [DataRow(EditorTransformHandle.Bottom, true)]
    [DataRow(EditorTransformHandle.BottomLeft, true)]
    [DataRow(EditorTransformHandle.Left, true)]
    [DataRow(EditorTransformHandle.Move, false)]
    [DataRow(EditorTransformHandle.Rotate, false)]
    [DataRow(EditorTransformHandle.None, false)]
    public void KeepsOutlineDuringCanvasGesture_ResizeHandles_True_MoveAndRotate_False_REQ_SEL_042(
        EditorTransformHandle handle,
        bool keepsOutline)
    {
        Assert.AreEqual(keepsOutline, EditorSelectionChrome.KeepsOutlineDuringCanvasGesture(handle));
    }

    [TestMethod]
    public void ComputeHandleLayout_IncludesDimensionBadgeOnUnionBottom_REQ_SEL_045()
    {
        var union = new LayerBounds { X = 10, Y = 20, Width = 80, Height = 40 };
        var viewport = new EditorCanvasTransform { Zoom = 1 };

        EditorHandleLayout layout = _service.ComputeHandleLayout(
            Transform(0, 0, 10, 10),
            viewport,
            EditorTransformHandleMode.MultiUnion,
            isLineShape: false,
            union);

        Assert.IsNotNull(layout.DimensionBadge);
        EditorDimensionBadgePlacement badge = layout.DimensionBadge!.Value;
        Assert.AreEqual(50, badge.EdgeMidpoint.X, 0.001);
        Assert.AreEqual(60, badge.EdgeMidpoint.Y, 0.001);
        Assert.AreEqual(0, badge.RotationDegrees, 0.001);
    }

    private static (double X, double Y) Midpoint((double X, double Y) a, (double X, double Y) b) =>
        ((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static double DistanceSquared((double X, double Y) a, (double X, double Y) b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return (dx * dx) + (dy * dy);
    }

    private static void AssertCenteredOnMiddleAxis(OrientedBox obb, EditorDimensionBadgePlacement badge)
    {
        (double centerX, double centerY) = obb.Center;
        double axisX = badge.EdgeMidpoint.X - centerX;
        double axisY = badge.EdgeMidpoint.Y - centerY;
        double cross = (axisX * badge.OutwardUnit.Y) - (axisY * badge.OutwardUnit.X);
        Assert.AreEqual(0, cross, 0.001);
    }
}
