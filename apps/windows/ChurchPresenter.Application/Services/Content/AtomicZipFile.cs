using System.IO.Compression;

namespace ChurchPresenter.Services.Content;

/// <summary>
/// The one atomic ZIP writer for <c>.cplibrary</c>, <c>.cpplaylist</c>, and <c>.cpsupport</c> export
/// (cplibrary REQ-011, cpplaylist REQ-012, cpsupport REQ-010). See I63. Gap: C302.
/// </summary>
internal static class AtomicZipFile
{
    /// <summary>
    /// Requires: <paramref name="destinationPath"/> is absolute.
    /// Ensures: <paramref name="write"/> fills a temp file <c>.{name}.{guid}.tmp</c> in the destination directory, then the temp
    /// replaces the destination in one step; when <paramref name="write"/> throws or is cancelled, the old destination is
    /// byte-identical (or still absent) and the temp is deleted.
    /// </summary>
    public static Task WriteAsync(string destinationPath, Func<ZipArchive, Task> write, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: AtomicZipFile.WriteAsync.");
}
