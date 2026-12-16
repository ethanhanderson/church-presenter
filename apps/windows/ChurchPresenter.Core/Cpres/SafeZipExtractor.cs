namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Caps for untrusted archives (spec file-access SEC-FIL-002, §4.5). Gap: C309.
/// </summary>
/// <param name="MaxTotalUncompressedBytes">Sum of all entry lengths.</param>
/// <param name="MaxEntryCount">Number of entries.</param>
/// <param name="MaxSingleEntryBytes">Largest single entry length.</param>
public sealed record ZipExtractLimits(long MaxTotalUncompressedBytes, int MaxEntryCount, long MaxSingleEntryBytes);

/// <summary>
/// The one extractor for untrusted <c>.cpres</c>, <c>.cplibrary</c>, <c>.cpplaylist</c>, and <c>.cpsupport</c> archives.
/// See I64. Gap: C300, C309.
/// </summary>
public static class SafeZipExtractor
{
    /// <summary>
    /// Requires: <paramref name="destinationRoot"/> is absolute and does not exist or is empty.
    /// Ensures: every written file is under <paramref name="destinationRoot"/> (<see cref="CpresPathGuard.ResolveUnderRoot"/>);
    /// an entry that is rooted, has a drive prefix or a <c>..</c> segment, or goes over <paramref name="limits"/> (checked
    /// before and during the copy, by actual bytes read) throws <see cref="CpresException"/>, and then
    /// <paramref name="destinationRoot"/> is deleted so no partial folder stays.
    /// </summary>
    public static void ExtractTo(string archivePath, string destinationRoot, ZipExtractLimits limits, CancellationToken cancellationToken) =>
        throw new NotImplementedException("Skeleton stub: SafeZipExtractor.ExtractTo.");
}
