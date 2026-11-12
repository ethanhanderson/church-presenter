using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>
/// A real temp content root with real registries and a real <see cref="CatalogService"/>.
/// Only the Media Bin is a mock, because it is a dependency and not the unit under test.
/// </summary>
internal sealed class SidebarHarness
{
    private SidebarHarness(string root, Mock<IContentDirectoryService> paths)
    {
        Root = root;
        Paths = paths;
    }

    public string Root { get; }

    public Mock<IContentDirectoryService> Paths { get; }

    public CatalogService Catalog { get; private set; } = null!;

    public ContentChangeBus Bus { get; private set; } = null!;

    public List<ContentChangeEvent> Events { get; } = new();

    public Mock<IMediaLibraryService> Media { get; } = new();

    public SidebarCatalogCommands Commands { get; private set; } = null!;

    public static async Task<SidebarHarness> CreateAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.Object.EnsureDocumentsLayoutAsync();

        var harness = new SidebarHarness(root, paths);
        harness.Media.Setup(m => m.GetRootItemsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<MediaLibraryItem>());
        harness.Bus = new ContentChangeBus(NullLogger<ContentChangeBus>.Instance);
        harness.Bus.Changed += (_, change) => harness.Events.Add(change);
        harness.Catalog = harness.NewCatalog();
        await harness.Catalog.LoadAsync();
        harness.Commands = harness.NewCommands(harness.Catalog);
        return harness;
    }

    /// <summary>A brand-new catalog service over the same files, so a test proves the disk and not the memory.</summary>
    public CatalogService NewCatalog()
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        return new CatalogService(
            Paths.Object,
            new LibraryRegistryService(Paths.Object, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(Paths.Object, NullLogger<PlaylistRegistryService>.Instance),
            cpres,
            new ContentMaintenanceLogService(Paths.Object, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance,
            Bus);
    }

    public SidebarCatalogCommands NewCommands(CatalogService catalog)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(Paths.Object, cpres, NullLogger<PresentationProjectService>.Instance);
        var documents = new PresentationDocumentService(Paths.Object, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        var actions = new PresentationItemActionService(
            Paths.Object,
            catalog,
            new WorkspaceService(Paths.Object, NullLogger<WorkspaceService>.Instance),
            new SettingsService(
                Paths.Object,
                new SharedConfigService(Paths.Object, NullLogger<SharedConfigService>.Instance),
                new MachineStateService(Paths.Object, NullLogger<MachineStateService>.Instance),
                NullLogger<SettingsService>.Instance),
            projects,
            documents,
            cpres,
            NullLogger<PresentationItemActionService>.Instance,
            Bus);
        return new SidebarCatalogCommands(catalog, Bus, actions, Media.Object, null, Paths.Object);
    }

    /// <summary>Loads the files with a fresh service instance and no write-back (the external-refresh path).</summary>
    public async Task<CatalogDto> ReloadAsync()
    {
        var fresh = NewCatalog();
        await fresh.LoadAsync(ContentMaintenanceTrigger.ExternalSync);
        return fresh.Catalog;
    }

    public string PlaylistsIndexPath => Paths.Object.GetPlaylistsIndexPath();

    /// <summary>Writes a presentation bundle under the content root and returns its content-relative path.</summary>
    public string WritePresentation(string title)
    {
        var absolute = TestPresentationBundles.WriteBundle(Paths.Object.GetPresentationsDirectory(), title + ".cpres", title, Guid.NewGuid().ToString("N"));
        return Paths.Object.ToContentRelativePath(absolute);
    }

    /// <summary>Adds a library that lists the given presentation paths and saves the catalog.</summary>
    public async Task<LibraryDto> AddLibraryAsync(string name, params string[] presentationPaths)
    {
        var library = new LibraryDto
        {
            Id = Guid.NewGuid().ToString(),
            Name = name,
            CreatedAt = DateTime.UtcNow.ToString("O"),
            Presentations = presentationPaths
                .Select(p => PresentationRefDto.CreatePresentationOccurrence(p, Path.GetFileName(p), DateTime.UtcNow.ToString("O")))
                .ToList(),
        };
        Catalog.Catalog.Libraries.Add(library);
        await Catalog.SaveAsync();
        return library;
    }

    public PlaylistDto Playlist(string id) => Catalog.Catalog.Playlists.Single(p => p.Id == id);

    public static string Id(SidebarCommandResult result)
    {
        if (!result.Success)
            throw new InvalidOperationException($"Command failed with {result.Error}.");
        return result.AffectedIds.Single();
    }
}
