using System.Globalization;
using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote.SupabaseSupport;
using Supabase.Postgrest;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace ChurchPresenter.Cloud.SetLists;

/// <summary>PostgREST implementation of <see cref="ISundayManagerGateway"/> over schema <c>music</c>. Not in DI. Gap: C714 (not tested against the live project).</summary>
internal sealed class SundayManagerGateway : ISundayManagerGateway
{
    private readonly global::Supabase.Client _client;

    public SundayManagerGateway(global::Supabase.Client client) => _client = client;

    /// <summary>Builds a client for schema <c>music</c>. The caller signs it in with the session of the Sunday Manager auth client.</summary>
    internal static global::Supabase.Client CreateClient(CloudEndpoint endpoint)
    {
        var options = new global::Supabase.SupabaseOptions
        {
            Schema = "music",
            AutoRefreshToken = true,
            AutoConnectRealtime = false,
            SessionHandler = new InMemorySessionHandler(),
        };
        return new global::Supabase.Client(endpoint.Url.GetLeftPart(UriPartial.Authority), endpoint.PublishableKey, options);
    }

    public async Task<IReadOnlyList<ExternalSetGroup>> ListGroupsAsync(CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(() => _client.From<GroupRow>().Order("play_order", Constants.Ordering.Ascending).Get(), cancellationToken).ConfigureAwait(false);
        return rows.Models.Select(g => new ExternalSetGroup(g.Id, g.Name)).ToList();
    }

    public async Task<IReadOnlyList<ExternalSet>> ListSetsAsync(Guid groupId, DateOnly from, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            () => _client.From<SetRow>()
                .Filter("group_id", Constants.Operator.Equals, groupId.ToString())
                .Filter("service_date", Constants.Operator.GreaterThanOrEqual, from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                .Order("service_date", Constants.Ordering.Ascending)
                .Get(),
            cancellationToken).ConfigureAwait(false);
        return rows.Models.Select(s => s.ToSet()).ToList();
    }

    public async Task<ExternalSet?> GetSetAsync(Guid setId, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            () => _client.From<SetRow>().Filter("id", Constants.Operator.Equals, setId.ToString()).Get(),
            cancellationToken).ConfigureAwait(false);
        return rows.Models.FirstOrDefault()?.ToSet();
    }

    public async Task<IReadOnlyList<ExternalSetSong>> GetSetSongsAsync(Guid setId, CancellationToken cancellationToken)
    {
        var setSongs = (await QueryAsync(
            () => _client.From<SetSongRow>()
                .Filter("set_id", Constants.Operator.Equals, setId.ToString())
                .Order("position", Constants.Ordering.Ascending)
                .Get(),
            cancellationToken).ConfigureAwait(false)).Models;
        if (setSongs.Count == 0)
            return [];

        var songs = (await ReadByIdsAsync<SongRow>(setSongs.Select(s => s.SongId), cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.Id);
        var arrangements = (await ReadByIdsAsync<ArrangementRow>(
                setSongs.Where(s => s.ArrangementId is not null).Select(s => s.ArrangementId!.Value), cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.Id);
        return setSongs.Select(s => Join(s, songs, arrangements)).ToList();
    }

    public async Task<IReadOnlyList<PresenterLink>> GetPresenterLinksAsync(Guid groupId, IReadOnlyCollection<Guid> songIds, CancellationToken cancellationToken)
    {
        if (songIds.Count == 0)
            return [];

        var rows = await QueryAsync(
            () => _client.From<LinkRow>()
                .Filter("group_id", Constants.Operator.Equals, groupId.ToString())
                .Filter("song_id", Constants.Operator.In, songIds.Select(id => id.ToString()).ToList())
                .Get(),
            cancellationToken).ConfigureAwait(false);
        return rows.Models
            .Select(r => new PresenterLink(r.Id, r.GroupId, r.SongId, r.LocalPresentationId, r.Status ?? "linked", r.LocalUpdatedAt))
            .ToList();
    }

    public async Task UpsertPresenterLinkAsync(PresenterLink link, CancellationToken cancellationToken)
    {
        if (link.Id is { } id)
        {
            await QueryAsync(
                () => _client.From<LinkRow>()
                    .Filter("id", Constants.Operator.Equals, id.ToString())
                    .Set(r => r.LocalPresentationId!, link.LocalPresentationId)
                    .Set(r => r.Status!, link.Status)
                    .Set(r => r.LocalUpdatedAt!, link.LocalUpdatedAt)
                    .Update(),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        var row = new LinkRow
        {
            Id = Guid.NewGuid(),
            GroupId = link.GroupId,
            SongId = link.SongId,
            LocalPresentationId = link.LocalPresentationId,
            Status = link.Status,
            LocalUpdatedAt = link.LocalUpdatedAt,
        };
        await QueryAsync(() => _client.From<LinkRow>().Insert(row), cancellationToken).ConfigureAwait(false);
    }

    private static ExternalSetSong Join(SetSongRow row, IReadOnlyDictionary<Guid, SongRow> songs, IReadOnlyDictionary<Guid, ArrangementRow> arrangements)
    {
        songs.TryGetValue(row.SongId, out var song);
        ArrangementRow? arrangement = null;
        if (row.ArrangementId is { } arrangementId)
            arrangements.TryGetValue(arrangementId, out arrangement);
        return new ExternalSetSong(row.SongId, row.Position, song?.Title ?? string.Empty, song?.Lyrics ?? string.Empty, row.ArrangementId, arrangement?.Name, row.KeyOverride);
    }

    private async Task<IReadOnlyList<T>> ReadByIdsAsync<T>(IEnumerable<Guid> ids, CancellationToken cancellationToken)
        where T : BaseModel, new()
    {
        var wanted = ids.Distinct().Select(id => id.ToString()).ToList();
        if (wanted.Count == 0)
            return [];

        var rows = await QueryAsync(() => _client.From<T>().Filter("id", Constants.Operator.In, wanted).Get(), cancellationToken).ConfigureAwait(false);
        return rows.Models;
    }

    private async Task<T> QueryAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        await CloudSession.RequireAsync(_client, cancellationToken).ConfigureAwait(false);
        return await CloudErrorMapper.GuardAsync(operation, cancellationToken).ConfigureAwait(false);
    }

    [Table("music_groups")]
    internal sealed class GroupRow : BaseModel
    {
        [PrimaryKey("id")] public Guid Id { get; set; }
        [Column("name")] public string Name { get; set; } = string.Empty;
    }

    [Table("sets")]
    internal sealed class SetRow : BaseModel
    {
        [PrimaryKey("id")] public Guid Id { get; set; }
        [Column("group_id")] public Guid GroupId { get; set; }
        [Column("service_date")] public string ServiceDate { get; set; } = string.Empty;
        [Column("notes")] public string? Notes { get; set; }

        public ExternalSet ToSet() =>
            new(Id, GroupId, DateOnly.ParseExact(ServiceDate[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture), Notes);
    }

    [Table("set_songs")]
    internal sealed class SetSongRow : BaseModel
    {
        [PrimaryKey("id")] public Guid Id { get; set; }
        [Column("set_id")] public Guid SetId { get; set; }
        [Column("song_id")] public Guid SongId { get; set; }
        [Column("position")] public int Position { get; set; }
        [Column("arrangement_id")] public Guid? ArrangementId { get; set; }
        [Column("key_override")] public string? KeyOverride { get; set; }
    }

    [Table("songs")]
    internal sealed class SongRow : BaseModel
    {
        [PrimaryKey("id")] public Guid Id { get; set; }
        [Column("title")] public string Title { get; set; } = string.Empty;
        [Column("lyrics")] public string? Lyrics { get; set; }
    }

    [Table("song_arrangements")]
    internal sealed class ArrangementRow : BaseModel
    {
        [PrimaryKey("id")] public Guid Id { get; set; }
        [Column("name")] public string Name { get; set; } = string.Empty;
    }

    [Table("presenter_links")]
    internal sealed class LinkRow : BaseModel
    {
        [PrimaryKey("id", true)] public Guid Id { get; set; }
        [Column("group_id")] public Guid GroupId { get; set; }
        [Column("song_id")] public Guid SongId { get; set; }
        [Column("local_presentation_id")] public string? LocalPresentationId { get; set; }
        [Column("status")] public string? Status { get; set; }
        [Column("local_updated_at")] public DateTimeOffset? LocalUpdatedAt { get; set; }
    }
}
