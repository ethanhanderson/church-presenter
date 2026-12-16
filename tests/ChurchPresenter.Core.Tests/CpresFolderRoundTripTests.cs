using ChurchPresenter.Core.Cpres;

namespace ChurchPresenter.Core.Tests;

/// <summary>
/// Validates presentation folder round-trip and archive unpack/pack behavior.
/// </summary>
[TestClass]
public sealed class CpresFolderRoundTripTests
{
    [TestMethod]
    public void Folder_save_and_open_round_trip_preserves_json_entries()
    {
        var dir = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(dir, "Welcome");

        var state = CreateSampleState();
        CpresFolderWriter.Save(folder, state);
        var parsed = CpresFolderReader.Open(folder);

        Assert.AreEqual(state.ManifestJson, parsed.ManifestJson);
        Assert.AreEqual(state.SlidesJson, parsed.SlidesJson);
        Assert.AreEqual(state.ArrangementJson, parsed.ArrangementJson);
    }

    [TestMethod]
    public void Unpack_archive_to_folder_then_export_matches_graph()
    {
        var dir = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var archivePath = Path.Combine(dir, "source.cpres");
        var folderPath = Path.Combine(dir, "source");
        var exportedPath = Path.Combine(dir, "exported.cpres");

        var state = CreateSampleState();
        CpresBundleWriter.Save(archivePath, state);
        CpresStorage.UnpackArchiveToFolder(archivePath, folderPath);

        Assert.IsTrue(CpresStoragePaths.IsFolderDocument(folderPath));
        CpresBundleExporter.Export(folderPath, exportedPath, new CpresBundleExportOptions());

        var fromFolder = CpresFolderReader.Open(folderPath);
        var fromExport = CpresBundleReader.Open(exportedPath);
        Assert.Contains("\"presentationId\":\"pid\"", fromExport.ManifestJson);
        Assert.AreEqual(fromFolder.SlidesJson, fromExport.SlidesJson);
        Assert.AreEqual(fromFolder.ArrangementJson, fromExport.ArrangementJson);
    }

    private static BundleSaveState CreateSampleState() =>
        new()
        {
            ManifestJson = """{"formatVersion":"1.0.0","presentationId":"pid","title":"T","createdAt":"2025-01-01T00:00:00.000Z","updatedAt":"2025-01-01T00:00:00.000Z","media":[],"fonts":[]}""",
            SlidesJson = """[]""",
            ArrangementJson = """{"order":[],"sections":[]}""",
            Themes = Array.Empty<ThemeFileEntry>(),
            Media = Array.Empty<MediaFileRef>(),
            Fonts = Array.Empty<FontFileRef>(),
        };
}
