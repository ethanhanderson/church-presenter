#nullable enable

using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Reuses <see cref="CompositionDrawingSurface"/> instances keyed by owner identity and pixel size
/// (REQ-OBJ-055). Surfaces are recreated only when dimensions change or the pool is cleared after
/// device-lost recovery.
/// </summary>
public sealed class CompositionSurfacePool
{
    private readonly GpuDeviceContext _device;
    private readonly Dictionary<SurfaceCacheKey, CompositionDrawingSurface> _surfaces = new();

    /// <summary>Initializes a pool bound to one GPU device context.</summary>
    public CompositionSurfacePool(GpuDeviceContext device)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
    }

    /// <summary>
    /// Returns an existing surface for <paramref name="owner"/> and <paramref name="pixelSize"/>,
    /// or creates and caches a new one.
    /// Ensures: the same owner, pixel size, and device give the same surface; no allocation per Render call or glyph tick (REQ-OBJ-055, I36).
    /// Ensures: after device-lost recovery, surfaces are made again and the frozen PreparedCue stays live.
    /// </summary>
    public CompositionDrawingSurface Acquire(object owner, Size pixelSize)
    {
        ArgumentNullException.ThrowIfNull(owner);
        int width = Math.Max(1, (int)Math.Round(pixelSize.Width));
        int height = Math.Max(1, (int)Math.Round(pixelSize.Height));
        var key = new SurfaceCacheKey(owner, width, height);

        if (_surfaces.TryGetValue(key, out CompositionDrawingSurface? existing))
            return existing;

        foreach (SurfaceCacheKey stale in _surfaces.Keys.Where(candidate =>
            ReferenceEquals(candidate.Owner, owner) && (candidate.Width != width || candidate.Height != height)).ToArray())
        {
            _surfaces[stale].Dispose();
            _surfaces.Remove(stale);
        }

        var surface = _device.CreateDrawingSurface(new Size(width, height));
        _surfaces[key] = surface;
        return surface;
    }

    /// <summary>Drops all cached surfaces after GPU device replacement.</summary>
    public void Clear()
    {
        foreach (CompositionDrawingSurface surface in _surfaces.Values)
            surface.Dispose();

        _surfaces.Clear();
    }

    private readonly record struct SurfaceCacheKey(object Owner, int Width, int Height);
}
