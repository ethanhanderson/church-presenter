namespace ChurchPresenter.Services.Import;

/// <summary>
/// Archive and parser caps for one import (IMP-037, IMP-053). Settings may lower a cap, never raise it above <see cref="HardMaximum"/>.
/// </summary>
public sealed record ImportLimits(
    long MaxArchiveBytes,
    long MaxUncompressedBytes,
    int MaxEntries,
    long MaxEntryBytes,
    int MaxCompressionRatio,
    int MaxXmlDepth)
{
    /// <summary>Hard maxima: archive 512 MB, uncompressed 2 GB, 10,000 entries, entry 512 MB, ratio 100:1, XML/JSON depth 64.</summary>
    public static ImportLimits HardMaximum { get; } = new(
        MaxArchiveBytes: 512L * 1024 * 1024,
        MaxUncompressedBytes: 2L * 1024 * 1024 * 1024,
        MaxEntries: 10_000,
        MaxEntryBytes: 512L * 1024 * 1024,
        MaxCompressionRatio: 100,
        MaxXmlDepth: 64);

    /// <summary>
    /// Ensures: each field = min(requested field, <see cref="HardMaximum"/> field); a value &lt;= 0 becomes the hard maximum.
    /// </summary>
    public static ImportLimits Clamp(ImportLimits requested) =>
        throw new NotImplementedException("Skeleton stub: import limit clamping (IMP-037).");
}
