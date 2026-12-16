using System.Text;

using ChurchPresenter.Core.Resources;

namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Writes presentation documents as folders using an atomic directory swap.
/// </summary>
public static class CpresFolderWriter
{
    /// <summary>
    /// Atomically saves a presentation folder: writes to a sibling <c>.saving</c> directory, then swaps it in.
    /// This is the daily-store write path (<c>Presentations/{title}/manifest.json, slides.json, arrangement.json</c>).
    /// Requires: <paramref name="folderPath"/> is the presentation folder; every media/font <c>BundlePath</c> and theme
    /// <c>FileName</c> is untrusted until it passes <see cref="CpresPathGuard.ResolveUnderRoot"/>.
    /// Ensures: a read-only file in the old folder fails the save with <see cref="UnauthorizedAccessException"/> before anything
    /// is written. A throw anywhere leaves every old file byte-identical and removes the temp. The old folder is renamed to a
    /// hidden <c>.{name}.{guid}.old</c> sibling, the new folder is moved in, and only then is the old one deleted, so the old
    /// folder is never deleted before the new one is in place (C303 for folders). A successful save is visible to the next
    /// <see cref="CpresFolderReader.Open"/>. See I63, I67.
    /// Ensures (target): no file is written outside the temp folder (zip-slip, I64); JSON is UTF-8 without BOM. Gap: C300, C308.
    /// </summary>
    public static void Save(string folderPath, BundleSaveState state)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            throw new CpresException(ErrorMessageResources.PathRequired);

        ArgumentNullException.ThrowIfNull(state);

        var full = Path.GetFullPath(folderPath);
        var parent = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(parent))
            throw new CpresException(ErrorMessageResources.InvalidPath);

        var folderName = Path.GetFileName(full);
        var temp = Path.Combine(parent, $".{folderName}.{Guid.NewGuid():N}.saving");
        var existingFolderPath = Directory.Exists(full) ? full : null;
        if (existingFolderPath is not null)
            ThrowIfAnyReadOnly(existingFolderPath);

        try
        {
            Directory.CreateDirectory(temp);
            WriteFolderContents(temp, existingFolderPath, state);
            SwapIn(temp, full, Path.Combine(parent, $".{folderName}.{Guid.NewGuid():N}.old"));
        }
        finally
        {
            TryDeleteDirectory(temp);
        }
    }

    // A read-only file is the owner's "do not change this"; it also used to stop the old folder's delete halfway.
    private static void ThrowIfAnyReadOnly(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            if (File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly))
                throw new UnauthorizedAccessException($"Access to the path '{Path.GetFileName(file)}' is denied. The file is read-only.");
        }
    }

    // Rename, move, then delete: a folder rename fails as a whole (for example when a file is open), so a failure before the
    // new folder is in place puts the old folder back unchanged.
    private static void SwapIn(string temp, string full, string backup)
    {
        if (!Directory.Exists(full))
        {
            Directory.Move(temp, full);
            return;
        }

        Directory.Move(full, backup);
        try
        {
            Directory.Move(temp, full);
        }
        catch
        {
            Directory.Move(backup, full);
            throw;
        }

        TryDeleteDirectory(backup);
    }

    private static void TryDeleteDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;

        try { Directory.Delete(path, recursive: true); } catch { /* best effort */ }
    }

    private static void WriteFolderContents(string folderPath, string? existingFolderPath, BundleSaveState state)
    {
        File.WriteAllText(CpresStoragePaths.GetManifestPath(folderPath), state.ManifestJson, Encoding.UTF8);
        File.WriteAllText(CpresStoragePaths.GetSlidesPath(folderPath), state.SlidesJson, Encoding.UTF8);
        File.WriteAllText(CpresStoragePaths.GetArrangementPath(folderPath), state.ArrangementJson, Encoding.UTF8);

        foreach (var theme in state.Themes)
        {
            var relative = theme.FileName.Replace('\\', '/');
            var destination = Path.Combine(folderPath, relative.Replace('/', Path.DirectorySeparatorChar));
            var themeParent = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(themeParent))
                Directory.CreateDirectory(themeParent);

            File.WriteAllText(destination, theme.Content, Encoding.UTF8);
        }

        foreach (var media in state.Media)
        {
            var data = CpresBundleWriter.ResolveSourceBytes(existingFolderPath, media.SourcePath, media.BundlePath);
            WriteBinary(folderPath, media.BundlePath, data);
        }

        foreach (var font in state.Fonts)
        {
            var data = CpresBundleWriter.ResolveSourceBytes(existingFolderPath, font.SourcePath, font.BundlePath);
            WriteBinary(folderPath, font.BundlePath, data);
        }
    }

    // HIGH PRIORITY (C300): relativePath comes from an untrusted manifest. "../x" escapes folderPath here.
    // The target is CpresPathGuard.ResolveUnderRoot before the write. Theme FileName values have the same gap.
    private static void WriteBinary(string folderPath, string relativePath, byte[] data)
    {
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        var destination = Path.Combine(folderPath, normalized.Replace('/', Path.DirectorySeparatorChar));
        var parent = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        File.WriteAllBytes(destination, data);
    }
}
