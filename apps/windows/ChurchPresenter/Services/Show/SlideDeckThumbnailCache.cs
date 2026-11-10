using System.Collections.Concurrent;

using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Services.Show;

/// <inheritdoc />
public sealed class SlideDeckThumbnailCache : ISlideDeckThumbnailCache
{
    private readonly ConcurrentDictionary<string, DeckThumbnailCacheEntry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task<ImageSource?>> _inflight = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public bool HasPixels(string cacheKey) =>
        _entries.TryGetValue(cacheKey, out DeckThumbnailCacheEntry? entry) && entry.HasPixels;

    /// <inheritdoc />
    public bool TryGetPixelSize(string cacheKey, out int width, out int height)
    {
        if (_entries.TryGetValue(cacheKey, out DeckThumbnailCacheEntry? entry) && entry.HasPixels)
        {
            width = entry.Width;
            height = entry.Height;
            return true;
        }

        width = 0;
        height = 0;
        return false;
    }

    /// <inheritdoc />
    public async Task<ImageSource?> CreateDisplaySourceAsync(
        string cacheKey,
        string? diagnosticSlideId = null,
        CancellationToken cancellationToken = default)
    {
        if (!_entries.TryGetValue(cacheKey, out DeckThumbnailCacheEntry? entry) || !entry.HasPixels)
            return null;

        return await DeckThumbnailPixelSnapshot
            .CreateDisplaySourceAsync(
                entry.Pixels!,
                entry.Width,
                entry.Height,
                diagnosticSlideId,
                cancellationToken)
            .ConfigureAwait(true);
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

        if (HasPixels(cacheKey))
        {
            return await CreateDisplaySourceAsync(
                cacheKey,
                diagnosticSlideId,
                cancellationToken).ConfigureAwait(true);
        }

        Task<ImageSource?> loadTask = _inflight.GetOrAdd(
            cacheKey,
            _ => RenderAndCacheAsync(
                this,
                cacheKey,
                renderFactory,
                diagnosticSlideId,
                cancellationToken));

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
    public void StorePixels(string cacheKey, DeckThumbnailRasterBundle bundle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        ArgumentNullException.ThrowIfNull(bundle);

        _entries.AddOrUpdate(
            cacheKey,
            _ => DeckThumbnailCacheEntry.FromBundle(bundle),
            (_, existing) =>
            {
                existing.SetPixels(bundle.Pixels, bundle.Width, bundle.Height);
                return existing;
            });
    }

    /// <inheritdoc />
    public void InvalidatePrefix(string keyPrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPrefix);
        foreach (string key in _entries.Keys.Where(key => key.StartsWith(keyPrefix, StringComparison.Ordinal)))
            _entries.TryRemove(key, out _);
    }

    /// <inheritdoc />
    public void Clear()
    {
        _entries.Clear();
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

    private static async Task<ImageSource?> RenderAndCacheAsync(
        SlideDeckThumbnailCache owner,
        string cacheKey,
        Func<CancellationToken, Task<DeckThumbnailRasterBundle>> renderFactory,
        string? diagnosticSlideId,
        CancellationToken cancellationToken)
    {
        try
        {
            DeckThumbnailRasterBundle bundle = await renderFactory(cancellationToken).ConfigureAwait(true);
            owner.StorePixels(cacheKey, bundle);
            return await owner.CreateDisplaySourceAsync(
                cacheKey,
                diagnosticSlideId,
                cancellationToken).ConfigureAwait(true);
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

    private sealed class DeckThumbnailCacheEntry
    {
        public byte[]? Pixels { get; private set; }

        public int Width { get; private set; }

        public int Height { get; private set; }

        public bool HasPixels =>
            Pixels is { Length: > 0 } && Width > 0 && Height > 0;

        public static DeckThumbnailCacheEntry FromBundle(DeckThumbnailRasterBundle bundle)
        {
            var entry = new DeckThumbnailCacheEntry();
            entry.SetPixels(bundle.Pixels, bundle.Width, bundle.Height);
            return entry;
        }

        public void SetPixels(byte[] pixels, int width, int height)
        {
            Pixels = pixels;
            Width = width;
            Height = height;
        }
    }
}
