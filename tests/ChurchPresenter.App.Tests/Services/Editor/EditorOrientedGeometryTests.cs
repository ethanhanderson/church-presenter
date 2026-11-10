using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor-selection")]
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

    [Fact]
    public void HitTestOrientedLayer_ObbHit_45deg_REQ_SEL_018()
    {
        var layer = Transform(0, 0, 100, 50, 45);

        _service.HitTestOrientedLayer(layer, 50, 25).Should().BeTrue();
        _service.HitTestOrientedLayer(layer, 200, 200).Should().BeFalse();
    }

    [Fact]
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

        result.Width.Should().BeApproximately(120, 0.001);
        result.Height.Should().BeApproximately(50, 0.001);
        result.RotationDegrees.Should().BeApproximately(90, 0.001);
        result.X.Should().BeApproximately(90, 0.001);
        result.Y.Should().BeApproximately(60, 0.001);
    }

    [Fact]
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

        result.Width.Should().BeApproximately(120, 0.001);
        result.X.Should().BeApproximately(100, 0.001);
        result.Y.Should().BeApproximately(50, 0.001);
    }

    [Fact]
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

        result.Width.Should().Be(8);
        result.Height.Should().BeApproximately(30, 0.001);
        result.Width.Should().BeGreaterThan(0);
        result.Height.Should().BeGreaterThan(0);
    }

    [Fact]
    public void ApplyRotation_ShiftSnap15_CommitsSnappedDegrees_REQ_SEL_059()
    {
        var start = Transform(0, 0, 100, 50, 10);

        EditorLayerTransform result = _service.ApplyRotation(start, 0, 22, snap15: true);

        result.RotationDegrees.Should().Be(30);
        result.X.Should().Be(start.X);
        result.Y.Should().Be(start.Y);
        result.Width.Should().Be(start.Width);
        result.Height.Should().Be(start.Height);
    }

    [Fact]
    public void NudgeBounds_OffArtboard_DoesNotClamp_REQ_SEL_020()
    {
        var bounds = new LayerBounds { X = 10, Y = -20, Width = 100, Height = 50 };

        LayerBounds nudged = _service.NudgeBounds(bounds, 0, 5, slideWidth: 1920, slideHeight: 1080);

        nudged.X.Should().Be(10);
        nudged.Y.Should().Be(-15);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.0)]
    [InlineData(2.0)]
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

        artboard.TopLeft.X.Should().BeApproximately(80 * zoom, 0.001);
        artboard.TopLeft.Y.Should().BeApproximately(40 * zoom, 0.001);
        artboard.BottomRight.X.Should().BeApproximately(280 * zoom, 0.001);
        artboard.BottomRight.Y.Should().BeApproximately(140 * zoom, 0.001);
    }

    [Fact]
    public void MapLocalPointToPresentation_At90deg_RotatesAboutCenter_REQ_SEL_034()
    {
        var layer = Transform(100, 50, 100, 50, 90);

        (double x, double y) = _service.MapLocalPointToPresentation(layer, 100, 50, flipX: false, flipY: false);

        x.Should().BeApproximately(175, 0.001);
        y.Should().BeApproximately(25, 0.001);
    }

    [Fact]
    public void MapPresentationPointToArtboardLocal_ScalesWithZoom_REQ_SEL_034()
    {
        var viewport = new EditorCanvasTransform { Zoom = 2 };

        (double x, double y) = _service.MapPresentationPointToArtboardLocal(80, 40, viewport);

        x.Should().BeApproximately(160, 0.001);
        y.Should().BeApproximately(80, 0.001);
    }

    [Fact]
    public void MapLocalPointToPresentation_At0deg_Identity_REQ_SEL_034()
    {
        var layer = Transform(100, 50, 100, 50, 0);

        (double x, double y) = _service.MapLocalPointToPresentation(layer, 120, 70, flipX: false, flipY: false);

        x.Should().BeApproximately(120, 0.001);
        y.Should().BeApproximately(70, 0.001);
    }

    [Fact]
    public void Marquee_IntersectsObb_SelectsTouchInclusive_REQ_SEL_019()
    {
        var layer = Transform(100, 50, 100, 50, 90);
        var marquee = new LayerBounds { X = 140, Y = 120, Width = 20, Height = 20 };

        _service.OrientedBoxIntersectsAabb(layer, marquee).Should().BeTrue();

        var separated = new LayerBounds { X = 0, Y = 0, Width = 10, Height = 10 };
        _service.OrientedBoxIntersectsAabb(layer, separated).Should().BeFalse();
    }

    [Fact]
    public void ConstrainAxisMove_ShiftHeld_LocksDominantAxis()
    {
        _service.ConstrainAxisMove(12, 3, shiftHeld: true).Should().Be((12, 0));
        _service.ConstrainAxisMove(3, 12, shiftHeld: true).Should().Be((0, 12));
        _service.ConstrainAxisMove(3, 12, shiftHeld: false).Should().Be((3, 12));
    }

    [Fact]
    public void ApplyUnionScale_ScalesLayersRelativeToUnionOrigin()
    {
        var layers = new List<(string LayerId, EditorLayerTransform Transform)>
        {
            ("a", Transform(0, 0, 100, 100, 0)),
            ("b", Transform(200, 0, 100, 100, 0)),
        };
        var union = new LayerBounds { X = 0, Y = 0, Width = 300, Height = 100 };

        var scaled = _service.ApplyUnionScale(
            layers,
            union,
            EditorTransformHandle.Right,
            scaleX: 2,
            scaleY: 1,
            fromCenter: false);

        scaled.Single(r => r.LayerId == "a").Transform.X.Should().Be(0);
        scaled.Single(r => r.LayerId == "a").Transform.Width.Should().Be(200);
        scaled.Single(r => r.LayerId == "b").Transform.X.Should().Be(400);
        scaled.Single(r => r.LayerId == "b").Transform.Width.Should().Be(200);
        scaled.Should().OnlyContain(r => r.Transform.RotationDegrees == 0);
    }

    [Fact]
    public void ApplyUnionRotate_RotatesLayerCentersAroundUnionCenter()
    {
        var layers = new List<(string LayerId, EditorLayerTransform Transform)>
        {
            ("a", Transform(0, 0, 100, 100, 0)),
            ("b", Transform(200, 0, 100, 100, 0)),
        };
        var union = new LayerBounds { X = 0, Y = 0, Width = 300, Height = 100 };

        var rotated = _service.ApplyUnionRotate(layers, union, 90, snap15: false);

        rotated.Single(r => r.LayerId == "a").Transform.RotationDegrees.Should().BeApproximately(90, 0.001);
        rotated.Single(r => r.LayerId == "b").Transform.RotationDegrees.Should().BeApproximately(90, 0.001);
        rotated.Single(r => r.LayerId == "a").Transform.X.Should().BeApproximately(100, 0.001);
        rotated.Single(r => r.LayerId == "a").Transform.Y.Should().BeApproximately(-100, 0.001);
        rotated.Single(r => r.LayerId == "b").Transform.X.Should().BeApproximately(100, 0.001);
        rotated.Single(r => r.LayerId == "b").Transform.Y.Should().BeApproximately(100, 0.001);
    }

    [Fact]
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
        _service.HitTestHandleLayout(layout, rightX, rightY, 8, false, 28)
            .Should().Be(EditorTransformHandle.Right);
        _service.HitTestHandleLayout(layout, 0, 0, 8, false, 28)
            .Should().Be(EditorTransformHandle.None);
    }

    [Fact]
    public void ComputeHandleLayout_FourCornersNoRotationHandle_REQ_SEL_030()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        var viewport = new EditorCanvasTransform { Zoom = 1 };

        EditorHandleLayout layout = _service.ComputeHandleLayout(
            layer,
            viewport,
            EditorTransformHandleMode.SingleObject,
            isLineShape: false);

        layout.ResizeHandles.Should().HaveCount(4);
        layout.ResizeHandles[0].Should().Be(layout.OutlineObb.TopLeft);
        layout.ResizeHandles[1].Should().Be(layout.OutlineObb.TopRight);
        layout.ResizeHandles[2].Should().Be(layout.OutlineObb.BottomRight);
        layout.ResizeHandles[3].Should().Be(layout.OutlineObb.BottomLeft);
        layout.RotationHandle.Should().BeNull();
    }

    [Fact]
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

        _service.HitTestHandleLayout(layout, midRightX, midRightY, 8, false, 28)
            .Should().Be(EditorTransformHandle.Right);
        _service.HitTestHandleLayout(layout, layout.OutlineObb.Center.X, layout.OutlineObb.Center.Y, 8, false, 28)
            .Should().Be(EditorTransformHandle.Move);
    }

    [Fact]
    public void InflateOrientedBox_OutwardOffset()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        OrientedBox obb = _service.GetOrientedBox(layer);

        OrientedBox inflated = _service.InflateOrientedBox(obb, 4);

        inflated.TopLeft.X.Should().BeApproximately(obb.TopLeft.X - 4, 0.001);
        inflated.TopLeft.Y.Should().BeApproximately(obb.TopLeft.Y - 4, 0.001);
        inflated.TopRight.X.Should().BeApproximately(obb.TopRight.X + 4, 0.001);
        inflated.TopRight.Y.Should().BeApproximately(obb.TopRight.Y - 4, 0.001);
        inflated.BottomRight.X.Should().BeApproximately(obb.BottomRight.X + 4, 0.001);
        inflated.BottomRight.Y.Should().BeApproximately(obb.BottomRight.Y + 4, 0.001);
        inflated.BottomLeft.X.Should().BeApproximately(obb.BottomLeft.X - 4, 0.001);
        inflated.BottomLeft.Y.Should().BeApproximately(obb.BottomLeft.Y + 4, 0.001);
    }

    [Fact]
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
        _service.HitTestHandleLayout(layout, cornerX - 12, cornerY - 12, 8, altHeld: false, 28)
            .Should().Be(EditorTransformHandle.Rotate);
        _service.HitTestHandleLayout(layout, cornerX, cornerY, 8, altHeld: false, 28)
            .Should().Be(EditorTransformHandle.TopLeft);
    }

    [Fact]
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

        result.Width.Should().BeApproximately(140, 0.001);
        result.Height.Should().BeApproximately(50, 0.001);
        result.X.Should().BeApproximately(80, 0.001);
        result.Y.Should().BeApproximately(50, 0.001);
    }

    [Fact]
    public void ComputeHandleLayout_LineShape_ExposesEndpointsNotEightHandles_REQ_SEL_037()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        var viewport = new EditorCanvasTransform { Zoom = 1 };

        EditorHandleLayout layout = _service.ComputeHandleLayout(
            layer,
            viewport,
            EditorTransformHandleMode.LineEndpoints,
            isLineShape: true);

        layout.LineEndpoints.Should().HaveCount(2);
        layout.ResizeHandles.Should().BeEmpty();
        layout.RotationHandle.Should().BeNull();
        _service.HitTestHandleLayout(layout, layout.LineEndpoints[1].X, layout.LineEndpoints[1].Y, 8, false, 28)
            .Should().Be(EditorTransformHandle.Right);
    }

    [Fact]
    public void GetOrientedBox_At90deg_MatchesLayerAabbEnvelope()
    {
        var layer = Transform(100, 50, 100, 50, 90);
        OrientedBox obb = _service.GetOrientedBox(layer);
        LayerBounds aabb = _service.GetLayerBounds(layer.X, layer.Y, layer.Width, layer.Height, layer.RotationDegrees);

        obb.TopLeft.X.Should().BeApproximately(175, 0.001);
        obb.TopLeft.Y.Should().BeApproximately(25, 0.001);
        obb.BottomRight.X.Should().BeApproximately(125, 0.001);
        obb.BottomRight.Y.Should().BeApproximately(125, 0.001);
        aabb.X.Should().BeApproximately(125, 0.001);
        aabb.Y.Should().BeApproximately(25, 0.001);
        aabb.Width.Should().BeApproximately(50, 0.001);
        aabb.Height.Should().BeApproximately(100, 0.001);
    }

    [Fact]
    public void ComputeDimensionBadgePlacement_Unrotated_UsesBottomEdge_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 100, 50, 0);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        badge.EdgeMidpoint.X.Should().BeApproximately(150, 0.001);
        badge.EdgeMidpoint.Y.Should().BeApproximately(100, 0.001);
        badge.OutwardUnit.X.Should().BeApproximately(0, 0.001);
        badge.OutwardUnit.Y.Should().BeApproximately(1, 0.001);
        badge.RotationDegrees.Should().BeApproximately(0, 0.001);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [Fact]
    public void ComputeDimensionBadgePlacement_UpsideDown_SnapsToLocalTop_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 100, 50, 180);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        badge.EdgeMidpoint.X.Should().BeApproximately(150, 0.001);
        badge.EdgeMidpoint.Y.Should().BeApproximately(100, 0.001);
        badge.OutwardUnit.X.Should().BeApproximately(0, 0.001);
        badge.OutwardUnit.Y.Should().BeApproximately(1, 0.001);
        badge.RotationDegrees.Should().BeApproximately(0, 0.001);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [Fact]
    public void ComputeDimensionBadgePlacement_RotatedPast45_UsesMoreHorizontalSide_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 200, 40, 55);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        (double rightMidX, double rightMidY) = Midpoint(obb.TopRight, obb.BottomRight);
        (double leftMidX, double leftMidY) = Midpoint(obb.BottomLeft, obb.TopLeft);
        (double bottomMidX, double bottomMidY) = Midpoint(obb.BottomRight, obb.BottomLeft);
        DistanceSquared(badge.EdgeMidpoint, (bottomMidX, bottomMidY)).Should().BeGreaterThan(1);
        bool onRight = DistanceSquared(badge.EdgeMidpoint, (rightMidX, rightMidY)) < 0.01;
        bool onLeft = DistanceSquared(badge.EdgeMidpoint, (leftMidX, leftMidY)) < 0.01;
        (onRight || onLeft).Should().BeTrue();
        badge.EdgeMidpoint.Y.Should().BeApproximately(Math.Max(rightMidY, leftMidY), 0.001);
        Math.Abs(badge.RotationDegrees).Should().BeApproximately(35, 0.01);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [Fact]
    public void ComputeDimensionBadgePlacement_At90deg_UsesNowHorizontalSide_REQ_SEL_045()
    {
        var layer = Transform(100, 50, 100, 50, 90);
        OrientedBox obb = _service.GetOrientedBox(layer);

        EditorDimensionBadgePlacement badge = _service.ComputeDimensionBadgePlacement(obb);

        (double rightMidX, double rightMidY) = Midpoint(obb.TopRight, obb.BottomRight);
        badge.EdgeMidpoint.X.Should().BeApproximately(rightMidX, 0.001);
        badge.EdgeMidpoint.Y.Should().BeApproximately(rightMidY, 0.001);
        badge.RotationDegrees.Should().BeApproximately(0, 0.01);
        AssertCenteredOnMiddleAxis(obb, badge);
    }

    [Theory]
    [InlineData(EditorTransformHandle.TopLeft, true)]
    [InlineData(EditorTransformHandle.Top, true)]
    [InlineData(EditorTransformHandle.TopRight, true)]
    [InlineData(EditorTransformHandle.Right, true)]
    [InlineData(EditorTransformHandle.BottomRight, true)]
    [InlineData(EditorTransformHandle.Bottom, true)]
    [InlineData(EditorTransformHandle.BottomLeft, true)]
    [InlineData(EditorTransformHandle.Left, true)]
    [InlineData(EditorTransformHandle.Move, false)]
    [InlineData(EditorTransformHandle.Rotate, false)]
    [InlineData(EditorTransformHandle.None, false)]
    public void KeepsOutlineDuringCanvasGesture_ResizeHandles_True_MoveAndRotate_False_REQ_SEL_042(
        EditorTransformHandle handle,
        bool keepsOutline)
    {
        EditorSelectionChrome.KeepsOutlineDuringCanvasGesture(handle).Should().Be(keepsOutline);
    }

    [Fact]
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

        layout.DimensionBadge.Should().NotBeNull();
        EditorDimensionBadgePlacement badge = layout.DimensionBadge!.Value;
        badge.EdgeMidpoint.X.Should().BeApproximately(50, 0.001);
        badge.EdgeMidpoint.Y.Should().BeApproximately(60, 0.001);
        badge.RotationDegrees.Should().BeApproximately(0, 0.001);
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
        cross.Should().BeApproximately(0, 0.001);
    }
}
