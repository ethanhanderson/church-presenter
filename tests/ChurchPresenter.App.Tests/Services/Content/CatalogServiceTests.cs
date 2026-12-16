using System.Text.Json;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Settings;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// Catalog load/save: structured registries under <c>Libraries/</c> and <c>Playlists/</c> are canonical;
/// legacy aggregate JSON is migration-only and is not written by <see cref="CatalogService.SaveAsync"/>.
/// </summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class CatalogServiceTests
{
    [TestMethod]
    public async Task LoadAsync_discovers_presentations_and_assigns_untracked_files_to_auto_library()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "fixture.cpres", "Fixture");
        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.ContainsSingle(svc.Catalog.Libraries);
        Assert.AreEqual("local-library", svc.Catalog.Libraries[0].Id);
        Assert.ContainsSingle(p => p.Title == "Fixture", svc.Catalog.Libraries[0].Presentations);
        Assert.IsTrue(File.Exists(paths.GetLibrariesIndexPath()));
        Assert.IsTrue(File.Exists(paths.GetLibraryManifestPath("Library")));
        Assert.IsFalse(File.Exists(paths.GetLibrariesJsonPath()), "legacy aggregate is not written after registry migration");
        Assert.IsTrue(Directory.Exists(paths.GetLibraryRootDirectory("Library")));
    }

    [TestMethod]
    public async Task LoadAsync_preserves_library_directories_without_legacy_metadata()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var retainedDirectory = paths.GetLibraryDirectory("cache-folder");
        Directory.CreateDirectory(retainedDirectory);
        await File.WriteAllTextAsync(Path.Combine(retainedDirectory, "marker.txt"), "keep");

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.IsTrue(Directory.Exists(retainedDirectory));
        Assert.IsTrue(File.Exists(Path.Combine(retainedDirectory, "marker.txt")));
    }

    [TestMethod]
    public async Task LoadAsync_reads_canonical_registry_manifest()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        await libraryRegistry.SaveAsync(new LibraryManifest
        {
            Id = "library-1",
            Name = "Songs",
            CreatedAt = "2026-01-01T00:00:00.000Z",
            Presentations = [],
        });

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.ContainsSingle(library => library.Id == "library-1", svc.Catalog.Libraries);
        Assert.IsTrue(File.Exists(paths.GetLibrariesIndexPath()));
        Assert.IsTrue(File.Exists(paths.GetLibraryManifestPath("Songs")));
    }

    [TestMethod]
    public async Task LoadAsync_recreates_missing_layout_and_repairs_invalid_catalog_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(paths.GetLibrariesDirectory());
        Directory.CreateDirectory(paths.GetPlaylistsDirectory());
        await File.WriteAllTextAsync(paths.GetLibrariesJsonPath(), "{not-json");
        await File.WriteAllTextAsync(paths.GetPlaylistsJsonPath(), "{still-not-json");

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.IsTrue(Directory.Exists(paths.GetPresentationsRootDirectory()));
        Assert.IsTrue(Directory.Exists(Path.Combine(paths.GetPresentationsRootDirectory(), "songs")));
        // Invalid legacy aggregate files are ignored; runtime now reads only canonical registries.
        Assert.AreEqual("{not-json", File.ReadAllText(paths.GetLibrariesJsonPath()));
        Assert.AreEqual("{still-not-json", File.ReadAllText(paths.GetPlaylistsJsonPath()));
        Assert.IsEmpty(svc.Catalog.Libraries);
        Assert.IsEmpty(svc.Catalog.Playlists);
    }

    [TestMethod]
    public async Task LoadAsync_creates_missing_content_directory_and_bootstraps_empty_catalog()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        Directory.Delete(root, recursive: true);

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.IsTrue(Directory.Exists(paths.GetLibrariesRootDirectory()));
        Assert.IsTrue(Directory.Exists(paths.GetPlaylistsRootDirectory()));
        Assert.IsTrue(Directory.Exists(paths.GetPresentationsRootDirectory()));
        Assert.IsFalse(File.Exists(paths.GetLibrariesJsonPath()));
        Assert.IsFalse(File.Exists(paths.GetPlaylistsJsonPath()));
        Assert.IsEmpty(svc.Catalog.Libraries);
        Assert.IsEmpty(svc.Catalog.Playlists);
    }

    [TestMethod]
    public async Task LoadAsync_moves_orphan_bundles_into_managed_presentations_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var orphanPath = TestPresentationBundles.WriteBundle(root, "orphan.cpres", "Recovered Song", "song-001");

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.IsFalse(Directory.Exists(orphanPath));
        var managedPresentations = Directory
            .EnumerateDirectories(paths.GetPresentationsRootDirectory(), "*", SearchOption.AllDirectories)
            .Where(ChurchPresenter.Core.Cpres.CpresStoragePaths.IsFolderDocument)
            .ToList();
        Assert.ContainsSingle(managedPresentations);
        Assert.ContainsSingle(library => library.Id == "local-library", svc.Catalog.Libraries);
        Assert.ContainsSingle(svc.Catalog.Libraries[0].Presentations);
        Assert.AreEqual(paths.ToContentRelativePath(managedPresentations[0]), svc.Catalog.Libraries[0].Presentations[0].Path);
    }

    [TestMethod]
    public async Task LoadAsync_external_sync_reloads_without_publishing_or_rewriting_index()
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

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance,
            bus);

        await svc.LoadAsync();
        published.Clear();
        var indexPath = paths.GetLibrariesIndexPath();
        var indexBefore = File.ReadAllText(indexPath);

        await svc.LoadAsync(ContentMaintenanceTrigger.ExternalSync);

        Assert.IsEmpty(published);
        Assert.AreEqual(indexBefore, File.ReadAllText(indexPath));
        Assert.IsNotEmpty(svc.Catalog.Libraries);
        Assert.Contains(presentation => presentation.Path == paths.ToContentRelativePath(folder), svc.Catalog.Libraries.SelectMany(library => library.Presentations));
    }

    [TestMethod]
    public async Task LoadAsync_migrates_legacy_cpres_archives_to_folders_and_rewrites_catalog_paths()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var archivePath = TestPresentationBundles.WriteArchive(
            paths.GetPresentationsDirectory(),
            "Legacy.cpres",
            "Legacy",
            "legacy-id");

        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        await libraryRegistry.SaveAsync(new LibraryManifest
        {
            Id = "library-1",
            Name = "Songs",
            CreatedAt = "2026-01-01T00:00:00.000Z",
            Presentations =
            [
                new PresentationRefDto
                {
                    Title = "Legacy",
                    Path = paths.ToContentRelativePath(archivePath),
                },
            ],
        });

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.IsFalse(File.Exists(archivePath));
        var folderPath = Directory
            .EnumerateDirectories(paths.GetPresentationsDirectory(), "*", SearchOption.TopDirectoryOnly)
            .Single(CpresStoragePaths.IsFolderDocument);
        Assert.IsTrue(CpresStoragePaths.IsFolderDocument(folderPath));
        Assert.ContainsSingle(library => library.Id == "library-1", svc.Catalog.Libraries);
        Assert.ContainsSingle(svc.Catalog.Libraries[0].Presentations);
        Assert.AreEqual(paths.ToContentRelativePath(folderPath), svc.Catalog.Libraries[0].Presentations[0].Path);
    }

    [TestMethod]
    public async Task LoadAsync_with_manual_scan_trigger_writes_maintenance_log_entries()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        TestPresentationBundles.WriteBundle(root, "orphan.cpres", "Recovered Song", "song-002");
        var logService = new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance);
        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            logService,
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync(ContentMaintenanceTrigger.ManualScan);

        var entries = await logService.ReadRecentEntriesAsync();
        Assert.Contains(entry => entry.Trigger == ContentMaintenanceTrigger.ManualScan.ToString() && entry.EventType == "orphan-bundle-moved", entries);
        Assert.Contains(entry => entry.Trigger == ContentMaintenanceTrigger.ManualScan.ToString() && entry.EventType == "scan-complete", entries);
    }

    [TestMethod]
    public async Task LoadAsync_merges_duplicate_library_and_playlist_ids()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha", "alpha-id");

        var jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
        };

        await File.WriteAllTextAsync(
            paths.GetLibrariesIndexPath(),
            JsonSerializer.Serialize(
                new DomainIndex
                {
                    Entries =
                    [
                        new DomainIndexEntry { Id = "songs", Name = "Songs", CreatedAt = "2026-01-01T00:00:00.000Z" },
                        new DomainIndexEntry { Id = "songs", Name = "Songs", Description = "merged", CreatedAt = "2026-01-01T00:00:00.000Z" },
                    ],
                },
                jsonOptions));
        Directory.CreateDirectory(paths.GetLibraryRootDirectory("songs"));
        await File.WriteAllTextAsync(
            paths.GetLibraryManifestPath("songs"),
            JsonSerializer.Serialize(
                new LibraryManifest
                {
                    Id = "songs",
                    Name = "Songs",
                    Description = "merged",
                    CreatedAt = "2026-01-01T00:00:00.000Z",
                    Presentations =
                    [
                        new PresentationRefDto { Path = "Presentations/Alpha", Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                    ],
                },
                jsonOptions));

        await File.WriteAllTextAsync(
            paths.GetPlaylistsIndexPath(),
            JsonSerializer.Serialize(
                new DomainIndex
                {
                    Entries =
                    [
                        new DomainIndexEntry { Id = "set-1", Name = "Set 1", CreatedAt = "2026-01-01T00:00:00.000Z" },
                        new DomainIndexEntry { Id = "set-1", Name = "Set 1", CreatedAt = "2026-01-01T00:00:00.000Z" },
                    ],
                },
                jsonOptions));
        Directory.CreateDirectory(paths.GetPlaylistRootDirectory("set-1"));
        await File.WriteAllTextAsync(
            paths.GetPlaylistManifestPath("set-1"),
            JsonSerializer.Serialize(
                new PlaylistManifest
                {
                    Id = "set-1",
                    Name = "Set 1",
                    CreatedAt = "2026-01-01T00:00:00.000Z",
                    Items =
                    [
                        new PresentationRefDto { Path = "Presentations/Alpha", Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                    ],
                },
                jsonOptions));

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);

        await svc.LoadAsync();

        Assert.ContainsSingle(library => library.Id == "songs", svc.Catalog.Libraries);
        Assert.AreEqual("merged", svc.Catalog.Libraries[0].Description);
        Assert.ContainsSingle(svc.Catalog.Libraries[0].Presentations);
        Assert.ContainsSingle(playlist => playlist.Id == "set-1", svc.Catalog.Playlists);
        Assert.HasCount(2, svc.Catalog.Playlists[0].Items);
    }

    [TestMethod]
    public async Task SaveAsync_persists_library_and_playlist_registry_manifests()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var svc = new CatalogService(
            paths,
            new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance),
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);
        await svc.LoadAsync();

        svc.Catalog.Libraries.Clear();
        svc.Catalog.Playlists.Clear();
        svc.Catalog.Libraries.Add(new LibraryDto
        {
            Id = "main",
            Name = "Main",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = "Presentations/test.cpres", Title = "Test", UpdatedAt = "2025-01-01T00:00:00.000Z" },
            },
        });
        svc.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = "sunday",
            Name = "Sunday",
            Items = new List<PresentationRefDto>
            {
                new() { Path = "Presentations/test.cpres", Title = "Test", UpdatedAt = "2025-01-01T00:00:00.000Z" },
            },
        });

        await svc.SaveAsync();

        Assert.IsTrue(File.Exists(paths.GetLibrariesIndexPath()));
        Assert.IsTrue(File.Exists(paths.GetPlaylistsIndexPath()));
        Assert.Contains("\"name\": \"Main\"", File.ReadAllText(paths.GetLibraryManifestPath("Main")));
        Assert.Contains("\"name\": \"Sunday\"", File.ReadAllText(paths.GetPlaylistManifestPath("Sunday")));
    }
}