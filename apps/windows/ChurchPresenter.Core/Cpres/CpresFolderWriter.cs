using System.Text;

using ChurchPresenter.Core.Resources;

namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Writes presentation documents as folders using an atomic directory swap.
/// </summary>
public static class CpresFolderWriter
{
    /// <summary>
    /// Atomically saves a presentation folder: writes to a sibling <c>.saving</c> directory, then replaces the destination.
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

        try
        {
            Directory.CreateDirectory(temp);
            WriteFolderContents(temp, existingFolderPath, state);

            if (Directory.Exists(full))
                Directory.Delete(full, recursive: true);

            Directory.Move(temp, full);
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                try { Directory.Delete(temp, recursive: true); } catch { /* best effort */ }
            }
        }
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
