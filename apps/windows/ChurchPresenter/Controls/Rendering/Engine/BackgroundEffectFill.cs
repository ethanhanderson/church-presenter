#nullable enable
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>
/// Samples composed content below the Slide layer (or behind slide siblings) and applies blur or
/// invert, clipped to the object path on a pooled Win2D surface.
/// </summary>
internal sealed class BackgroundEffectFill : IDisposable
{
    private readonly CompositionSurfacePool _pool;
    private readonly object _ownerKey;
    private CompositionDrawingSurface? _surface;
    private CompositionSurfaceBrush? _brush;
    public BackgroundEffectFill(CompositionSurfacePool pool, string nodeKey)
    {
        _pool = pool ?? throw new ArgumentNullException(nameof(pool));
        _ownerKey = nodeKey;
    }
    public CompositionSurfaceBrush? Brush => _brush;
    public void Refresh(
        Compositor compositor,
        CanvasBitmap? sample,
        BackgroundEffectSampleSource sampleSource,
        bool invert,
        double blurRadius,
        Rect clipBounds,
        string? failureLabel = null)
    {
        int width = Math.Max(1, (int)Math.Round(clipBounds.Width));
        int height = Math.Max(1, (int)Math.Round(clipBounds.Height));
        if (width <= 0 || height <= 0)
            return;
        _surface = _pool.Acquire(_ownerKey, new Size(width, height));
        using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(_surface))
        {
            session.Clear(SceneColor.Transparent);
            var localBounds = new Rect(0, 0, width, height);
            if (sample == null)
            {
                string label = failureLabel ?? (sampleSource == BackgroundEffectSampleSource.BelowSlide
                    ? "Background effect"
                    : "Behind object");
                SceneDiagnosticPlaceholder.Draw(session, localBounds, label);
                _brush ??= compositor.CreateSurfaceBrush(_surface);
                _brush.Stretch = CompositionStretch.Fill;
                return;
            }
            using CanvasCommandList snapshot = new(session.Device);
            using (CanvasDrawingSession snapSession = snapshot.CreateDrawingSession())
            {
                snapSession.Clear(Color.FromArgb(0, 0, 0, 0));
                snapSession.DrawImage(sample, localBounds, sample.Bounds);
            }
            if (invert)
            {
                using ColorMatrixEffect invertEffect = new()
                {
                    Source = snapshot,
                    ColorMatrix = new Matrix5x4
                    {
                        M11 = -1, M22 = -1, M33 = -1, M44 = 1,
                        M51 = 1, M52 = 1, M53 = 1,
                    },
                };
                session.DrawImage(invertEffect);
            }
            else if (blurRadius > 0)
            {
                using GaussianBlurEffect blur = new()
                {
                    Source = snapshot,
                    BlurAmount = (float)Math.Clamp(blurRadius, 0, 100),
                    BorderMode = EffectBorderMode.Hard,
                    Optimization = EffectOptimization.Speed,
                };
                session.DrawImage(blur);
            }
            else
            {
                session.DrawImage(snapshot);
            }
        }
        _brush ??= compositor.CreateSurfaceBrush(_surface);
        _brush.Stretch = CompositionStretch.Fill;
    }
    public void Dispose()
    {
        _brush?.Dispose();
        _brush = null;
        _surface = null;
    }
}
