using System.Globalization;
using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.SetLists;

/// <summary>Sunday Manager (schema <c>music</c>) implementation of <see cref="ISetListSource"/>. Not in DI. Gap: C714 (the live gateway is untested; the project is paused).</summary>
public sealed class SundayManagerSetListSource : ISetListSource
{
    private readonly ISundayManagerGateway _gateway;
    private readonly ISongPresentationFactory _factory;
    private readonly ICatalogService _catalog;
    private readonly IContentDirectoryService _paths;
    private readonly TimeProvider _time;

    /// <remarks>Requires: the client targets schema <c>music</c> (see <c>SundayManagerGateway.CreateClient</c>) and holds the Sunday Manager session.</remarks>
    public SundayManagerSetListSource(
        global::Supabase.Client client,
        ISongPresentationFactory factory,
        ICatalogService catalog,
        IContentDirectoryService paths)
        : this(new SundayManagerGateway(client), factory, catalog, paths, TimeProvider.System)
    {
    }

    internal SundayManagerSetListSource(
        ISundayManagerGateway gateway,
        ISongPresentationFactory factory,
        ICatalogService catalog,
        IContentDirectoryService paths,
        TimeProvider time)
    {
        _gateway = gateway;
        _factory = factory;
        _catalog = catalog;
        _paths = paths;
        _time = time;
    }

    public Task<IReadOnlyList<ExternalSetGroup>> ListGroupsAsync(CancellationToken cancellationToken = default) =>
        _gateway.ListGroupsAsync(cancellationToken);

    public Task<IReadOnlyList<ExternalSet>> ListUpcomingSetsAsync(Guid groupId, DateOnly from, CancellationToken cancellationToken = default) =>
        _gateway.ListSetsAsync(groupId, from, cancellationToken);

    public async Task<SetListPullResult> PullSetAsync(Guid setId, string libraryId, CancellationToken cancellationToken = default)
    {
        var set = await _gateway.GetSetAsync(setId, cancellationToken).ConfigureAwait(false)
            ?? throw new CloudException(new CloudFailure.InvalidArgument());
        var groups = await _gateway.ListGroupsAsync(cancellationToken).ConfigureAwait(false);
        var songs = (await _gateway.GetSetSongsAsync(setId, cancellationToken).ConfigureAwait(false)).OrderBy(s => s.Position).ToList();

        await _catalog.LoadAsync().ConfigureAwait(false);
        if (!_catalog.Catalog.Libraries.Any(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("The library does not exist.", nameof(libraryId));

        var links = await _gateway.GetPresenterLinksAsync(set.GroupId, songs.Select(s => s.SongId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var index = new LocalSongIndex(_catalog, _paths, libraryId);
        var resolved = new List<ResolvedSong>();
        foreach (var song in songs)
        {
            var link = links.FirstOrDefault(l => l.SongId == song.SongId);
            resolved.Add(await ResolveAsync(set, song, link, libraryId, index, cancellationToken).ConfigureAwait(false));
        }

        var groupName = groups.FirstOrDefault(g => g.Id == set.GroupId)?.Name ?? "Set";
        var playlistId = await SavePlaylistAsync(set, groupName, resolved).ConfigureAwait(false);
        return Tally(playlistId, resolved);
    }

    private async Task<ResolvedSong> ResolveAsync(
        ExternalSet set,
        ExternalSetSong song,
        PresenterLink? link,
        string libraryId,
        LocalSongIndex index,
        CancellationToken cancellationToken)
    {
        var linked = string.IsNullOrWhiteSpace(link?.LocalPresentationId) ? null : index.FindById(link!.LocalPresentationId!);
        if (linked is not null)
            return new ResolvedSong(song, linked, SongOutcome.Matched, false);

        var byTitle = index.FindByTitle(song.Title);
        if (byTitle is not null)
            return new ResolvedSong(song, byTitle.Ref, SongOutcome.Matched, byTitle.Count > 1);

        if (string.IsNullOrWhiteSpace(song.Lyrics))
            return new ResolvedSong(song, MissingRef(song), SongOutcome.Missing, false);

        return await CreateAsync(set, song, link, libraryId, index, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ResolvedSong> CreateAsync(
        ExternalSet set,
        ExternalSetSong song,
        PresenterLink? link,
        string libraryId,
        LocalSongIndex index,
        CancellationToken cancellationToken)
    {
        var id = await _factory.CreateFromLyricsAsync(song, libraryId, cancellationToken).ConfigureAwait(false);
        await _catalog.LoadAsync().ConfigureAwait(false);
        var created = index.FindById(id) ?? throw new InvalidOperationException("The new presentation is not in the catalog.");
        if (link is null)
        {
            // An existing link row is shared with other PCs and is never re-pointed; only a missing row is inserted.
            var row = new PresenterLink(null, set.GroupId, song.SongId, id, "linked", _time.GetUtcNow());
            await _gateway.UpsertPresenterLinkAsync(row, cancellationToken).ConfigureAwait(false);
        }

        return new ResolvedSong(song, created, SongOutcome.Created, false);
    }

    private async Task<string> SavePlaylistAsync(ExternalSet set, string groupName, IReadOnlyList<ResolvedSong> resolved)
    {
        await _catalog.LoadAsync().ConfigureAwait(false);
        var now = _time.GetUtcNow();
        var playlist = SetPlaylistItems.Find(_catalog.Catalog, set.Id);
        if (playlist is null)
        {
            playlist = new PlaylistDto
            {
                Id = Guid.NewGuid().ToString(),
                Name = SetPlaylistItems.PlaylistName(groupName, set.ServiceDate),
                CreatedAt = now.ToString("O", CultureInfo.InvariantCulture),
            };
            _catalog.Catalog.Playlists.Add(playlist);
        }

        playlist.Items = SetPlaylistItems.Build(playlist.Items, resolved, KnownPaths());
        playlist.UpdatedAt = now.ToString("O", CultureInfo.InvariantCulture);
        SetPlaylistItems.WriteLink(playlist, set, now);
        await _catalog.SaveAsync().ConfigureAwait(false);
        return playlist.Id;
    }

    private HashSet<string> KnownPaths() =>
        _catalog.Catalog.Libraries.SelectMany(l => l.Presentations).Select(p => p.Path.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private PresentationRefDto MissingRef(ExternalSetSong song)
    {
        var title = song.Title.Trim();
        var folder = ContentNaming.SanitizeFileName(title);
        var path = _paths.ToContentRelativePath(_paths.GeneratePresentationPath(folder));
        return PresentationRefDto.CreatePresentationOccurrence(path, title, _time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
    }

    private static SetListPullResult Tally(string playlistId, IReadOnlyList<ResolvedSong> resolved) =>
        new(
            playlistId,
            resolved.Count(r => r.Outcome == SongOutcome.Matched),
            resolved.Count(r => r.Outcome == SongOutcome.Created),
            resolved.Count(r => r.Outcome == SongOutcome.Missing),
            resolved.Count(r => r.Ambiguous));
}
