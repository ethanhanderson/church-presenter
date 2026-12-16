using System.IO.Compression;
using System.Text;

using ChurchPresenter.Core.Cpres;

namespace ChurchPresenter.Core.Tests;

/// <summary>Temp folders and hand-built archives for the Core skeleton tests. Real file system, no mocks.</summary>
internal static class CpresTestFiles
{
    public const string MinimalManifest =
        """{"formatVersion":"1.0.0","presentationId":"pid","title":"T","media":[],"fonts":[]}""";

    public static string NewTempDirectory()
    {
        var dir = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static BundleSaveState State(
        string manifest = MinimalManifest,
        IReadOnlyList<MediaFileRef>? media = null,
        IReadOnlyList<ThemeFileEntry>? themes = null) => new()
        {
            ManifestJson = manifest,
            SlidesJson = "[]",
            ArrangementJson = """{"order":[],"sections":[]}""",
            Themes = themes ?? Array.Empty<ThemeFileEntry>(),
            Media = media ?? Array.Empty<MediaFileRef>(),
            Fonts = Array.Empty<FontFileRef>(),
        };

    /// <summary>Writes a ZIP with the exact entry names given, so a test can plant hostile names.</summary>
    public static string WriteRawArchive(string directory, string fileName, IReadOnlyDictionary<string, string> entries)
    {
        var path = Path.Combine(directory, fileName);
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            var entry = zip.CreateEntry(name);
            using var s = entry.Open();
            s.Write(Encoding.UTF8.GetBytes(content));
        }

        return path;
    }

    public static Dictionary<string, string> RequiredEntries(string manifest = MinimalManifest) => new()
    {
        ["manifest.json"] = manifest,
        ["slides.json"] = "[]",
        ["arrangement.json"] = """{"order":[],"sections":[]}""",
    };
}
