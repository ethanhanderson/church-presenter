using System.IO.Compression;

using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class CollectionPackageServiceTests
{
    [TestMethod]
    public async Task ExportLibraryAsync_and_ImportLibraryAsync_roundtrip_presentations()
    {
        var sourceRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var packagePath = Path.Combine(Path.GetTempPath(), "church-presenter-tests", $"{Guid.NewGuid():N}.cplibrary");
        var sourcePaths = TestContentPaths.Create(sourceRoot);
        await sourcePaths.EnsureDocumentsLayoutAsync();

        var alphaPath = TestPresentationBundles.WriteBundle(sourcePaths.GetPresentationsDirectory(), "alpha.cpres", "Alpha");
        var betaPath = TestPresentationBundles.WriteBundle(sourcePaths.GetPresentationsDirectory(), "beta.cpres", "Beta");
        var sourceCatalog = CreateCatalog(sourcePaths);
        await sourceCatalog.LoadAsync();
        sourceCatalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Seasonal",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourcePaths.ToContentRelativePath(alphaPath), Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = sourcePaths.ToContentRelativePath(betaPath), Title = "Beta", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        await sourceCatalog.SaveAsync();

        var exporter = CreatePackageService(sourcePaths, sourceCatalog);
        await exporter.ExportLibraryAsync(sourceCatalog.Catalog.Libraries.Single(l => l.Name == "Seasonal").Id, packagePath);

        using (var archive = ZipFile.OpenRead(packagePath))
        {
            Assert.IsNotNull(archive.GetEntry("manifest.json"));
            Assert.IsNotNull(archive.GetEntry("library.json"));
            Assert.Contains(entry => entry.FullName == "Presentations/Alpha.cpres", archive.Entries);
            Assert.Contains(entry => entry.FullName == "Presentations/Beta.cpres", archive.Entries);
        }

        var importRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var importPaths = TestContentPaths.Create(importRoot);
        await importPaths.EnsureDocumentsLayoutAsync();
        var importCatalog = CreateCatalog(importPaths);
        var importer = CreatePackageService(importPaths, importCatalog);

        var imported = await importer.ImportLibraryAsync(packagePath);
        await importCatalog.LoadAsync();

        var library = Assert.ContainsSingle(item => item.Id == imported.LibraryId, importCatalog.Catalog.Libraries);
        Assert.HasCount(2, library.Presentations);
        Assert.IsNotEmpty(imported.ImportedPresentationPaths);
        Assert.IsTrue(imported.ImportedPresentationPaths.All(path => PresentationStorageUtilities.Exists(importPaths.ResolvePresentationPath(path))));
    }

    [TestMethod]
    public async Task ExportPlaylistAsync_and_ImportPlaylistAsync_preserve_external_metadata_and_order()
    {
        var sourceRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var packagePath = Path.Combine(Path.GetTempPath(), "church-presenter-tests", $"{Guid.NewGuid():N}.cpplaylist");
        var sourcePaths = TestContentPaths.Create(sourceRoot);
        await sourcePaths.EnsureDocumentsLayoutAsync();

        var alphaPath = TestPresentationBundles.WriteBundle(sourcePaths.GetPresentationsDirectory(), "alpha.cpres", "Alpha");
        var sourceCatalog = CreateCatalog(sourcePaths);
        await sourceCatalog.LoadAsync();
        sourceCatalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Sunday Set",
            ExternalSet = new ExternalSetLinkDto
            {
                SetId = "set-1",
                GroupId = "group-1",
                ServiceDate = "2026-04-05",
                SyncedAt = "2026-04-01T00:00:00.000Z",
            },
            Sync = new SyncMetadata
            {
                Status = "synced",
                LastSyncAttempt = "2026-04-01T00:00:00.000Z",
            },
            Items = new List<PresentationRefDto>
            {
                new() { Path = sourcePaths.ToContentRelativePath(alphaPath), Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = sourcePaths.ToContentRelativePath(alphaPath), Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        await sourceCatalog.SaveAsync();

        var exporter = CreatePackageService(sourcePaths, sourceCatalog);
        await exporter.ExportPlaylistAsync(sourceCatalog.Catalog.Playlists.Single().Id, packagePath);

        var importRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var importPaths = TestContentPaths.Create(importRoot);
        await importPaths.EnsureDocumentsLayoutAsync();
        var importCatalog = CreateCatalog(importPaths);
        var importer = CreatePackageService(importPaths, importCatalog);

        var imported = await importer.ImportPlaylistAsync(packagePath);
        await importCatalog.LoadAsync();

        var playlist = Assert.ContainsSingle(item => item.Id == imported.PlaylistId, importCatalog.Catalog.Playlists);
        Assert.IsNotNull(playlist.ExternalSet);
        Assert.AreEqual("group-1", playlist.ExternalSet!.GroupId);
        Assert.AreEqual("2026-04-05", playlist.ExternalSet.ServiceDate);
        Assert.IsNotNull(playlist.Sync);
        Assert.AreEqual("synced", playlist.Sync!.Status);
        Assert.HasCount(2, playlist.Items);
        Assert.AreEqual(playlist.Items[1].Path, playlist.Items[0].Path);
    }

    [TestMethod]
    public async Task PreviewLibraryImportAsync_reports_media_copy_requirements_and_conflicts_before_import()
    {
        var sourceRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var packagePath = Path.Combine(Path.GetTempPath(), "church-presenter-tests", $"{Guid.NewGuid():N}.cplibrary");
        var sourcePaths = TestContentPaths.Create(sourceRoot);
        await sourcePaths.EnsureDocumentsLayoutAsync();

        var alphaPath = TestPresentationBundles.WriteBundle(
            sourcePaths.GetPresentationsDirectory(),
            "alpha.cpres",
            "Alpha",
            presentationId: "alpha-id",
            includeMedia: true);
        var sourceCatalog = CreateCatalog(sourcePaths);
        await sourceCatalog.LoadAsync();
        sourceCatalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = "library-1",
            Name = "Seasonal",
            Presentations =
            [
                new() { Path = sourcePaths.ToContentRelativePath(alphaPath), Title = "Alpha" },
            ],
        });
        await sourceCatalog.SaveAsync();
        await CreatePackageService(sourcePaths, sourceCatalog).ExportLibraryAsync("library-1", packagePath);

        var importRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var importPaths = TestContentPaths.Create(importRoot);
        await importPaths.EnsureDocumentsLayoutAsync();
        TestPresentationBundles.WriteBundle(
            importPaths.GetPresentationsDirectory(),
            "Alpha",
            "Existing Alpha",
            presentationId: "different-id");
        var importCatalog = CreateCatalog(importPaths);
        var importer = CreatePackageService(importPaths, importCatalog);

        CollectionPackagePreview preview = await importer.PreviewLibraryImportAsync(packagePath);

        Assert.Contains(change =>
            change.Kind == SupportPackageChangeKind.Conflict &&
            change.Path == "Presentations/Alpha" &&
            change.RequiresConfirmation &&
            !change.IsDestructive, preview.Changes);
        Assert.Contains(requirement =>
            requirement.Kind == PackageCopyRequirementKind.CopyPresentationBundle &&
            requirement.DestinationPath == "Presentations/Alpha", preview.CopyRequirements);
        Assert.Contains(requirement =>
            requirement.Kind == PackageCopyRequirementKind.CopyEmbeddedMediaPayload &&
            requirement.SourcePath == "media/background.mp4", preview.CopyRequirements);
    }

    [TestMethod]
    public async Task ExportLibraryAsync_document_mode_writes_manifest_flags_and_strips_media()
    {
        var sourceRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var packagePath = Path.Combine(Path.GetTempPath(), "church-presenter-tests", $"{Guid.NewGuid():N}.cplibrary");
        var sourcePaths = TestContentPaths.Create(sourceRoot);
        await sourcePaths.EnsureDocumentsLayoutAsync();

        var alphaPath = TestPresentationBundles.WriteBundle(
            sourcePaths.GetPresentationsDirectory(),
            "alpha.cpres",
            "Alpha",
            presentationId: null,
            includeMedia: true);
        var sourceCatalog = CreateCatalog(sourcePaths);
        await sourceCatalog.LoadAsync();
        sourceCatalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = "library-1",
            Name = "Seasonal",
            Presentations =
            [
                new() { Path = sourcePaths.ToContentRelativePath(alphaPath), Title = "Alpha" },
            ],
        });
        await sourceCatalog.SaveAsync();

        var exporter = CreatePackageService(sourcePaths, sourceCatalog);
        await exporter.ExportLibraryAsync(
            "library-1",
            packagePath,
            new CollectionPackageExportOptions
            {
                IncludeMedia = false,
                IncludeFonts = false,
            });

        using var archive = ZipFile.OpenRead(packagePath);
        using var manifestStream = archive.GetEntry("manifest.json")!.Open();
        using var reader = new StreamReader(manifestStream);
        var manifestJson = await reader.ReadToEndAsync();
        Assert.Contains("\"includeMedia\": false", manifestJson);
        Assert.Contains("\"presentationBundleMode\": \"document\"", manifestJson);

        var presentationEntry = archive.GetEntry("Presentations/Alpha.cpres");
        Assert.IsNotNull(presentationEntry);
        var tempPresentation = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.cpres");
        presentationEntry!.ExtractToFile(tempPresentation, overwrite: true);
        using (var presentationArchive = ZipFile.OpenRead(tempPresentation))
        {
            Assert.IsNull(presentationArchive.GetEntry("media/background.mp4"));
        }

        File.Delete(tempPresentation);
    }

    [TestMethod]
    public async Task ExportPlaylistAsync_without_media_uses_document_mode_presentations()
    {
        var sourceRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var packagePath = Path.Combine(Path.GetTempPath(), "church-presenter-tests", $"{Guid.NewGuid():N}.cpplaylist");
        var sourcePaths = TestContentPaths.Create(sourceRoot);
        await sourcePaths.EnsureDocumentsLayoutAsync();

        var alphaPath = TestPresentationBundles.WriteBundle(
            sourcePaths.GetPresentationsDirectory(),
            "alpha.cpres",
            "Alpha",
            presentationId: null,
            includeMedia: true);
        var sourceCatalog = CreateCatalog(sourcePaths);
        await sourceCatalog.LoadAsync();
        sourceCatalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = "playlist-1",
            Name = "Sunday Set",
            Items =
            [
                new() { Path = sourcePaths.ToContentRelativePath(alphaPath), Title = "Alpha" },
            ],
        });
        await sourceCatalog.SaveAsync();

        var exporter = CreatePackageService(sourcePaths, sourceCatalog);
        await exporter.ExportPlaylistAsync(
            "playlist-1",
            packagePath,
            new CollectionPackageExportOptions { IncludeMedia = false, IncludeFonts = false });

        using var archive = ZipFile.OpenRead(packagePath);
        using var manifestStream = archive.GetEntry("manifest.json")!.Open();
        using var reader = new StreamReader(manifestStream);
        var manifestJson = await reader.ReadToEndAsync();
        Assert.Contains("\"includeMedia\": false", manifestJson);
    }

    private static CatalogService CreateCatalog(FakeContentDirectoryService paths)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        return new CatalogService(paths, new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance), new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance), cpres, new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance), NullLogger<CatalogService>.Instance);
    }

    private static CollectionPackageService CreatePackageService(FakeContentDirectoryService paths, CatalogService catalog)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var presentations = new PresentationDocumentService(paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        return new CollectionPackageService(paths, catalog, presentations, cpres, NullLogger<CollectionPackageService>.Instance);
    }
}