using System.Globalization;
using System.Security.Cryptography;

using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>File operations of the engine: hashing, atomic replace, and the recoverable delete (I138).</summary>
internal static class LocalFiles
{
    public const string TrashFolder = ".cloud-trash";

    public static string FullPath(string root, SyncPath path) =>
        Path.Combine(root, path.Value!.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The sha256 of the file now, or null when it is missing or locked.</summary>
    public static async Task<string?> TryHashAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
            return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>True when the file on disk still matches the scan (<paramref name="expected"/> null means: still absent).</summary>
    public static async Task<bool> IsUnchangedAsync(string root, SyncPath path, FileStamp? expected, CancellationToken cancellationToken)
    {
        var file = FullPath(root, path);
        if (expected is null)
            return !File.Exists(file);

        var now = await TryHashAsync(file, cancellationToken).ConfigureAwait(false);
        return string.Equals(now, expected.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Downloads to a temp file in the target folder and checks the sha256. Returns the temp path, or null on a mismatch (nothing left behind).</summary>
    public static async Task<string?> FetchVerifiedAsync(ICloudFileApi files, Guid workspaceId, string root, SyncPath path, string sha256, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(FullPath(root, path))!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, "~" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                await files.DownloadBlobAsync(workspaceId, sha256, stream, cancellationToken).ConfigureAwait(false);

            var actual = await TryHashAsync(temp, cancellationToken).ConfigureAwait(false);
            if (string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
                return temp;
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        TryDelete(temp);
        return null;
    }

    /// <summary>The one atomic step: move the verified temp file over the target.</summary>
    public static void Replace(string temp, string target) => File.Move(temp, target, overwrite: true);

    public static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temp name never syncs (SyncScope); the next download uses a new name.
        }
    }

    /// <summary>Moves the file to <c>.cloud-trash/&lt;timestamp&gt;/&lt;path&gt;</c> and removes emptied parent folders.</summary>
    public static void MoveToTrash(string root, SyncPath path, DateTimeOffset now)
    {
        var source = FullPath(root, path);
        if (!File.Exists(source))
            return;

        var stamp = now.UtcDateTime.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var target = Path.Combine(root, TrashFolder, stamp, path.Value!.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(target))
            target += "." + Guid.NewGuid().ToString("N")[..8];

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(source, target);
        RemoveEmptyParents(root, Path.GetDirectoryName(source)!);
    }

    private static void RemoveEmptyParents(string root, string directory)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var current = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
        while (current.Length > rootFull.Length && current.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
               && Directory.Exists(current) && !Directory.EnumerateFileSystemEntries(current).Any())
        {
            Directory.Delete(current);
            current = Path.GetDirectoryName(current)!;
        }
    }
}
