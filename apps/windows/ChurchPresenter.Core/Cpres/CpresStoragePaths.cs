namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Path conventions for presentation documents stored as folders or <c>.cpres</c> ZIP archives.
/// </summary>
public static class CpresStoragePaths
{
    /// <summary>Manifest file name inside a presentation folder.</summary>
    public const string ManifestFileName = "manifest.json";

    /// <summary>Slides file name inside a presentation folder.</summary>
    public const string SlidesFileName = "slides.json";

    /// <summary>Arrangement file name inside a presentation folder.</summary>
    public const string ArrangementFileName = "arrangement.json";

    /// <summary>Prefix for media paths resolved inside an on-disk presentation folder.</summary>
    public const string FolderPrefix = "folder:";

    /// <summary>Prefix for media paths resolved inside a <c>.cpres</c> archive.</summary>
    public const string BundlePrefix = "bundle:";

    /// <summary>Returns <c>true</c> when <paramref name="path"/> is a <c>.cpres</c> file path.</summary>
    public static bool IsArchivePath(string path) =>
        path.EndsWith(".cpres", StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns <c>true</c> when <paramref name="path"/> is a presentation folder with a manifest.</summary>
    public static bool IsFolderDocument(string path) =>
        Directory.Exists(path) && File.Exists(Path.Combine(path, ManifestFileName));

    /// <summary>Returns <c>true</c> when <paramref name="path"/> refers to readable presentation storage.</summary>
    public static bool IsPresentationStorage(string path) =>
        (IsArchivePath(path) && File.Exists(path)) || IsFolderDocument(path);

    /// <summary>Gets the manifest path for a presentation folder.</summary>
    public static string GetManifestPath(string folderPath) =>
        Path.Combine(folderPath, ManifestFileName);

    /// <summary>Gets the slides path for a presentation folder.</summary>
    public static string GetSlidesPath(string folderPath) =>
        Path.Combine(folderPath, SlidesFileName);

    /// <summary>Gets the arrangement path for a presentation folder.</summary>
    public static string GetArrangementPath(string folderPath) =>
        Path.Combine(folderPath, ArrangementFileName);

    /// <summary>Returns <c>true</c> when a watcher event path should be ignored.</summary>
    public static bool IsTransientPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;

        var name = Path.GetFileName(path);
        if (string.IsNullOrEmpty(name))
            return false;

        return name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".saving", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(".", StringComparison.Ordinal);
    }
}
