using System.Numerics;

using ChurchPresenter.Services.Editor;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Editor;

[Trait("Spec", "spec-architecture-editor")]
public sealed class InteractiveGeometryPreviewTests
{
    [Fact]
    public void CreateTranslation_MovesOriginByDelta()
    {
        Matrix3x2 matrix = InteractiveGeometryPreview.CreateTranslation(40, -12);

        Vector2 mapped = Vector2.Transform(Vector2.Zero, matrix);

        mapped.X.Should().BeApproximately(40, 0.001f);
        mapped.Y.Should().BeApproximately(-12, 0.001f);
    }

    [Fact]
    public void CreateFrameDelta_MoveOnly_TranslatesCenter()
    {
        Matrix3x2 matrix = InteractiveGeometryPreview.CreateFrameDelta(
            startX: 10,
            startY: 20,
            startWidth: 100,
            startHeight: 50,
            startRotation: 0,
            previewX: 40,
            previewY: 80,
            previewWidth: 100,
            previewHeight: 50,
            previewRotation: 0);

        Vector2 startCenter = new(60, 45);
        Vector2 mapped = Vector2.Transform(startCenter, matrix);

        mapped.X.Should().BeApproximately(90, 0.01f);
        mapped.Y.Should().BeApproximately(105, 0.01f);
    }

    [Fact]
    public void CreateFrameDelta_UniformScale_KeepsCenterAndScalesCorner()
    {
        Matrix3x2 matrix = InteractiveGeometryPreview.CreateFrameDelta(
            startX: 0,
            startY: 0,
            startWidth: 100,
            startHeight: 100,
            startRotation: 0,
            previewX: 0,
            previewY: 0,
            previewWidth: 200,
            previewHeight: 200,
            previewRotation: 0);

        Vector2 mappedCenter = Vector2.Transform(new Vector2(50, 50), matrix);
        Vector2 mappedCorner = Vector2.Transform(new Vector2(100, 50), matrix);

        mappedCenter.X.Should().BeApproximately(100, 0.01f);
        mappedCenter.Y.Should().BeApproximately(100, 0.01f);
        mappedCorner.X.Should().BeApproximately(200, 0.01f);
        mappedCorner.Y.Should().BeApproximately(100, 0.01f);
    }

    [Fact]
    public void ToVisualSpace_IdentityWhenSizesMatch()
    {
        Matrix3x2 slide = InteractiveGeometryPreview.CreateTranslation(16, 9);

        Matrix3x2 visual = InteractiveGeometryPreview.ToVisualSpace(slide, 1920, 1080, 1920, 1080);

        visual.Should().Be(slide);
    }

    [Fact]
    public void ToVisualSpace_UsesUniformScale_NotAnisotropic()
    {
        Matrix3x2 slide = InteractiveGeometryPreview.CreateTranslation(192, 0);
        Matrix3x2 visual = InteractiveGeometryPreview.ToVisualSpace(slide, 1920, 1080, 960, 540);

        Vector2 mapped = Vector2.Transform(Vector2.Zero, visual);
        mapped.X.Should().BeApproximately(96, 0.01f);
        mapped.Y.Should().BeApproximately(0, 0.01f);
    }

    [Fact]
    public void OpacityScale_HalvesWhenCurrentIsHalfOfStart()
    {
        InteractiveGeometryPreview.OpacityScale(1, 0.5).Should().BeApproximately(0.5f, 0.0001f);
        InteractiveGeometryPreview.OpacityScale(0.5, 0.25).Should().BeApproximately(0.5f, 0.0001f);
    }

    [Fact]
    public void OpacityScale_ClampsWhenCurrentExceedsBakedStart()
    {
        InteractiveGeometryPreview.OpacityScale(0.5, 1).Should().Be(1f);
    }

    [Fact]
    public void RequiresVectorReraster_WidthOrHeightChange_REQ_SEL_043()
    {
        var start = new GeometryPreviewSnapshot(10, 20, 100, 50, 0, 1);
        var moved = start with { X = 40, Y = 80 };
        var rotated = start with { Rotation = 15 };
        var wider = start with { Width = 160 };
        var taller = start with { Height = 80 };

        InteractiveGeometryPreview.RequiresVectorReraster(start, moved).Should().BeFalse();
        InteractiveGeometryPreview.RequiresVectorReraster(start, rotated).Should().BeFalse();
        InteractiveGeometryPreview.RequiresVectorReraster(start, wider).Should().BeTrue();
        InteractiveGeometryPreview.RequiresVectorReraster(start, taller).Should().BeTrue();
        InteractiveGeometryPreview.RequiresVectorReraster(start, start).Should().BeFalse();
    }

    [Fact]
    public void RequiresVectorReraster_OffArtboardMove_REQ_SEL_043()
    {
        var artboard = new GeometryPreviewClip(0, 0, 1920, 1080);
        var onArtboard = new GeometryPreviewSnapshot(100, 50, 200, 100, 0, 1);
        var stillInside = onArtboard with { X = 140 };
        var clipped = onArtboard with { X = -150 };
        var restored = onArtboard with { X = 100 };

        InteractiveGeometryPreview.RequiresVectorReraster(onArtboard, stillInside, artboard).Should().BeFalse();
        InteractiveGeometryPreview.RequiresVectorReraster(onArtboard, clipped, artboard).Should().BeTrue();
        InteractiveGeometryPreview.RequiresVectorReraster(clipped, restored, artboard).Should().BeTrue();
        InteractiveGeometryPreview.RequiresVectorReraster(clipped, clipped, artboard).Should().BeFalse();
        InteractiveGeometryPreview.RequiresVectorReraster(clipped, restored).Should().BeFalse();
    }

    [Fact]
    public void RequiresVectorReraster_RotatedAabbOutsideClip_REQ_SEL_043()
    {
        var artboard = new GeometryPreviewClip(0, 0, 1920, 1080);
        var rotatedInside = new GeometryPreviewSnapshot(200, 200, 100, 50, 90, 1);
        var rotatedMovedInside = rotatedInside with { X = 210 };
        var rotatedNearTop = new GeometryPreviewSnapshot(10, 10, 100, 50, 90, 1);

        InteractiveGeometryPreview.IsAxisAlignedBoundsInsideClip(rotatedInside, artboard).Should().BeTrue();
        InteractiveGeometryPreview.RequiresVectorReraster(rotatedInside, rotatedMovedInside, artboard).Should().BeFalse();
        InteractiveGeometryPreview.IsAxisAlignedBoundsInsideClip(rotatedNearTop, artboard).Should().BeFalse();
        InteractiveGeometryPreview.RequiresVectorReraster(rotatedNearTop, rotatedNearTop with { X = 20 }, artboard)
            .Should()
            .BeTrue();
    }

    [Fact]
    public void HasChanged_DetectsOpacityWithoutGeometryMove()
    {
        var start = new GeometryPreviewSnapshot(10, 20, 100, 50, 0, 1);
        var current = start with { Opacity = 0.4 };

        InteractiveGeometryPreview.HasChanged(start, current).Should().BeTrue();
        InteractiveGeometryPreview.HasChanged(start, start).Should().BeFalse();
    }

    [Fact]
    public void CreateFrameDelta_SnapshotOverload_MatchesComponentArgs()
    {
        var start = new GeometryPreviewSnapshot(10, 20, 100, 50, 0, 1);
        var preview = start with { X = 40, Y = 80 };

        Matrix3x2 fromSnapshot = InteractiveGeometryPreview.CreateFrameDelta(start, preview);
        Matrix3x2 fromArgs = InteractiveGeometryPreview.CreateFrameDelta(
            start.X, start.Y, start.Width, start.Height, start.Rotation,
            preview.X, preview.Y, preview.Width, preview.Height, preview.Rotation);

        fromSnapshot.Should().Be(fromArgs);
    }
}
