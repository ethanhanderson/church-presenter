using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Graphics.Imaging;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Draws a picture to a PNG: an element with the controls that draw the previews, or a plan as the outputs draw it.
/// </summary>
static class OffscreenHost
{
    /// <summary>
    /// Draws at this size in pixels. Requires: the UI thread. This makes the element itself, after the window is there: in an
    /// app that never had a window, WinUI ends the process when a control starts an animation.
    /// </summary>
    public static async Task<(byte[] Png, int Width, int Height)> Draw(Func<FrameworkElement> make, int width, int height)
    {
        // A shader draws only in a window that Windows shows, so this one is shown, with no frame, far off every screen.
        var window = new Window();
        var app = window.AppWindow;
        app.IsShownInSwitchers = false;
        if (app.Presenter is OverlappedPresenter p) { p.SetBorderAndTitleBar(false, false); p.IsResizable = false; }
        app.MoveAndResize(new RectInt32(-32000, -32000, width, height));
        try
        {
            var frame = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Black), RequestedTheme = ElementTheme.Dark };
            // A Canvas does not cut off what is larger than the window.
            var root = new Canvas();
            root.Children.Add(frame);
            var loaded = new TaskCompletionSource();
            root.Loaded += (_, _) => loaded.TrySetResult();
            window.Content = root;
            app.Show(false);
            if (await Task.WhenAny(loaded.Task, Task.Delay(5000)) != loaded.Task) throw new InvalidOperationException("The picture did not load in 5 seconds.");
            // The picture comes in real pixels, and XAML measures in units of the display's scale.
            double scale = root.XamlRoot.RasterizationScale;
            (frame.Width, frame.Height) = (width / scale, height / scale);
            frame.Children.Add(make());
            // Images and shaders come in after the first frame.
            await Task.Delay(400);
            var picture = new RenderTargetBitmap();
            await picture.RenderAsync(frame);
            if (picture.PixelWidth == 0) throw new InvalidOperationException("The picture came out empty.");
            var pixels = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(await picture.GetPixelsAsync());
            return (await Png(pixels, picture.PixelWidth, picture.PixelHeight), picture.PixelWidth, picture.PixelHeight);
        }
        finally { window.Close(); }
    }

    /// <summary>Draws a plan at this size in pixels, in the same way as an output does. It needs no window and works on every thread.</summary>
    public static async Task<(byte[] Png, int Width, int Height)> Draw(OutputPlan plan, int width, int height)
    {
        using var device = new CanvasDevice();
        using var painter = new PlanPainter(device);
        using var target = new CanvasRenderTarget(device, width, height, 96);
        painter.Set(plan, width, height);
        for (var end = Environment.TickCount64 + 5000; ; await Task.Delay(20))
        {
            using (var ds = target.CreateDrawingSession()) painter.Paint(ds, FrameClock.Now);
            if (painter.IsReady || Environment.TickCount64 > end) break;
        }
        return (await Png(target.GetPixelBytes(), width, height), width, height);
    }

    static async Task<byte[]> Png(byte[] pixels, int width, int height)
    {
        using var stream = new MemoryStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream.AsRandomAccessStream());
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)width, (uint)height, 96, 96, pixels);
        await encoder.FlushAsync();
        return stream.ToArray();
    }
}

/// <summary>What each kind of item looks like on a screen.</summary>
static class ItemPicture
{
    /// <summary>What a screen shows now, or that it is off.</summary>
    public static FrameworkElement OfScreen(Screen screen) => View(Now(screen));

    /// <summary>A slide on black, with its media below it, as it is just after it goes live.</summary>
    public static FrameworkElement OfSlide(Slide slide) => View(Live(slide));

    public static FrameworkElement OfProp(PropItem prop) => View(Live(prop));

    static OutputView View((OutputSnapshot Shown, Screen Screen) x) => new() { Snapshot = x.Shown, Screen = x.Screen };

    // ---- The same moments as plans for the outputs ----

    /// <summary>What the screen shows now. It is black when the screen is off.</summary>
    public static OutputPlan PlanOfScreen(Screen screen)
    {
        var plan = Plan(b => b.Build(Now(screen).Shown, screen, screen.Shape));
        return screen.IsEnabled ? plan : plan with { Frame = plan.Frame with { Layers = [], Background = Microsoft.UI.Colors.Black } };
    }
    public static OutputPlan PlanOfSlide(Slide slide) => Plan(b => b.Build(Live(slide).Shown, Live(slide).Screen, PictureSlice.Normal));
    public static OutputPlan PlanOfProp(PropItem prop) => Plan(b => b.Build(Live(prop).Shown, Live(prop).Screen, PictureSlice.Normal));
    public static OutputPlan PlanOfStage(StageLayout layout) => Plan(b => b.Sample(layout));

    // A whole picture with bars, as in a window. A video shows its still, because nothing plays here.
    static OutputPlan Plan(Func<PlanBuilder, FramePlan> frame) => new(frame(new(XamlFonts.Measure, _ => 0)), new(PictureSlice.Normal), true, 1, null, null);

    // ---- The moments ----

    static (OutputSnapshot Shown, Screen Screen) Now(Screen screen) => (LiveState.Current.Snapshot(), screen);

    static (OutputSnapshot Shown, Screen Screen) Live(PropItem prop) => Live(new Dictionary<string, LayerState> { ["props"] = new(true, prop.Name, null) });

    static (OutputSnapshot Shown, Screen Screen) Live(Slide slide)
    {
        var layers = new Dictionary<string, LayerState> { ["slide"] = new(true, slide.Item.Title, null) };
        if (slide.Media is { } media && LayerCue.From(media) is ("media", var cue)) layers["media"] = new(true, cue.Title, cue);
        return Live(layers, slide);
    }

    static (OutputSnapshot Shown, Screen Screen) Live(Dictionary<string, LayerState> layers, Slide? slide = null)
    {
        var screen = new Screen { Key = "picture", Group = ScreenGroup.Audience };
        // No layer set has an empty name, so every layer shows.
        return (new(layers, -1, "", new Dictionary<string, string> { [screen.Key] = "" }, true, true)
        {
            Order = LiveState.Current.Layers.Select(l => l.Key).ToList(), Enabled = new Dictionary<string, bool> { [screen.Key] = true }, Carried = slide,
        }, screen);
    }

    public static FrameworkElement OfThemeSlide(ThemeSlide slide)
    {
        var canvas = new Canvas { Width = 1920, Height = 1080, Background = new SolidColorBrush(slide.Background) };
        foreach (var o in slide.Objects)
        {
            var box = ObjectVisual.Build(o, o == slide.TextBox && slide.Sample.Length > 0 ? slide.Sample : o.ShownText);
            Canvas.SetLeft(box, o.X);
            Canvas.SetTop(box, o.Y);
            canvas.Children.Add(box);
        }
        return new Viewbox { Stretch = Stretch.Uniform, Child = canvas };
    }

    public static FrameworkElement OfStage(StageLayout layout) => new StageSchematic { Layout = layout };

    public static FrameworkElement OfShader(ShaderInfo shader) => new Viewbox { Stretch = Stretch.Fill, Child = new ShaderView { Width = 640, Height = 360, Shader = shader.Name } };
}
