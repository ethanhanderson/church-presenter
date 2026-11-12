using Windows.Media.Core;
using Windows.Storage;

namespace ChurchPresenter.Adapters.Media;

/// <summary>
/// Opens a <see cref="MediaSource"/> from a file path or a network stream URL (LIB-009b). A URL with an http, https, rtsp,
/// rtmp, or srt scheme uses <see cref="MediaSource.CreateFromUri"/>. Windows MediaPlayer opens http and https natively;
/// the other schemes fail at open and surface through <c>MediaPlayer.MediaFailed</c>, so they are never faked.
/// </summary>
internal static class MediaSourceFactory
{
    private static readonly string[] StreamSchemes = { "http", "https", "rtsp", "rtmp", "srt" };

    public static bool IsStreamUrl(string? path) =>
        Uri.TryCreate(path, UriKind.Absolute, out var uri) && StreamSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase);

    public static async Task<MediaSource> CreateAsync(string path, CancellationToken cancellationToken)
    {
        if (IsStreamUrl(path))
            return MediaSource.CreateFromUri(new Uri(path, UriKind.Absolute));

        StorageFile file = await StorageFile.GetFileFromPathAsync(path).AsTask(cancellationToken).ConfigureAwait(false);
        return MediaSource.CreateFromStorageFile(file);
    }
}
