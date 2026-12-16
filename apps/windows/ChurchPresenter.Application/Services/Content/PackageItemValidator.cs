namespace ChurchPresenter.Services.Content;

/// <summary>
/// Validates <c>library.json</c> and <c>playlist.json</c> rows on package import, before any write (cpplaylist REQ-003,
/// REQ-003a, §4.4; cplibrary §4.3). Gap: C314, C324.
/// </summary>
internal static class PackageItemValidator
{
    /// <summary>
    /// Requires: <paramref name="rawKinds"/> holds the raw <c>kind</c> literal of each row (null when absent), in row order.
    /// Ensures: throws <see cref="InvalidDataException"/> for an unknown or <c>externalPlan</c> kind, a missing kind on a row
    /// with no <c>path</c>, a duplicate placement id, a presentation row whose <c>destinationLayerId</c> is not Slide or
    /// Announcements, a header color that is not <c>#RRGGBB</c>, or a stream URL with a bad scheme; library rows must all be
    /// presentations. Never mutates <paramref name="items"/>. See I54.
    /// </summary>
    public static void Validate(IReadOnlyList<PresentationRefDto> items, IReadOnlyList<string?> rawKinds, bool isLibrary) =>
        throw new NotImplementedException("Skeleton stub: PackageItemValidator.Validate.");
}
