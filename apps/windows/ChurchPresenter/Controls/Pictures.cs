using Microsoft.UI.Xaml.Media.Imaging;

namespace ChurchPresenter.Controls;

/// <summary>
/// Loads a picture by the name that a cue has for it: a full path in the library, or "Media/Clouds_Loop.jpg" in the app's
/// own assets.
/// </summary>
public static class Pictures
{
    /// <summary>The full path of the file.</summary>
    public static string PathOf(string picture) => Path.IsPathRooted(picture) ? picture : Path.Combine(AppContext.BaseDirectory, "Assets", picture.Replace('/', '\\'));

    /// <summary>Requires: picture is not empty; the UI thread. Width is the size to decode, in pixels; 0 for full size.</summary>
    public static BitmapImage Load(string picture, int width = 0)
    {
        // The image starts to load when UriSource is set, so the decode size comes first.
        var image = new BitmapImage { DecodePixelWidth = width };
        image.UriSource = Path.IsPathRooted(picture) ? new Uri(picture) : new Uri($"ms-appx:///Assets/{picture}");
        return image;
    }
}
