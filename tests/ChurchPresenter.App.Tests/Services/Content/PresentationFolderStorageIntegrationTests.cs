using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;

using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// End-to-end coverage for daily folder JSON storage, legacy <c>.cpres</c> migration, packages, and disk watcher events.
/// </summary>
public sealed class PresentationFolderStorageIntegrationTests
{
    [Fact]
    public async Task Create_save_export_import_and_catalog_discover_folder_presentations()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var importRoot = Path.Combine(Path.GetTempPath(), "church-presenter-imports", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.Object.EnsureDocumentsLayoutAsync();

        var (catalog, projects, presentations, local, cpres) = CreateServices(paths);

        var created = await local.CreatePresentationAsync("Welcome", null, null, "Songs", null);
        created.LocalPath.Should().NotContain(".cpres");
        CpresStoragePaths.IsFolderDocument(paths.Object.ResolvePresentationPath(created.LocalPath)).Should().BeTrue();

        var project = projects.Open(created.LocalPath);
        project.Manifest.Title = "Welcome Updated";
        projects.Save(project, created.LocalPath);
        projects.Open(created.LocalPath).Manifest.Title.Should().Be("Welcome Updated");

        var exportPath = Path.Combine(root, "export", "Welcome.cpres");
        Directory.CreateDirectory(Path.GetDirectoryName(exportPath)!);
        cpres.Export(paths.Object.ResolvePresentationPath(created.LocalPath), exportPath, new CpresBundleExportOptions());
        File.Exists(exportPath).Should().BeTrue();

        var importedArchive = Path.Combine(importRoot, "Imported.cpres");
        Directory.CreateDirectory(importRoot);
        File.Copy(exportPath, importedArchive);
        var imported = await local.ImportPresentationAsync(importedArchive, created.LibraryId, null, null, null);
        CpresStoragePaths.IsFolderDocument(paths.Object.ResolvePresentationPath(imported.LocalPath)).Should().BeTrue();

        await catalog.LoadAsync();
        catalog.Catalog.Libraries
            .SelectMany(library => library.Presentations)
            .Select(presentation => presentation.Path)
            .Should().Contain(imported.LocalPath);
    }

    [Fact]
    public async Task Legacy_cpres_in_presentations_migrates_to_folder_on_catalog_load()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.Object.EnsureDocumentsLayoutAsync();

        var archivePath = TestPresentationBundles.WriteArchive(
            paths.Object.GetPresentationsDirectory(),
            "Legacy.cpres",
            "Legacy",
            "legacy-id");

        var catalog = new CatalogService(
            paths.Object,
            new LibraryRegistryService(paths.Object, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths.Object, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths.Object, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await catalog.LoadAsync();

        File.Exists(archivePath).Should().BeFalse();
        Directory
            .EnumerateDirectories(paths.Object.GetPresentationsDirectory())
            .Should()
            .ContainSingle(folder => CpresStoragePaths.IsFolderDocument(folder));
    }

    [Fact]
    public async Task Orphan_cpres_outside_presentations_relocates_then_migrates_to_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.Object.EnsureDocumentsLayoutAsync();

        var orphanArchive = TestPresentationBundles.WriteArchive(root, "Orphan.cpres", "Orphan Song", "orphan-id");

        var catalog = new CatalogService(
            paths.Object,
            new LibraryRegistryService(paths.Object, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths.Object, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths.Object, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await catalog.LoadAsync();

        File.Exists(orphanArchive).Should().BeFalse();
        Directory
            .EnumerateDirectories(paths.Object.GetPresentationsDirectory(), "*", SearchOption.AllDirectories)
            .Should()
            .Contain(folder => CpresStoragePaths.IsFolderDocument(folder)
                && string.Equals(Path.GetFileName(folder), "Orphan Song", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Library_package_export_embeds_cpres_built_from_folder_presentations()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.Object.EnsureDocumentsLayoutAsync();

        var alphaFolder = TestPresentationBundles.WriteBundle(
            paths.Object.GetPresentationsDirectory(),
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
                    Path = paths.Object.ToContentRelativePath(alphaFolder),
                    UpdatedAt = "2026-01-01T00:00:00.000Z",
                },
            ],
        });
        await catalog.SaveAsync();

        var packageService = new CollectionPackageService(
            paths.Object,
            catalog,
            presentations,
            cpres,
            NullLogger<CollectionPackageService>.Instance);

        var packagePath = Path.Combine(root, "export", "Songs.cplibrary");
        Directory.CreateDirectory(Path.GetDirectoryName(packagePath)!);
        await packageService.ExportLibraryAsync("library-1", packagePath);

        using var archive = System.IO.Compression.ZipFile.OpenRead(packagePath);
        archive.Entries.Should().Contain(entry => entry.FullName == "Presentations/Alpha.cpres");
    }

    [Fact]
    public async Task External_slides_json_edit_publishes_presentation_updated()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.Object.EnsureDocumentsLayoutAsync();

        var folder = TestPresentationBundles.WriteBundle(
            paths.Object.GetPresentationsDirectory(),
            "welcome.cpres",
            "Welcome",
            "welcome-id");

        var published = new List<ContentChangeEvent>();
        var bus = new ContentChangeBus(NullLogger<ContentChangeBus>.Instance);
        bus.Changed += (_, change) => published.Add(change);

        var watcher = new ContentRootWatcher(
            paths.Object,
            bus,
            new ContentWriteSuppressor(),
            new ContentStore(NullLogger<ContentStore>.Instance),
            NullLogger<ContentRootWatcher>.Instance);

        watcher.Start();
        await File.WriteAllTextAsync(
            CpresStoragePaths.GetSlidesPath(folder),
            """[{"id":"slide-1","type":"blank","layers":[{"id":"layer-1","type":"text","content":"Disk patch"}]}]""");
        await Task.Delay(800);

        published.Should().Contain(change =>
            change.Kind == ContentChangeKind.PresentationUpdated
            && change.Source == nameof(ContentRootWatcher));

        watcher.Dispose();
    }

    private static (
        CatalogService Catalog,
        PresentationProjectService Projects,
        PresentationDocumentService Presentations,
        LocalCollectionService Local,
        CpresDocumentService Cpres) CreateServices(Mock<IContentDirectoryService> paths)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var libraryRegistry = new LibraryRegistryService(paths.Object, NullLogger<LibraryRegistryService>.Instance);
        var playlistRegistry = new PlaylistRegistryService(paths.Object, NullLogger<PlaylistRegistryService>.Instance);
        var catalog = new CatalogService(
            paths.Object,
            libraryRegistry,
            playlistRegistry,
            cpres,
            new ContentMaintenanceLogService(paths.Object, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);
        var projects = new PresentationProjectService(paths.Object, cpres, NullLogger<PresentationProjectService>.Instance);
        var presentations = new PresentationDocumentService(paths.Object, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        var local = new LocalCollectionService(
            paths.Object,
            catalog,
            libraryRegistry,
            playlistRegistry,
            presentations,
            projects,
            NullLogger<LocalCollectionService>.Instance);
        return (catalog, projects, presentations, local, cpres);
    }
}
