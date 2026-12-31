using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>Objects that come after their slide or leave before it: their order, the clicks in the show, and what the outputs draw.</summary>
[TestClass, DoNotParallelize]
public sealed class SlideBuildTests
{
    static LiveState Live => LiveState.Current;
    static Screen Main => Live.Screens.First(s => s.Key == "main");
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        TransitionSettings.Set(TransitionSettings.Slides, new(0, "", 0));
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static CanvasObject Box(string name, ObjectBuild? comes = null, ObjectBuild? goes = null) => new() { Kind = CanvasKind.Shape, Name = name, X = 100, Y = 100, W = 200, H = 200, Fill = Colors.Red, ComesIn = comes, GoesOut = goes };
    static readonly Transition Half = new(Transition.DissolveName, 0.5);
    static string Say(SlideBuilds b) => string.Join(", ", b.Events.Select(e => FormattableString.Invariant($"{(e.Goes ? "-" : "+")}{e.Object.Name}{(e.To == SlideBuilds.AllLines && e.From == 0 ? "" : $"[{e.From}]")} {e.Step}@{e.At:0.##}")));

    [TestMethod]
    public void TheOrderOfTheBuilds()
    {
        Assert.AreEqual((0, 0), (SlideBuilds.Of([Box("a")]).Steps, SlideBuilds.Of([Box("a")]).Events.Count), "an object with no build is there with the slide");
        var b = SlideBuilds.Of([
            Box("auto", new(BuildStart.With, 1, Half)), Box("then", new(BuildStart.After, 0, Half)),
            Box("click", new(BuildStart.Click, 0.2, Half), new(BuildStart.Click, 0, Half)), Box("too", new(BuildStart.With, 0, Half)), Box("last", new(BuildStart.After, 0, Transition.Cut))]);
        Assert.AreEqual("+auto 0@1, +then 0@1.5, +click 1@0.2, -click 2@0, +too 2@0, +last 2@0.5", Say(b));
        Assert.AreEqual((2, 0.7), (b.Steps, Math.Round(b.Length(1), 3)));

        // Order says where a build is. Nothing leaves before it came.
        Assert.AreEqual("+b 1@0, +a 2@0", Say(SlideBuilds.Of([Box("a", new(Order: 2)), Box("b", new(Order: 1))])));
        Assert.AreEqual("+a 1@0, -a 2@0, +b 3@0", Say(SlideBuilds.Of([Box("a", new(Order: 3), new(Order: 1)), Box("b", new(Order: 2))])));
        Assert.AreEqual("", Say(SlideBuilds.Of([new() { Kind = CanvasKind.Shape, Show = ShowRule.Never, ComesIn = new() }])), "an object on no screen needs no click");

        // By itself, as in the editor.
        Assert.AreEqual("+a 0@0, +b 0@0.9", Say(SlideBuilds.Of([Box("a", new()), Box("b", new())], alone: true)));
    }

    [TestMethod]
    public void WordsComeLineByLine()
    {
        var words = new CanvasObject { Kind = CanvasKind.Text, Name = "w", Text = "Grace\n\nMercy\nPeace", ComesIn = new(ByLine: true, Move: Half) };
        Assert.AreEqual("+w[0] 1@0, +w[1] 2@0, +w[3] 3@0", Say(SlideBuilds.Of([words])), "an empty line comes with the next one");
        words.ComesIn = new(BuildStart.With, 0.1, Half, true);
        Assert.AreEqual("+w[0] 0@0.1, +w[1] 0@0.7, +w[3] 0@1.3", Say(SlideBuilds.Of([words])));
        words.Text = "Grace";
        Assert.AreEqual("+w 0@0.1", Say(SlideBuilds.Of([words])));
    }

    static ServiceItem Talk(params string[] words)
    {
        var item = new ServiceItem { Title = "Talk", Kind = ItemKind.Presentation };
        for (int i = 0; i < words.Length; i++) item.Slides.Add(new() { Item = item, Number = i + 1, Text = words[i] });
        return item;
    }

    static void With(ServiceItem item, Action test)
    {
        Live.Service.Add(new("Test", [item]));
        Live.RebuildSlides();
        try { test(); }
        finally { Live.ClearAll(); Live.Service.RemoveAt(Live.Service.Count - 1); Live.RebuildSlides(); }
    }

    static PlanBuilder Builder() => new(_ => new(1.33, 1.08), _ => 0);
    static Items<PlanItem> Drawn() => Builder().Build(Live.Snapshot(), Main, 16 / 9.0).Layers.First(l => l.Key == "slide").Items;
    static string There(double after = 100) => string.Join("", Drawn().Select(i => i switch { StayItem s => s.Stay.Shows(FrameClock.Now + after) ? "1" : "0", GroupItem { Items.Count: 0 } => "0", _ => "1" }));

    [TestMethod]
    public void NextRunsTheBuildsAndThenTheNextSlide()
    {
        var item = Talk("Title", "End");
        item.Slides[0].Objects.Add(Box("a", new(Move: Half)));
        item.Slides[0].Objects.Add(Box("b", new(Move: Half), new(Move: Half)));
        With(item, () =>
        {
            int at = Live.Slides.IndexOf(item.Slides[0]);
            Live.TakeSlide(at);
            Assert.AreEqual((0, 3), Live.BuildsAt(at));
            Assert.AreEqual("100", There());
            int history = Live.History.Count;
            Assert.IsTrue(Live.Go(1));
            Assert.AreEqual((at, (1, 3), "110"), (Live.TakenIndex, Live.BuildsAt(at)!.Value, There()));
            Assert.IsTrue(Drawn()[1] is StayItem { Stay: var stay } && double.IsFinite(stay.From) && stay.At(stay.From + 0.25) is { Progress: > 0.49 and < 0.51, Goes: false });
            Live.Go(1);
            Assert.AreEqual("111", There());
            Assert.IsNotInstanceOfType<StayItem>(Drawn()[1], "a build that is over costs nothing");
            Live.Go(1);
            Assert.AreEqual(("110", history + 1), (There(), Live.History.Count), "all builds of a slide are one line of the history");

            // Back, at once.
            Live.Go(-1);
            Assert.AreEqual(((2, 3), "111", "111"), (Live.BuildsAt(at)!.Value, There(), There(0)));
            Live.Go(1);
            Live.Go(1);
            Assert.AreEqual((at + 1, (at + 1, false)), (Live.TakenIndex, (Live.LiveSlideIndex, Live.BuildsAt(at + 1) is not null)));
            Live.Go(-1);
            Assert.AreEqual((at, (3, 3), "110"), (Live.TakenIndex, Live.BuildsAt(at)!.Value, There(0)), "the slide before is complete");
            Live.TakeSlide(at);
            Assert.AreEqual((0, 3), Live.BuildsAt(at), "a click starts it again");

            // A cleared slide has no builds to run.
            Live.Clear("slide");
            Live.Go(1);
            Assert.AreEqual(at + 1, Live.TakenIndex);
        });
    }

    [TestMethod]
    public void AnEditTakesNothingOffTheScreens()
    {
        var item = Talk("Title", "End");
        var box = Box("a");
        item.Slides[0].Objects.Add(box);
        With(item, () =>
        {
            int at = Live.Slides.IndexOf(item.Slides[0]);
            Live.TakeSlide(at);
            box.ComesIn = new();
            Assert.AreEqual(((1, 1), "11"), (Live.BuildsAt(at)!.Value, There(0)), "the operator did not click since the edit");
            Live.TakeSlide(at);
            Assert.AreEqual(((0, 1), "10"), (Live.BuildsAt(at)!.Value, There()));
            Live.RebuildSlides();
            Assert.AreEqual((0, 1), Live.BuildsAt(at), "an edit of the service changes nothing");
            Live.Go(1);
            var moment = Live.History[0];
            Live.TakeSlide(at + 1);
            Live.Restore(moment);
            Assert.AreEqual(((1, 1), "11"), (Live.BuildsAt(at)!.Value, There(0)), "back in the history");
        });
    }

    [TestMethod]
    public void ALockedLayerRunsNoBuild()
    {
        var item = Talk("Title", "End");
        item.Slides[0].Objects.Add(Box("a", new()));
        With(item, () =>
        {
            int at = Live.Slides.IndexOf(item.Slides[0]);
            Live.TakeSlide(at);
            Live.Layers.First(l => l.Key == "slide").IsLocked = true;
            try { Assert.IsFalse(Live.Builds(1)); }
            finally { Live.Layers.First(l => l.Key == "slide").IsLocked = false; }
            Assert.IsTrue(Live.Builds(1));
        });
    }

    [TestMethod]
    public void TheBuildsShareTheSecondsOfTheSlide()
    {
        var item = Talk("One", "Two");
        item.Seconds = 9;
        item.Slides[0].Objects.Add(Box("a", new()));
        item.Slides[0].Objects.Add(Box("b", new()));
        With(item, () =>
        {
            int at = Live.Slides.IndexOf(item.Slides[0]);
            Live.TakeSlide(at);
            var steps = new List<int>();
            for (int i = 0; i < 9; i++) { Live.Tick(); steps.Add(Live.BuildsAt(at)?.Step ?? -1); }
            Assert.AreEqual("0 0 0 1 1 1 2 2 2", string.Join(" ", steps));
            Live.Tick();
            Assert.AreEqual(at + 1, Live.LiveSlideIndex);
        });
    }

    [TestMethod]
    public void LinesOfWordsAreThingsOfTheirOwn()
    {
        var item = Talk("Grace\nMercy\nPeace");
        var words = item.Slides[0].Objects[0];
        (words.Fill, words.ComesIn) = (Colors.Blue, new(ByLine: true));
        With(item, () =>
        {
            int at = Live.Slides.IndexOf(item.Slides[0]);
            Live.TakeSlide(at);
            string Lines() => string.Join(" | ", ((GroupItem)Drawn()[0]).Items.Select(i => (i is StayItem s ? (s.Stay.Shows(FrameClock.Now + 10) ? "" : "later ", s.Items[0]) : ("", i)) switch { (var when, BoxItem) => when + "box", (var when, TextItem t) => $"{when}{t.Only?.From}-{(t.Only?.To == SlideBuilds.AllLines ? "" : t.Only?.To)}", _ => "?" }));
            Assert.AreEqual("later box | later 0-", Lines());
            Live.Go(1);
            Assert.AreEqual("box | 0-1 | later 1-", Lines());
            Live.Go(1);
            Assert.AreEqual("box | 0-1 | 1-2 | later 2-", Lines());
            Live.Go(1);
            Assert.AreEqual("box | 0-2 | 2-", Lines(), "the first two lines are one thing now");
        });
    }

    [TestMethod]
    public void ACopyAndAThemeKeepTheBuilds()
    {
        var build = new ObjectBuild(BuildStart.After, 1.5, new("Push", 0.6), true, 3);
        var box = Box("a", build);
        Assert.AreEqual((build, null), (box.Clone().ComesIn, box.Clone().GoesOut));
        var read = ContentJson.Read<CanvasObject>(ContentJson.Write(box));
        Assert.AreEqual(build, read.ComesIn);
        Assert.IsFalse(ContentJson.Write(Box("a")).Contains("ComesIn"), "an object with no build says nothing");

        // A theme with no builds leaves those of the words, and one that has them gives them.
        var item = Talk("Title");
        var theme = new Theme { Name = "Test theme" };
        var look = new ThemeSlide { Name = "One" };
        theme.Slides.Add(look);
        var words = item.Slides[0].Objects.First(o => o.IsSlideText);
        words.ComesIn = build;
        ThemeCatalog.Apply(theme, look, item.Slides);
        Assert.AreEqual(build, words.ComesIn);
        var (redo, undo) = ThemeCatalog.Steps(theme, look, item.Slides.ToList());
        look.TextBox.ComesIn = new(ByLine: true);
        (redo, undo) = ThemeCatalog.Steps(theme, look, item.Slides.ToList());
        redo();
        Assert.AreEqual(look.TextBox.ComesIn, words.ComesIn);
        undo();
        Assert.AreEqual(build, words.ComesIn);
    }

    // ---- Pixels ----

    static Color[] Draw(PlanItem item, params double[] times)
    {
        using var device = new CanvasDevice();
        using var painter = new PlanPainter(device);
        painter.Set(new(new(1920, 1080, 1920, 1080, PictureFit.Fill, Colors.Black, [new("a", 1, 0, [item])], 0), new(PictureSlice.Normal), false, 1, null, null), 192, 108);
        return times.Select(t =>
        {
            using var target = new CanvasRenderTarget(device, 192, 108, 96);
            // The code of a transition compiles on another thread.
            for (int i = 0; i < 100; i++)
            {
                using (var ds = target.CreateDrawingSession()) painter.Paint(ds, t);
                if (painter.IsReady && !painter.IsLoading) break;
                Thread.Sleep(20);
            }
            return target.GetPixelColors(20, 20, 1, 1)[0];
        }).ToArray();
    }

    [TestMethod]
    public void AThingComesAndLeavesAtItsTime()
    {
        var move = new PlanMove(ShaderCatalog.DissolveCode, ShaderValues.None, 1);
        for (int i = 0; i < 200 && !ShaderSpeed.IsReady(move.Code, move.Values); i++) Thread.Sleep(20);
        double now = FrameClock.Now;
        PlanItem box = new BoxItem(new(100, 100, 400, 400), new(Colors.Red));
        var stay = new Stay(now + 1, move, now + 4, move);
        // Alone, in a turned group, and in a picture of steps, as on a slide with glass.
        foreach (var (what, item) in new (string, PlanItem)[]
        {
            ("alone", new StayItem(new(100, 100, 400, 400), [box], stay)),
            ("in a group", new GroupItem(new(100, 100, 400, 400), 0, 1, [new StayItem(new(100, 100, 400, 400), [box], stay)])),
            ("in steps", new EffectItem(new(0, 0, 1920, 1080), new(0, 0, 1920, 1080), [new EffectStep(new(0, 0, 1920, 1080), [new StayItem(new(100, 100, 400, 400), [box], stay)], "", ShaderValues.None)])),
        })
        {
            var red = Draw(item, now, now + 1.5, now + 2, now + 3, now + 4.5, now + 5, now + 6).Select(c => (int)c.R).ToArray();
            Assert.AreEqual("0 mid 255 255 mid 0 0", string.Join(" ", red.Select(r => r is > 100 and < 156 ? "mid" : $"{r}")), what);
        }
        // Code that has no picture of its own gets stronger.
        var gray = new EffectItem(new(0, 0, 1920, 1080), new(0, 0, 1920, 1080), [new EffectStep(new(0, 0, 1920, 1080), null, "float4 Draw(float2 uv) { return float4(1, 1, 1, 1); }", ShaderValues.None) { Stay = stay }]);
        for (int i = 0; i < 200 && !ShaderSpeed.IsReady(gray.Steps[0].Code, ShaderValues.None); i++) Thread.Sleep(20);
        var white = Draw(gray, now, now + 1.5, now + 3, now + 6).Select(c => (int)c.G).ToArray();
        Assert.IsTrue(white is [0, > 100 and < 156, 255, 0], string.Join(" ", white));
    }
}
