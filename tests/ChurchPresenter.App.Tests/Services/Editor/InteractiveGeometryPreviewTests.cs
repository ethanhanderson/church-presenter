using System.Numerics;

using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Editor;

[TestCategory("spec-architecture-editor")]
[TestClass]
public sealed class InteractiveGeometryPreviewTests
{
    [TestMethod]
    public void CreateTranslation_MovesOriginByDelta()
    {
        Matrix3x2 matrix = InteractiveGeometryPreview.CreateTranslation(40, -12);

        Vector2 mapped = Vector2.Transform(Vector2.Zero, matrix);

        Assert.AreEqual(40, mapped.X, 0.001f);
        Assert.AreEqual(-12, mapped.Y, 0.001f);
    }

    [TestMethod]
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

        Assert.AreEqual(90, mapped.X, 0.01f);
        Assert.AreEqual(105, mapped.Y, 0.01f);
    }

    [TestMethod]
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

        Assert.AreEqual(100, mappedCenter.X, 0.01f);
        Assert.AreEqual(100, mappedCenter.Y, 0.01f);
        Assert.AreEqual(200, mappedCorner.X, 0.01f);
        Assert.AreEqual(100, mappedCorner.Y, 0.01f);
    }

    [TestMethod]
    public void ToVisualSpace_IdentityWhenSizesMatch()
    {
        Matrix3x2 slide = InteractiveGeometryPreview.CreateTranslation(16, 9);

        Matrix3x2 visual = InteractiveGeometryPreview.ToVisualSpace(slide, 1920, 1080, 1920, 1080);

        Assert.AreEqual(slide, visual);
    }

    [TestMethod]
    public void ToVisualSpace_UsesUniformScale_NotAnisotropic()
    {
        Matrix3x2 slide = InteractiveGeometryPreview.CreateTranslation(192, 0);
        Matrix3x2 visual = InteractiveGeometryPreview.ToVisualSpace(slide, 1920, 1080, 960, 540);

        Vector2 mapped = Vector2.Transform(Vector2.Zero, visual);
        Assert.AreEqual(96, mapped.X, 0.01f);
        Assert.AreEqual(0, mapped.Y, 0.01f);
    }

    [TestMethod]
    public void OpacityScale_HalvesWhenCurrentIsHalfOfStart()
    {
        Assert.AreEqual(0.5f, InteractiveGeometryPreview.OpacityScale(1, 0.5), 0.0001f);
        Assert.AreEqual(0.5f, InteractiveGeometryPreview.OpacityScale(0.5, 0.25), 0.0001f);
    }

    [TestMethod]
    public void OpacityScale_ClampsWhenCurrentExceedsBakedStart()
    {
        Assert.AreEqual(1f, InteractiveGeometryPreview.OpacityScale(0.5, 1));
    }

    [TestMethod]
    public void RequiresVectorReraster_WidthOrHeightChange_REQ_SEL_043()
    {
        var start = new GeometryPreviewSnapshot(10, 20, 100, 50, 0, 1);
        var moved = start with { X = 40, Y = 80 };
        var rotated = start with { Rotation = 15 };
        var wider = start with { Width = 160 };
        var taller = start with { Height = 80 };

        Assert.IsFalse(InteractiveGeometryPreview.RequiresVectorReraster(start, moved));
        Assert.IsFalse(InteractiveGeometryPreview.RequiresVectorReraster(start, rotated));
        Assert.IsTrue(InteractiveGeometryPreview.RequiresVectorReraster(start, wider));
        Assert.IsTrue(InteractiveGeometryPreview.RequiresVectorReraster(start, taller));
        Assert.IsFalse(InteractiveGeometryPreview.RequiresVectorReraster(start, start));
    }

    [TestMethod]
    public void RequiresVectorReraster_OffArtboardMove_REQ_SEL_043()
    {
        var artboard = new GeometryPreviewClip(0, 0, 1920, 1080);
        var onArtboard = new GeometryPreviewSnapshot(100, 50, 200, 100, 0, 1);
        var stillInside = onArtboard with { X = 140 };
        var clipped = onArtboard with { X = -150 };
        var restored = onArtboard with { X = 100 };

        Assert.IsFalse(InteractiveGeometryPreview.RequiresVectorReraster(onArtboard, stillInside, artboard));
        Assert.IsTrue(InteractiveGeometryPreview.RequiresVectorReraster(onArtboard, clipped, artboard));
        Assert.IsTrue(InteractiveGeometryPreview.RequiresVectorReraster(clipped, restored, artboard));
        Assert.IsFalse(InteractiveGeometryPreview.RequiresVectorReraster(clipped, clipped, artboard));
        Assert.IsFalse(InteractiveGeometryPreview.RequiresVectorReraster(clipped, restored));
    }

    [TestMethod]
    public void RequiresVectorReraster_RotatedAabbOutsideClip_REQ_SEL_043()
    {
        var artboard = new GeometryPreviewClip(0, 0, 1920, 1080);
        var rotatedInside = new GeometryPreviewSnapshot(200, 200, 100, 50, 90, 1);
        var rotatedMovedInside = rotatedInside with { X = 210 };
        var rotatedNearTop = new GeometryPreviewSnapshot(10, 10, 100, 50, 90, 1);

        Assert.IsTrue(InteractiveGeometryPreview.IsAxisAlignedBoundsInsideClip(rotatedInside, artboard));
        Assert.IsFalse(InteractiveGeometryPreview.RequiresVectorReraster(rotatedInside, rotatedMovedInside, artboard));
        Assert.IsFalse(InteractiveGeometryPreview.IsAxisAlignedBoundsInsideClip(rotatedNearTop, artboard));
        Assert.IsTrue(InteractiveGeometryPreview.RequiresVectorReraster(rotatedNearTop, rotatedNearTop with { X = 20 }, artboard));
    }

    [TestMethod]
    public void HasChanged_DetectsOpacityWithoutGeometryMove()
    {
        var start = new GeometryPreviewSnapshot(10, 20, 100, 50, 0, 1);
        var current = start with { Opacity = 0.4 };

        Assert.IsTrue(InteractiveGeometryPreview.HasChanged(start, current));
        Assert.IsFalse(InteractiveGeometryPreview.HasChanged(start, start));
    }

    [TestMethod]
    public void CreateFrameDelta_SnapshotOverload_MatchesComponentArgs()
    {
        var start = new GeometryPreviewSnapshot(10, 20, 100, 50, 0, 1);
        var preview = start with { X = 40, Y = 80 };

        Matrix3x2 fromSnapshot = InteractiveGeometryPreview.CreateFrameDelta(start, preview);
        Matrix3x2 fromArgs = InteractiveGeometryPreview.CreateFrameDelta(
            start.X, start.Y, start.Width, start.Height, start.Rotation,
            preview.X, preview.Y, preview.Width, preview.Height, preview.Rotation);

        Assert.AreEqual(fromArgs, fromSnapshot);
    }
}
