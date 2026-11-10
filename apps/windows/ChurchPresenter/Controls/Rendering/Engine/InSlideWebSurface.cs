#nullable enable
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.Graphics.DirectX;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using System.Numerics;
using Windows.Foundation;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>
/// Constrained in-slide WebView2 surface (REQ-OBJ-063, SEC-RND-001). Audience output is non-interactive;
/// navigation failures paint a diagnostic placeholder instead of crashing.
/// </summary>
internal sealed class InSlideWebSurface : IDisposable
{
    private readonly Compositor _compositor;
    private readonly Panel _anchor;
    private readonly DispatcherQueue? _dispatcherQueue;
    private WebView2? _webView;
    private CompositionVisualSurface? _visualSurface;
    private CompositionDrawingSurface? _fallbackSurface;
    private CompositionSurfaceBrush? _brush;
    private bool _disposed;
    private TaskCompletionSource<object?> _firstFrame = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public InSlideWebSurface(Compositor compositor, Panel anchor)
    {
        _compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
        _anchor = anchor ?? throw new ArgumentNullException(nameof(anchor));
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
    }
    public string? Url { get; private set; }
    public async Task<CompositionSurfaceBrush?> ConnectAsync(string url, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(url))
            return await CreateFallbackBrushAsync("Web", cancellationToken).ConfigureAwait(true);
        if (string.Equals(Url, url, StringComparison.OrdinalIgnoreCase) && _brush != null)
            return _brush;
        Url = url;
        _firstFrame = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _webView ??= new WebView2
            {
                Width = 640,
                Height = 360,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            if (!_anchor.Children.Contains(_webView))
                _anchor.Children.Add(_webView);
            await _webView.EnsureCoreWebView2Async().AsTask(cancellationToken).ConfigureAwait(true);
            if (_webView.CoreWebView2 != null)
            {
                var settings = _webView.CoreWebView2.Settings;
                settings.IsScriptEnabled = false;
                settings.AreDefaultScriptDialogsEnabled = false;
                settings.AreDevToolsEnabled = false;
                settings.IsStatusBarEnabled = false;
                settings.IsZoomControlEnabled = false;
                _webView.CoreWebView2.Navigate(url);
            }
            Visual webVisual = ElementCompositionPreview.GetElementVisual(_webView);
            _visualSurface ??= _compositor.CreateVisualSurface();
            _visualSurface.SourceVisual = webVisual;
            _visualSurface.SourceOffset = Vector2.Zero;
            _visualSurface.SourceSize = new Vector2(640, 360);
            _brush ??= _compositor.CreateSurfaceBrush(_visualSurface);
            _brush.Stretch = CompositionStretch.UniformToFill;
            _brush.HorizontalAlignmentRatio = 0.5f;
            _brush.VerticalAlignmentRatio = 0.5f;
            _firstFrame.TrySetResult(null);
            return _brush;
        }
        catch (Exception)
        {
            return await CreateFallbackBrushAsync("Web unavailable", cancellationToken).ConfigureAwait(true);
        }
    }
    public async Task WaitForFirstFrameAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        Task firstFrame = _firstFrame.Task;
        if (firstFrame.IsCompleted)
            return;
        Task completed = await Task.WhenAny(firstFrame, Task.Delay(timeout, cancellationToken)).ConfigureAwait(true);
        if (completed != firstFrame)
            cancellationToken.ThrowIfCancellationRequested();
    }
    private Task<CompositionSurfaceBrush?> CreateFallbackBrushAsync(string label, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CanvasDevice device = CanvasDevice.GetSharedDevice();
        CompositionGraphicsDevice graphicsDevice =
            CanvasComposition.CreateCompositionGraphicsDevice(_compositor, device);
        _fallbackSurface ??= graphicsDevice.CreateDrawingSurface(
            new Size(320, 180),
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            DirectXAlphaMode.Premultiplied);
        using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(_fallbackSurface))
        {
            session.Clear(SceneColor.Transparent);
            SceneDiagnosticPlaceholder.Draw(session, new Rect(0, 0, 320, 180), label);
        }
        _brush = _compositor.CreateSurfaceBrush(_fallbackSurface);
        _brush.Stretch = CompositionStretch.UniformToFill;
        _firstFrame.TrySetResult(null);
        return Task.FromResult<CompositionSurfaceBrush?>(_brush);
    }
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        CompositionSurfaceBrush? brush = _brush;
        CompositionDrawingSurface? fallback = _fallbackSurface;
        CompositionVisualSurface? visualSurface = _visualSurface;
        WebView2? webView = _webView;
        _brush = null;
        _fallbackSurface = null;
        _visualSurface = null;
        _webView = null;
        void Release()
        {
            brush?.Dispose();
            fallback?.Dispose();
            visualSurface?.Dispose();
            if (webView != null && _anchor.Children.Contains(webView))
                _anchor.Children.Remove(webView);
            webView?.Close();
        }
        if (_dispatcherQueue != null)
            _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Release);
        else
            Release();
    }
}
