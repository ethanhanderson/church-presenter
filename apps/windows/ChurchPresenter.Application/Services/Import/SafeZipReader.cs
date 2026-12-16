namespace ChurchPresenter.Services.Import;

/// <summary>
/// Central-directory view of an untrusted archive, read without inflating entries (I §6 performance, IMP-051).
/// </summary>
public sealed record SafeZipEntryInfo(string EntryPath, long CompressedBytes, long? DeclaredUncompressedBytes, bool IsDirectory);

/// <summary>
/// Files extracted for one source. Every path is under <see cref="ExtractRoot"/> (I93).
/// </summary>
/// <param name="ExtractRoot">Canonical, unique temp folder under the app cache for this source (IMP-039).</param>
/// <param name="Files">Relative entry path -> full canonical path under <paramref name="ExtractRoot"/>.</param>
public sealed record SafeExtractResult(string ExtractRoot, IReadOnlyDictionary<string, string> Files);

/// <summary>
/// The only zip reader for foreign import (IMP-036..039, IMP-041). See I93.
/// </summary>
public interface ISafeZipReader
{
    /// <summary>
    /// Ensures: lists entries from the central directory only; writes nothing.
    /// Ensures: entry count or declared size above <paramref name="limits"/> reports <c>ArchiveLimit</c> and returns an empty list.
    /// </summary>
    Task<IReadOnlyList<SafeZipEntryInfo>> ListAsync(string archivePath, ImportLimits limits, ImportReport report, CancellationToken ct);

    /// <summary>
    /// Requires: <paramref name="limits"/> is already clamped (<see cref="ImportLimits.Clamp"/>).
    /// Ensures: each entry path is canonicalized; <c>..</c>, rooted, drive-letter, or escaping entries report <c>ZipSlip</c> and are never written.
    /// Ensures: symlink entries and zips nested beyond one known inner level report <c>NestedZip</c>/<c>ArchiveLimit</c> and are skipped.
    /// Ensures: <c>.exe</c>, <c>.dll</c>, <c>.ps1</c>, <c>.bat</c> (by type sniff, not only name) report <c>BlockedFileType</c>; other entries still extract.
    /// Ensures: passing any size, count, or ratio cap extracts nothing for the source and reports <c>ArchiveLimit</c>.
    /// Ensures: on cancel or any fault the extract root is deleted before the call returns or throws.
    /// </summary>
    Task<SafeExtractResult> ExtractAsync(string archivePath, ImportLimits limits, ImportReport report, CancellationToken ct);

    /// <summary>
    /// Ensures: true only when the canonical form of <paramref name="entryPath"/> joined to <paramref name="extractRoot"/> stays under it. Pure.
    /// </summary>
    bool IsSafeEntryPath(string extractRoot, string entryPath);
}
