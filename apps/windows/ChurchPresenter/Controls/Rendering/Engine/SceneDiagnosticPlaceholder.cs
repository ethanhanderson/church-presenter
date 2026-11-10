#nullable enable
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Windows.Foundation;
using Windows.UI;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>Win2D diagnostic placeholder for failed live fills (REQ-OBJ-062, REQ-OBJ-063).</summary>
internal static class SceneDiagnosticPlaceholder
{
    public static void Draw(CanvasDrawingSession session, Rect bounds, string label)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        session.FillRectangle(bounds, Color.FromArgb(180, 48, 48, 48));
        float cell = (float)Math.Max(8d, Math.Min(bounds.Width, bounds.Height) / 8d);
        for (float y = (float)bounds.Y; y < bounds.Bottom; y += cell * 2)
        {
            for (float x = (float)bounds.X; x < bounds.Right; x += cell * 2)
            {
                session.FillRectangle(x, y, cell, cell, Color.FromArgb(40, 255, 255, 255));
                session.FillRectangle(x + cell, y + cell, cell, cell, Color.FromArgb(40, 255, 255, 255));
            }
        }
        if (string.IsNullOrWhiteSpace(label))
            return;
        using CanvasTextFormat format = new()
        {
            FontFamily = "Segoe UI",
            FontSize = Math.Max(10f, cell),
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            VerticalAlignment = CanvasVerticalAlignment.Center,
            WordWrapping = CanvasWordWrapping.NoWrap,
        };
        session.DrawText(label, bounds, Color.FromArgb(220, 255, 200, 64), format);
    }
}
