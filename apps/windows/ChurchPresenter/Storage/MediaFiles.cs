using System.Buffers;
using System.Security.Cryptography;

namespace ChurchPresenter.Storage;

/// <summary>
/// Every change that the media store makes on the disk goes through here. Tests replace it to stop the app before or after
/// each one of them.
/// </summary>
public class MediaFiles
{
    public virtual bool Exists(string file) => File.Exists(file);

    public virtual void Move(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(from, to); // Never overwrites: a file already there throws.
    }

    public virtual void Delete(string file)
    {
        if (!File.Exists(file)) return;
        // A read-only file from a camera card copies as read-only, and Windows refuses to delete it.
        if (File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(file, FileAttributes.Normal);
        File.Delete(file);
    }

    /// <summary>Copies a file in and returns the hash of the bytes written. Ensures: the copy is on the disk before this returns.</summary>
    public virtual (string Sha256, long Bytes) Copy(string from, string to, IProgress<double>? progress, CancellationToken cancel)
    {
        using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        return Copy(source, source.Length, to, progress, cancel);
    }

    /// <summary>The same for a file inside a package. Throws when there are more bytes than the package says, so that it cannot fill the disk.</summary>
    public virtual (string Sha256, long Bytes) Copy(Stream source, long length, string to, IProgress<double>? progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        using var target = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(1 << 20);
        try
        {
            long done = 0, all = Math.Max(1, length);
            for (int n; (n = source.Read(buffer)) > 0;)
            {
                cancel.ThrowIfCancellationRequested();
                if (done + n > length) throw new InvalidDataException("The file is longer than it says.");
                hash.AppendData(buffer, 0, n);
                target.Write(buffer, 0, n);
                done += n;
                progress?.Report((double)done / all);
            }
            target.Flush(true);
            return (Convert.ToHexStringLower(hash.GetHashAndReset()), done);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    public static string Hash(string file)
    {
        using var f = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(f));
    }
}
