using ChurchPresenter.Storage;
using Windows.Graphics.Imaging;
using Windows.Media.Core;
using Windows.Media.Editing;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;

namespace ChurchPresenter.Data;

/// <summary>What a file says about itself, for the line under its name.</summary>
public sealed record MediaTags(string Artist = "");

/// <summary>
/// Reads the length and size of a media file with Windows, and makes a still of it. A file that Windows has no codec for
/// still goes into the library, with no length and no still. Call it off the UI thread.
/// </summary>
public static class MediaProbe
{
    /// <summary>Wide enough for a screen, small enough for a list.</summary>
    const uint StillWidth = 1280;

    public static string StillOf(LibraryPaths paths, string sha) => Path.Combine(paths.Cache, sha + ".jpg");

    public static MediaFacts Read(string file, LibraryPaths paths, out MediaTags tags)
    {
        var (facts, found) = Task.Run(async () =>
        {
            try
            {
                var f = await StorageFile.GetFileFromPathAsync(file);
                switch (MediaStore.Types.GetValueOrDefault(Path.GetExtension(file)))
                {
                    case MediaType.Audio:
                        var music = await f.Properties.GetMusicPropertiesAsync();
                        return (new MediaFacts(music.Duration.TotalSeconds), new MediaTags(music.Artist));
                    case MediaType.Image:
                        var image = await f.Properties.GetImagePropertiesAsync();
                        return (new MediaFacts(0, (int)image.Width, (int)image.Height), new MediaTags());
                    default:
                        var video = await f.Properties.GetVideoPropertiesAsync();
                        if (video.Width > 0) return (new MediaFacts(video.Duration.TotalSeconds, (int)video.Width, (int)video.Height), new MediaTags());
                        // The properties of an MKV or a WebM file have no size. The player knows it, or says that it cannot open the file.
                        using (var source = MediaSource.CreateFromStorageFile(f))
                        {
                            await source.OpenAsync();
                            var picture = new MediaPlaybackItem(source).VideoTracks.FirstOrDefault()?.GetEncodingProperties();
                            return (new MediaFacts((source.Duration ?? video.Duration).TotalSeconds, (int)(picture?.Width ?? 0), (int)(picture?.Height ?? 0)), new MediaTags());
                        }
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException) { return (new MediaFacts(), new MediaTags()); }
        }).GetAwaiter().GetResult();
        tags = found;
        return facts;
    }

    /// <summary>
    /// Makes the stills that are not there, and deletes those of files that are gone. The Cache folder can be deleted at any
    /// time. Returns true when it made one.
    /// </summary>
    public static async Task<bool> FillCacheAsync(LibraryStore store)
    {
        var files = store.Read(db => db.Files.Where(f => f.Type != MediaType.Audio).ToList());
        var cache = store.Paths.Cache;
        Directory.CreateDirectory(cache);
        var wanted = files.Select(f => f.Sha256 + ".jpg").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var old in Directory.GetFiles(cache))
            if (!wanted.Contains(Path.GetFileName(old))) { try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        bool made = false;
        foreach (var f in files)
        {
            var still = StillOf(store.Paths, f.Sha256);
            // Many files take a while, and a rename moves a file meanwhile. So its place is read now, and again when the file was gone from there.
            string? PlaceNow() => store.Read(db => db.Files.Where(x => x.Id == f.Id).Select(x => x.Path).FirstOrDefault());
            for (string? place = null; !File.Exists(still) && PlaceNow() is { } now && now != place;)
            {
                place = now;
                var source = store.Paths.Full(place);
                if (!File.Exists(source)) continue;
                try
                {
                    using var stream = await OpenStillAsync(source, f.Type, f.Seconds);
                    await SaveAsync(stream, still);
                    made = true;
                }
                // No codec. The card then shows its two colors, and the next start tries again.
                catch (Exception e) when (e is not OutOfMemoryException) { try { File.Delete(still + ".part"); } catch (IOException) { } }
            }
        }
        return made;
    }

    static async Task<IRandomAccessStream> OpenStillAsync(string file, MediaType type, double seconds)
    {
        if (type == MediaType.Image) return new MemoryStream(await File.ReadAllBytesAsync(file)).AsRandomAccessStream();
        var clip = await MediaClip.CreateFromFileAsync(await StorageFile.GetFileFromPathAsync(file));
        var movie = new MediaComposition();
        movie.Clips.Add(clip);
        // The first frame is often black, so take one a little way in.
        return await movie.GetThumbnailAsync(TimeSpan.FromSeconds(Math.Min(2, seconds * 0.2)), (int)StillWidth, 0, VideoFramePrecision.NearestFrame);
    }

    static async Task SaveAsync(IRandomAccessStream from, string to)
    {
        var decoder = await BitmapDecoder.CreateAsync(from);
        double scale = Math.Min(1, StillWidth / (double)decoder.OrientedPixelWidth);
        var size = new BitmapTransform
        {
            ScaledWidth = Math.Max(1, (uint)(decoder.PixelWidth * scale)), ScaledHeight = Math.Max(1, (uint)(decoder.PixelHeight * scale)), InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, size, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        using var memory = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, memory);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
        memory.Seek(0);
        // Written beside its place first, so a stop here does not leave half a picture that looks complete.
        using (var file = File.Create(to + ".part")) await memory.AsStreamForRead().CopyToAsync(file);
        File.Move(to + ".part", to, overwrite: true);
    }
}
