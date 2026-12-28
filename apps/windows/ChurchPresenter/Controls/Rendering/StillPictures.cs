using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Windows.Graphics.Imaging;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Draws plans to pictures that stand still: the cards, the history, the dry run and the files of <c>cpres render</c>. One thread
/// with its own graphics device draws all of them, so a page with many cards does not stop the UI thread and never uses the device of
/// an output. Ensures: a shader stands at the same moment in every picture; when the graphics card goes away, the open requests draw
/// again on a new device, and the finished pictures stay, because they are in the memory of the computer.
/// </summary>
static class StillPictures
{
    /// <summary>The second at which a shader stands. All of them have something to see then.</summary>
    const double Moment = 10;
    /// <summary>Seconds. A picture that has no file by then comes without it.</summary>
    const int LongestWait = 5;
    /// <summary>Decoded files that stay for the next cards. One background is often on many slides.</summary>
    const int MostFiles = 40;

    /// <summary>
    /// One picture to draw. Done runs on the drawing thread with the pixels, 4 bytes for each, or with null when it could not be drawn.
    /// It must give the array back to the shared pool, and the array can be longer than the picture.
    /// </summary>
    public sealed class Request(OutputPlan plan, int width, int height, Action<byte[]?> done)
    {
        public OutputPlan Plan => plan;
        public int Width => width;
        public int Height => height;
        public int Bytes => width * height * 4;
        public Action<byte[]?> Done => done;
        public readonly long Since = Environment.TickCount64;
        public int Failed;
        /// <summary>Nobody needs the picture now, for example because its card has another slide.</summary>
        public volatile bool IsGone;
    }

    static readonly BlockingCollection<Request> _open = [];
    static Thread? _thread;

    /// <summary>Works from every thread and returns at once.</summary>
    public static void Ask(Request r)
    {
        _open.Add(r);
        if (_thread is not null) return;
        var thread = new Thread(Run) { Name = "Still pictures", IsBackground = true, Priority = ThreadPriority.BelowNormal };
        if (Interlocked.CompareExchange(ref _thread, thread, null) is null) thread.Start();
    }

    /// <summary>The files can be different now, so the next pictures read them again.</summary>
    public static void ReadAgain() => _old = true;
    static volatile bool _old;

    static void Run()
    {
        while (true)
        {
            // The device comes with the first picture.
            var first = _open.Take();
            try
            {
                using var device = new CanvasDevice();
                using var files = new PictureStore(device);
                Draw(device, files, first);
            }
            catch (Exception e) when (e is not OutOfMemoryException) { App.LogCrash("The small pictures make their device again", e); Thread.Sleep(200); }
        }
    }

    /// <summary>Draws until the device is lost.</summary>
    static void Draw(CanvasDevice device, PictureStore files, Request r)
    {
        CanvasRenderTarget? target = null;
        try
        {
            for (; ; r = _open.Take())
            {
                if (r.IsGone) continue;
                byte[]? pixels = null;
                if (_old) { _old = false; files.Keep(_ => false); }
                try
                {
                    using var painter = new PlanPainter(device, files);
                    if (target is null || target.SizeInPixels.Width != r.Width || target.SizeInPixels.Height != r.Height) { target?.Dispose(); target = new(device, r.Width, r.Height, 96); }
                    painter.Set(r.Plan, r.Width, r.Height);
                    using (var ds = target.CreateDrawingSession()) painter.Paint(ds, Moment);
                    if (!painter.IsReady && Environment.TickCount64 - r.Since < LongestWait * 1000)
                    {
                        // Its files load on other threads. The pictures that wait behind it go first.
                        if (_open.Count == 0) Thread.Sleep(4);
                        _open.Add(r);
                        continue;
                    }
                    pixels = ArrayPool<byte>.Shared.Rent(r.Bytes);
                    target.GetPixelBytes(pixels.AsBuffer(0, r.Bytes));
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // One plan that cannot be drawn must not stop the others.
                    if (r.Failed++ < 1) _open.Add(r); else r.Done(null);
                    if (device.IsDeviceLost(e.HResult)) throw;
                    App.LogCrash("A small picture cannot be drawn", e);
                    continue;
                }
                r.Done(pixels);
                if (files.Count > MostFiles) files.Keep(_ => false);
            }
        }
        finally { target?.Dispose(); }
    }

    /// <summary>Draws a plan to a PNG of this size in pixels. It needs no window.</summary>
    public static async Task<byte[]> Png(OutputPlan plan, int width, int height)
    {
        var drawn = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Ask(new(plan, width, height, p => drawn.TrySetResult(p?.AsSpan(0, width * height * 4).ToArray())));
        var pixels = await drawn.Task ?? throw new InvalidOperationException("The picture could not be drawn. crash.log says why.");
        using var stream = new MemoryStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream.AsRandomAccessStream());
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)width, (uint)height, 96, 96, pixels);
        await encoder.FlushAsync();
        return stream.ToArray();
    }
}

/// <summary>What each kind of item looks like on a screen, as a plan. Requires: the UI thread.</summary>
static class ItemPicture
{
    /// <summary>A video shows its still, because nothing plays in a picture that stands still.</summary>
    static PlanBuilder Builder => new(XamlFonts.Measure, _ => 0);

    /// <summary>A whole picture, with bars when the place for it has another shape.</summary>
    public static OutputPlan Whole(FramePlan frame) => new(frame, new(PictureSlice.Normal), true, 1, null, null);

    /// <summary>What a screen shows now. It is black when the screen is off.</summary>
    public static OutputPlan OfScreen(Screen screen)
    {
        var frame = Builder.Build(LiveState.Current.Snapshot(), screen, screen.Shape);
        return Whole(screen.IsEnabled ? frame : frame with { Layers = [], Background = Colors.Black });
    }

    /// <summary>A slide on black, with its media below it, as it is just after it goes live.</summary>
    public static OutputPlan OfSlide(Slide slide)
    {
        var layers = new Dictionary<string, LayerState> { ["slide"] = new(true, slide.Item.Title, null) };
        if (slide.Media is { } media && LayerCue.From(media) is ("media", var cue)) layers["media"] = new(true, cue.Title, cue);
        return Live(layers, slide);
    }

    public static OutputPlan OfProp(PropItem prop) => Live(new() { ["props"] = new(true, prop.Name, null) { Props = new LiveProp[] { new(prop.Name) } } });

    static OutputPlan Live(Dictionary<string, LayerState> layers, Slide? slide = null)
    {
        var screen = new Screen { Key = "picture", Group = ScreenGroup.Audience };
        // No layer set has an empty name, so every layer shows.
        var shown = new OutputSnapshot(layers, -1, "", new Dictionary<string, string> { [screen.Key] = "" }, true, true)
        {
            Order = LiveState.Current.Layers.Select(l => l.Key).ToList(), Enabled = new Dictionary<string, bool> { [screen.Key] = true }, Carried = slide,
        };
        return Whole(Builder.Build(shown, screen, PictureSlice.Normal));
    }

    public static OutputPlan OfThemeSlide(ThemeSlide slide) => Whole(Builder.OnScreen(slide));

    /// <summary>A stage layout with sample words, or a shader. Requires: one of these.</summary>
    public static OutputPlan Of(object item) => Whole(Builder.Card(item)!);
}
