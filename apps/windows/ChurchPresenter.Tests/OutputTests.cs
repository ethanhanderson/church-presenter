using System.Runtime.InteropServices;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>What the outputs draw: the plans from the live state, and the pixels that a plan gives.</summary>
[TestClass, DoNotParallelize]
public sealed class OutputTests
{
    static LiveState Live => LiveState.Current;
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---- The time of a video ----

    [TestMethod]
    public void AVideoEndsWithAndWithoutAPlayer()
    {
        var media = Live.Layers.First(l => l.Key == "media");
        var t = Live.Transport.FirstOrDefault(t => t.LayerKey == "media");
        if (t is null) Live.Transport.Add(t = new TransportSource { LayerKey = "media" });
        int jumps = 0;
        void Jumped(TransportSource _) => jumps++;
        t.Sought += Jumped;
        try
        {
            (media.IsOn, t.IsLooping, t.Duration, t.Position, t.IsPlaying) = (true, false, 2, 0.5, true);
            jumps = 0;
            Live.Tick();
            Assert.AreEqual((1.5, true), (t.Position, t.IsPlaying), "without a player each tick is a second");
            Live.Tick();
            Assert.AreEqual((2.0, false), (t.Position, t.IsPlaying), "the end");

            Live.PlayedTo = _ => 1.25;
            t.IsPlaying = true;
            Live.Tick();
            Assert.AreEqual((1.25, true), (t.Position, t.IsPlaying), "the player says where it is");
            Live.PlayedTo = _ => 2;
            Live.Tick();
            Assert.AreEqual((2.0, false), (t.Position, t.IsPlaying));
            Assert.AreEqual(0, jumps, "the player must not jump when only the time went on");
            t.Position = 1;
            Assert.AreEqual(1, jumps);
        }
        finally { t.Sought -= Jumped; Live.PlayedTo = null; (t.IsPlaying, media.IsOn) = (false, false); }
    }

    // ---- Plans ----

    // The fonts are measured with XAML, and a test has none.
    static PlanBuilder Builder() => new(_ => new(1.33, 1.08), _ => 0);
    static Slide Words(string text) => new() { Item = new ServiceItem { Title = "Doxology" }, Text = text };
    static OutputSnapshot Showing(Slide slide, double opacity = 1) => Live.Snapshot() with
    {
        LiveSlide = -1, Carried = slide,
        Layers = Live.Layers.ToDictionary(l => l.Key, l => new LayerState(l.Key == "slide", "", null, opacity)),
    };
    static Screen Main => Live.Screens.First(s => s.Key == "main");
    static string TextOf(FramePlan p) => p.Layers.First(l => l.Key == "slide").Items.OfType<TextItem>().Single().Words;

    [TestMethod]
    public void APlanDoesNotChangeWithTheSlide()
    {
        var slide = Words("Praise God, from whom all blessings flow");
        var plan = Builder().Build(Showing(slide), Main, 16 / 9.0);
        slide.Text = "Praise him, all creatures here below";
        slide.Objects[0].FontSize = 20;
        Assert.AreEqual("Praise God, from whom all blessings flow", TextOf(plan));
    }

    [TestMethod]
    public void OnlyALayerThatChangedGetsNewItems()
    {
        var builder = Builder();
        var slide = Words("Praise God, from whom all blessings flow");
        var first = builder.Build(Showing(slide), Main, 16 / 9.0);
        Assert.AreSame(first, builder.Build(Showing(slide), Main, 16 / 9.0), "nothing changed");

        PlanLayer Slide(FramePlan p) => p.Layers.First(l => l.Key == "slide");
        var faded = builder.Build(Showing(slide, 0.5), Main, 16 / 9.0);
        Assert.AreNotSame(first, faded);
        Assert.AreEqual(0.5, Slide(faded).Opacity);
        Assert.AreSame(Slide(first).Items, Slide(faded).Items, "the texture of the words stays");
        slide.Text = "Amen";
        Assert.AreNotSame(Slide(first).Items, Slide(builder.Build(Showing(slide), Main, 16 / 9.0)).Items);
    }

    [TestMethod]
    public void ALookHidesALayerOnItsScreen()
    {
        var o = Showing(Words("Amen")) with { Looks = new Dictionary<string, string> { [Main.Key] = "Announcements only" } };
        Assert.AreEqual(0, Builder().Build(o, Main, 16 / 9.0).Layers.First(l => l.Key == "slide").Opacity);
    }

    [TestMethod]
    public void OnlyAPreviewShowsALayerWeaker()
    {
        var o = Showing(Words("Amen"));
        var output = Builder().Build(o, Main, 16 / 9.0);
        bool over = false;
        var builder = new PlanBuilder(_ => new(1.33, 1.08), _ => 0, key => over && key == "slide");
        double Shown() => builder.Build(o, Main, 16 / 9.0).Layers.First(l => l.Key == "slide").Opacity;
        Assert.AreEqual(1, Shown());
        over = true;
        var preview = builder.Build(o, Main, 16 / 9.0);
        Assert.AreEqual(0.45, preview.Layers.First(l => l.Key == "slide").Opacity, 0.001);
        Assert.AreEqual(output, preview with { Time = output.Time, Layers = [.. preview.Layers.Select(l => l.Key == "slide" ? l with { Opacity = 1 } : l)] }, "all else is the same");
        over = false;
        Assert.AreEqual(1, Shown(), "the pointer left the button");
    }

    /// <summary>In a service a slide and its media change as one, so both take the transition of the slide. Media from the bin takes the one of the media.</summary>
    [TestMethod]
    public void MediaOfASlideComesWithTheTransitionOfTheSlide()
    {
        var saved = TransitionSettings.All.ToDictionary();
        var files = MediaBin.Items.Where(i => i is { IsAudio: false, IsMissing: false, Transition: null }).Take(3).ToList();
        SlideMedia Media(int i) => new(files[i].Kind, files[i].Name);
        var song = new ServiceItem { Title = "Doxology" };
        song.Slides.Add(new() { Item = song, Number = 1, Text = "Praise God, from whom all blessings flow", Media = Media(0) });
        song.Slides.Add(new() { Item = song, Number = 2, Text = "Praise him, all creatures here below", Media = Media(1), Transition = new("Iris", 1) });
        var card = LiveState.MediaItem(files[2].Name, Media(2));
        Live.Service.Add(new("Test", [song, card]));
        Live.RebuildSlides();
        try
        {
            TransitionSettings.Restore(new Dictionary<string, TransitionSetting> { ["Slides"] = new(2, "Push", 1.5), ["Media"] = new(0, "Push", 0.2) });
            var builder = Builder();
            PlanLayer Layer(string key) => builder.Build(Live.Snapshot(), Main, 16 / 9.0).Layers.First(l => l.Key == key);
            void Comes(Transition want, string why)
            {
                Assert.AreEqual(PlanBuilder.Move(want), Layer("slide").Enter, $"the words: {why}");
                Assert.AreEqual(PlanBuilder.Move(want), Layer("media").Enter, $"the media: {why}");
            }
            Transition push = new("Push", 1.5);
            Live.TakeSlide(Live.Slides.IndexOf(song.Slides[0]));
            Comes(push, "all slides");
            Live.TakeSlide(Live.Slides.IndexOf(song.Slides[1]));
            Comes(new("Iris", 1), "the slide has its own");
            Live.TakeSlide(Live.Slides.IndexOf(card.Slides[0]));
            Comes(push, "a media card is a slide too");
            Assert.AreEqual((1.0, 0), (Layer("slide").Opacity, Layer("slide").Items.Count), "the words leave with the transition, and not with a fade");
            Live.CueSource(files[0].Name);
            Assert.AreEqual(PlanMove.Cut, Layer("media").Enter, "the operator played it from the bin");
        }
        finally
        {
            Live.Service.RemoveAt(Live.Service.Count - 1);
            Live.RebuildSlides();
            TransitionSettings.Restore(saved);
        }
    }

    // ---- Pixels ----

    static readonly Color Gray = Color.FromArgb(255, 128, 128, 128);
    static Items<PlanLayer> Layer(double opacity, params PlanItem[] items) => [new("a", opacity, 0, [.. items])];
    static FramePlan Frame(Items<PlanLayer> layers) => new(1920, 1080, 1920, 1080, PictureFit.Fill, Colors.Black, layers, 0);
    static OutputPlan Plan(FramePlan f, PictureSlice? slice = null) => new(f, slice ?? new(PictureSlice.Normal), false, 1, null, null);

    static Func<int, int, Color> Draw(OutputPlan plan, int w = 192, int h = 108)
    {
        using var device = new CanvasDevice();
        using var painter = new PlanPainter(device);
        using var target = new CanvasRenderTarget(device, w, h, 96);
        painter.Set(plan, w, h);
        using (var ds = target.CreateDrawingSession()) painter.Paint(ds, FrameClock.Now);
        var pixels = target.GetPixelColors();
        return (x, y) => pixels[y * w + x];
    }

    static void Near(int want, int is_, string what, int by = 2) => Assert.IsTrue(Math.Abs(want - is_) <= by, $"{what}: {is_}, not {want}");

    [TestMethod]
    public void TwoDisplaysShareAWidePicture()
    {
        // Two displays of 16:9 with an overlap of a fifth of the height.
        double one = 16 / 9.0, over = 0.2, shape = one * 2 - over;
        var frame = Frame([new("a", 1, 0, [new BoxItem(new(0, 0, 1080 * shape, 1080), new(Colors.White)), new BoxItem(new(1080 * shape / 2 - 20, 0, 40, 1080), new(Colors.Red))])]) with { Width = 1080 * shape, FrameWidth = 1080 * shape };
        var left = Draw(Plan(frame, new(shape, 0, 0, over)), 320, 180);
        var right = Draw(Plan(frame, new(shape, one - over, over, 0)), 320, 180);
        // The overlap is 36 pixels. The red line is in the middle of it, at half light on both.
        Near(128, left(302, 90).R, "left red", 8);
        Near(128, right(18, 90).R, "right red", 8);
        Assert.IsTrue(left(302, 90).G < 10 && right(18, 90).G < 10);
        foreach (var x in new[] { 4, 10, 26, 32 }) Near(255, left(284 + x, 90).R + right(x, 90).R, $"light at {x}", 8);
        Assert.AreEqual((255, 255), (left(100, 90).G, right(200, 90).G));
    }

    [TestMethod]
    public void OneBadItemDoesNotTakeTheOthers()
    {
        var at = Draw(Plan(Frame(Layer(1, new BoxItem(new(0, 0, 960, 1080), new(Colors.White)), new TextItem("Amen", new("Arial", 400), -5, 10, 8, Colors.White, new(0, 0, 100, 100)), new BoxItem(new(960, 0, 960, 1080), new(Gray))))));
        Assert.AreEqual((255, 128), (at(40, 50).R, at(150, 50).R));
    }

    // ---- The thread of an output ----

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string kind, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);

    static void Until(Func<bool> done, string what)
    {
        for (var end = Environment.TickCount64 + 8000; !done(); Thread.Sleep(10)) Assert.IsTrue(Environment.TickCount64 < end, what);
    }

    static OutputRenderer Start(out IntPtr window, Action shows)
    {
        const uint popup = 0x80000000;
        return new OutputRenderer(window = CreateWindowEx(0, "Static", "test", popup, 0, 0, 320, 180, 0, 0, 0, 0), "test", shows);
    }

    static void End(OutputRenderer output, IntPtr window) { output.Stop(() => { }); output.Join(3000); DestroyWindow(window); }

    [TestMethod]
    public void AnOutputIsReadyWhileItsScreenIsOff()
    {
        int shows = 0;
        var output = Start(out var window, () => Interlocked.Increment(ref shows));
        try
        {
            var plan = Plan(Frame(Layer(1, new BoxItem(new(0, 0, 960, 1080), new(Colors.White)))));
            output.Resize(320, 180);
            Until(() => output.Frames > 0, "the black picture");
            Assert.AreEqual((0, false), (shows, output.HasPicture), "The window must not come without a plan.");
            output.Show(plan);
            Until(() => shows == 1, "the first picture");
            output.Rest();
            Assert.IsFalse(output.HasPicture);
            // The same plan again: the slide did not change while the screen was off.
            output.Show(plan);
            Until(() => shows == 2, "the picture after the rest");
            Assert.IsTrue(output.HasPicture);
        }
        finally { End(output, window); }
    }

    /// <summary>The window is never shown. A size that no graphics card can do has the same effect as a lost device: the picture fails.</summary>
    [TestMethod]
    public void AnOutputStartsAgainAfterAProblem()
    {
        int shows = 0;
        var output = Start(out var window, () => Interlocked.Increment(ref shows));
        try
        {
            output.Show(Plan(Frame(Layer(1, new BoxItem(new(0, 0, 960, 1080), new(Colors.White))))));
            output.Resize(320, 180);
            Until(() => output.Frames > 0, "the first picture");
            output.Resize(100_000, 180);
            Thread.Sleep(400);
            int before = output.Frames;
            output.Resize(640, 360);
            Until(() => output.Frames > before, "the picture after the problem");
            Assert.AreEqual(1, shows);
        }
        finally { End(output, window); }
    }
}
