#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;

using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Alpha-edge feather blur clipped to path (REQ-OBJ-015).
/// </summary>
internal static class SceneFeatherEffects
{
    public static void DrawWithFeather(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        SceneFeather feather,
        Action<CanvasDrawingSession> drawContent)
    {
        if (!feather.Enabled || feather.Radius <= 0)
        {
            drawContent(session);
            return;
        }

        try
        {
            CanvasDevice device = session.Device ?? throw new InvalidOperationException("Canvas device required.");
            using CanvasCommandList content = new(device);
            using (CanvasDrawingSession contentSession = content.CreateDrawingSession())
                drawContent(contentSession);

            using CanvasCommandList mask = new(device);
            using (CanvasDrawingSession maskSession = mask.CreateDrawingSession())
            {
                maskSession.Clear(Color.FromArgb(0, 0, 0, 0));
                maskSession.FillGeometry(geometry, Color.FromArgb(255, 255, 255, 255));
            }

            using GaussianBlurEffect blur = new()
            {
                Source = mask,
                BlurAmount = (float)Math.Max(0, feather.Radius),
                BorderMode = EffectBorderMode.Hard,
                Optimization = EffectOptimization.Speed,
            };

            string style = feather.Style?.ToLowerInvariant() ?? "center";
            using CompositeEffect feathered = new()
            {
                Sources = { blur, content },
                Mode = CanvasComposite.SourceIn,
            };

            if (style is "inside")
            {
                using CanvasActiveLayer layer = session.CreateLayer(1f, geometry);
                session.DrawImage(feathered);
                return;
            }

            session.DrawImage(feathered);
        }
        catch (Exception)
        {
            drawContent(session);
        }
    }
}
