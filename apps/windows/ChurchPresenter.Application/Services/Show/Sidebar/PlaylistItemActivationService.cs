using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;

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

    public PlaylistItemActivationService(
        ICatalogService catalog,
        ICueDispatcher dispatcher,
        ISlideActionExecutionService actions,
        IMediaLibraryService mediaLibrary,
        ICuePreparationService cuePreparation)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
        _cuePreparation = cuePreparation ?? throw new ArgumentNullException(nameof(cuePreparation));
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
            PlaylistItemKind.MediaReference => ActivateMediaAsync(item, cancellationToken),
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

    /// <summary>Takes a media row the way the Media drawer does: prepare, dispatch to the underlay, release cleared layers.</summary>
    private async Task<SidebarCommandResult> ActivateMediaAsync(PresentationRefDto row, CancellationToken cancellationToken)
    {
        var library = await FindLibraryItemAsync(row, cancellationToken).ConfigureAwait(false);
        var cue = _cuePreparation.PrepareMediaCue(library);
        if (cue == null)
            return SidebarCommandResult.Fail(SidebarCommandError.SourceMissing);

        return await DispatchAsync(cue, MediaPlaybackLayerTargetNames.MediaUnderlay, row, [OutputLayerKind.Media, OutputLayerKind.Audio], cancellationToken)
            .ConfigureAwait(false);
    }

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

        OutputLayerKind layer = isAudio ? OutputLayerKind.Audio : OutputLayerKind.Media;
        return DispatchAsync(cue, cue.Target, row, [layer], cancellationToken);
    }

    private async Task<SidebarCommandResult> DispatchAsync(
        PreparedMediaCue cue,
        string target,
        PresentationRefDto row,
        IEnumerable<OutputLayerKind> layersToRelease,
        CancellationToken cancellationToken)
    {
        var source = new LiveCommandSource { Kind = LiveCommandSourceKind.Operator, Id = row.ItemId };
        var receipt = await _dispatcher.DispatchMediaCueAsync(cue, target, source, cancellationToken).ConfigureAwait(false);
        if (!receipt.Succeeded)
            return SidebarCommandResult.Fail(SidebarCommandError.DispatchFailed);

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
