using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class LocalCollectionServiceTests
{
    [TestMethod]
    public async Task CreatePresentationAsync_saves_blank_bundle_and_assigns_library()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        var playlistRegistry = new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance);
        var catalog = new CatalogService(paths, libraryRegistry, playlistRegistry, cpres, new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance), NullLogger<CatalogService>.Instance);
        var projects = new PresentationProjectService(paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var presentations = new PresentationDocumentService(paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        var service = new LocalCollectionService(paths, catalog, presentations, projects, NullLogger<LocalCollectionService>.Instance);

        var result = await service.CreatePresentationAsync(
            "Sunday Worship",
            null,
            null,
            "Songs",
            null,
            aspectRatio: "4:3",
            slideSize: new SlideSizeDto { Width = 1440, Height = 1080 });
        await catalog.LoadAsync();

        var absolutePath = paths.ResolvePresentationPath(result.LocalPath);
        Assert.IsTrue(PresentationStorageUtilities.Exists(absolutePath));
        Assert.AreEqual("Sunday Worship", result.Title);
        Assert.ContainsSingle(l => l.Id == result.LibraryId && l.Presentations.Any(p => p.Path == result.LocalPath), catalog.Catalog.Libraries);

        var project = projects.Open(result.LocalPath);
        Assert.AreEqual("Sunday Worship", project.Manifest.Title);
        Assert.AreEqual("4:3", project.Manifest.AspectRatio);
        Assert.AreEquivalent(new SlideSizeDto { Width = 1440, Height = 1080 }, project.Manifest.SlideSize);
        Assert.ContainsSingle(s => s.Type == "blank", project.Slides);
        Assert.AreEqual(project.Slides[0].Id, Assert.ContainsSingle(project.Arrangement.Order));
    }

    [TestMethod]
    public async Task ImportPresentationAsync_copies_bundle_into_local_collection_and_assigns_library_and_playlist()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var importRoot = Path.Combine(Path.GetTempPath(), "church-presenter-imports", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var sourcePath = TestPresentationBundles.WriteBundle(importRoot, "sermon.cpres", "Sunday Sermon");
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        var playlistRegistry = new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance);
        var catalog = new CatalogService(paths, libraryRegistry, playlistRegistry, cpres, new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance), NullLogger<CatalogService>.Instance);
        var projects = new PresentationProjectService(paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var presentations = new PresentationDocumentService(paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        var service = new LocalCollectionService(paths, catalog, presentations, projects, NullLogger<LocalCollectionService>.Instance);

        var result = await service.ImportPresentationAsync(sourcePath, null, null, "Songs", "Sunday Set");
        await catalog.LoadAsync();

        Assert.IsTrue(PresentationStorageUtilities.Exists(paths.ResolvePresentationPath(result.LocalPath)));
        Assert.IsTrue(Guid.TryParse(result.LibraryId, out _));
        Assert.IsTrue(Guid.TryParse(result.PlaylistId, out _));
        Assert.ContainsSingle(l => l.Id == result.LibraryId && l.Presentations.Any(p => p.Path == result.LocalPath), catalog.Catalog.Libraries);
        Assert.ContainsSingle(p => p.Id == result.PlaylistId && p.Items.Any(i => i.Path == result.LocalPath), catalog.Catalog.Playlists);
    }

    [TestMethod]
    public async Task ImportLibraryAsync_imports_all_presentations_into_named_library()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var importRoot = Path.Combine(Path.GetTempPath(), "church-presenter-imports", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        TestPresentationBundles.WriteBundle(importRoot, "alpha.cpres", "Alpha");
        TestPresentationBundles.WriteBundle(importRoot, "beta.cpres", "Beta");

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        var playlistRegistry = new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance);
        var catalog = new CatalogService(paths, libraryRegistry, playlistRegistry, cpres, new ContentMaintenanceLogService(paths, NullLogger<ContentMaintenanceLogService>.Instance), NullLogger<CatalogService>.Instance);
        var projects = new PresentationProjectService(paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var presentations = new PresentationDocumentService(paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        var service = new LocalCollectionService(paths, catalog, presentations, projects, NullLogger<LocalCollectionService>.Instance);

        var result = await service.ImportLibraryAsync(importRoot, "Seasonal");
        await catalog.LoadAsync();

        Assert.IsTrue(Guid.TryParse(result.LibraryId, out _));
        Assert.HasCount(2, result.ImportedPresentationPaths);
        Assert.ContainsSingle(l => l.Id == result.LibraryId && l.Presentations.Count == 2, catalog.Catalog.Libraries);
        Assert.IsNotEmpty(result.ImportedPresentationPaths);
        Assert.IsTrue(result.ImportedPresentationPaths.All(path => PresentationStorageUtilities.Exists(paths.ResolvePresentationPath(path))));
    }
}