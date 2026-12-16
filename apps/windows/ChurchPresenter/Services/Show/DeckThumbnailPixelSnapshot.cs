using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;

using ChurchPresenter.Hosting;

using Microsoft.UI.Xaml.Media.Imaging;

using Windows.Graphics.Imaging;

namespace ChurchPresenter.Services.Show;

/// <summary>Creates compositor-safe display sources from frozen BGRA8 pixel buffers at 1:1 card scale.</summary>
internal static class DeckThumbnailPixelSnapshot
{
    // XAML copies the bitmap into its own surface after SetBitmapAsync completes, on its own worker thread. Disposing the bitmap
    // right after the await closes it under that copy and fail-fasts the app (0xC000027B, RO_E_CLOSED in AsyncCopyToSurfaceTask).
    // The bitmap therefore lives as long as its source and the garbage collector releases it.
    // The bitmap's pixels are native memory behind a small managed wrapper, so the collector does not see them and may never run
    // while hundreds of dropped images wait (measured: 2.4 GB private after a few deck size changes). Memory pressure tells it (I179).
    private static readonly ConditionalWeakTable<SoftwareBitmapSource, NativeBitmapLease> LiveBitmaps = new();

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

        SoftwareBitmap bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            width,
            height,
            BitmapAlphaMode.Premultiplied);

        var source = new SoftwareBitmapSource();
        LiveBitmaps.Add(source, new NativeBitmapLease(bitmap, (long)width * height * 4));
        cancellationToken.ThrowIfCancellationRequested();
        await source.SetBitmapAsync(bitmap).AsTask().ConfigureAwait(true);

        ShowNavigationDiagnostics.Log(
            "DeckThumb.Bitmap",
            $"slide={diagnosticSlideId ?? "?"} pixels={width}x{height}");

        return source;
    }

    // Keeps the bitmap alive with its source and reports its native bytes to the garbage collector until both are collected.
    private sealed class NativeBitmapLease
    {
        private readonly long _bytes;

        public NativeBitmapLease(SoftwareBitmap bitmap, long bytes)
        {
            Bitmap = bitmap;
            _bytes = bytes;
            GC.AddMemoryPressure(bytes);
        }

        // Held only to keep the bitmap alive; never touched in the finalizer, which may run after the bitmap's own.
        public SoftwareBitmap Bitmap { get; }

        ~NativeBitmapLease() => GC.RemoveMemoryPressure(_bytes);
    }
}
