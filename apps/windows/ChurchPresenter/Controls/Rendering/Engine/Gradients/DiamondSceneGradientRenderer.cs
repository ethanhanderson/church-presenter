#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;

using System.Numerics;

using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine.Gradients;

/// <summary>
/// Diamond gradient: Manhattan distance from center after rotation by
/// <see cref="SceneGradient.Angle"/>, sampled into an object-bounds image brush (REQ-OBJ-013).
/// </summary>
internal sealed class DiamondSceneGradientRenderer : ISceneGradientRenderer
{
    private const int MaxEdge = 512;

    public ICanvasBrush CreateBrush(
        CanvasDrawingSession session,
        Rect bounds,
        SceneGradient gradient,
        double opacity)
    {
        CanvasGradientStop[] stops = SceneGradientStopSampler.Build(gradient.Stops, opacity);
        int width = Math.Clamp((int)Math.Ceiling(Math.Max(1, bounds.Width)), 1, MaxEdge);
        int height = Math.Clamp((int)Math.Ceiling(Math.Max(1, bounds.Height)), 1, MaxEdge);
        byte[] pixels = new byte[width * height * 4];

        double radians = -(gradient.Angle ?? 0) * Math.PI / 180d;
        double cos = Math.Cos(radians);
        double sin = Math.Sin(radians);
        float cx = width / 2f;
        float cy = height / 2f;
        float denom = Math.Max(0.5f, cx + cy);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;
                float rx = (float)(dx * cos - dy * sin);
                float ry = (float)(dx * sin + dy * cos);
                float t = Math.Clamp((Math.Abs(rx) + Math.Abs(ry)) / denom, 0f, 1f);
                Color color = SceneGradientStopSampler.Sample(stops, t);
                int index = (y * width + x) * 4;
                pixels[index] = color.B;
                pixels[index + 1] = color.G;
                pixels[index + 2] = color.R;
                pixels[index + 3] = color.A;
            }
        }

        CanvasBitmap bitmap = CanvasBitmap.CreateFromBytes(
            session,
            pixels,
            width,
            height,
            DirectXPixelFormat.B8G8R8A8UIntNormalized);

        float scaleX = (float)(bounds.Width / width);
        float scaleY = (float)(bounds.Height / height);
        return new CanvasImageBrush(session, bitmap)
        {
            SourceRectangle = new Rect(0, 0, width, height),
            Interpolation = CanvasImageInterpolation.Linear,
            Transform = Matrix3x2.CreateScale(scaleX, scaleY)
                * Matrix3x2.CreateTranslation((float)bounds.X, (float)bounds.Y),
        };
    }
}
