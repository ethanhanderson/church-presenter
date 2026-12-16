using System.Security.Cryptography;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>
/// Walks a content root and hashes the synced files (SHA-256, streamed). Hashes are cached per instance by (length, last-write time UTC).
/// An online-only placeholder is never opened, so it is never downloaded.
/// </summary>
internal sealed class LocalSnapshotScanner : ILocalSnapshotScanner
{
    private static readonly string[] ReservedFirstSegments = ["MachineState", ".cloud-trash"];

    private readonly Dictionary<string, CachedHash> _cache = new(StringComparer.OrdinalIgnoreCase);

    private sealed record CachedHash(long Length, DateTime LastWriteUtc, string Sha256);

    /// <summary>How many files this instance has hashed from disk (not from the cache). For tests.</summary>
    internal int HashComputations { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<SyncPath, FileStamp>> ScanAsync(string contentRoot, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(contentRoot))
            throw new DirectoryNotFoundException($"The content root '{contentRoot}' does not exist.");

        return Task.Run(() => Scan(contentRoot, cancellationToken), cancellationToken);
    }

    private IReadOnlyDictionary<SyncPath, FileStamp> Scan(string contentRoot, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(contentRoot);
        var result = new Dictionary<SyncPath, FileStamp>();
        foreach (var file in EnumerateCandidateFiles(root))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stamp = TryStamp(root, file);
            if (stamp is not null)
                result[stamp.Path] = stamp;
        }

        return result;
    }

    private static IEnumerable<string> EnumerateCandidateFiles(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var file in SafeEnumerate(directory, files: true))
                yield return file;

            foreach (var child in SafeEnumerate(directory, files: false))
            {
                if (!IsReservedTopLevel(root, directory, child))
                    pending.Push(child);
            }
        }
    }

    private static List<string> SafeEnumerate(string directory, bool files)
    {
        try
        {
            return files ? Directory.EnumerateFiles(directory).ToList() : Directory.EnumerateDirectories(directory).ToList();
        }
        catch (DirectoryNotFoundException)
        {
            return []; // the folder went away during the scan: its files are gone
        }
        // Any other failure (access denied, I/O error) is not "no files": it would look like a delete and commit tombstones. The scan fails instead.
    }

    private static bool IsReservedTopLevel(string root, string parent, string child) =>
        string.Equals(parent, root, StringComparison.OrdinalIgnoreCase)
        && ReservedFirstSegments.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase);

    private FileStamp? TryStamp(string root, string file)
    {
        var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
        var path = TryParseSynced(relative);
        if (path is null || CloudStorageFolderInspector.IsOnlineOnlyPlaceholder(file))
            return null;

        try
        {
            return HashFile(file, path.Value);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static SyncPath? TryParseSynced(string relative)
    {
        var firstSegment = relative.Split('/')[0];
        if (ReservedFirstSegments.Contains(firstSegment, StringComparer.OrdinalIgnoreCase))
            return null;

        try
        {
            var path = SyncPath.Parse(relative);
            return SyncScope.IsSynced(path) ? path : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private FileStamp? HashFile(string file, SyncPath path)
    {
        var info = new FileInfo(file);
        var length = info.Length;
        var written = info.LastWriteTimeUtc;
        if (_cache.TryGetValue(file, out var cached) && cached.Length == length && cached.LastWriteUtc == written)
            return new FileStamp(path, cached.Sha256, length);

        var hash = ComputeSha256(file);
        HashComputations++;
        info.Refresh();
        if (info.Length != length || info.LastWriteTimeUtc != written)
            return null;

        _cache[file] = new CachedHash(length, written, hash);
        return new FileStamp(path, hash, length);
    }

    private static string ComputeSha256(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
