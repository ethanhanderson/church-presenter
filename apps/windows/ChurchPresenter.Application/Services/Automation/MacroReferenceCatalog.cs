using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// <see cref="IMacroReferenceCatalog"/> over the shared configuration, the layer stack, and the live input catalog. Lives outside
/// <c>Services/Automation/Macros/</c> because macro files never reference <see cref="ISharedConfigService"/> or <see cref="ILayerStackService"/> (I167).
/// Ensures: reads the current loaded configuration, layer stack, and content catalog on every call (no cache that outlives a reload; the one
/// exception is the media item id snapshot, C817); never writes; never throws.
/// Ids compare case-insensitively (<see cref="StringComparison.OrdinalIgnoreCase"/>), as in the Show Controls services. Layer ids go through
/// <c>LayerId.TryNormalize</c>, which also accepts the legacy spellings. In DI (built members only).
/// Ensures: audio cues read <c>ShowConfig.AudioPlaylists</c>; playlists and rows read <see cref="ICatalogService.Catalog"/> (in memory, current);
/// media items read the id snapshot that <see cref="RefreshMediaAsync"/> fills from <see cref="IMediaLibraryService"/>.
/// </summary>
public sealed class MacroReferenceCatalog(
    ISharedConfigService sharedConfig,
    ILayerStackService layerStack,
    ILiveInputCatalog liveInputs,
    ICatalogService catalog,
    IMediaLibraryService mediaLibrary) : IMacroReferenceCatalog, IMacroReferenceRefresh
{
    private const string StageScreenKind = "stage";

    private static readonly HashSet<string> EmptyIds = new(StringComparer.OrdinalIgnoreCase);

    private readonly ISharedConfigService _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
    private readonly ILayerStackService _layerStack = layerStack ?? throw new ArgumentNullException(nameof(layerStack));
    private readonly ILiveInputCatalog _liveInputs = liveInputs ?? throw new ArgumentNullException(nameof(liveInputs));
    private readonly ICatalogService _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IMediaLibraryService _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));

    // Replaced as a whole by RefreshMediaAsync; readers take the reference once, so no lock is needed.
    private volatile HashSet<string> _mediaIds = EmptyIds;

    /// <inheritdoc />
    /// <remarks>Reads the current layer stack (built-in slugs, <c>custom-*</c> ids, and the Audio lane).</remarks>
    public bool LayerExists(string layerId) => FindLayer(layerId) is not null;

    /// <inheritdoc />
    public bool LayerEnabled(string layerId) => FindLayer(layerId)?.IsEnabled == true;

    /// <inheritdoc />
    public ChurchPresenter.Backend.Rendering.OutputLayerKind? LayerRole(string layerId) =>
        FindLayer(layerId) is { } layer ? LayerRoles.RoleOf(layer) : null;

    /// <inheritdoc />
    /// <remarks>Reads the clear groups of every stored Look in <c>OutputConfig.Looks</c>.</remarks>
    public bool ClearGroupExists(string clearGroupId) =>
        !string.IsNullOrWhiteSpace(clearGroupId)
        && _sharedConfig.Output.Looks.Any(look => look.ClearGroups.Any(group => IdEquals(group.Id, clearGroupId)));

    /// <inheritdoc />
    /// <remarks>Reads <c>OutputConfig.Looks</c>.</remarks>
    public bool LookExists(string lookId) =>
        !string.IsNullOrWhiteSpace(lookId) && _sharedConfig.Output.Looks.Any(look => IdEquals(look.Id, lookId));

    /// <inheritdoc />
    /// <remarks>Reads the logical screens of kind <c>stage</c> in <c>OutputConfig.LogicalScreens</c>.</remarks>
    public bool StageScreenExists(string screenId) =>
        !string.IsNullOrWhiteSpace(screenId)
        && _sharedConfig.Output.LogicalScreens.Any(screen =>
            IdEquals(screen.Id, screenId) && string.Equals(screen.Kind, StageScreenKind, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    /// <remarks>The stage screen exists and <c>StageConfig.Layouts</c> holds the layout. A stored layout is not tied to one screen, so any layout shows on any stage screen.</remarks>
    public bool StageLayoutExists(string screenId, string layoutId) =>
        StageScreenExists(screenId)
        && !string.IsNullOrWhiteSpace(layoutId)
        && _sharedConfig.Stage.Layouts.Any(layout => IdEquals(layout.Id, layoutId));

    /// <inheritdoc />
    /// <remarks>Reads <c>ShowConfig.Timers</c>.</remarks>
    public bool TimerExists(string timerId) =>
        !string.IsNullOrWhiteSpace(timerId) && _sharedConfig.Show.Timers.Any(timer => IdEquals(timer.Id, timerId));

    /// <inheritdoc />
    /// <remarks>Reads <c>ShowConfig.Messages</c>.</remarks>
    public bool MessageExists(string messageId) =>
        !string.IsNullOrWhiteSpace(messageId) && _sharedConfig.Show.Messages.Any(message => IdEquals(message.Id, messageId));

    /// <inheritdoc />
    /// <remarks>Reads <c>ShowConfig.Props</c>.</remarks>
    public bool PropExists(string propId) =>
        !string.IsNullOrWhiteSpace(propId) && _sharedConfig.Show.Props.Any(prop => IdEquals(prop.Id, propId));

    /// <inheritdoc />
    /// <remarks>Reads <c>ShowConfig.AudioPlaylists[].ItemIds</c>. This checks Audio Bin playlist membership; <see cref="IMacroMediaSource.ResolveAudioCueAsync"/> resolves any media id, so an id outside every playlist warns here yet still plays (C817).</remarks>
    public bool AudioCueExists(string audioCueId) =>
        !string.IsNullOrWhiteSpace(audioCueId)
        && _sharedConfig.Show.AudioPlaylists.Any(playlist => playlist.ItemIds.Any(id => IdEquals(id, audioCueId)));

    /// <inheritdoc />
    /// <remarks>Reads the media id snapshot; false before the first <see cref="RefreshMediaAsync"/> (C817).</remarks>
    public bool MediaItemExists(string mediaItemId) => !string.IsNullOrWhiteSpace(mediaItemId) && _mediaIds.Contains(mediaItemId);

    /// <inheritdoc />
    /// <remarks>Asks <see cref="ILiveInputCatalog.Resolve"/>; a source that resolves exists.</remarks>
    public bool LiveInputExists(string inputId) =>
        !string.IsNullOrWhiteSpace(inputId) && _liveInputs.Resolve(inputId) is not null;

    /// <inheritdoc />
    /// <remarks>Reads <c>ICatalogService.Catalog.Playlists</c>.</remarks>
    public bool PlaylistExists(string playlistId) => FindPlaylist(playlistId) is not null;

    /// <inheritdoc />
    /// <remarks>Reads the rows (<c>ItemId</c>) of the playlist in <c>ICatalogService.Catalog.Playlists</c>.</remarks>
    public bool PlaylistItemExists(string playlistId, string itemId) =>
        !string.IsNullOrWhiteSpace(itemId)
        && FindPlaylist(playlistId)?.Items.Any(row => IdEquals(row.ItemId, itemId)) == true;

    /// <inheritdoc />
    public async Task RefreshMediaAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _mediaIds = await ReadMediaIdsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            // A failed read keeps the previous snapshot; the snapshot only feeds editor and validator warnings (C817).
        }
    }

    private async Task<HashSet<string>> ReadMediaIdsAsync(CancellationToken cancellationToken)
    {
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        foreach (MediaLibraryItem item in await _mediaLibrary.GetRootItemsAsync(cancellationToken).ConfigureAwait(false))
            AddId(ids, item.Id);

        foreach (MediaPlaylistManifest playlist in await _mediaLibrary.GetPlaylistsAsync(cancellationToken).ConfigureAwait(false))
        {
            foreach (MediaLibraryItem item in playlist.Items)
                AddId(ids, item.Id);
        }

        return ids;
    }

    private LayerDefinition? FindLayer(string layerId) =>
        LayerId.TryNormalize(layerId, out LayerId id) ? _layerStack.Current.Find(id) : null;

    private PlaylistDto? FindPlaylist(string playlistId) =>
        string.IsNullOrWhiteSpace(playlistId) ? null : _catalog.Catalog?.Playlists.FirstOrDefault(playlist => IdEquals(playlist.Id, playlistId));

    private static void AddId(HashSet<string> ids, string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
            _ = ids.Add(id);
    }

    private static bool IdEquals(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Refreshes the media item id snapshot behind <see cref="IMacroReferenceCatalog.MediaItemExists"/>. Lives outside the Macros folder (I167).
/// Ensures: replaces the snapshot with the ids of the media library root items and media playlist items, read once; a failed read keeps
/// the previous snapshot and never throws except <c>OperationCanceledException</c>.
/// Ensures (target callers): the host calls it in <c>App.StartLaunchAutomationAsync</c> before <c>IMacroTriggerService.StartAsync</c>, and the
/// macro editor (Phase 3, C808) calls it when it opens. Gap: C817 (no media library change event).
/// </summary>
public interface IMacroReferenceRefresh
{
    /// <summary>Re-reads the media item ids.</summary>
    Task RefreshMediaAsync(CancellationToken cancellationToken = default);
}
