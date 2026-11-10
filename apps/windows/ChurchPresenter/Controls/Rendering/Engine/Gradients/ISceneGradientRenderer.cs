#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine.Gradients;

/// <summary>
/// Host raster for one object-paint gradient kind (REQ-OBJ-013).
/// </summary>
internal interface ISceneGradientRenderer
{
    ICanvasBrush CreateBrush(
        CanvasDrawingSession session,
        Rect bounds,
        SceneGradient gradient,
        double opacity);
}
