using ChurchPresenter.Core.Cpres;

namespace ChurchPresenter.Services.Content;

/// <summary>
/// Shared helpers for presentation folders and legacy <c>.cpres</c> archives.
/// </summary>
public static class PresentationStorageUtilities
{
    /// <summary>Returns <c>true</c> when presentation storage exists at <paramref name="path"/>.</summary>
    public static bool Exists(string path) => CpresStoragePaths.IsPresentationStorage(path);

    /// <summary>Deletes a presentation folder or archive.</summary>
    public static void Delete(string path)
    {
        if (Directory.Exists(path))
            Directory.Delete(path, recursive: true);
        else if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>Copies a presentation folder recursively.</summary>
    public static void CopyFolder(string sourceFolder, string destinationFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolder);

        Directory.CreateDirectory(destinationFolder);
        foreach (var directory in Directory.EnumerateDirectories(sourceFolder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceFolder, directory);
            Directory.CreateDirectory(Path.Combine(destinationFolder, relative));
        }

        foreach (var file in Directory.EnumerateFiles(sourceFolder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceFolder, file);
            var destination = Path.Combine(destinationFolder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    /// <summary>Gets the newest write time for a presentation folder or archive.</summary>
    public static DateTime GetLastWriteTimeUtc(string path)
    {
        if (CpresStoragePaths.IsFolderDocument(path))
        {
            var manifest = CpresStoragePaths.GetManifestPath(path);
            if (File.Exists(manifest))
                return File.GetLastWriteTimeUtc(manifest);

            return Directory.GetLastWriteTimeUtc(path);
        }

        return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
    }

    /// <summary>Gets the display title segment from a presentation storage path.</summary>
    public static string GetDisplayName(string path)
    {
        if (CpresStoragePaths.IsArchivePath(path))
            return Path.GetFileNameWithoutExtension(path);

        return Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
    }
}
