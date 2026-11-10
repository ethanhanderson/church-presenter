using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// App-lifetime cache for slide deck thumbnail pixel buffers rendered via <c>ThumbnailEngine</c>.
/// Display <see cref="ImageSource"/> instances are created fresh per Show page visit from stored pixels
/// so transient navigation never reuses closed WinRT image handles.
/// </summary>
public interface ISlideDeckThumbnailCache
{
    /// <summary>True when a pixel buffer exists for the cache key.</summary>
    bool HasPixels(string cacheKey);

    /// <summary>Returns stored raster dimensions when pixels exist for the cache key.</summary>
    bool TryGetPixelSize(string cacheKey, out int width, out int height);

    /// <summary>Builds a fresh <see cref="Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource"/> from stored pixels at 1:1 card scale.</summary>
    Task<ImageSource?> CreateDisplaySourceAsync(
        string cacheKey,
        string? diagnosticSlideId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Renders via <paramref name="renderFactory"/> when pixels are missing, stores pixels, returns a fresh display source.</summary>
    Task<ImageSource?> GetOrRenderAsync(
        string cacheKey,
        Func<CancellationToken, Task<DeckThumbnailRasterBundle>> renderFactory,
        string? diagnosticSlideId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Replaces stored pixels after an in-place content refresh raster.</summary>
    void StorePixels(string cacheKey, DeckThumbnailRasterBundle bundle);

    /// <summary>Removes entries whose keys start with <paramref name="keyPrefix"/>.</summary>
    void InvalidatePrefix(string keyPrefix);

    /// <summary>Clears all cached deck thumbnails.</summary>
    void Clear();

    /// <summary>Drops in-flight render tasks during Show navigation teardown.</summary>
    void CancelInflight();

    /// <summary>Drops an in-flight render for one cache key without disturbing other rows.</summary>
    void CancelInflight(string cacheKey);
}
