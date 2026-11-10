using System.Runtime.InteropServices.WindowsRuntime;

using ChurchPresenter.Hosting;

using Microsoft.UI.Xaml.Media.Imaging;

using Windows.Graphics.Imaging;

namespace ChurchPresenter.Services.Show;

/// <summary>Creates compositor-safe display sources from frozen BGRA8 pixel buffers at 1:1 card scale.</summary>
internal static class DeckThumbnailPixelSnapshot
{
    public static async Task<SoftwareBitmapSource?> CreateDisplaySourceAsync(
        byte[] pixels,
        int width,
        int height,
        string? diagnosticSlideId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width <= 0 || height <= 0)
            return null;

        cancellationToken.ThrowIfCancellationRequested();

        using SoftwareBitmap bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            width,
            height,
            BitmapAlphaMode.Premultiplied);

        var source = new SoftwareBitmapSource();
        cancellationToken.ThrowIfCancellationRequested();
        await source.SetBitmapAsync(bitmap).AsTask().ConfigureAwait(true);

        ShowNavigationDiagnostics.Log(
            "DeckThumb.Bitmap",
            $"slide={diagnosticSlideId ?? "?"} pixels={width}x{height}");

        return source;
    }
}
