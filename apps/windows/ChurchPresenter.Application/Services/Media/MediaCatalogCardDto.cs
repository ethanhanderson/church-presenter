using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.Services.Media;

/// <summary>
/// Media drawer card read model (REQ-WIN-014, W §4.8). Holds no UI type: the host maps <see cref="ThumbnailCacheKey"/> to an image.
/// Gap: C517 (the drawer still wraps <c>MediaLibraryItem</c> in the host view model).
/// IsAvailable is false for missing media; the card stays visible and clickable for relink (MED-034, I107).
/// </summary>
public sealed record MediaCatalogCardDto(
    string CueId,
    string DisplayName,
    MediaAssetKind MediaKind,
    bool IsAvailable,
    TimeSpan? Duration,
    string? ThumbnailCacheKey);

/// <summary>Builds drawer cards from the catalog without waiting for thumbnails (MED-040, MED-054).</summary>
public static class MediaCatalogCardProjection
{
    /// <summary>
    /// Ensures: one card per asset in input order, including missing assets (MED-042 default filter shows missing).
    /// Ensures: reads no file and decodes no thumbnail; the key changes when <see cref="MediaAsset.SourceFingerprint"/> changes (MED-051).
    /// </summary>
    public static IReadOnlyList<MediaCatalogCardDto> Build(IEnumerable<MediaAsset> assets) =>
        throw new NotImplementedException("Skeleton stub: media drawer card projection (REQ-WIN-014).");
}
