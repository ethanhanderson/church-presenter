#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;

using System.Numerics;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine.Gradients;

/// <summary>
/// Object-bounds radial gradient from the box center. <see cref="SceneGradient.Angle"/> is unused (REQ-OBJ-013).
/// </summary>
internal sealed class RadialSceneGradientRenderer : ISceneGradientRenderer
{
    public ICanvasBrush CreateBrush(
        CanvasDrawingSession session,
        Rect bounds,
        SceneGradient gradient,
        double opacity)
    {
        CanvasGradientStop[] stops = SceneGradientStopSampler.Build(gradient.Stops, opacity);
        var center = new Vector2(
            (float)(bounds.X + bounds.Width / 2),
            (float)(bounds.Y + bounds.Height / 2));
        float radius = (float)(Math.Max(bounds.Width, bounds.Height) / 2);
        return new CanvasRadialGradientBrush(session, stops)
        {
            Center = center,
            RadiusX = radius,
            RadiusY = radius,
        };
    }
}
