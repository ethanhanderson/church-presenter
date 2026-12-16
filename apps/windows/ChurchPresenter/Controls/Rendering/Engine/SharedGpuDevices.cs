#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>The GPU device and the static surface cache every screen on one compositor shares (I159).</summary>
internal sealed class SharedGpuDevice(GpuDeviceContext device, SharedSurfaceCache surfaces)
{
    public GpuDeviceContext Device { get; } = device;

    public SharedSurfaceCache Surfaces { get; } = surfaces;
}

/// <summary>
/// One <see cref="CompositionGraphicsDevice"/> (inside <see cref="GpuDeviceContext"/>) and one <see cref="SharedSurfaceCache"/> for each compositor, shared by the
/// <see cref="LayerStackHost"/> of every screen and counted by holder (I159). The last host to leave closes the idle surfaces and then the device, on later
/// Low-priority turns, so nothing closes while a host of the compositor still shows a surface.
/// Requires: UI thread only.
/// </summary>
internal static class SharedGpuDevices
{
    private static readonly KeyedResourceLeases<Compositor, SharedGpuDevice> Devices =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the number of live shared devices (diagnostics).</summary>
    public static int LiveCount => Devices.Count;

    /// <summary>Joins the compositor's shared device, creating it for the first host.</summary>
    public static SharedGpuDevice Acquire(Compositor compositor)
    {
        ArgumentNullException.ThrowIfNull(compositor);
        return Devices.Acquire(compositor, static key =>
        {
            var device = new GpuDeviceContext(key);
            return new SharedGpuDevice(device, new SharedSurfaceCache(device));
        });
    }

    /// <summary>Leaves the compositor's shared device; the last host closes it.</summary>
    public static void Release(Compositor compositor)
    {
        SharedGpuDevice? last = Devices.Release(compositor);
        if (last is null)
            return;

        // Idle surfaces close on the next Low turn; the device closes on a later one (GpuDeviceContext.Dispose defers its own graphics device).
        last.Surfaces.ShutDown();
        DispatcherQueue? dispatcherQueue = DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
        if (dispatcherQueue is null || !dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, last.Device.Dispose))
            last.Device.Dispose();
    }
}
