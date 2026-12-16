using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <inheritdoc />
/// <remarks>
/// This is the only sidebar service that holds <see cref="ICueDispatcher"/> (invariant I1).
/// Header and cue actions run through <see cref="ISlideActionExecutionService"/>, which expands them into live
/// commands. That service starts the dispatch and does not wait for it, so a success here means "dispatch started".
/// </remarks>
public sealed class PlaylistItemActivationService : IPlaylistItemActivationService
{
    private readonly ICatalogService _catalog;
    private readonly ICueDispatcher _dispatcher;
    private readonly ISlideActionExecutionService _actions;
    private readonly IMediaLibraryService _mediaLibrary;
    private readonly ICuePreparationService _cuePreparation;
    private readonly object _playedGate = new();
    // The playlist row last taken for each media source (the resolved path of its cue), so a PlayNext end finds the row after it (C737).
    private readonly Dictionary<string, PlayedRow> _playedRows = new(StringComparer.OrdinalIgnoreCase);

    private sealed record PlayedRow(string PlaylistId, string ItemId);

    public PlaylistItemActivationService(
        ICatalogService catalog,
        ICueDispatcher dispatcher,
        ISlideActionExecutionService actions,
        IMediaLibraryService mediaLibrary,
        ICuePreparationService cuePreparation,
        IMediaPlayNextSource playNext)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
        _cuePreparation = cuePreparation ?? throw new ArgumentNullException(nameof(cuePreparation));
        ArgumentNullException.ThrowIfNull(playNext);
        playNext.MediaPlayNextRequested += OnMediaPlayNextRequested;
    }

    /// <inheritdoc />
    public Task<SidebarCommandResult> ActivateAsync(string playlistId, string itemId, CancellationToken cancellationToken)
    {
        var playlist = _catalog.Catalog.Playlists.FirstOrDefault(p => SameId(p.Id, playlistId));
        var item = playlist?.Items.FirstOrDefault(i => SameId(i.ItemId, itemId));
        if (item == null)
            return Task.FromResult(SidebarCommandResult.Fail(SidebarCommandError.NotFound));

        return item.ItemKind switch
        {
            PlaylistItemKind.Header or PlaylistItemKind.Cue => Task.FromResult(RunActions(item)),
            PlaylistItemKind.MediaReference => ActivateMediaAsync(playlist!.Id, item, cancellationToken),
            PlaylistItemKind.VideoStream => ActivateStreamAsync(item, isAudio: false, cancellationToken),
            PlaylistItemKind.AudioStream => ActivateStreamAsync(item, isAudio: true, cancellationToken),
            PlaylistItemKind.Placeholder => Task.FromResult(SidebarCommandResult.Fail(SidebarCommandError.InvalidTarget)),
            _ => Task.FromResult(SidebarCommandResult.Ok()),
        };
    }

    /// <summary>Dispatches the row's actions in order. A row with no actions is a valid no-op (LIB-009a).</summary>
    private SidebarCommandResult RunActions(PresentationRefDto item)
    {
        if (item.Actions is { Count: > 0 } actions)
        {
            // A copy keeps the catalog row safe from any change the executor might make.
            _actions.ExecuteForSlide(new PresentationSlide { Id = item.ItemId ?? string.Empty, Actions = actions.ToList() });
        }

        return SidebarCommandResult.Ok(item.ItemId!);
    }

    /// <inheritdoc />
    public async Task<SidebarCommandResult> ActivateOnLayerAsync(string playlistId, string itemId, string? destinationLayerId, CancellationToken cancellationToken)
    {
        var playlist = _catalog.Catalog.Playlists.FirstOrDefault(p => SameId(p.Id, playlistId));
        var item = playlist?.Items.FirstOrDefault(i => SameId(i.ItemId, itemId));
        if (item == null)
            return SidebarCommandResult.Fail(SidebarCommandError.NotFound);

        if (item.ItemKind != PlaylistItemKind.MediaReference)
            return SidebarCommandResult.Fail(SidebarCommandError.InvalidTarget);

        string? chosen = string.IsNullOrWhiteSpace(destinationLayerId) ? null : destinationLayerId.Trim();
        LayerId? explicitLayer = null;
        if (chosen is not null)
        {
            if (!LayerId.TryNormalize(chosen, out LayerId parsed))
                return SidebarCommandResult.Fail(SidebarCommandError.InvalidTarget, $"The destination '{chosen}' is not a layer id.");

            explicitLayer = parsed;
        }

        var library = await FindLibraryItemAsync(item, cancellationToken).ConfigureAwait(false);
        if (chosen is null)
            library.DestinationLayerId = null; // Default layer: this take ignores the stored destination.

        var result = await TakeMediaAsync(playlist!.Id, item, library, explicitLayer, cancellationToken).ConfigureAwait(false);
        if (result.Success && IsInMediaBin(library))
            _ = await _mediaLibrary.UpdateItemDestinationAsync(null, library.Id, chosen, cancellationToken).ConfigureAwait(false);

        return result;
    }

    /// <summary>Takes a media row the way the Media drawer does: prepare, dispatch to the stored destination or the underlay, release cleared layers.</summary>
    private async Task<SidebarCommandResult> ActivateMediaAsync(string playlistId, PresentationRefDto row, CancellationToken cancellationToken)
    {
        var library = await FindLibraryItemAsync(row, cancellationToken).ConfigureAwait(false);
        return await TakeMediaAsync(playlistId, row, library, null, cancellationToken).ConfigureAwait(false);
    }

    // The explicit layer wins over the stored destination. A stored destination that is not a layer id rejects the take (I153).
    private async Task<SidebarCommandResult> TakeMediaAsync(string playlistId, PresentationRefDto row, MediaLibraryItem library, LayerId? explicitTarget, CancellationToken cancellationToken)
    {
        if (!MediaDestinationResolver.TryChooseTarget(library.DestinationLayerId, explicitTarget, out LayerId? target, out string? targetError))
            return SidebarCommandResult.Fail(SidebarCommandError.InvalidTarget, targetError);

        var cue = _cuePreparation.PrepareMediaCue(library);
        if (cue == null)
            return SidebarCommandResult.Fail(SidebarCommandError.SourceMissing);

        List<LayerId> release = [BuiltInLayerIds.For(OutputLayerKind.Media), BuiltInLayerIds.For(OutputLayerKind.Audio)];
        if (target is { } layer)
            release.Add(layer);

        SidebarCommandResult result = await DispatchAsync(cue, target, row, release, cancellationToken).ConfigureAwait(false);
        if (result.Success && !string.IsNullOrWhiteSpace(cue.Media.ResolvedSourcePath) && !string.IsNullOrWhiteSpace(row.ItemId))
        {
            lock (_playedGate)
                _playedRows[cue.Media.ResolvedSourcePath] = new PlayedRow(playlistId, row.ItemId);
        }

        return result;
    }

    // C737: a non-looping media cue with PlayNext asks for the next playlist media row when it ends. The next row is the first media row after the
    // played row in the same playlist; rows of other kinds are skipped. It takes on the layer that ended, through the dispatcher (I9). With no next row the
    // handler leaves Handled false and the runtime takes the Stop mapping of the cue. A failed next take leaves the last frame on the layer.
    private void OnMediaPlayNextRequested(object? sender, MediaPlayNextRequestedEventArgs e)
    {
        _ = sender;
        if (!TryFindNextMediaRow(e.Media.ResolvedSourcePath, out string playlistId, out PresentationRefDto? next))
            return;

        e.Handled = true;
        _ = TakeNextMediaAsync(playlistId, next, e.Layer);
    }

    private bool TryFindNextMediaRow(string? source, out string playlistId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PresentationRefDto? next)
    {
        playlistId = string.Empty;
        next = null;
        PlayedRow? played;
        lock (_playedGate)
            _playedRows.TryGetValue(source ?? string.Empty, out played);

        var playlist = played is null ? null : _catalog.Catalog.Playlists.FirstOrDefault(p => SameId(p.Id, played.PlaylistId));
        if (played is null || playlist is null)
            return false;

        int index = playlist.Items.FindIndex(i => SameId(i.ItemId, played.ItemId));
        next = index < 0 ? null : playlist.Items.Skip(index + 1).FirstOrDefault(i => i.ItemKind == PlaylistItemKind.MediaReference);
        playlistId = playlist.Id;
        return next is not null;
    }

    private async Task TakeNextMediaAsync(string playlistId, PresentationRefDto row, LayerId layer)
    {
        try
        {
            var library = await FindLibraryItemAsync(row, CancellationToken.None).ConfigureAwait(false);
            _ = await TakeMediaAsync(playlistId, row, library, layer, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Taking the next playlist media row failed: {ex.Message}");
        }
    }

    private static bool IsInMediaBin(MediaLibraryItem library) => !string.IsNullOrWhiteSpace(library.Id) && !string.Equals(library.Id, library.Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Builds a media cue whose source is the stream URL, in <c>ResolvedSourcePath</c>.
    /// Reachability is decided by the host media adapter, not here.
    /// </summary>
    private Task<SidebarCommandResult> ActivateStreamAsync(PresentationRefDto row, bool isAudio, CancellationToken cancellationToken)
    {
        if (!StreamUrlRules.TryValidate(row.Url, out var url))
            return Task.FromResult(SidebarCommandResult.Fail(SidebarCommandError.InvalidUrl));

        var cue = new PreparedMediaCue
        {
            Target = isAudio ? MediaPlaybackLayerTargetNames.Audio : MediaPlaybackLayerTargetNames.MediaUnderlay,
            Media = new OutputLayerMedia
            {
                MediaId = url,
                MediaType = isAudio ? "audio" : "video",
                DisplayName = row.DisplayTitle,
                Fit = isAudio ? null : "cover",
                Loop = false,
                Muted = false,
                Autoplay = true,
                ResolvedSourcePath = url,
            },
        };

        LayerId layer = BuiltInLayerIds.For(isAudio ? OutputLayerKind.Audio : OutputLayerKind.Media);
        return DispatchAsync(cue, layer, row, [layer], cancellationToken);
    }

    private async Task<SidebarCommandResult> DispatchAsync(
        PreparedMediaCue cue,
        LayerId? target,
        PresentationRefDto row,
        IEnumerable<LayerId> layersToRelease,
        CancellationToken cancellationToken)
    {
        var source = new LiveCommandSource { Kind = LiveCommandSourceKind.Operator, Id = row.ItemId };
        var receipt = await _dispatcher.DispatchMediaCueAsync(cue, target, source, cancellationToken).ConfigureAwait(false);
        if (!receipt.Succeeded)
            return SidebarCommandResult.Fail(SidebarCommandError.DispatchFailed, receipt.Error);

        await _dispatcher.ReleaseClearedLayersAsync(layersToRelease, cancellationToken).ConfigureAwait(false);
        return SidebarCommandResult.Ok(row.ItemId!);
    }

    /// <summary>The Media Bin item for the row, or a transient item built from the stored path when the file is not in the bin.</summary>
    private async Task<MediaLibraryItem> FindLibraryItemAsync(PresentationRefDto row, CancellationToken cancellationToken)
    {
        var items = await _mediaLibrary.GetRootItemsAsync(cancellationToken).ConfigureAwait(false);
        var match = items.FirstOrDefault(i => SamePath(i.Path, row.Path) || SameId(i.Id, row.Path));
        return match ?? new MediaLibraryItem
        {
            Id = row.Path,
            Name = row.DisplayTitle,
            Path = row.Path,
            Type = MediaInference.InferMediaTypeFromPath(row.Path),
        };
    }

    private static bool SameId(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string? left, string? right) =>
        string.Equals(
            (left ?? string.Empty).Trim().Replace('\\', '/'),
            (right ?? string.Empty).Trim().Replace('\\', '/'),
            StringComparison.OrdinalIgnoreCase);
}
