using System.Numerics;

namespace ChurchPresenter.Services.Editor;

/// <summary>Layer frame captured at the start of a canvas or inspector live-preview session.</summary>
public readonly record struct GeometryPreviewSnapshot(
    double X,
    double Y,
    double Width,
    double Height,
    double Rotation,
    double Opacity);

/// <summary>
/// Document-space last-mile clip for interactive overlay decisions (artboard ∩ visible tile).
/// Unspecified when <see cref="Width"/> or <see cref="Height"/> is not positive.
/// </summary>
public readonly record struct GeometryPreviewClip(double X, double Y, double Width, double Height)
{
    public static GeometryPreviewClip Unspecified => default;

    public bool IsSpecified => Width > 0 && Height > 0;
}

/// <summary>
/// Slide-space affine deltas for interactive move/rotate previews (REQ-EDT-009).
/// Translation and rotation of a frozen overlay are allowed only while the layer AABB stays
/// fully inside the last-mile clip. Width/height changes, and pose changes that leave that clip,
/// require overlay re-raster at live bounds (REQ-SEL-043, REQ-RND-039).
/// </summary>
public static class InteractiveGeometryPreview
{
    /// <summary>
    /// Maps a layer frame from its captured start transform to the live preview transform.
    /// Scale and rotation are about the start center; the center then translates to the preview center.
    /// </summary>
    public static Matrix3x2 CreateFrameDelta(
        double startX,
        double startY,
        double startWidth,
        double startHeight,
        double startRotation,
        double previewX,
        double previewY,
        double previewWidth,
        double previewHeight,
        double previewRotation)
    {
        float width0 = (float)Math.Max(startWidth, 1e-3);
        float height0 = (float)Math.Max(startHeight, 1e-3);
        var center0 = new Vector2((float)(startX + (startWidth / 2)), (float)(startY + (startHeight / 2)));
        var center1 = new Vector2((float)(previewX + (previewWidth / 2)), (float)(previewY + (previewHeight / 2)));
        float scaleX = (float)(previewWidth / width0);
        float scaleY = (float)(previewHeight / height0);
        float deltaRotation = (float)((previewRotation - startRotation) * Math.PI / 180d);

        return Matrix3x2.CreateTranslation(-center0)
            * Matrix3x2.CreateScale(scaleX, scaleY)
            * Matrix3x2.CreateRotation(deltaRotation)
            * Matrix3x2.CreateTranslation(center1);
    }

    /// <summary>Maps a captured start frame to the live preview frame.</summary>
    public static Matrix3x2 CreateFrameDelta(in GeometryPreviewSnapshot start, in GeometryPreviewSnapshot preview) =>
        CreateFrameDelta(
            start.X,
            start.Y,
            start.Width,
            start.Height,
            start.Rotation,
            preview.X,
            preview.Y,
            preview.Width,
            preview.Height,
            preview.Rotation);

    /// <summary>
    /// Overlay visual opacity relative to the baked start raster (cannot exceed the start).
    /// </summary>
    public static float OpacityScale(double startOpacity, double currentOpacity)
    {
        if (startOpacity <= 0.0001)
            return currentOpacity <= 0.0001 ? 0f : 1f;

        return (float)Math.Clamp(currentOpacity / startOpacity, 0d, 1d);
    }

    /// <summary>True when any live-preview metric moved past <paramref name="epsilon"/>.</summary>
    public static bool HasChanged(in GeometryPreviewSnapshot start, in GeometryPreviewSnapshot current, double epsilon = 0.001) =>
        Math.Abs(current.X - start.X) > epsilon
        || Math.Abs(current.Y - start.Y) > epsilon
        || Math.Abs(current.Width - start.Width) > epsilon
        || Math.Abs(current.Height - start.Height) > epsilon
        || Math.Abs(current.Rotation - start.Rotation) > epsilon
        || Math.Abs(current.Opacity - start.Opacity) > epsilon;

    /// <summary>
    /// True when local width or height changed enough that affine overlay scale would stretch
    /// path vertices and document-unit strokes (REQ-SEL-043). Pose-only changes do not
    /// re-raster unless a last-mile clip is supplied.
    /// </summary>
    public static bool RequiresVectorReraster(
        in GeometryPreviewSnapshot start,
        in GeometryPreviewSnapshot preview,
        double epsilon = 0.001) =>
        RequiresVectorReraster(start, preview, GeometryPreviewClip.Unspecified, epsilon);

    /// <summary>
    /// True when the overlay must be re-drawn at live bounds: local W×H changed, or a pose
    /// change while the layer AABB is not fully inside <paramref name="clip"/> (REQ-SEL-043).
    /// </summary>
    public static bool RequiresVectorReraster(
        in GeometryPreviewSnapshot start,
        in GeometryPreviewSnapshot preview,
        in GeometryPreviewClip clip,
        double epsilon = 0.001)
    {
        if (Math.Abs(preview.Width - start.Width) > epsilon
            || Math.Abs(preview.Height - start.Height) > epsilon)
        {
            return true;
        }

        bool poseChanged = Math.Abs(preview.X - start.X) > epsilon
            || Math.Abs(preview.Y - start.Y) > epsilon
            || Math.Abs(preview.Rotation - start.Rotation) > epsilon;
        if (!poseChanged || !clip.IsSpecified)
            return false;

        return !IsAxisAlignedBoundsInsideClip(start, clip, epsilon)
            || !IsAxisAlignedBoundsInsideClip(preview, clip, epsilon);
    }

    /// <summary>
    /// True when the unrotated or rotated AABB of <paramref name="frame"/> lies inside
    /// <paramref name="clip"/> (inclusive, with <paramref name="epsilon"/>).
    /// Unspecified clips are treated as fully containing the frame.
    /// </summary>
    public static bool IsAxisAlignedBoundsInsideClip(
        in GeometryPreviewSnapshot frame,
        in GeometryPreviewClip clip,
        double epsilon = 0.001)
    {
        if (!clip.IsSpecified)
            return true;

        (double x, double y, double width, double height) = AxisAlignedBounds(frame);
        return x >= clip.X - epsilon
            && y >= clip.Y - epsilon
            && x + width <= clip.X + clip.Width + epsilon
            && y + height <= clip.Y + clip.Height + epsilon;
    }

    /// <summary>Axis-aligned envelope of the local box after rotation about its center.</summary>
    public static (double X, double Y, double Width, double Height) AxisAlignedBounds(in GeometryPreviewSnapshot frame)
    {
        double width = Math.Max(0, frame.Width);
        double height = Math.Max(0, frame.Height);
        if (width <= 0 || height <= 0 || Math.Abs(frame.Rotation) < 0.001)
            return (frame.X, frame.Y, width, height);

        double centerX = frame.X + (width / 2);
        double centerY = frame.Y + (height / 2);
        double radians = frame.Rotation * (Math.PI / 180d);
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

        (double x1, double y1) = Rotate(frame.X, frame.Y);
        (double x2, double y2) = Rotate(frame.X + width, frame.Y);
        (double x3, double y3) = Rotate(frame.X + width, frame.Y + height);
        (double x4, double y4) = Rotate(frame.X, frame.Y + height);

        double minX = Math.Min(Math.Min(x1, x2), Math.Min(x3, x4));
        double minY = Math.Min(Math.Min(y1, y2), Math.Min(y3, y4));
        double maxX = Math.Max(Math.Max(x1, x2), Math.Max(x3, x4));
        double maxY = Math.Max(Math.Max(y1, y2), Math.Max(y3, y4));
        return (minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>Uniform translation for multi-layer move previews.</summary>
    public static Matrix3x2 CreateTranslation(double deltaX, double deltaY) =>
        Matrix3x2.CreateTranslation((float)deltaX, (float)deltaY);

    /// <summary>
    /// Maps a slide-pixel matrix into a composition visual. Uses a uniform scale from width so
    /// the Uniform artboard mapping cannot anisotropically squash DIP space (REQ-RND-038).
    /// </summary>
    public static Matrix3x2 ToVisualSpace(Matrix3x2 slideDelta, double sceneWidth, double sceneHeight, double visualWidth, double visualHeight)
    {
        _ = sceneHeight;
        _ = visualHeight;
        float scale = sceneWidth > 0 ? (float)(visualWidth / sceneWidth) : 1f;
        if (Math.Abs(scale - 1f) < 1e-5f)
            return slideDelta;

        Matrix3x2 toVisual = Matrix3x2.CreateScale(scale, scale);
        Matrix3x2 toSlide = Matrix3x2.CreateScale(1f / scale, 1f / scale);
        return toSlide * slideDelta * toVisual;
    }
}
