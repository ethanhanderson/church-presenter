using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

public sealed partial class SourceItemsViewModel
{
    // The Media Bin items, read when a media row is selected, so the menu can show the stored destination without waiting on a file read.
    private IReadOnlyList<MediaLibraryItem> _binItems = [];

    /// <summary>True when exactly one media row is selected. The "Play on layer" submenu shows for it (C743).</summary>
    public bool CanPlayOnLayer => CurrentPlaylistId != null && SingleRow is { Kind: PlaylistItemKind.MediaReference };

    /// <summary>Reads the Media Bin items for the "Play on layer" check marks. A failed read leaves the last list.</summary>
    public async Task RefreshMediaBinAsync()
    {
        try
        {
            _binItems = await _mediaLibrary.GetRootItemsAsync(default).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            // The menu then shows no check mark. The take still reads the item itself.
        }
    }

    /// <summary>
    /// The "Play on layer" entries of the selected media row: Default layer, then every enabled layer that accepts the media.
    /// Ensures: read from the current stack each time the menu opens (I153). The check marks the stored destination of the Media Bin item.
    /// </summary>
    public IReadOnlyList<LayerDestinationChoice> GetMediaDestinationChoices()
    {
        if (SingleRow is not { } row || FindRef(row) is not { } reference)
            return [];

        var item = _binItems.FirstOrDefault(i => string.Equals(i.Id, reference.Path, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Normalize(i.Path), Normalize(reference.Path), StringComparison.OrdinalIgnoreCase));
        var type = item?.Type ?? MediaInference.InferMediaTypeFromPath(reference.Path);
        return MediaDestinationResolver.Choices(
            _host.LayerStack,
            string.Equals(type, "image", StringComparison.OrdinalIgnoreCase),
            string.Equals(type, "audio", StringComparison.OrdinalIgnoreCase),
            item?.DestinationLayerId);
    }

    /// <summary>Takes the selected media row on the chosen layer and stores the choice (C743). A rejected take shows the reason in the notice bar.</summary>
    [RelayCommand]
    private async Task PlayOnLayerAsync(string? layerId)
    {
        if (Source is not { Kind: SidebarSourceKind.Playlist } source || SingleRow is not { } row)
            return;

        await _runner.RunAsync(
            async () =>
            {
                var result = await _activation.ActivateOnLayerAsync(source.Id, row.RowId, layerId, default).ConfigureAwait(true);
                if (result.Success)
                    _liveRows.RecordLiveRow(source.Id, row.RowId); // C816: a macro step moves from the row the operator took.

                return result;
            },
            $"Could not take \"{row.Label}\"").ConfigureAwait(true);
        await RefreshMediaBinAsync().ConfigureAwait(true);
    }

    private static string Normalize(string? path) => (path ?? string.Empty).Trim().Replace('\\', '/');
}
