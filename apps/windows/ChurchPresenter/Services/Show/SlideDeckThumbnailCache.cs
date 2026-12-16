using System.Collections.Concurrent;

using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Show.Deck;

using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Services.Show;

/// <inheritdoc />
public sealed class SlideDeckThumbnailCache : ISlideDeckThumbnailCache
{
    private const int BytesPerPixel = 4;

    private readonly object _gate = new();
    private readonly Dictionary<string, CachedImage> _entries = new(StringComparer.Ordinal);
    private readonly DeckThumbnailResidency _residency;
    private readonly ConcurrentDictionary<string, Task<ImageSource?>> _inflight = new(StringComparer.Ordinal);

    public SlideDeckThumbnailCache()
        : this(new DeckThumbnailResidency())
    {
    }

    internal SlideDeckThumbnailCache(DeckThumbnailResidency residency) =>
        _residency = residency ?? throw new ArgumentNullException(nameof(residency));

    /// <inheritdoc />
    public long ResidentBytes
    {
        get
        {
            lock (_gate)
                return _residency.ResidentBytes;
        }
    }

    /// <inheritdoc />
    public bool HasImage(string cacheKey)
    {
        lock (_gate)
            return _entries.ContainsKey(cacheKey);
    }

    /// <inheritdoc />
    public bool TryGetImageSize(string cacheKey, out int width, out int height)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(cacheKey, out CachedImage? entry))
            {
                width = entry.Width;
                height = entry.Height;
                return true;
            }
        }

        width = 0;
        height = 0;
        return false;
    }

    /// <inheritdoc />
    public ImageSource? GetDisplaySource(string cacheKey)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(cacheKey, out CachedImage? entry))
                return null;

            _residency.Touch(cacheKey);
            return entry.Display;
        }
    }

    /// <inheritdoc />
    public async Task<ImageSource?> GetOrRenderAsync(
        string cacheKey,
        Func<CancellationToken, Task<DeckThumbnailRasterBundle>> renderFactory,
        string? diagnosticSlideId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        ArgumentNullException.ThrowIfNull(renderFactory);

        if (GetDisplaySource(cacheKey) is { } held)
            return held;

        Task<ImageSource?> loadTask = _inflight.GetOrAdd(
            cacheKey,
            _ => RenderAndCacheAsync(this, cacheKey, renderFactory, cancellationToken));

        try
        {
            return await loadTask.WaitAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            if (loadTask.IsCompleted)
                _inflight.TryRemove(cacheKey, out _);
        }
    }

    /// <inheritdoc />
    public void StoreImage(string cacheKey, DeckThumbnailRasterBundle bundle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        ArgumentNullException.ThrowIfNull(bundle);

        IReadOnlyList<string> evicted;
        lock (_gate)
        {
            _entries[cacheKey] = new CachedImage(bundle.Source, bundle.Width, bundle.Height);
            evicted = _residency.Add(cacheKey, (long)bundle.Width * bundle.Height * BytesPerPixel);
            RemoveEntries(evicted);
        }

        LogEvictions(evicted);
    }

    /// <inheritdoc />
    public void PinKeys(IReadOnlyCollection<string> cacheKeys)
    {
        ArgumentNullException.ThrowIfNull(cacheKeys);

        IReadOnlyList<string> evicted;
        lock (_gate)
        {
            evicted = _residency.Pin(cacheKeys);
            RemoveEntries(evicted);
        }

        LogEvictions(evicted);
    }

    /// <inheritdoc />
    public void InvalidatePrefix(string keyPrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPrefix);
        lock (_gate)
            RemoveEntries(_residency.RemovePrefix(keyPrefix));
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _residency.Clear();
        }

        _inflight.Clear();
    }

    /// <inheritdoc />
    public void CancelInflight() => _inflight.Clear();

    /// <inheritdoc />
    public void CancelInflight(string cacheKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        _inflight.TryRemove(cacheKey, out _);
    }

    private void RemoveEntries(IReadOnlyList<string> keys)
    {
        foreach (string key in keys)
            _entries.Remove(key);
    }

    private void LogEvictions(IReadOnlyList<string> evicted)
    {
        if (evicted.Count == 0)
            return;

        ShowNavigationDiagnostics.Log(
            "DeckThumb.Evict",
            $"count={evicted.Count} residentMB={ResidentBytes / (1024 * 1024)}");
    }

    private static async Task<ImageSource?> RenderAndCacheAsync(
        SlideDeckThumbnailCache owner,
        string cacheKey,
        Func<CancellationToken, Task<DeckThumbnailRasterBundle>> renderFactory,
        CancellationToken cancellationToken)
    {
        try
        {
            DeckThumbnailRasterBundle bundle = await renderFactory(cancellationToken).ConfigureAwait(true);
            owner.StoreImage(cacheKey, bundle);

            // The render already built the display source; building a second one costs a bitmap upload.
            return bundle.Source;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch
        {
            return null;
        }
    }

    // One image copy per key: the display source keeps its own bitmap alive (DeckThumbnailPixelSnapshot), so no pixel buffer here.
    private sealed record CachedImage(ImageSource Display, int Width, int Height);
}
