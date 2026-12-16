using ChurchPresenter.Backend.Media;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;

namespace ChurchPresenter.Services.Media;

/// <summary>
/// Shared Media Bin and Audio Bin lookups and cue shaping, so the operator Audio Bin trigger and the macro audioCue step play alike.
/// Ensures: pure apart from the read-only <see cref="IMediaLibraryService"/> calls; never writes; ids compare case-insensitively.
/// </summary>
public static class MediaBinCues
{
    /// <summary>
    /// Finds a media library item by id: root items first, then media playlists.
    /// Ensures: null for a blank or unknown id; returns the stored instance (clone before you change it).
    /// </summary>
    public static async Task<MediaLibraryItem?> FindItemAsync(IMediaLibraryService mediaLibrary, string? itemId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mediaLibrary);
        if (string.IsNullOrWhiteSpace(itemId))
            return null;

        foreach (MediaLibraryItem item in await mediaLibrary.GetRootItemsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (string.Equals(item.Id, itemId, StringComparison.OrdinalIgnoreCase))
                return item;
        }

        foreach (MediaPlaylistManifest playlist in await mediaLibrary.GetPlaylistsAsync(cancellationToken).ConfigureAwait(false))
        {
            MediaLibraryItem? item = playlist.Items.FirstOrDefault(candidate => string.Equals(candidate.Id, itemId, StringComparison.OrdinalIgnoreCase));
            if (item != null)
                return item;
        }

        return null;
    }

    /// <summary>
    /// Returns a copy of the item shaped for the audio lane: type audio, audio target, unmuted, autoplay, and a fade of
    /// <paramref name="fadeInSeconds"/> (0 to 30, rounded to milliseconds; 0 is a cut).
    /// </summary>
    public static MediaLibraryItem ForAudioLane(MediaLibraryItem item, double fadeInSeconds)
    {
        ArgumentNullException.ThrowIfNull(item);
        MediaLibraryItem copy = Clone(item);
        copy.Type = "audio";
        copy.CueDefaults.Target = MediaPlaybackLayerTargetNames.Audio;
        copy.CueDefaults.Muted = false;
        copy.CueDefaults.Autoplay = true;
        copy.CueDefaults.Transition = new SlideTransition
        {
            Type = "fade",
            Duration = (int)Math.Round(Math.Clamp(fadeInSeconds, 0, 30) * 1000, MidpointRounding.AwayFromZero),
        };
        return copy;
    }

    /// <summary>Copies an item, including its cue defaults.</summary>
    public static MediaLibraryItem Clone(MediaLibraryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new()
        {
            Id = item.Id,
            Name = item.Name,
            Path = item.Path,
            Type = item.Type,
            Mime = item.Mime,
            Duration = item.Duration,
            Width = item.Width,
            Height = item.Height,
            AddedAt = item.AddedAt,
            CueDefaults = item.CueDefaults.Clone(),
            DestinationLayerId = item.DestinationLayerId,
            ExtensionData = item.ExtensionData == null ? null : new Dictionary<string, System.Text.Json.JsonElement>(item.ExtensionData, StringComparer.OrdinalIgnoreCase),
        };
    }
}
