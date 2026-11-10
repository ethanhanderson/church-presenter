#nullable enable

using ChurchPresenter.Adapters.Rendering.Pipeline;
using ChurchPresenter.Hosting;

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// A framework-managed XAML brush that paints a logical screen's canonical render. Wraps the
/// per-screen <see cref="CompositionVisualSurface"/> exposed by <see cref="IScreenFramePublisher"/> in a
/// <see cref="CompositionSurfaceBrush"/> and surfaces it through <see cref="XamlCompositionBrushBase"/>.
/// Stretch is Fill so a host already sized to the screen aspect paints the composed frame edge to edge.
/// </summary>
public sealed class ScreenMirrorBrush : XamlCompositionBrushBase
{
    private readonly IScreenFramePublisher _publisher;
    private string _screenId;
    private bool _connected;
    private bool _deferredCompositionClearScheduled;

    /// <summary>Creates a mirror brush bound to the given screen's canonical render.</summary>
    public ScreenMirrorBrush(IScreenFramePublisher publisher, string screenId)
    {
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _screenId = string.IsNullOrWhiteSpace(screenId) ? "audience" : screenId;
    }

    /// <summary>Re-points the brush at another screen's canonical render (instant brush swap).</summary>
    public void SetScreen(string screenId)
    {
        if (string.IsNullOrWhiteSpace(screenId) || string.Equals(_screenId, screenId, StringComparison.OrdinalIgnoreCase))
            return;

        _screenId = screenId;
        if (_connected)
            UpdateBrush();
    }

    /// <summary>Forces a brush refresh when the canonical render surface is created asynchronously.</summary>
    public void RefreshSurface()
    {
        if (_connected)
            UpdateBrush();
    }

    /// <inheritdoc />
    protected override void OnConnected()
    {
        _connected = true;
        _deferredCompositionClearScheduled = false;
        _publisher.ScreensChanged += OnScreensChanged;
        ShowNavigationDiagnostics.Log("MirrorBrush.OnConnected", $"screen={_screenId} brushHash={GetHashCode()}");
        UpdateBrush();
    }

    /// <inheritdoc />
    protected override void OnDisconnected()
    {
        _connected = false;
        _publisher.ScreensChanged -= OnScreensChanged;
        ShowNavigationDiagnostics.Log("MirrorBrush.OnDisconnected", $"screen={_screenId} brushHash={GetHashCode()}");

        ScheduleDeferredCompositionClear();
    }

    private void ScheduleDeferredCompositionClear()
    {
        if (_deferredCompositionClearScheduled)
            return;

        _deferredCompositionClearScheduled = true;
        DispatcherQueue? dispatcherQueue = DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
        if (dispatcherQueue is null)
        {
            if (!_connected)
                CompositionBrush = null;

            _deferredCompositionClearScheduled = false;
            return;
        }

        dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            _deferredCompositionClearScheduled = false;
            if (_connected)
                return;

            CompositionBrush = null;
        });
    }

    private void OnScreensChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        if (_connected)
            UpdateBrush();
    }

    private void UpdateBrush()
    {
        Compositor compositor = ResolveCompositor();
        CompositionVisualSurface? surface = _publisher.GetScreenSurface(_screenId);
        if (surface is null)
        {
            CompositionBrush = null;
            ShowNavigationDiagnostics.Log(
                "MirrorBrush.UpdateBrush",
                $"screen={_screenId} surface=null");
            return;
        }

        // Drop wrapper reference only; eager Dispose during cached Show reload races the compositor.
        CompositionBrush = null;

        CompositionSurfaceBrush brush = compositor.CreateSurfaceBrush(surface);
        brush.Stretch = CompositionStretch.Fill;
        brush.BitmapInterpolationMode = CompositionBitmapInterpolationMode.MagLinearMinLinearMipLinear;
        brush.SnapToPixels = true;
        brush.HorizontalAlignmentRatio = 0.5f;
        brush.VerticalAlignmentRatio = 0.5f;
        CompositionBrush = brush;
        ShowNavigationDiagnostics.Log(
            "MirrorBrush.UpdateBrush",
            $"screen={_screenId} ok");
    }

    private static Compositor ResolveCompositor() =>
        CompositionTarget.GetCompositorForCurrentThread();
}
