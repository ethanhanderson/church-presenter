using System.Text;

using ChurchPresenter.Core.Resources;

namespace ChurchPresenter.Core.Cpres;

/// <summary>
/// Reads presentation documents stored as folders of JSON and optional binaries.
/// </summary>
public static class CpresFolderReader
{
    /// <summary>
    /// Opens a presentation folder and parses required JSON entries and theme files.
    /// </summary>
    /// <param name="folderPath">Absolute path to the presentation folder.</param>
    /// <returns>Parsed manifest, slides, arrangement, and theme file contents.</returns>
    public static ParsedBundle Open(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            throw new CpresException(ErrorMessageResources.PathRequired);

        var full = Path.GetFullPath(folderPath);
        if (!Directory.Exists(full))
            throw new CpresException(ErrorMessageResources.InvalidPath);

        var manifestPath = CpresStoragePaths.GetManifestPath(full);
        var slidesPath = CpresStoragePaths.GetSlidesPath(full);
        var arrangementPath = CpresStoragePaths.GetArrangementPath(full);

        if (!File.Exists(manifestPath) || !File.Exists(slidesPath) || !File.Exists(arrangementPath))
            throw new CpresException(ErrorMessageResources.MissingBundleFile("manifest.json, slides.json, or arrangement.json"));

        var manifest = File.ReadAllText(manifestPath, Encoding.UTF8);
        var slides = File.ReadAllText(slidesPath, Encoding.UTF8);
        var arrangement = File.ReadAllText(arrangementPath, Encoding.UTF8);

        CpresBundleReader.ValidateManifest(manifest);

        var themes = new List<ThemeFileEntry>();
        var themesDirectory = Path.Combine(full, "themes");
        if (Directory.Exists(themesDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(themesDirectory, "*.json", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(full, file).Replace('\\', '/');
                themes.Add(new ThemeFileEntry
                {
                    FileName = relative,
                    Content = File.ReadAllText(file, Encoding.UTF8),
                });
            }
        }

        return new ParsedBundle
        {
            ManifestJson = manifest,
            SlidesJson = slides,
            ArrangementJson = arrangement,
            Themes = themes,
        };
    }

    /// <summary>
    /// Reads a binary file from a presentation folder.
    /// </summary>
    public static byte[] ReadMediaFromFolder(string folderPath, string relativePath)
    {
        var full = Path.GetFullPath(folderPath);
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        var candidate = Path.GetFullPath(Path.Combine(full, normalized.Replace('/', Path.DirectorySeparatorChar)));

        if (!candidate.StartsWith(full, StringComparison.OrdinalIgnoreCase))
            throw new CpresException(ErrorMessageResources.MissingBundleFile(relativePath));

        if (!File.Exists(candidate))
            throw new CpresException(ErrorMessageResources.MissingBundleFile(relativePath));

        return File.ReadAllBytes(candidate);
    }
}
