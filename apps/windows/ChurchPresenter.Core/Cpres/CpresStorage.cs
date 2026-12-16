namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Unified open/save entry points for presentation folders and <c>.cpres</c> ZIP archives.
/// </summary>
public static class CpresStorage
{
    /// <summary>Opens a presentation from a folder or <c>.cpres</c> archive.</summary>
    public static ParsedBundle Open(string path)
    {
        if (CpresStoragePaths.IsFolderDocument(path))
            return CpresFolderReader.Open(path);

        if (CpresStoragePaths.IsArchivePath(path) && File.Exists(path))
            return CpresBundleReader.Open(path);

        throw new CpresException(ChurchPresenter.Core.Resources.ErrorMessageResources.InvalidPath);
    }

    /// <summary>
    /// Saves a presentation to a folder or <c>.cpres</c> archive based on <paramref name="path"/>.
    /// </summary>
    public static void Save(string path, BundleSaveState state)
    {
        if (CpresStoragePaths.IsArchivePath(path))
        {
            CpresBundleWriter.Save(path, state);
            return;
        }

        CpresFolderWriter.Save(path, state);
    }

    /// <summary>
    /// Unpacks a <c>.cpres</c> archive into a presentation folder (package import path).
    /// Requires: <paramref name="archivePath"/> is an untrusted archive.
    /// Ensures: the folder holds the same manifest, slides, arrangement, themes, and the binaries named by the inventory.
    /// Ensures (target): an entry or inventory path that is rooted or has <c>..</c> throws <see cref="CpresException"/> and writes
    /// nothing outside <paramref name="folderPath"/>. See I64. Gap: C300.
    /// </summary>
    public static void UnpackArchiveToFolder(string archivePath, string folderPath)
    {
        var parsed = CpresBundleReader.Open(archivePath);
        var mediaRefs = ParseInventory(parsed.ManifestJson, "media");
        var fontRefs = ParseInventory(parsed.ManifestJson, "fonts");

        var saveState = new BundleSaveState
        {
            ManifestJson = parsed.ManifestJson,
            SlidesJson = parsed.SlidesJson,
            ArrangementJson = parsed.ArrangementJson,
            Themes = parsed.Themes,
            Media = mediaRefs.Select(entry => new MediaFileRef
            {
                Id = entry.Id,
                SourcePath = $"{CpresStoragePaths.BundlePrefix}{entry.Path}",
                BundlePath = entry.Path,
            }).ToList(),
            Fonts = fontRefs.Select(entry => new FontFileRef
            {
                Id = entry.Id,
                SourcePath = $"{CpresStoragePaths.BundlePrefix}{entry.Path}",
                BundlePath = entry.Path,
            }).ToList(),
        };

        CpresFolderWriter.Save(folderPath, saveState);

        // Rewrite source paths to folder-relative after bytes were copied out of the archive.
        var folderState = new BundleSaveState
        {
            ManifestJson = saveState.ManifestJson,
            SlidesJson = saveState.SlidesJson,
            ArrangementJson = saveState.ArrangementJson,
            Themes = saveState.Themes,
            Media = mediaRefs.Select(entry => new MediaFileRef
            {
                Id = entry.Id,
                SourcePath = $"{CpresStoragePaths.FolderPrefix}{entry.Path}",
                BundlePath = entry.Path,
            }).ToList(),
            Fonts = fontRefs.Select(entry => new FontFileRef
            {
                Id = entry.Id,
                SourcePath = $"{CpresStoragePaths.FolderPrefix}{entry.Path}",
                BundlePath = entry.Path,
            }).ToList(),
        };

        CpresFolderWriter.Save(folderPath, folderState);
    }

    private static IEnumerable<(string Id, string Path)> ParseInventory(string manifestJson, string propertyName)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(manifestJson);
        if (!doc.RootElement.TryGetProperty(propertyName, out var entries) || entries.ValueKind != System.Text.Json.JsonValueKind.Array)
            yield break;

        foreach (var entry in entries.EnumerateArray())
        {
            if (!entry.TryGetProperty("id", out var idElement) || idElement.ValueKind != System.Text.Json.JsonValueKind.String)
                continue;

            if (!entry.TryGetProperty("path", out var pathElement) || pathElement.ValueKind != System.Text.Json.JsonValueKind.String)
                continue;

            var path = pathElement.GetString();
            if (string.IsNullOrWhiteSpace(path))
                continue;

            yield return (idElement.GetString()!, path.Replace('\\', '/'));
        }
    }
}
