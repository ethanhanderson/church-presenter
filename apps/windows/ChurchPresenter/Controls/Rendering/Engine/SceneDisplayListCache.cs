#nullable enable

using Microsoft.Graphics.Canvas;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Retains a DPI-independent <see cref="CanvasCommandList"/> for a static slide raster (REQ-RND-034).
/// Replay applies a new destination-pixel transform without recompiling <c>SlideScene</c>.
/// </summary>
internal sealed class SceneDisplayListCache : IDisposable
{
    private CanvasCommandList? _list;
    private string? _key;
    private bool _disposed;

    /// <summary>
    /// True when a recorded list matches <paramref name="key"/>.
    /// Requires: <paramref name="key"/> includes <c>RenderProfile.ToCacheKey()</c> and the batch identity (I32, C235).
    /// Ensures: a <c>RenderSize</c> change replays the same list at the new destination pixels with no scene recompile (REQ-RND-034).
    /// </summary>
    public bool TryGet(string key, out CanvasCommandList list)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_list is not null && string.Equals(_key, key, StringComparison.Ordinal))
        {
            list = _list;
            return true;
        }

        list = null!;
        return false;
    }

    /// <summary>Records document-space drawing for <paramref name="key"/>, replacing any prior list.</summary>
    public CanvasCommandList Record(CanvasDevice device, string key, Action<CanvasDrawingSession> draw)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(draw);

        _list?.Dispose();
        var list = new CanvasCommandList(device);
        using (CanvasDrawingSession session = list.CreateDrawingSession())
            draw(session);

        _list = list;
        _key = key;
        return list;
    }

    /// <summary>Drops the retained list after device-lost or scene identity change.</summary>
    public void Clear()
    {
        _list?.Dispose();
        _list = null;
        _key = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Clear();
    }
}
