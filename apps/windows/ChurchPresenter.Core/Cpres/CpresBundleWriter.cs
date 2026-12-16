using System.IO.Compression;
using System.Text;

using ChurchPresenter.Core.Resources;

namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Writes <c>.cpres</c> bundles using an atomic replace pattern (temp file then move).
/// </summary>
public static class CpresBundleWriter
{
    /// <summary>
    /// Atomically saves a bundle: writes a temporary zip in the target directory, then replaces the destination file.
    /// Requires: non-empty path; every media/font <c>BundlePath</c> is archive-relative with forward slashes.
    /// Ensures: the temp file <c>.{name}.{guid}.tmp</c> is in the destination directory (same volume); a throw while the temp
    /// is written leaves the old destination byte-identical and removes the temp; entry names use forward slashes; JSON is
    /// UTF-8 without BOM. See I63.
    /// Ensures (target): the swap is one <c>File.Replace</c>/<c>File.Move(overwrite)</c> so no moment exists with no file;
    /// an unresolved binary source fails the save (never a 0-byte entry); inventory rows get <c>sha256</c> and <c>byteSize</c>.
    /// Gap: C303, C307.
    /// </summary>
    /// <param name="path">Destination path for the <c>.cpres</c> file.</param>
    /// <param name="state">JSON fragments and binary references to embed.</param>
    /// <exception cref="CpresException">Thrown when the path is invalid.</exception>
    public static void Save(string path, BundleSaveState state)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new CpresException(ErrorMessageResources.PathRequired);

        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(parent))
            throw new CpresException(ErrorMessageResources.InvalidPath);

        Directory.CreateDirectory(parent);
        var temp = Path.Combine(parent, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        var existingBundlePath = File.Exists(full) ? full : null;

        try
        {
            WriteZipToPath(temp, existingBundlePath, state);
            if (File.Exists(full))
                File.Delete(full);
            File.Move(temp, full);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { /* best effort */ }
            }
        }
    }

    private static void WriteZipToPath(string tempPath, string? existingBundlePath, BundleSaveState state)
    {
        using var fs = File.Create(tempPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);

        WriteString(zip, "manifest.json", state.ManifestJson);
        WriteString(zip, "slides.json", state.SlidesJson);
        WriteString(zip, "arrangement.json", state.ArrangementJson);

        foreach (var theme in state.Themes)
            WriteString(zip, theme.FileName.Replace('\\', '/'), theme.Content);

        foreach (var m in state.Media)
        {
            var data = ResolveSourceBytes(existingBundlePath, m.SourcePath, m.BundlePath);
            WriteBytes(zip, m.BundlePath.Replace('\\', '/'), data);
        }

        foreach (var f in state.Fonts)
        {
            var data = ResolveSourceBytes(existingBundlePath, f.SourcePath, f.BundlePath);
            WriteBytes(zip, f.BundlePath.Replace('\\', '/'), data);
        }
    }

    /// <summary>
    /// Ensures: <c>bundle:</c> reads from the existing archive, <c>folder:</c> from the existing folder, else the bundle path inside
    /// the existing storage, else the disk path. Today it returns an empty array when nothing resolves. Gap: C307.
    /// </summary>
    internal static byte[] ResolveSourceBytes(string? existingStoragePath, string sourcePath, string? bundlePath = null)
    {
        if (sourcePath.StartsWith(CpresStoragePaths.BundlePrefix, StringComparison.Ordinal))
        {
            var inner = sourcePath[CpresStoragePaths.BundlePrefix.Length..];
            if (string.IsNullOrEmpty(existingStoragePath) || !File.Exists(existingStoragePath))
                return Array.Empty<byte>();
            return CpresBundleReader.ReadMediaFromBundle(existingStoragePath, inner);
        }

        if (sourcePath.StartsWith(CpresStoragePaths.FolderPrefix, StringComparison.Ordinal))
        {
            var inner = sourcePath[CpresStoragePaths.FolderPrefix.Length..];
            if (string.IsNullOrEmpty(existingStoragePath) || !Directory.Exists(existingStoragePath))
                return Array.Empty<byte>();
            return CpresFolderReader.ReadMediaFromFolder(existingStoragePath, inner);
        }

        if (!string.IsNullOrEmpty(existingStoragePath))
        {
            if (Directory.Exists(existingStoragePath) && !string.IsNullOrWhiteSpace(bundlePath))
            {
                try
                {
                    return CpresFolderReader.ReadMediaFromFolder(existingStoragePath, bundlePath);
                }
                catch (CpresException)
                {
                    // Fall through to disk path resolution.
                }
            }

            if (File.Exists(existingStoragePath) && !string.IsNullOrWhiteSpace(bundlePath))
            {
                try
                {
                    return CpresBundleReader.ReadMediaFromBundle(existingStoragePath, bundlePath);
                }
                catch (CpresException)
                {
                    // Fall through to disk path resolution.
                }
            }
        }

        return File.Exists(sourcePath) ? File.ReadAllBytes(sourcePath) : Array.Empty<byte>();
    }

    private static void WriteString(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var s = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        s.Write(bytes);
    }

    private static void WriteBytes(ZipArchive zip, string entryName, byte[] content)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var s = entry.Open();
        s.Write(content);
    }
}