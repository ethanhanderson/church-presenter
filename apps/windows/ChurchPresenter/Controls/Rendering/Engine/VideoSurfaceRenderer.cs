#nullable enable

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;

using Windows.Media.Playback;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Bridges a <see cref="MediaPlayer"/> into the Microsoft.UI composition tree as a real layer. One renderer
/// belongs to one screen's layer slot and owns only a <see cref="CompositionSurfaceBrush"/>; the frame copy
/// and the drawing surface come from the player's <see cref="SharedVideoFrameSource"/>, so N screens showing
/// the same player cost one frame copy (I159). The brush composites, masks, and fades off the UI thread.
/// <para>
/// <b>Contract:</b> the caller sets <see cref="MediaPlayer.IsVideoFrameServerEnabled"/> to <c>true</c>
/// <em>before</em> any media source is opened on the player; changing it later has no effect (Windows Media
/// documentation), so <see cref="MediaPlayer.VideoFrameAvailable"/> never fires and the surface stays frozen.
/// </para>
/// </summary>
public sealed class VideoSurfaceRenderer : IDisposable
{
    private readonly Compositor _compositor;
    private readonly DispatcherQueue? _dispatcherQueue;
    private SharedVideoFrameSource? _source;
    private CompositionSurfaceBrush? _brush;
    private MediaPlayer? _player;
    private bool _disposed;

    /// <summary>Initializes a video surface renderer bound to one compositor.</summary>
    public VideoSurfaceRenderer(Compositor compositor)
    {
        _compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
    }

    /// <summary>
    /// Joins the player's shared frame source and returns this screen's brush over its surface.
    /// Rebinding to the same player reuses the existing source and brush.
    /// </summary>
    public CompositionSurfaceBrush? CreateBrush(MediaPlayer player, string? fit = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (_disposed)
            return null;

        if (!ReferenceEquals(player, _player) || _source == null)
        {
            SharedVideoFrameSource? previous = _source;
            _source = SharedVideoFrameSource.Acquire(_compositor, player);
            _player = player;
            previous?.Release();
        }

        if (_brush == null)
        {
            _brush = _compositor.CreateSurfaceBrush(_source.Surface);
            _brush.HorizontalAlignmentRatio = 0.5f;
            _brush.VerticalAlignmentRatio = 0.5f;
        }
        else if (!ReferenceEquals(_brush.Surface, _source.Surface))
        {
            _brush.Surface = _source.Surface;
        }

        _brush.Stretch = ResolveStretch(fit);
        return _brush;
    }

    /// <summary>
    /// Completes once the first frame has been drawn into the surface, or after the timeout.
    /// Lets callers delay an enter transition until real pixels are present.
    /// </summary>
    public Task WaitForFirstFrameAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
        _source?.WaitForFirstFrameAsync(timeout, cancellationToken) ?? Task.CompletedTask;

    private static CompositionStretch ResolveStretch(string? fit) =>
        fit?.ToLowerInvariant() switch
        {
            "contain" or "uniform" => CompositionStretch.Uniform,
            "fill" or "stretch" => CompositionStretch.Fill,
            "none" => CompositionStretch.None,
            _ => CompositionStretch.UniformToFill,
        };

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        SharedVideoFrameSource? source = _source;
        CompositionSurfaceBrush? brush = _brush;
        _source = null;
        _brush = null;
        _player = null;

        // Defer to the next Low-priority dispatcher turn: this Dispose runs inside LayerStackHost.Detach(),
        // and disposing the brush or releasing the source synchronously would race the in-flight compositor
        // frame (native fail-fast 0xC000027B), matching the deferral in GpuDeviceContext.
        void Release()
        {
            brush?.Dispose();
            source?.Release();
        }

        if (_dispatcherQueue != null)
            _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Release);
        else
            Release();
    }
}
