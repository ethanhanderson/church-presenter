#nullable enable

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// One holder of one drawing surface of a <see cref="SharedSurfaceCache"/>, with the brush the holder made over it.
/// The holder owns the brush: it sets the visual's brush to null first, then gives the hold to <see cref="SharedSurfaceCache.ReleaseDeferred"/>.
/// </summary>
internal sealed class SurfaceHold
{
    internal SurfaceHold(SurfaceLease<CompositionDrawingSurface> lease) => Lease = lease;

    internal SurfaceLease<CompositionDrawingSurface> Lease { get; }

    /// <summary>Gets the surface. Valid until the hold is released.</summary>
    public CompositionDrawingSurface Surface => Lease.Surface;

    /// <summary>Gets whether the holder must draw (no other holder drew this raster).</summary>
    public bool NeedsDraw => Lease.NeedsDraw;

    /// <summary>Gets or sets the brush the holder created over <see cref="Surface"/>. It is disposed after the visual stopped using it.</summary>
    public CompositionSurfaceBrush? Brush { get; set; }
}

/// <summary>
/// Static slide surfaces shared by every <see cref="LayerStackHost"/> on one compositor (I159), over one <see cref="GpuDeviceContext"/>.
/// Wraps <see cref="SharedSurfaceTable{TSurface}"/> (the counting and spare policy) and does the compositor-safe closing.
/// Disposal order: the holder nulls the visual's brush, then <see cref="ReleaseDeferred"/> runs on a later Low-priority turn: it disposes the brush and releases
/// the lease; a surface the table retires is closed one more Low turn later. So a surface is closed only after no brush of any holder uses it, and after the compositor
/// committed the change that detached the brush (0xC000027B). A surface that has other holders is never closed.
/// Requires: UI thread only.
/// </summary>
internal sealed class SharedSurfaceCache
{
    private readonly GpuDeviceContext _device;
    private readonly DispatcherQueue? _dispatcherQueue;
    private readonly SharedSurfaceTable<CompositionDrawingSurface> _table = new();
    private int _deviceLostCount;
    private int _appliedDeviceLostCount;
    private int _privateCounter;
    private bool _shutDown;

    public SharedSurfaceCache(GpuDeviceContext device)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _device.RenderingDeviceReplaced += OnRenderingDeviceReplaced;
    }

    /// <summary>Gets the number of surfaces with at least one holder (diagnostics).</summary>
    public int InUseCount => _table.InUseCount;

    /// <summary>Gets the number of idle surfaces kept for reuse (diagnostics). At most <see cref="SharedSurfaceTable{TSurface}.MaxSpares"/>.</summary>
    public int SpareCount => _table.SpareCount;

    /// <summary>Joins the shared raster of (layer, take, content, variant) at the pixel size; the first holder draws it.</summary>
    public SurfaceHold Acquire(LayerId layer, SceneRasterIdentity identity, string variant, PixelSize size) =>
        AcquireCore(layer, identity.TakeId, identity.Content, variant, size);

    /// <summary>Gets a surface no other holder shares (a still image or a mask). The holder always draws it.</summary>
    public SurfaceHold AcquirePrivate(PixelSize size) =>
        AcquireCore(default, 0, string.Empty, "private:" + (++_privateCounter), size);

    /// <summary>Records that the holder drew the surface, so later holders of the key reuse it.</summary>
    public void MarkDrawn(SurfaceHold hold) => _table.MarkDrawn(hold.Lease);

    private SurfaceHold AcquireCore(LayerId layer, long takeId, string content, string variant, PixelSize size)
    {
        // A device replacement is seen here, before any holder asks for a surface, so the first redraw after it makes new surfaces for all screens.
        if (_deviceLostCount != _appliedDeviceLostCount)
        {
            _appliedDeviceLostCount = _deviceLostCount;
            _table.AdvanceGeneration();
            ScheduleDisposeRetired();
        }

        var key = new SharedRasterKey(layer, takeId, content, variant, Math.Max(1, size.Width), Math.Max(1, size.Height), _table.Generation);
        SurfaceLease<CompositionDrawingSurface> lease = _table.Acquire(
            key,
            (width, height) => _device.CreateDrawingSurface(new Size(width, height)));
        ScheduleDisposeRetired();
        return new SurfaceHold(lease);
    }

    /// <summary>
    /// Gives a hold back after its visual stopped using the brush (the brush property was set to null or to another brush).
    /// Ensures: the brush and the lease go on a later Low-priority turn. Does nothing for null.
    /// </summary>
    public void ReleaseDeferred(SurfaceHold? hold)
    {
        if (hold is null)
            return;

        void Release()
        {
            hold.Brush?.Dispose();
            hold.Brush = null;
            _table.Release(hold.Lease);
            ScheduleDisposeRetired();
        }

        // Without a dispatcher the hold stays until GC finalizes the surface; never close it on the spot.
        _ = _dispatcherQueue?.TryEnqueue(DispatcherQueuePriority.Low, Release);
    }

    /// <summary>Stops listening to the device and closes the idle surfaces, on a later turn. The last screen on the compositor calls it before the device is released.</summary>
    public void ShutDown()
    {
        if (_shutDown)
            return;

        _shutDown = true;
        _device.RenderingDeviceReplaced -= OnRenderingDeviceReplaced;
        void Close()
        {
            foreach (CompositionDrawingSurface surface in _table.DrainIdle())
                surface.Dispose();
        }

        _ = _dispatcherQueue?.TryEnqueue(DispatcherQueuePriority.Low, Close);
    }

    // May run on a background thread: only counts. The next Acquire on the UI thread advances the table generation.
    private void OnRenderingDeviceReplaced(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        Interlocked.Increment(ref _deviceLostCount);
    }

    private void ScheduleDisposeRetired()
    {
        if (_table.RetiredCount == 0)
            return;

        IReadOnlyList<CompositionDrawingSurface> retired = _table.DrainRetired();
        void Close()
        {
            foreach (CompositionDrawingSurface surface in retired)
                surface.Dispose();
        }

        _ = _dispatcherQueue?.TryEnqueue(DispatcherQueuePriority.Low, Close);
    }
}
