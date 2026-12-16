using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Show.Sidebar;

namespace ChurchPresenter.Services.Show.Take;

/// <summary>A request to take one playlist row live, by id or by a step from the playlist's live row.</summary>
/// <param name="PlaylistId">Playlist id.</param>
/// <param name="ItemId">Row id, or null when <paramref name="Step"/> is set.</param>
/// <param name="Step">Relative move from the playlist's live row, or null when <paramref name="ItemId"/> is set.</param>
/// <param name="Source">Who asked. Every dispatch of the take carries it (I13, I162).</param>
/// <param name="CorrelationId">Correlation id. Null: a new one.</param>
public sealed record PlaylistItemTakeRequest(
    string PlaylistId,
    string? ItemId,
    SlideStep? Step,
    LiveCommandSource Source,
    string? CorrelationId = null);

/// <summary>Why a playlist row take did not go live.</summary>
public enum PlaylistItemTakeError
{
    /// <summary>Taken.</summary>
    None,

    /// <summary>Not exactly one of <see cref="PlaylistItemTakeRequest.ItemId"/> and <see cref="PlaylistItemTakeRequest.Step"/> is set.</summary>
    InvalidRequest,

    /// <summary>No playlist has this id.</summary>
    PlaylistNotFound,

    /// <summary>The row id is not in the playlist, or a step passed an end of the playlist (no wrap).</summary>
    ItemNotFound,

    /// <summary>A Next or Previous step needs a live row of the playlist and none is recorded.</summary>
    NoLiveRow,

    /// <summary>The row was found but its activation failed; see <see cref="PlaylistItemTakeResult.Message"/>.</summary>
    ActivationFailed,
}

/// <summary>Result of a playlist row take.</summary>
/// <param name="Error">None on success.</param>
/// <param name="Message">Plain words for the operator.</param>
/// <param name="ItemId">The resolved row id.</param>
public sealed record PlaylistItemTakeResult(PlaylistItemTakeError Error, string? Message = null, string? ItemId = null)
{
    /// <summary>Whether the row was taken.</summary>
    public bool Succeeded => Error == PlaylistItemTakeError.None;
}

/// <summary>
/// Takes a playlist row live for macros (<c>takePlaylistItem</c>): resolves a row id or a step, then activates the row the same way
/// as the operator (<see cref="IPlaylistItemActivationService.ActivateAsync"/>).
/// Gap: C816 (b) (the activation service takes no source or correlation id).
/// </summary>
public interface IPlaylistItemTakeService
{
    /// <summary>
    /// Resolves and takes one row.
    /// Ensures: rows are read from the in-memory catalog (<c>ICatalogService.Catalog</c>) in playlist order; ids compare case-insensitively.
    /// Ensures: a step moves from the playlist's live row: the row last taken in that playlist by this service or by the operator's
    /// activation. First and Last need no live row; Next and Previous without one return NoLiveRow. Steps do not wrap: Next on the
    /// last row and Previous on the first return ItemNotFound. Every error dispatches nothing.
    /// Ensures: every dispatch of the take carries <see cref="PlaylistItemTakeRequest.Source"/> and the correlation id (I162).
    /// Ensures: a successful take records the row as the playlist's live row; never changes the catalog, selection, or documents (I14).
    /// Ensures: takes in one playlist run one at a time (resolve, activate, record), so two concurrent Next steps take two different rows.
    /// The playlist gate is not reentrant: the activation must not await a take on the same playlist. Today it does not (its slide actions
    /// run through the legacy <c>ExecuteForSlide(slide)</c>, which does not await macro runs). See C816.
    /// </summary>
    Task<PlaylistItemTakeResult> TakeAsync(PlaylistItemTakeRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// The live-row cursor of each playlist: the row last taken in that playlist (C816). <see cref="PlaylistItemTakeService"/> records its own takes.
/// The operator activation path records its takes through <see cref="RecordLiveRow"/>, so a macro Next step moves from the row the operator took.
/// Gap: C816 (a macro row take does not carry the request source and correlation id yet).
/// </summary>
public interface IPlaylistLiveRowCursor
{
    /// <summary>
    /// Records <paramref name="itemId"/> as the live row of <paramref name="playlistId"/>.
    /// Requires: called only after the activation of that row succeeded. Ensures: in memory only; ids compare case-insensitively; a blank id is a no-op.
    /// </summary>
    void RecordLiveRow(string playlistId, string itemId);

    /// <summary>Gets the recorded live row id of the playlist, or null when none is recorded.</summary>
    string? GetLiveRow(string playlistId);
}

/// <summary>The playlist row take port and its live-row cursor. One instance per process (singleton), so both callers share the cursor.</summary>
public sealed class PlaylistItemTakeService(
    ICatalogService catalog,
    IPlaylistItemActivationService activation) : IPlaylistItemTakeService, IPlaylistLiveRowCursor
{
    private readonly ICatalogService _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IPlaylistItemActivationService _activation = activation ?? throw new ArgumentNullException(nameof(activation));
    private const int NoLive = int.MinValue;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _liveRows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SemaphoreSlim> _playlistGates = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<PlaylistItemTakeResult> TakeAsync(PlaylistItemTakeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if ((request.ItemId is null) == (request.Step is null))
            return new PlaylistItemTakeResult(PlaylistItemTakeError.InvalidRequest, "Name exactly one row id or one step.");

        PlaylistDto? playlist = _catalog.Catalog?.Playlists.FirstOrDefault(candidate => SameId(candidate.Id, request.PlaylistId));
        if (playlist is null)
            return new PlaylistItemTakeResult(PlaylistItemTakeError.PlaylistNotFound, $"No playlist has the id '{request.PlaylistId}'.");

        // One take at a time per playlist: resolve, activate, and record are one unit, so two concurrent Next steps take different rows.
        SemaphoreSlim playlistGate = GateOf(playlist.Id);
        await playlistGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await TakeRowAsync(playlist, request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = playlistGate.Release();
        }
    }

    /// <inheritdoc />
    public void RecordLiveRow(string playlistId, string itemId)
    {
        // A blank id names no row; the cursor stays as it was.
        if (string.IsNullOrWhiteSpace(playlistId) || string.IsNullOrWhiteSpace(itemId))
            return;

        lock (_gate)
            _liveRows[playlistId] = itemId;
    }

    /// <inheritdoc />
    public string? GetLiveRow(string playlistId)
    {
        lock (_gate)
            return _liveRows.TryGetValue(playlistId, out string? itemId) ? itemId : null;
    }

    private async Task<PlaylistItemTakeResult> TakeRowAsync(PlaylistDto playlist, PlaylistItemTakeRequest request, CancellationToken cancellationToken)
    {
        PlaylistItemTakeResult target = request.Step is { } step ? ResolveStep(playlist, step) : ResolveId(playlist, request.ItemId!);
        if (!target.Succeeded)
            return target;

        // Gap C816 (b): the activation service takes no source or correlation id, so the row's dispatches do not carry the request ids yet.
        SidebarCommandResult activated = await _activation.ActivateAsync(playlist.Id, target.ItemId!, cancellationToken).ConfigureAwait(false);
        if (!activated.Success)
            return new PlaylistItemTakeResult(PlaylistItemTakeError.ActivationFailed, activated.Message ?? activated.Error.ToString(), target.ItemId);

        RecordLiveRow(playlist.Id, target.ItemId!);
        return target;
    }

    private SemaphoreSlim GateOf(string playlistId)
    {
        lock (_gate)
        {
            if (!_playlistGates.TryGetValue(playlistId, out SemaphoreSlim? gate))
            {
                gate = new SemaphoreSlim(1, 1);
                _playlistGates[playlistId] = gate;
            }

            return gate;
        }
    }

    private static PlaylistItemTakeResult ResolveId(PlaylistDto playlist, string itemId)
    {
        PresentationRefDto? row = playlist.Items.FirstOrDefault(candidate => SameId(candidate.ItemId, itemId));
        return row is null
            ? new PlaylistItemTakeResult(PlaylistItemTakeError.ItemNotFound, $"The playlist has no row '{itemId}'.")
            : new PlaylistItemTakeResult(PlaylistItemTakeError.None, ItemId: row.ItemId);
    }

    // First and Last need no live row. A recorded live row that is no longer in the playlist counts as no live row.
    private PlaylistItemTakeResult ResolveStep(PlaylistDto playlist, SlideStep step)
    {
        List<PresentationRefDto> rows = playlist.Items.Where(row => !string.IsNullOrWhiteSpace(row.ItemId)).ToList();
        int index = step switch
        {
            SlideStep.First => 0,
            SlideStep.Last => rows.Count - 1,
            _ => LiveIndex(playlist.Id, rows),
        };
        if (index == NoLive)
            return new PlaylistItemTakeResult(PlaylistItemTakeError.NoLiveRow, "No row of this playlist is live.");

        index += step switch
        {
            SlideStep.Next => 1,
            SlideStep.Previous => -1,
            _ => 0,
        };
        return index >= 0 && index < rows.Count
            ? new PlaylistItemTakeResult(PlaylistItemTakeError.None, ItemId: rows[index].ItemId)
            : new PlaylistItemTakeResult(PlaylistItemTakeError.ItemNotFound, "The step passed an end of the playlist.");
    }

    private int LiveIndex(string playlistId, List<PresentationRefDto> rows)
    {
        string? live = GetLiveRow(playlistId);
        int index = live is null ? -1 : rows.FindIndex(row => SameId(row.ItemId, live));
        return index < 0 ? NoLive : index;
    }

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
