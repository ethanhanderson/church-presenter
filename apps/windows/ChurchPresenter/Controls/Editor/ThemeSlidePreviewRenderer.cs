using System.Runtime.InteropServices.WindowsRuntime;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Renders theme slide previews for the theme picker through <c>ThumbnailEngine</c> at thumbnail size, one at a time,
/// and keeps the pixels of each for the life of the picker.
/// Requires: used on the UI thread. Ensures: a slide renders at most once; every call returns a new display source,
/// because a <c>SoftwareBitmapSource</c> from <c>DeckThumbnailPixelSnapshot</c> is safe for one Image, once
/// (its bitmap is disposed after the first copy); a failed or cancelled render gives null.
/// </summary>
internal sealed class ThemeSlidePreviewRenderer
{
    // 16:9 at twice the tile width, so previews stay sharp at 200% scale without full-size rasters.
    private static readonly PixelSize RasterSize = new(352, 198);

    private readonly Dictionary<string, DeckThumbnailRasterBundle> _pixels = new(StringComparer.Ordinal);
    private readonly ThumbnailEngine? _engine = App.Services?.GetService<ThumbnailEngine>();

    /// <summary>A new display source for one slide of a theme, or null.</summary>
    public async Task<ImageSource?> RenderAsync(ThemeTemplate theme, ThemeTemplateSlide slide, CancellationToken token)
    {
        if (await PixelsAsync(theme, slide, token) is not { } bundle)
            return null;

        try
        {
            return await DeckThumbnailPixelSnapshot.CreateDisplaySourceAsync(bundle.Pixels, bundle.Width, bundle.Height, slide.Id, token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// A durable bitmap of one slide of a theme, or null. Unlike <see cref="RenderAsync"/>, the result may show in many
    /// Images and again after a container recycles, because a <c>WriteableBitmap</c> owns its pixels.
    /// </summary>
    public async Task<WriteableBitmap?> RenderDurableAsync(ThemeTemplate theme, ThemeTemplateSlide slide, CancellationToken token) =>
        await PixelsAsync(theme, slide, token) is { } bundle ? ToWriteableBitmap(bundle) : null;

    private static WriteableBitmap? ToWriteableBitmap(DeckThumbnailRasterBundle bundle)
    {
        try
        {
            // Same format as the display source: BGRA8, premultiplied alpha, which is what WriteableBitmap holds.
            var bitmap = new WriteableBitmap(bundle.Width, bundle.Height);
            using Stream stream = bitmap.PixelBuffer.AsStream();
            int length = (int)Math.Min(bundle.Pixels.Length, bitmap.PixelBuffer.Length);
            stream.Write(bundle.Pixels, 0, length);
            bitmap.Invalidate();
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Renders a slide's pixels ahead of time, so a later <see cref="RenderAsync"/> only makes the display copy.</summary>
    public Task WarmAsync(ThemeTemplate theme, ThemeTemplateSlide slide, CancellationToken token) => PixelsAsync(theme, slide, token);

    private async Task<DeckThumbnailRasterBundle?> PixelsAsync(ThemeTemplate theme, ThemeTemplateSlide slide, CancellationToken token)
    {
        string key = $"{theme.Id}/{slide.Id}";
        if (_pixels.TryGetValue(key, out DeckThumbnailRasterBundle? cached))
            return cached;

        var preview = new ThemePreviewChoice(theme, slide, theme.Name);
        if (_engine is null || preview.PreviewProject is not { } project || preview.PreviewSlide is not { } previewSlide)
            return null;

        try
        {
            DeckThumbnailRasterBundle bundle = await _engine.RenderSlideBundleAsync(
                project, previewSlide, RenderIntent.Thumbnail, targetRasterSize: RasterSize, cancellationToken: token);
            _pixels[key] = bundle;
            return bundle;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception)
        {
            // The picker keeps its icon when a theme slide fails to render.
            return null;
        }
    }
}
