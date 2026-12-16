using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// App-lifetime cache of slide deck images rendered by <c>ThumbnailEngine</c>, one shared display source per cache key (I177).
/// Memory (I179): each key holds its display source and the bitmap behind it, and no pixel buffer. The budget charges width x height x 4
/// bytes per key; XAML's own surface copy is not charged, so process memory grows by more than the charged bytes.
/// Keys of the deck shown now and of the live presentation are pinned; the other keys stay within
/// <see cref="ChurchPresenter.Services.Show.Deck.DeckThumbnailResidency"/>'s byte budget, least recently used out first.
/// An evicted image stays on any card that still binds it.
/// Requires: UI thread for every member.
/// </summary>
public interface ISlideDeckThumbnailCache
{
    /// <summary>True when an image exists for the cache key.</summary>
    bool HasImage(string cacheKey);

    /// <summary>Returns the stored image size in pixels when an image exists for the cache key.</summary>
    bool TryGetImageSize(string cacheKey, out int width, out int height);

    /// <summary>
    /// Returns the shared display source for the key, or null when none is held.
    /// Ensures: every page and card that binds this key gets the same source until the image changes or the key is removed,
    /// so a revisit uploads no bitmap (I177). Ensures: a hit marks the key as recently used.
    /// </summary>
    ImageSource? GetDisplaySource(string cacheKey);

    /// <summary>Renders via <paramref name="renderFactory"/> when no image is held, stores it, and returns the shared display source.</summary>
    Task<ImageSource?> GetOrRenderAsync(
        string cacheKey,
        Func<CancellationToken, Task<DeckThumbnailRasterBundle>> renderFactory,
        string? diagnosticSlideId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the display source of a raster under the key (an in-place content refresh replaces the old one).
    /// Ensures: the cache keeps no reference to <see cref="DeckThumbnailRasterBundle.Pixels"/> (I179).
    /// </summary>
    void StoreImage(string cacheKey, DeckThumbnailRasterBundle bundle);

    /// <summary>
    /// Replaces the pinned key set with the keys of the cards the deck shows now (I179).
    /// Ensures: a pinned key is never evicted; keys that leave the set become evictable and the budget applies at once.
    /// </summary>
    void PinKeys(IReadOnlyCollection<string> cacheKeys);

    /// <summary>The image bytes the cache holds (width × height × 4 per key), pinned or not. For traces and checks.</summary>
    long ResidentBytes { get; }

    /// <summary>Removes entries whose keys start with <paramref name="keyPrefix"/>.</summary>
    void InvalidatePrefix(string keyPrefix);

    /// <summary>Clears all cached deck images and the pinned set.</summary>
    void Clear();

    /// <summary>Drops in-flight render tasks during Show navigation teardown.</summary>
    void CancelInflight();

    /// <summary>Drops an in-flight render for one cache key without disturbing other rows.</summary>
    void CancelInflight(string cacheKey);
}
