#nullable enable

using System.Diagnostics;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.Graphics.DirectX;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;

using ChurchPresenter.Services.Media;

using Windows.Foundation;
using Windows.Media.Playback;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// The one frame source of one <see cref="MediaPlayer"/> (I159). It subscribes
/// <see cref="MediaPlayer.VideoFrameAvailable"/> once, copies each frame once into a
/// <see cref="CanvasRenderTarget"/> on the shared Win2D device, and draws it into one
/// <see cref="CompositionDrawingSurface"/>. Every screen's <see cref="VideoSurfaceRenderer"/> wraps this
/// surface in its own brush, so decode and copy cost does not grow with the number of screens.
/// All screens use the one UI-thread <see cref="Microsoft.UI.Composition.Compositor"/> (every
/// <see cref="LayerStackHost"/> reads it from an element on the same dispatcher), so one surface is valid for all.
/// Requires: the player has <see cref="MediaPlayer.IsVideoFrameServerEnabled"/> set before its source opens.
/// </summary>
internal sealed class SharedVideoFrameSource : IDisposable
{
    // One source per (player, compositor): a request from another compositor must not replace a live source (I159).
    private static readonly Dictionary<SourceKey, SharedVideoFrameSource> Sources = new(SourceKeyComparer.Instance);

    // I159: guards frame drawing against device-loss rebuild and disposal; never held across an await.
    private readonly object _gate = new();
    private readonly DispatcherQueue? _dispatcherQueue;
    private readonly CompositionGraphicsDevice _graphicsDevice;
    private readonly MediaPlayer _player;
    private CanvasDevice _canvasDevice;
    private CanvasRenderTarget? _frameTarget;
    private int _frameWidth;
    private int _frameHeight;
    private int _renderScheduled;
    private readonly LeaseCounter _leases = new();
    private bool _disposed;

    // Replaced on MediaOpened so a new media item on the same player waits for its own first frame, not the old pixels.
    private volatile TaskCompletionSource<object?> _firstFrame = NewFirstFrame();

    private SharedVideoFrameSource(Compositor compositor, MediaPlayer player)
    {
        Compositor = compositor;
        _player = player;

        // Frame-server callbacks arrive on a worker thread, but the drawing surface is affine to the
        // dispatcher of the thread that owns the compositor (the UI thread), so drawing marshals back here.
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _canvasDevice = CanvasDevice.GetSharedDevice();
        _canvasDevice.DeviceLost += OnDeviceLost;
        CompositionGraphicsDevice? graphicsDevice = null;
        CompositionDrawingSurface? surface = null;
        try
        {
            graphicsDevice = CanvasComposition.CreateCompositionGraphicsDevice(compositor, _canvasDevice);
            surface = graphicsDevice.CreateDrawingSurface(
                new Size(1, 1),
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                DirectXAlphaMode.Premultiplied);

            player.IsVideoFrameServerEnabled = true;
            player.VideoFrameAvailable += OnVideoFrameAvailable;
            player.MediaOpened += OnMediaOpened;
        }
        catch
        {
            // A constructor that throws is never disposed by its caller, so undo every step that already ran.
            _canvasDevice.DeviceLost -= OnDeviceLost;
            TryUnsubscribe();
            surface?.Dispose();
            graphicsDevice?.Dispose();
            throw;
        }

        _graphicsDevice = graphicsDevice!;
        Surface = surface!;
    }
    /// <summary>Gets the compositor that owns <see cref="Surface"/>.</summary>
    public Compositor Compositor { get; }

    /// <summary>Gets the surface every screen's brush draws from.</summary>
    public CompositionDrawingSurface Surface { get; }

    /// <summary>Gets the number of renderers that hold this source.</summary>
    internal int LeaseCount => _leases.Count;

    /// <summary>Gets the number of live shared sources (one per live player).</summary>
    internal static int LiveSourceCount => Sources.Count;

    /// <summary>Joins a renderer to the player's source, creating it for the first renderer (UI thread only).</summary>
    public static SharedVideoFrameSource Acquire(Compositor compositor, MediaPlayer player)
    {
        var key = new SourceKey(player, compositor);
        if (Sources.TryGetValue(key, out SharedVideoFrameSource? existing) && !existing._disposed)
        {
            existing._leases.Acquire();
            return existing;
        }

        var created = new SharedVideoFrameSource(compositor, player);
        created._leases.Acquire();
        Sources[key] = created;
        return created;
    }

    /// <summary>Leaves the source; the last renderer to leave disposes it (UI thread only).</summary>
    public void Release()
    {
        if (!_leases.TryRelease(out bool isLast))
        {
            Debug.Assert(false, "SharedVideoFrameSource.Release without a matching Acquire.");
            return;
        }

        if (!isLast)
            return;

        var key = new SourceKey(_player, Compositor);
        if (Sources.TryGetValue(key, out SharedVideoFrameSource? current) && ReferenceEquals(current, this))
            Sources.Remove(key);

        Dispose();
    }

    /// <summary>Completes once the first frame has been drawn into the surface, or after the timeout.</summary>
    public async Task WaitForFirstFrameAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        Task firstFrame = _firstFrame.Task;
        if (firstFrame.IsCompleted)
            return;

        Task completed = await Task.WhenAny(firstFrame, Task.Delay(timeout, cancellationToken)).ConfigureAwait(true);
        if (completed != firstFrame)
            cancellationToken.ThrowIfCancellationRequested();
    }

    private static TaskCompletionSource<object?> NewFirstFrame() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // A new media item opened on this player: the surface still holds the old item's pixels until a new frame is drawn.
    private void OnMediaOpened(MediaPlayer sender, object args)
    {
        _ = sender;
        _ = args;
        if (_firstFrame.Task.IsCompleted && !_disposed)
            _firstFrame = NewFirstFrame();
    }

    private void OnVideoFrameAvailable(MediaPlayer sender, object args)
    {
        _ = args;
        // Coalesce: at most one render is queued, and it always copies the player's current frame.
        DispatcherQueue? dispatcher = _dispatcherQueue;
        if (dispatcher == null)
        {
            RenderLatestFrame(sender);
            return;
        }

        if (Interlocked.Exchange(ref _renderScheduled, 1) == 1)
            return;

        if (!dispatcher.TryEnqueue(DispatcherQueuePriority.High, () => RenderLatestFrame(sender)))
            Interlocked.Exchange(ref _renderScheduled, 0);
    }

    private void RenderLatestFrame(MediaPlayer player)
    {
        Interlocked.Exchange(ref _renderScheduled, 0);

        // An uncaught exception would be unobserved and freeze the video, so every GPU operation is guarded.
        try
        {
            lock (_gate)
            {
                if (_disposed)
                    return;

                int width = (int)player.PlaybackSession.NaturalVideoWidth;
                int height = (int)player.PlaybackSession.NaturalVideoHeight;
                if (width <= 0 || height <= 0)
                    return;

                EnsureFrameTarget(width, height);
                player.CopyFrameToVideoSurface(_frameTarget);
                using CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(Surface);
                session.DrawImage(_frameTarget);
                _firstFrame.TrySetResult(null);
            }
        }
        catch (Exception ex)
        {
            HandleFrameException(ex);
        }
    }

    private void EnsureFrameTarget(int width, int height)
    {
        if (_frameTarget != null && _frameWidth == width && _frameHeight == height)
            return;

        _frameTarget?.Dispose();
        _frameTarget = new CanvasRenderTarget(_canvasDevice, width, height, 96);
        _frameWidth = width;
        _frameHeight = height;
        CanvasComposition.Resize(Surface, new Size(width, height));
    }

    private void HandleFrameException(Exception ex)
    {
        CanvasDevice device;
        lock (_gate)
        {
            if (_disposed)
                return;
            device = _canvasDevice;
        }

        // A lost GPU device is funneled into Win2D's DeviceLost event so OnDeviceLost can rebuild it.
        // Other (transient) errors are dropped; the next frame callback retries.
        if (!device.IsDeviceLost(ex.HResult))
            return;

        try
        {
            device.RaiseDeviceLost();
        }
        catch (Exception)
        {
            // RaiseDeviceLost can throw if the device is already being torn down; ignore.
        }
    }

    private void OnDeviceLost(CanvasDevice sender, object args)
    {
        _ = args;
        lock (_gate)
        {
            if (_disposed)
                return;

            sender.DeviceLost -= OnDeviceLost;
            _canvasDevice = CanvasDevice.GetSharedDevice();
            _canvasDevice.DeviceLost += OnDeviceLost;
            CanvasComposition.SetCanvasDevice(_graphicsDevice, _canvasDevice);
            _frameTarget?.Dispose();
            _frameTarget = null;
            _frameWidth = 0;
            _frameHeight = 0;
        }
    }

    private void TryUnsubscribe()
    {
        try
        {
            _player.VideoFrameAvailable -= OnVideoFrameAvailable;
            _player.MediaOpened -= OnMediaOpened;
        }
        catch (Exception)
        {
            // The owner may have disposed the player first (last screen released it); nothing left to unhook.
        }
    }

    private readonly record struct SourceKey(MediaPlayer Player, Compositor Compositor);

    private sealed class SourceKeyComparer : IEqualityComparer<SourceKey>
    {
        public static readonly SourceKeyComparer Instance = new();

        public bool Equals(SourceKey x, SourceKey y) =>
            ReferenceEquals(x.Player, y.Player) && ReferenceEquals(x.Compositor, y.Compositor);

        public int GetHashCode(SourceKey key) =>
            HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Player),
                System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Compositor));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        CanvasRenderTarget? frameTarget;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _canvasDevice.DeviceLost -= OnDeviceLost;
            TryUnsubscribe();
            _firstFrame.TrySetResult(null);
            frameTarget = _frameTarget;
            _frameTarget = null;
        }

        // Defer GPU resource disposal to a Low-priority dispatcher turn: the compositor may still reference
        // them in an in-flight frame (native fail-fast 0xC000027B), as GpuDeviceContext also defers.
        void DisposeResources()
        {
            frameTarget?.Dispose();
            Surface.Dispose();
            _graphicsDevice.Dispose();
        }

        if (_dispatcherQueue != null)
            _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, DisposeResources);
        else
            DisposeResources();
    }
}
