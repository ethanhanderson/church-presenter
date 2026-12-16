using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class PresentationItemActionServiceTests
{
    [TestMethod]
    public async Task AddPresentationToLibraryAsync_upserts_ref_without_creating_duplicate_entries()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha", "alpha-id");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var sourceLibraryId = Guid.NewGuid().ToString();
        var targetLibraryId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = sourceLibraryId,
            Name = "Songs",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z", ArrangementId = "chorus-first" },
            },
        });
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = targetLibraryId,
            Name = "Seasonal",
            Presentations = new List<PresentationRefDto>(),
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.AddPresentationToLibraryAsync(targetLibraryId, sourceRelativePath);
        await catalog.LoadAsync();

        var source = catalog.Catalog.Libraries.Single(l => l.Id == sourceLibraryId);
        var target = catalog.Catalog.Libraries.Single(l => l.Id == targetLibraryId);

        Assert.ContainsSingle(p => p.Path == sourceRelativePath, source.Presentations);
        Assert.ContainsSingle(p => p.Path == sourceRelativePath, target.Presentations);

        await service.AddPresentationToLibraryAsync(targetLibraryId, sourceRelativePath);
        await catalog.LoadAsync();

        target = catalog.Catalog.Libraries.Single(l => l.Id == targetLibraryId);
        Assert.ContainsSingle(p => p.Path == sourceRelativePath, target.Presentations, "upsert must not create duplicate entries");
    }

    [TestMethod]
    public async Task AddPresentationToPlaylistAsync_appends_ref_to_playlist_preserving_library_membership()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha", "alpha-id");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        var playlistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z", ArrangementId = "chorus-first" },
            },
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = playlistId,
            Name = "Sunday Set",
            Items = new List<PresentationRefDto>(),
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.AddPresentationToPlaylistAsync(playlistId, sourceRelativePath);
        await catalog.LoadAsync();

        var library = catalog.Catalog.Libraries.Single(l => l.Id == libraryId);
        var playlist = catalog.Catalog.Playlists.Single(p => p.Id == playlistId);

        Assert.ContainsSingle(p => p.Path == sourceRelativePath, library.Presentations, "library membership must be preserved");
        Assert.ContainsSingle(p => p.Path == sourceRelativePath, playlist.Items);
    }

    [TestMethod]
    public async Task DuplicatePresentationAsync_creates_new_bundle_and_attaches_to_targets()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha", "alpha-id");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        var playlistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = playlistId,
            Name = "Sunday Set",
            Items = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        var duplicated = await service.DuplicatePresentationAsync(sourceRelativePath, libraryId, playlistId);
        await catalog.LoadAsync();

        Assert.AreNotEqual(sourceRelativePath, duplicated.PresentationPath);
        Assert.AreEqual("Alpha Copy", duplicated.Title);
        Assert.IsTrue(PresentationStorageUtilities.Exists(paths.ResolvePresentationPath(duplicated.PresentationPath)));

        var library = Assert.ContainsSingle(item => item.Id == libraryId, catalog.Catalog.Libraries);
        Assert.Contains(sourceRelativePath, library.Presentations.Select(item => item.Path));
        Assert.Contains(duplicated.PresentationPath, library.Presentations.Select(item => item.Path));

        var playlist = Assert.ContainsSingle(item => item.Id == playlistId, catalog.Catalog.Playlists);
        Assert.Contains(sourceRelativePath, playlist.Items.Select(item => item.Path));
        Assert.Contains(duplicated.PresentationPath, playlist.Items.Select(item => item.Path));
    }

    [TestMethod]
    public async Task RenamePresentationAsync_remaps_catalog_and_workspace_paths()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha", "alpha-id");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        var playlistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = playlistId,
            Name = "Sunday Set",
            Items = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        await catalog.SaveAsync();

        var workspace = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        workspace.Update(item => item.SelectedPresentationPath = sourceRelativePath);

        var service = CreateService(paths, catalog, workspace);

        var renamed = await service.RenamePresentationAsync(sourceRelativePath, "Renamed Song");
        await catalog.LoadAsync();

        Assert.AreNotEqual(sourceRelativePath, renamed.NewPresentationPath);
        Assert.IsTrue(PresentationStorageUtilities.Exists(paths.ResolvePresentationPath(renamed.NewPresentationPath)));
        Assert.IsFalse(PresentationStorageUtilities.Exists(sourceAbsolutePath));

        var library = Assert.ContainsSingle(item => item.Id == libraryId, catalog.Catalog.Libraries);
        Assert.ContainsSingle(item => item.Path == renamed.NewPresentationPath && item.Title == "Renamed Song", library.Presentations);

        var playlist = Assert.ContainsSingle(item => item.Id == playlistId, catalog.Catalog.Playlists);
        Assert.ContainsSingle(item => item.Path == renamed.NewPresentationPath && item.Title == "Renamed Song", playlist.Items);

        Assert.AreEqual(renamed.NewPresentationPath, workspace.Workspace.SelectedPresentationPath);
    }

    [TestMethod]
    public async Task MovePresentationToLibraryAsync_moves_membership_without_deleting_bundle()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var sourceLibraryId = Guid.NewGuid().ToString();
        var targetLibraryId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = sourceLibraryId,
            Name = "Songs",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z", ArrangementId = "chorus-first" },
            },
        });
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = targetLibraryId,
            Name = "Seasonal",
            Presentations = new List<PresentationRefDto>(),
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.MovePresentationToLibraryAsync(sourceLibraryId, targetLibraryId, sourceRelativePath);
        await catalog.LoadAsync();

        Assert.IsEmpty(catalog.Catalog.Libraries.Single(item => item.Id == sourceLibraryId).Presentations);
        Assert.ContainsSingle(item =>
            item.Path == sourceRelativePath
            && item.ArrangementId == "chorus-first", catalog.Catalog.Libraries.Single(item => item.Id == targetLibraryId).Presentations);
        Assert.IsTrue(PresentationStorageUtilities.Exists(sourceAbsolutePath));
    }

    [TestMethod]
    public async Task Presentation_reference_metadata_is_persisted_for_scoped_reference()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        var playlistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations =
            [
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            ],
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = playlistId,
            Name = "Sunday Set",
            Items =
            [
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            ],
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.SetPresentationReferenceArrangementAsync(libraryId, null, sourceRelativePath, "chorus-first");
        await service.SetPresentationReferenceDestinationAsync(null, playlistId, sourceRelativePath, "announcements");
        await catalog.LoadAsync();

        Assert.AreEqual("chorus-first", catalog.Catalog.Libraries.Single(item => item.Id == libraryId)
            .Presentations.Single()
            .ArrangementId);
        Assert.AreEqual("announcements", catalog.Catalog.Playlists.Single(item => item.Id == playlistId)
            .Items.Single()
            .DestinationLayerId);
    }

    [TestMethod]
    public async Task ResizePresentationAsync_updates_manifest_size_and_catalog_timestamp()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations =
            [
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            ],
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.ResizePresentationAsync(sourceRelativePath, new SlideSizeDto { Width = 1400, Height = 1050 });
        await catalog.LoadAsync();

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var project = projects.Open(sourceRelativePath);

        Assert.AreEquivalent(new SlideSizeDto { Width = 1400, Height = 1050 }, project.Manifest.SlideSize);
        Assert.AreEqual("4:3", project.Manifest.AspectRatio);
        Assert.AreEqual(project.Manifest.UpdatedAt, catalog.Catalog.Libraries.Single(item => item.Id == libraryId)
            .Presentations.Single()
            .UpdatedAt);
    }

    [TestMethod]
    public async Task MovePresentationToPlaylistAsync_moves_membership_without_removing_library_reference()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        var sourcePlaylistId = Guid.NewGuid().ToString();
        var targetPlaylistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = sourcePlaylistId,
            Name = "Set A",
            Items = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = targetPlaylistId,
            Name = "Set B",
            Items = new List<PresentationRefDto>(),
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.MovePresentationToPlaylistAsync(sourcePlaylistId, targetPlaylistId, sourceRelativePath);
        await catalog.LoadAsync();

        Assert.IsEmpty(catalog.Catalog.Playlists.Single(item => item.Id == sourcePlaylistId).Items);
        Assert.ContainsSingle(item => item.Path == sourceRelativePath, catalog.Catalog.Playlists.Single(item => item.Id == targetPlaylistId).Items);
        Assert.ContainsSingle(item => item.Path == sourceRelativePath, catalog.Catalog.Libraries.Single(item => item.Id == libraryId).Presentations);
    }

    [TestMethod]
    public async Task AddPresentationToPlaylistAsync_inserts_at_requested_index()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var firstAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "first.cpres", "First");
        var secondAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "second.cpres", "Second");
        var thirdAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "third.cpres", "Third");
        var firstRelativePath = paths.ToContentRelativePath(firstAbsolutePath);
        var secondRelativePath = paths.ToContentRelativePath(secondAbsolutePath);
        var thirdRelativePath = paths.ToContentRelativePath(thirdAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        var playlistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations =
            [
                new() { Path = firstRelativePath, Title = "First", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = secondRelativePath, Title = "Second", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = thirdRelativePath, Title = "Third", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            ],
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = playlistId,
            Name = "Sunday Set",
            Items =
            [
                new() { Path = firstRelativePath, Title = "First", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = thirdRelativePath, Title = "Third", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            ],
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.AddPresentationToPlaylistAsync(playlistId, secondRelativePath, insertIndex: 1);
        await catalog.LoadAsync();

        Assert.IsTrue(Sequences.ContainsInOrder(
            catalog.Catalog.Playlists.Single(item => item.Id == playlistId).Items.Select(item => item.Path),
            [firstRelativePath, secondRelativePath, thirdRelativePath]));
    }

    [TestMethod]
    public async Task MovePresentationToPlaylistAsync_inserts_at_requested_index()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var firstAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "first.cpres", "First");
        var secondAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "second.cpres", "Second");
        var thirdAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "third.cpres", "Third");
        var firstRelativePath = paths.ToContentRelativePath(firstAbsolutePath);
        var secondRelativePath = paths.ToContentRelativePath(secondAbsolutePath);
        var thirdRelativePath = paths.ToContentRelativePath(thirdAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var sourcePlaylistId = Guid.NewGuid().ToString();
        var targetPlaylistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Songs",
            Presentations =
            [
                new() { Path = firstRelativePath, Title = "First", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = secondRelativePath, Title = "Second", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = thirdRelativePath, Title = "Third", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            ],
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = sourcePlaylistId,
            Name = "Source",
            Items = [new() { Path = secondRelativePath, Title = "Second", UpdatedAt = "2026-01-01T00:00:00.000Z" }],
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = targetPlaylistId,
            Name = "Target",
            Items =
            [
                new() { Path = firstRelativePath, Title = "First", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                new() { Path = thirdRelativePath, Title = "Third", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            ],
        });
        await catalog.SaveAsync();

        var service = CreateService(paths, catalog);

        await service.MovePresentationToPlaylistAsync(sourcePlaylistId, targetPlaylistId, secondRelativePath, insertIndex: 1);
        await catalog.LoadAsync();

        Assert.IsEmpty(catalog.Catalog.Playlists.Single(item => item.Id == sourcePlaylistId).Items);
        Assert.IsTrue(Sequences.ContainsInOrder(
            catalog.Catalog.Playlists.Single(item => item.Id == targetPlaylistId).Items.Select(item => item.Path),
            [firstRelativePath, secondRelativePath, thirdRelativePath]));
    }

    [TestMethod]
    public async Task ExportPresentationBundleAsync_copies_bundle_to_destination()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var exportPath = Path.Combine(Path.GetTempPath(), "church-presenter-tests", $"{Guid.NewGuid():N}.cpres");
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        var service = CreateService(paths, catalog);

        await service.ExportPresentationBundleAsync(sourceRelativePath, exportPath);

        Assert.IsTrue(File.Exists(exportPath));
        Assert.IsGreaterThan(0, new FileInfo(exportPath).Length);

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var parsed = cpres.Open(exportPath);
        Assert.Contains("Alpha", parsed.ManifestJson);
    }

    [TestMethod]
    public async Task DeletePresentationAsync_removes_catalog_workspace_recent_file_and_bundle()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(paths.GetPresentationsDirectory(), "alpha.cpres", "Alpha", "alpha-id");
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);

        var catalog = CreateCatalog(paths);
        await catalog.LoadAsync();

        var libraryId = Guid.NewGuid().ToString();
        var playlistId = Guid.NewGuid().ToString();
        catalog.Catalog.Libraries.Add(new LibraryDto
        {
            Id = libraryId,
            Name = "Songs",
            Presentations = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        catalog.Catalog.Playlists.Add(new PlaylistDto
        {
            Id = playlistId,
            Name = "Sunday Set",
            Items = new List<PresentationRefDto>
            {
                new() { Path = sourceRelativePath, Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
            },
        });
        await catalog.SaveAsync();

        var workspace = new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        workspace.Update(item => item.SelectedPresentationPath = sourceRelativePath);
        var settings = new SettingsService(paths, new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance), new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        settings.Update(item =>
        {
            item.RecentFiles.Add(new PresentationRefDto
            {
                Path = sourceRelativePath,
                Title = "Alpha",
                UpdatedAt = "2026-01-01T00:00:00.000Z",
            });
        });
        await settings.SaveAsync();

        var service = CreateService(paths, catalog, workspace, settings);

        var deleted = await service.DeletePresentationAsync(sourceRelativePath);
        await catalog.LoadAsync();
        await workspace.LoadAsync();
        await settings.LoadAsync();

        Assert.AreEqual(sourceRelativePath, deleted.PresentationPath);
        Assert.IsTrue(deleted.DeletedBundleFile);
        Assert.IsEmpty(catalog.Catalog.Libraries.Single(item => item.Id == libraryId).Presentations);
        Assert.IsEmpty(catalog.Catalog.Playlists.Single(item => item.Id == playlistId).Items);
        Assert.IsNull(workspace.Workspace.SelectedPresentationPath);
        Assert.DoesNotContain(item => item.Path == sourceRelativePath, settings.Settings.RecentFiles);
        Assert.IsFalse(PresentationStorageUtilities.Exists(sourceAbsolutePath));
    }

    [TestMethod]
    public async Task ExportPresentationDocumentAsync_strips_media_and_sets_bundleMode()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourceAbsolutePath = TestPresentationBundles.WriteBundle(
            paths.GetPresentationsDirectory(),
            "alpha.cpres",
            "Alpha",
            "alpha-id",
            includeMedia: true);
        var sourceRelativePath = paths.ToContentRelativePath(sourceAbsolutePath);
        var destinationPath = Path.Combine(root, "exported.cpres");

        var service = CreateService(paths, CreateCatalog(paths));
        await service.ExportPresentationDocumentAsync(sourceRelativePath, destinationPath);

        using var archive = System.IO.Compression.ZipFile.OpenRead(destinationPath);
        Assert.IsNull(archive.GetEntry("media/background.mp4"));
        var parsed = CpresBundleReader.Open(destinationPath);
        Assert.Contains("\"bundleMode\":\"document\"", parsed.ManifestJson);
    }

    private static CatalogService CreateCatalog(FakeContentDirectoryService paths)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        return new CatalogService(paths, new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance), new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance), cpres, new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance), NullLogger<CatalogService>.Instance);
    }

    private static PresentationItemActionService CreateService(
        FakeContentDirectoryService paths,
        CatalogService catalog,
        WorkspaceService? workspace = null,
        SettingsService? settings = null)
    {
        workspace ??= new WorkspaceService(paths, NullLogger<WorkspaceService>.Instance);
        settings ??= new SettingsService(paths, new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance), new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var documents = new PresentationDocumentService(paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        return new PresentationItemActionService(
            paths,
            catalog,
            workspace,
            settings,
            projects,
            documents,
            cpres,
            NullLogger<PresentationItemActionService>.Instance);
    }
}