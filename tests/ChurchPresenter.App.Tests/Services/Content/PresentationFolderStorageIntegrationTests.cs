using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// End-to-end coverage for daily folder JSON storage, legacy <c>.cpres</c> migration, packages, and disk watcher events.
/// </summary>
[TestClass]
public sealed class PresentationFolderStorageIntegrationTests
{
    [TestMethod]
    public async Task Create_save_export_import_and_catalog_discover_folder_presentations()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var importRoot = Path.Combine(Path.GetTempPath(), "church-presenter-imports", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var (catalog, projects, presentations, local, cpres) = CreateServices(paths);

        var created = await local.CreatePresentationAsync("Welcome", null, null, "Songs", null);
        Assert.DoesNotContain(".cpres", created.LocalPath);
        Assert.IsTrue(CpresStoragePaths.IsFolderDocument(paths.ResolvePresentationPath(created.LocalPath)));

        var project = projects.Open(created.LocalPath);
        project.Manifest.Title = "Welcome Updated";
        projects.Save(project, created.LocalPath);
        Assert.AreEqual("Welcome Updated", projects.Open(created.LocalPath).Manifest.Title);

        var exportPath = Path.Combine(root, "export", "Welcome.cpres");
        Directory.CreateDirectory(Path.GetDirectoryName(exportPath)!);
        cpres.Export(paths.ResolvePresentationPath(created.LocalPath), exportPath, new CpresBundleExportOptions());
        Assert.IsTrue(File.Exists(exportPath));

        var importedArchive = Path.Combine(importRoot, "Imported.cpres");
        Directory.CreateDirectory(importRoot);
        File.Copy(exportPath, importedArchive);
        var imported = await local.ImportPresentationAsync(importedArchive, created.LibraryId, null, null, null);
        Assert.IsTrue(CpresStoragePaths.IsFolderDocument(paths.ResolvePresentationPath(imported.LocalPath)));

        await catalog.LoadAsync();
        Assert.Contains(imported.LocalPath, catalog.Catalog.Libraries
            .SelectMany(library => library.Presentations)
            .Select(presentation => presentation.Path));
    }

    [TestMethod]
    public async Task Orphan_cpres_outside_presentations_relocates_then_migrates_to_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var orphanArchive = TestPresentationBundles.WriteArchive(root, "Orphan.cpres", "Orphan Song", "orphan-id");

        var catalog = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await catalog.LoadAsync();

        Assert.IsFalse(File.Exists(orphanArchive));
        Assert.Contains(folder => CpresStoragePaths.IsFolderDocument(folder)
                && string.Equals(Path.GetFileName(folder), "Orphan Song", StringComparison.OrdinalIgnoreCase), Directory
            .EnumerateDirectories(paths.GetPresentationsDirectory(), "*", SearchOption.AllDirectories));
    }

    [TestMethod]
    public async Task Library_package_export_embeds_cpres_built_from_folder_presentations()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var alphaFolder = TestPresentationBundles.WriteBundle(
            paths.GetPresentationsDirectory(),
            "alpha.cpres",
            "Alpha",
            "alpha-id");

        var (catalog, _, presentations, _, cpres) = CreateServices(paths);
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = "library-1",
            Name = "Songs",
            Presentations =
            [
                new PresentationRefDto
                {
                    Title = "Alpha",
                    Path = paths.ToContentRelativePath(alphaFolder),
                    UpdatedAt = "2026-01-01T00:00:00.000Z",
                },
            ],
        });
        await catalog.SaveAsync();

        var packageService = new CollectionPackageService(
            paths,
            catalog,
            presentations,
            cpres,
            NullLogger<CollectionPackageService>.Instance);

        var packagePath = Path.Combine(root, "export", "Songs.cplibrary");
        Directory.CreateDirectory(Path.GetDirectoryName(packagePath)!);
        await packageService.ExportLibraryAsync("library-1", packagePath);

        using var archive = System.IO.Compression.ZipFile.OpenRead(packagePath);
        Assert.Contains(entry => entry.FullName == "Presentations/Alpha.cpres", archive.Entries);
    }

    [TestMethod]
    public async Task External_slides_json_edit_publishes_presentation_updated()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var folder = TestPresentationBundles.WriteBundle(
            paths.GetPresentationsDirectory(),
            "welcome.cpres",
            "Welcome",
            "welcome-id");

        var published = new List<ContentChangeEvent>();
        var bus = new ContentChangeBus(NullLogger<ContentChangeBus>.Instance);
        bus.Changed += (_, change) => published.Add(change);

        var watcher = new ContentRootWatcher(
            paths,
            bus,
            new ContentWriteSuppressor(),
            new ContentStore(NullLogger<ContentStore>.Instance),
            NullLogger<ContentRootWatcher>.Instance);

        watcher.Start();
        await File.WriteAllTextAsync(
            CpresStoragePaths.GetSlidesPath(folder),
            """[{"id":"slide-1","type":"blank","layers":[{"id":"layer-1","type":"text","content":"Disk patch"}]}]""");
        await Task.Delay(800);

        Assert.Contains(change =>
            change.Kind == ContentChangeKind.PresentationUpdated
            && change.Source == nameof(ContentRootWatcher), published);

        watcher.Dispose();
    }

    private static (
        CatalogService Catalog,
        PresentationProjectService Projects,
        PresentationDocumentService Presentations,
        LocalCollectionService Local,
        CpresDocumentService Cpres) CreateServices(FakeContentDirectoryService paths)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        var playlistRegistry = new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance);
        var catalog = new CatalogService(
            paths,
            libraryRegistry,
            playlistRegistry,
            cpres,
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);
        var projects = new PresentationProjectService(paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var presentations = new PresentationDocumentService(paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        var local = new LocalCollectionService(
            paths,
            catalog,
            presentations,
            projects,
            NullLogger<LocalCollectionService>.Instance);
        return (catalog, projects, presentations, local, cpres);
    }
}
