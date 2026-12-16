using ChurchPresenter.Cloud.SetLists;
using ChurchPresenter.Core.Cpres;
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Cloud.SetLists;

/// <summary>Network stand-in for the Sunday Manager project: plain lists, plus a record of every write.</summary>
internal sealed class InMemoryGateway : ISundayManagerGateway
{
    public List<ExternalSetGroup> Groups { get; } = [];
    public List<ExternalSet> Sets { get; } = [];
    public Dictionary<Guid, List<ExternalSetSong>> SetSongs { get; } = [];
    public List<PresenterLink> Links { get; } = [];
    public List<PresenterLink> Upserts { get; } = [];

    public Task<IReadOnlyList<ExternalSetGroup>> ListGroupsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalSetGroup>>(Groups.ToList());

    public Task<IReadOnlyList<ExternalSet>> ListSetsAsync(Guid groupId, DateOnly from, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalSet>>(Sets.Where(s => s.GroupId == groupId && s.ServiceDate >= from).OrderBy(s => s.ServiceDate).ToList());

    public Task<ExternalSet?> GetSetAsync(Guid setId, CancellationToken cancellationToken) =>
        Task.FromResult(Sets.FirstOrDefault(s => s.Id == setId));

    public Task<IReadOnlyList<ExternalSetSong>> GetSetSongsAsync(Guid setId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalSetSong>>(SetSongs.TryGetValue(setId, out var songs) ? songs.OrderBy(s => s.Position).ToList() : []);

    public Task<IReadOnlyList<PresenterLink>> GetPresenterLinksAsync(Guid groupId, IReadOnlyCollection<Guid> songIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PresenterLink>>(Links.Where(l => l.GroupId == groupId && songIds.Contains(l.SongId)).ToList());

    public Task UpsertPresenterLinkAsync(PresenterLink link, CancellationToken cancellationToken)
    {
        Upserts.Add(link);
        Links.RemoveAll(l => l.GroupId == link.GroupId && l.SongId == link.SongId);
        Links.Add(link with { Id = link.Id ?? Guid.NewGuid() });
        return Task.CompletedTask;
    }
}

/// <summary>The real catalog and creation services over a temp content root, with the gateway double.</summary>
internal sealed class SetListKit
{
    public static readonly Guid GroupId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid SetId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public FakeContentDirectoryService Paths { get; }
    public CatalogService Catalog { get; }
    public PresentationProjectService Projects { get; }
    public LocalCollectionService Collection { get; }
    public SongPresentationFactory Factory { get; }
    public InMemoryGateway Gateway { get; } = new();
    public SundayManagerSetListSource Source { get; }

    private SetListKit(string root)
    {
        Paths = TestContentPaths.Create(root);
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        Catalog = new CatalogService(
            Paths,
            new LibraryRegistryService(Paths, NullLogger<LibraryRegistryService>.Instance),
            new PlaylistRegistryService(Paths, NullLogger<PlaylistRegistryService>.Instance),
            cpres,
            new ContentMaintenanceLogService(Paths, NullLogger<ContentMaintenanceLogService>.Instance),
            NullLogger<CatalogService>.Instance);
        Projects = new PresentationProjectService(Paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var documents = new PresentationDocumentService(Paths, cpres, Projects, NullLogger<PresentationDocumentService>.Instance);
        Collection = new LocalCollectionService(Paths, Catalog, documents, Projects, NullLogger<LocalCollectionService>.Instance);
        Factory = new SongPresentationFactory(Collection, Catalog, Projects);
        Source = new SundayManagerSetListSource(Gateway, Factory, Catalog, Paths, TimeProvider.System);
        Gateway.Groups.Add(new ExternalSetGroup(GroupId, "Worship Team"));
        Gateway.Sets.Add(new ExternalSet(SetId, GroupId, new DateOnly(2026, 11, 22), null));
    }

    public static async Task<SetListKit> CreateAsync()
    {
        var kit = new SetListKit(Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N")));
        await kit.Paths.EnsureDocumentsLayoutAsync();
        await kit.Catalog.LoadAsync();
        return kit;
    }

    /// <summary>Adds an empty library and returns its id.</summary>
    public async Task<string> AddLibraryAsync(string name)
    {
        await Catalog.LoadAsync();
        var id = Guid.NewGuid().ToString();
        Catalog.Catalog.Libraries.Add(new LibraryDto { Id = id, Name = name });
        await Catalog.SaveAsync();
        await Catalog.LoadAsync();
        return id;
    }

    /// <summary>Creates a blank local presentation in a library and returns its manifest id.</summary>
    public async Task<string> AddPresentationAsync(string title, string libraryId)
    {
        var created = await Collection.CreatePresentationAsync(title, libraryId, null, null, null);
        return Projects.Open(created.LocalPath).Manifest.PresentationId;
    }

    public ExternalSetSong Song(Guid id, int position, string title, string lyrics, string? arrangement = null) =>
        new(id, position, title, lyrics, arrangement is null ? null : Guid.NewGuid(), arrangement, null);

    public void SetSongs(params ExternalSetSong[] songs) => Gateway.SetSongs[SetId] = songs.ToList();

    public async Task<PlaylistDto> PlaylistAsync(string playlistId)
    {
        await Catalog.LoadAsync();
        return Catalog.Catalog.Playlists.Single(p => p.Id == playlistId);
    }
}
