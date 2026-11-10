#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;

using System.Numerics;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine.Gradients;

/// <summary>
/// Object-bounds linear gradient along <see cref="SceneGradient.Angle"/> (REQ-OBJ-013).
/// </summary>
internal sealed class LinearSceneGradientRenderer : ISceneGradientRenderer
{
    public ICanvasBrush CreateBrush(
        CanvasDrawingSession session,
        Rect bounds,
        SceneGradient gradient,
        double opacity)
    {
        CanvasGradientStop[] stops = SceneGradientStopSampler.Build(gradient.Stops, opacity);
        (Vector2 start, Vector2 end) = ResolveEndpoints(bounds, gradient.Angle ?? 0);
        return new CanvasLinearGradientBrush(session, stops)
        {
            StartPoint = start,
            EndPoint = end,
        };
    }

    internal static (Vector2 Start, Vector2 End) ResolveEndpoints(Rect bounds, double angleDegrees)
    {
        double radians = angleDegrees * Math.PI / 180d;
        var center = new Vector2((float)(bounds.X + bounds.Width / 2), (float)(bounds.Y + bounds.Height / 2));
        float halfLength = (float)(Math.Abs(Math.Cos(radians)) * bounds.Width + Math.Abs(Math.Sin(radians)) * bounds.Height) / 2f;
        var direction = new Vector2((float)Math.Cos(radians), (float)Math.Sin(radians));
        return (center - direction * halfLength, center + direction * halfLength);
    }
}
