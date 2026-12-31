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
            (media.IsOn, t.AtEnd, t.Duration, t.Position, t.IsPlaying) = (true, EndAction.Hold, 2, 0.5, true);
            jumps = 0;
            Live.Tick();
            Assert.AreEqual((1.5, true), (t.Position, t.IsPlaying), "without a player each tick is a second");
            Live.Tick();
            Assert.AreEqual((2.0, false), (t.Position, t.IsPlaying), "the end");

            t.IsPlaying = true;
            Assert.AreEqual((0.0, 1), (t.Position, jumps), "a start at the end begins again");
            jumps = 0;
            Live.PlayedTo = _ => 1.25;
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

    /// <summary>A media card with no file cannot replace anything: the words before it stay on the screens, also after an edit of the service.</summary>
    [TestMethod]
    public void ACardWithAMissingFileLeavesTheWordsUp()
    {
        var song = new ServiceItem { Title = "Doxology" };
        song.Slides.Add(new() { Item = song, Number = 1, Text = "Praise God, from whom all blessings flow" });
        song.Slides.Add(new() { Item = song, Number = 2, Text = "Praise him, all creatures here below" });
        var card = LiveState.MediaItem("Gone", new(MediaKind.Video, "No such file"));
        Live.Service.Add(new("Test", [song, card]));
        Live.RebuildSlides();
        try
        {
            string Shown() => string.Join(" ", Builder().Build(Live.Snapshot(), Main, 16 / 9.0).Layers.First(l => l.Key == "slide").Items.OfType<TextItem>().Select(t => t.Words));
            Live.TakeSlide(Live.Slides.IndexOf(song.Slides[1]));
            string words = Shown();
            StringAssert.Contains(words, "creatures");
            int at = Live.Slides.IndexOf(card.Slides[0]);
            Live.TakeSlide(at);
            Assert.AreEqual(words, Shown());
            Assert.AreEqual(at, Live.LiveSlideIndex, "Next goes on past the card");
            Live.RebuildSlides();
            Assert.AreEqual((words, at), (Shown(), Live.LiveSlideIndex), "after an edit");
            Live.TakeSlide(Live.Slides.IndexOf(song.Slides[0]));
            StringAssert.Contains(Shown(), "blessings");
        }
        finally { Live.Service.RemoveAt(Live.Service.Count - 1); Live.RebuildSlides(); }
    }

    static ServiceItem Presentation(string title, params string[] words)
    {
        var item = new ServiceItem { Title = title, Kind = ItemKind.Presentation };
        for (int i = 0; i < words.Length; i++) item.Slides.Add(new() { Item = item, Number = i + 1, Text = words[i], Group = "Slide" });
        return item;
    }

    /// <summary>
    /// Announcements have a layer and a live slide of their own. Their media plays on the media layer, so its clear button takes it off
    /// and leaves the words.
    /// </summary>
    [TestMethod]
    public void AnnouncementsGoToTheirOwnLayer()
    {
        var file = MediaBin.Items.First(i => i is { Kind: MediaKind.Video, IsMissing: false });
        var song = Presentation("Doxology", "Praise God, from whom all blessings flow", "Praise him, all creatures here below");
        var news = Presentation("Announcements", "Coats for winter", "Food pantry");
        var card = new Slide { Item = news, Number = 3, IsMedia = true, Group = "Slide", Media = new(file.Kind, file.Name) };
        (news.Destination, news.Slides[1].Media) = (Destination.Announcements, new(file.Kind, file.Name));
        news.Slides.Add(card);
        Live.Service.Add(new("Test", [song, news, Presentation("Sermon", "In the beginning")]));
        Live.RebuildSlides();
        try
        {
            Live.ClearAll();
            string Shown(string key) => Builder().Build(Live.Snapshot(), Main, 16 / 9.0).Layers.First(l => l.Key == key) is { Opacity: > 0 } l ? string.Join(" ", l.Items.OfType<TextItem>().Select(t => t.Words)) : "";
            void Take(Slide s) => Live.TakeSlide(Live.Slides.IndexOf(s));
            string Stage() => StageWords();

            Take(song.Slides[0]);
            Take(news.Slides[0]);
            Assert.AreEqual(("Praise God, from whom all blessings flow", "Coats for winter"), (Shown("slide"), Shown("ann")));
            Assert.AreEqual("Praise God, from whom all blessings flow", Stage(), "the band keeps its words");
            Assert.IsTrue(Live.IsOnAir(song) && Live.IsOnAir(news));

            Take(news.Slides[1]);
            Assert.AreEqual((file.Name, true, ""), (Live.CueOn("media")?.Source, Live.L("media").IsOn, Shown("slide")), "old words must not show through to its picture");
            Live.Clear("media");
            Assert.AreEqual((false, "Food pantry"), (Live.L("media").IsOn, Shown("ann")));

            Take(song.Slides[1]);
            Assert.AreEqual(("Praise him, all creatures here below", "Food pantry"), (Shown("slide"), Shown("ann")), "the loop goes on while the song changes");
            Live.Clear("ann");
            Assert.AreEqual((false, true), (Live.IsOnAir(news), Live.IsOnAir(song)));
            Live.Undo();
            Assert.AreEqual("Food pantry", Shown("ann"));

            Live.Clear("slide");
            Take(news.Slides[0]);
            Assert.AreEqual("Coats for winter", Stage(), "nothing else shows, so the person who reads it sees it");
            Take(song.Slides[0]);
            var lobby = Live.Screens.First(s => s.Key == "lobby");
            (string look, bool on) = (lobby.Look, lobby.IsEnabled);
            (lobby.Look, lobby.IsEnabled) = ("Lyrics only", true);
            Take(news.Slides[1]);
            (lobby.Look, lobby.IsEnabled) = (look, on);
            Assert.AreNotEqual("", Shown("slide"), "another screen shows the words without the announcements");
            Take(card);
            Assert.AreEqual((false, false, true), (Live.L("ann").IsOn, Live.L("slide").IsOn, Live.L("media").IsOn), "a card has no words, and its picture is below both layers");

            Take(news.Slides[1]);
            Live.TakeSlide(Live.TakenIndex + 2, step: true);
            Assert.AreEqual(("", "In the beginning"), (Shown("ann"), Shown("slide")), "Next out of the announcements ends them");
        }
        finally { Live.ClearAll(); Live.Service.RemoveAt(Live.Service.Count - 1); Live.RebuildSlides(); }
    }

    /// <summary>The words that a stage screen follows now.</summary>
    static string StageWords()
    {
        var o = Live.Snapshot();
        double Opacity(string key) => o.Layer(key).On ? 1 : 0;
        return LiveText.LayerOf(o, Opacity) is var layer ? LiveText.Of(o, layer, Opacity(layer)).Words : "";
    }

    /// <summary>
    /// A slide for the stage only: the band and the speaker see it, and the room keeps its words, its picture and its sound. The next slide
    /// that the operator takes ends it.
    /// </summary>
    [TestMethod]
    public void ASlideForTheStageChangesNothingInTheRoom()
    {
        var file = MediaBin.Items.First(i => i is { Kind: MediaKind.Video, IsMissing: false });
        var song = Presentation("Doxology", "Praise God, from whom all blessings flow", "Praise him, all creatures here below");
        var cues = Presentation("Band cues", "Repeat the last line", "Pastor prays, soft pad");
        (cues.Destination, cues.Slides[1].Media) = (Destination.Stage, new(file.Kind, file.Name));
        Live.Service.Add(new("Test", [song, cues, Presentation("Sermon", "In the beginning")]));
        Live.RebuildSlides();
        try
        {
            Live.ClearAll();
            void Take(Slide s) => Live.TakeSlide(Live.Slides.IndexOf(s));
            string Room() => string.Join(" | ", Builder().Build(Live.Snapshot(), Main, 16 / 9.0).Layers.Where(l => l.Opacity > 0).Select(l => $"{l.Key} {string.Join(" ", l.Items.OfType<TextItem>().Select(t => t.Words))}"));

            Take(song.Slides[0]);
            var room = Room();
            foreach (var cue in cues.Slides)
            {
                Take(cue);
                Assert.AreEqual((room, cue.Text), (Room(), StageWords()));
            }
            Assert.AreEqual((false, true, true), (Live.L("media").IsOn, Live.IsOnAir(cues), Live.IsOnAir(song)), "its media does not play");
            Assert.IsFalse(LookCatalog.All.Any(l => l.ShowsLayer("stage")));
            var moment = Live.History[0];

            Live.Clear("stage");
            Assert.AreEqual(song.Slides[0].Text, StageWords(), "the stage goes back to what the room has");
            Live.Undo();
            Assert.AreEqual(cues.Slides[1].Text, StageWords());

            Live.TakeSlide(Live.TakenIndex + 1, step: true);
            Assert.AreEqual((false, "In the beginning"), (Live.L("stage").IsOn, StageWords()));
            Live.Restore(moment);
            Assert.AreEqual((room, cues.Slides[1].Text), (Room(), StageWords()), "the history has it too");
            Take(song.Slides[1]);
            Assert.AreEqual((false, song.Slides[1].Text), (Live.L("stage").IsOn, StageWords()), "a click on another slide ends it too");

            Live.SetLocked("stage", true);
            Take(cues.Slides[0]);
            Assert.IsFalse(Live.L("stage").IsOn);
            Live.SetLocked("stage", false);
            Take(cues.Slides[0]);
            Live.SetDestination(cues, Destination.Slide);
            Assert.AreEqual((false, cues.Slides[0].Text), (Live.L("stage").IsOn, Live.LiveSlide?.Text), "it goes along to the slide layer");
        }
        finally { Live.L("stage").IsLocked = false; Live.ClearAll(); Live.Service.RemoveAt(Live.Service.Count - 1); Live.RebuildSlides(); UndoStack.Edit.Clear(); }
    }

    /// <summary>
    /// Announcements go on by themselves and start again, while the operator stays in a song. Each slide stays for its own time, a disabled
    /// one is passed, and the operator can hold the loop.
    /// </summary>
    [TestMethod]
    public void AnnouncementsGoOnByThemselves()
    {
        var file = MediaBin.Items.First(i => i is { Kind: MediaKind.Video, IsMissing: false });
        var song = Presentation("Doxology", "Praise God, from whom all blessings flow", "Praise him, all creatures here below");
        var news = Presentation("Announcements", "Coats for winter", "Food pantry", "Choir practice", "Old news");
        (news.Destination, news.Seconds, news.Loops, news.Slides[1].Seconds, news.Slides[3].IsEnabled) = (Destination.Announcements, 3, true, 2, false);
        Live.Service.Add(new("Test", [song, news]));
        Live.RebuildSlides();
        try
        {
            void Take(Slide s) => Live.TakeSlide(Live.Slides.IndexOf(s));
            void Ticks(int n) { for (int i = 0; i < n; i++) Live.Tick(); }
            Live.ClearAll();
            Assert.AreEqual(8, LiveState.SecondsOf(news));
            Ticks(9);
            Assert.IsNull(Live.SecondsLeft(news), "nothing starts by itself");

            Take(news.Slides[0]);
            Take(song.Slides[0]);
            Ticks(1);
            Assert.AreEqual(3, Live.SecondsLeft(news));
            int history = Live.History.Count;
            Ticks(3);
            Assert.AreEqual(("Food pantry", 2), (Live.Announcement?.Text, Live.SecondsLeft(news)));
            Assert.AreEqual((song, song.Slides[0]), (Live.TakenItem, Live.LiveSlide), "the operator keeps the place");
            Ticks(2);
            Assert.AreEqual("Choir practice", Live.Announcement?.Text);
            Ticks(3);
            Assert.AreEqual("Coats for winter", Live.Announcement?.Text, "it passes the disabled slide and starts again");
            Assert.AreEqual(history + 1, Live.History.Count, "a loop is one line of the history");

            Live.Hold(news, true);
            Ticks(9);
            Assert.AreEqual(("Coats for winter", true), (Live.Announcement?.Text, Live.IsHeld(news)));
            Live.Hold(news, false);
            Live.L("ann").IsLocked = true;
            Ticks(9);
            Live.L("ann").IsLocked = false;
            Assert.AreEqual("Coats for winter", Live.Announcement?.Text, "a lock holds it too");

            // The media of the operator stays; the loop has only its own.
            news.Slides[1].Media = new(file.Kind, file.Name);
            Live.Cue("media", LayerCue.From(new SlideMedia(MediaKind.Shader, ShaderCatalog.Backgrounds.First().Name)).Cue);
            var before = Live.CueOn("media");
            Ticks(3);
            Assert.AreEqual(("Food pantry", before), (Live.Announcement?.Text, Live.CueOn("media")));

            news.Loops = false;
            Ticks(9);
            Assert.AreEqual(("Choir practice", null), (Live.Announcement?.Text, Live.SecondsLeft(news)), "without a loop the last slide stays");

            Live.ClearAll();
            Ticks(9);
            Assert.IsFalse(Live.L("ann").IsOn);
            Assert.AreEqual((3, false, 2), ContentJson.Read<ServiceItem>(ContentJson.Write(news)) is var read ? (read.Seconds, read.Loops, read.Slides[1].Seconds) : default);
            Assert.AreEqual((3, 2), SongEdit.CopyOf(news) is var copy ? (copy.Seconds, copy.Slides[1].Seconds) : default);
            Assert.IsFalse(ContentJson.Write(song).Contains("Seconds"), "a presentation that waits for the operator is stored as before");
        }
        finally { Live.ClearAll(); Live.Service.RemoveAt(Live.Service.Count - 1); Live.RebuildSlides(); }
    }

    /// <summary>The live slide goes along when its presentation gets another layer, also through undo, an edit and the history.</summary>
    [TestMethod]
    public void ALiveSlideFollowsTheLayerOfItsPresentation()
    {
        var news = Presentation("Announcements", "Coats for winter", "Food pantry");
        Live.Service.Add(new("Test", [news]));
        Live.RebuildSlides();
        try
        {
            Live.ClearAll();
            (bool, bool, string?, string?) Now() => (Live.L("slide").IsOn, Live.L("ann").IsOn, Live.LiveSlide?.Text, Live.Announcement?.Text);
            Live.TakeSlide(Live.Slides.IndexOf(news.Slides[1]));
            var before = Live.History[0];
            Live.SetDestination(news, Destination.Announcements);
            Assert.AreEqual((false, true, null, "Food pantry"), Now());
            Assert.IsTrue(Live.IsLiveAt(Live.TakenIndex) && Live.IsOnAir(news));
            UndoStack.Edit.Undo();
            Assert.AreEqual((true, false, "Food pantry", null), Now());
            UndoStack.Edit.Redo();
            news.Slides.Insert(0, new() { Item = news, Text = "Welcome", Group = "Slide" });
            Live.RebuildSlides();
            Assert.AreEqual((false, true, null, "Food pantry"), Now(), "after an edit");
            Live.Restore(before);
            Assert.IsTrue(Live.L("slide").IsOn, "the moment had it on the slide layer");
            Assert.AreEqual(Destination.Announcements, SongEdit.CopyOf(news).Destination);
            Assert.AreEqual(Destination.Announcements, ContentJson.Read<ServiceItem>(ContentJson.Write(news)).Destination);
        }
        finally { Live.ClearAll(); Live.Service.RemoveAt(Live.Service.Count - 1); Live.RebuildSlides(); UndoStack.Edit.Clear(); }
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

    [TestMethod]
    public void AViewShowsPartOfThePictureLarger()
    {
        // The left half of the picture is gray. The view shows the picture at half size, 40 pixels from the left, and blue around it.
        var frame = Frame(Layer(1, new BoxItem(new(0, 0, 960, 1080), new(Gray))));
        var plan = Plan(frame) with { View = new(192, 108, 40, 20, 0.5, Colors.Blue) };
        var at = Draw(plan);
        Near(255, at(20, 50).B, "around");
        Near(128, at(60, 40).R, "in the picture");
        Near(0, at(100, 40).R, "the black half");
        Near(255, at(150, 40).B, "right of the picture");
        Near(255, at(60, 90).B, "below the picture");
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

    /// <summary>Four displays in two rows: each shows its quarter, and in the corner where all four meet their light adds up to one.</summary>
    [TestMethod]
    public void FourDisplaysShareAPictureInTwoRows()
    {
        double one = 16 / 9.0, side = one * 0.2, down = 0.2, wide = one * 2 - side, high = 2 - down;
        var frame = Frame([new("a", 1, 0, [new BoxItem(new(0, 0, 1920, 1080), new(Colors.White)), new BoxItem(new(0, 0, 400, 1080), new(Colors.Red)), new BoxItem(new(1000, 700, 920, 380), new(Colors.Blue))])]);
        // An overlap of 64 by 36 pixels on displays of 320 by 180.
        Func<int, int, Color> At(int column, int row) => Draw(Plan(frame, new(wide / high, column * (one - side), column == 0 ? 0 : side, column == 0 ? side : 0, row * (1 - down), row == 0 ? 0 : down, row == 0 ? down : 0, high)), 320, 180);
        var (a, b, c, d) = (At(0, 0), At(1, 0), At(0, 1), At(1, 1));
        Assert.AreEqual((255, 0), (a(20, 90).R, a(20, 90).G), "red at the left");
        Assert.AreEqual((255, 0), (c(20, 90).R, c(20, 90).G), "red at the left of the second row");
        Assert.AreEqual((255, 255), (b(200, 60).R, b(200, 60).B), "white at the top right");
        Assert.AreEqual((0, 255), (d(200, 100).R, d(200, 100).B), "blue at the bottom right");
        Near(255, a(200, 144 + 10).G + c(200, 10).G, "light between the rows", 8);
        foreach (var (x, y) in new[] { (6, 8), (12, 18), (20, 30) })
            Near(255, a(256 + x, 144 + y).G + b(x, 144 + y).G + c(256 + x, y).G + d(x, y).G, $"light in the corner at {x}, {y}", 10);
    }

    [TestMethod]
    public async Task AFlippedPictureIsAMirrorImage()
    {
        var file = Path.Combine(Path.GetTempPath(), $"flip-{Guid.NewGuid():N}.png");
        using var device = new CanvasDevice();
        using (var made = new CanvasRenderTarget(device, 192, 108, 96))
        {
            using (var ds = made.CreateDrawingSession()) { ds.Clear(Colors.Black); ds.FillRectangle(0, 0, 40, 30, Colors.White); }
            await made.SaveAsync(file);
        }
        try
        {
            using var painter = new PlanPainter(device);
            using var target = new CanvasRenderTarget(device, 192, 108, 96);
            async Task<string> Corner(Flip flip, double turn = 0)
            {
                painter.Set(Plan(Frame(Layer(1, new GroupItem(new(0, 0, 1920, 1080), turn, 1, [new PictureItem(new(0, 0, 1920, 1080), file, PictureScale.Fill, 0, flip)])))), 192, 108);
                for (int i = 0; i < 100; i++)
                {
                    using (var ds = target.CreateDrawingSession()) painter.Paint(ds, FrameClock.Now);
                    if (painter.IsReady) break;
                    await Task.Delay(20);
                }
                var p = target.GetPixelColors();
                return string.Concat(new[] { (10, 10), (180, 10), (10, 100), (180, 100) }.Select(c => p[c.Item2 * 192 + c.Item1].R > 128 ? "X" : "-"));
            }
            Assert.AreEqual("X---", await Corner(Flip.None));
            Assert.AreEqual("-X--", await Corner(Flip.Horizontal));
            Assert.AreEqual("--X-", await Corner(Flip.Vertical));
            Assert.AreEqual("---X", await Corner(Flip.Both));
            Assert.AreEqual("X---", await Corner(Flip.Both, 180));
        }
        finally { File.Delete(file); }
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
            // The clean-up after a page change must also come when nothing moves.
            using var cleaned = new ManualResetEventSlim();
            output.AfterPicture(cleaned.Set);
            Assert.IsTrue(cleaned.Wait(3000));
        }
        finally { End(output, window); }
    }

    /// <summary>The picture must not stop when the operator changes the depth, and a card that cannot do it stays at 8.</summary>
    [TestMethod]
    public void AnOutputGoesOnWithAnotherColorDepth()
    {
        int shows = 0;
        var output = Start(out var window, () => Interlocked.Increment(ref shows));
        try
        {
            output.Show(Plan(Frame(Layer(1, new BoxItem(new(0, 0, 960, 1080), new(Colors.White))))));
            output.Resize(320, 180);
            Until(() => shows == 1, "the first picture");
            foreach (var bits in new[] { 10, 8 })
            {
                output.Bits = bits;
                Until(() => output.Count.Now.Bits == bits, $"{bits} bits");
                int before = output.Frames;
                Until(() => output.Frames > before, "a picture after the change");
                Assert.IsTrue(output.HasPicture);
            }
            Assert.AreEqual(1, shows);
        }
        finally { End(output, window); }
    }

    /// <summary>One more picture that waits must not stay for ever, or each click would show one picture later from then on.</summary>
    [TestMethod]
    public void AnOutputThatGotAheadGoesBack()
    {
        var output = Start(out var window, () => { });
        try
        {
            // A video that is not there any more: it draws its color, and it moves.
            output.Show(Plan(Frame(Layer(1, new VideoItem(new(0, 0, 960, 1080), 987_654, "", new(Colors.White), PictureScale.Fit)))));
            output.Resize(320, 180);
            Until(() => output.Frames > 5, "the first pictures");
            Assert.IsFalse(output.IsAhead);
            output.GetAhead(0.6);
            Until(() => output.IsAhead, "one more picture");
            output.Resize(640, 360);
            int before = output.Frames;
            Until(() => output.Frames > before + 5, "pictures after another size");
            Until(() => !output.IsAhead, "the end");
            before = output.Frames;
            Until(() => output.Frames > before + 5, "pictures after the end");
        }
        finally { End(output, window); }
    }

    // ---- What came late ----

    /// <summary>A display with 60 pictures each second. Each step is a picture: what it is, and the refresh at which it came.</summary>
    static PictureCount.Numbers Counted(params (bool Follows, int Video, double At)[] pictures)
    {
        var count = new PictureCount();
        count.Cut(1 / 60.0, 8);
        var video = new object();
        uint id = 0;
        foreach (var (follows, frame, at) in pictures)
        {
            if (frame > 0) count.Video(video, frame / 24.0);
            count.Gave(++id, follows, null);
            // A picture without a time: Windows only told of the next one.
            if (at > 0) count.Came(new(id, 100 + at / 60));
        }
        return count.Now;
    }

    [TestMethod]
    public void OnlyAPictureThatHadToComeCanBeLate()
    {
        // It moves, one picture stays for three, and then it stands still for a second and moves again.
        var n = Counted((false, 0, 1), (true, 0, 2), (true, 0, 5), (true, 0, 6), (false, 0, 66), (true, 0, 67)).Moves;
        Assert.AreEqual((4, 1, 50.0), (n.Pictures, n.Late, Math.Round(n.Longest, 3)));
        CollectionAssert.AreEqual(new[] { 3, 0, 1, 0, 0 }, n.Held);
        // Windows told nothing of two pictures. They came in time when the one after them did.
        n = Counted((false, 0, 1), (true, 0, 0), (true, 0, 0), (true, 0, 4)).Moves;
        Assert.AreEqual((3, 0), (n.Pictures, n.Late));
        n = Counted((false, 0, 1), (true, 0, 0), (true, 0, 0), (true, 0, 7)).Moves;
        Assert.AreEqual((3, 1, 66.667), (n.Pictures, n.Late, Math.Round(n.Longest, 3)));
    }

    [TestMethod]
    public void TheGapsOfAVideoCountItsOwnPictures()
    {
        // 24 pictures each second: each one shows for 2 or 3 pictures of the display. That is not late, but 6 is.
        var n = Counted((false, 1, 1), (true, 1, 2), (true, 2, 3), (true, 2, 4), (true, 2, 5), (true, 3, 6), (true, 3, 7), (true, 3, 8), (true, 3, 9), (true, 3, 10), (true, 3, 11), (true, 4, 12));
        Assert.AreEqual((3, 1, 100.0, 50.0), (n.Video.Pictures, n.Video.Late, Math.Round(n.Video.Longest, 3), Math.Round(n.Normal, 3)));
        CollectionAssert.AreEqual(new[] { 0, 1, 1, 0, 1 }, n.Video.Held);
    }

    /// <summary>The window is never shown. A size that no graphics card can do has the same effect as a lost device: the picture fails.</summary>
    // ---- The times of the pictures of a video ----

    /// <summary>The times that the frames get, in milliseconds. Each one has the moment at which it came, and for how long the app stood still before it.</summary>
    static double[] Times(params IEnumerable<(double Came, double Stopped)> frames)
    {
        var times = new FrameTimes();
        return [.. frames.Select(f => Math.Round((times.Next(100 + f.Came / 1000, f.Stopped / 1000) - 100) * 1000, 3))];
    }
    static double[] Times(params double[] came) => Times(came.Select(c => (c, 0.0)));

    static IEnumerable<double> Steps(double[] times, int skip) => times.Skip(skip).Zip(times.Skip(skip + 1), (a, b) => b - a);

    [TestMethod]
    [DataRow(1000 / 24.0)]
    [DataRow(1000 / 29.97)]
    [DataRow(1000 / 60.0)]
    public void AFrameThatComesLateGetsItsNormalTime(double every)
    {
        // The app stood still for 25 ms at frame 6. With 60 frames each second one is lost, and the player gives the one after it.
        double[] on = [.. Enumerable.Range(0, 12).Select(n => n * every)];
        double end = on[6] + 25;
        var frames = on.Where((t, n) => n < 6 || t >= end).Select(t => (t, 0.0)).Append((end, 25)).Order().ToArray();
        var times = Times(frames);
        for (int n = 0; n < frames.Length; n++)
            Assert.AreEqual(Math.Round(times[n] / every), times[n] / every, 0.002, $"frame {n} came at {frames[n].Item1:0.0} and has the time {times[n]:0.0}");
        Assert.AreEqual(Math.Floor(end / every) * every, times[6], 0.01);
    }

    /// <summary>What the player did after a stop of 40 ms on a display with 240 refreshes: two frames for one step, and then the normal ones.</summary>
    [TestMethod]
    public void TheFramesAfterAStopBelongToTheirSteps()
    {
        const double every = 1000 / 60.0;
        var times = Times([.. Enumerable.Range(0, 30).Select(n => (n * every, 0.0)), (29 * every + 57.3, 40), (29 * every + 62.6, 0), (29 * every + 66.7, 0), (29 * every + 70.9, 0), (29 * every + 83.3, 0)]);
        var steps = times[30..].Select(t => Math.Round(t / every - 29, 1)).ToArray();
        CollectionAssert.AreEqual(new double[] { 3, 4, 4, 4, 5 }, steps.Select(s => Math.Round(s)).ToArray(), string.Join(", ", steps));
        Assert.IsTrue(steps.All(s => Math.Abs(s - Math.Round(s)) <= 0.1), string.Join(", ", steps));
    }

    /// <summary>The player sends each frame at the next refresh of the display. On the output, each frame must still have the same time.</summary>
    [TestMethod]
    [DataRow(30, 240)]
    [DataRow(23.976, 240)]
    [DataRow(24, 60)]
    [DataRow(25, 60)]
    public void SmallDifferencesGoAway(double rate, double refreshes)
    {
        var random = new Random(1);
        double every = 1000 / rate, refresh = 1000 / refreshes;
        var times = Times([.. Enumerable.Range(0, 600).Select(n => Math.Ceiling((n * every + random.NextDouble() * 0.5) / refresh) * refresh)]);
        double most = Steps(times, 40).Max(s => Math.Abs(s - every));
        Assert.IsLessThan(refresh * 0.3, most);
        for (int n = 40; n < 600; n++) Assert.IsInRange(-1, refresh + 1, times[n] - n * every);
    }

    [TestMethod]
    public void AVideoThatChangesItsRateKeepsItsOwnTimes()
    {
        // From one rate to another and back, as a file can do it: no gap may get longer than the steps of the file by more than a part of a refresh.
        double at = 0;
        var came = new List<double>();
        foreach (var (rate, frames) in new[] { (24, 72), (60, 180), (30, 90), (24, 72), (30, 90), (60, 180), (24, 72) }) for (int n = 0; n < frames; n++) came.Add(at += 1000.0 / rate);
        var times = Times([.. came]);
        Assert.IsLessThan(1000 / 24.0 + 8, Steps(times, 0).Max());
        Assert.IsLessThan(8, times.Zip(came, (t, c) => Math.Abs(t - c)).Max());
        Assert.IsLessThan(7, times.Zip(came, (t, c) => Math.Abs(t - c)).Count(d => d > 1), "it learns the new rate at once");
        // A long step, for example at the end of a round. The app did not stand still, so the video is not late.
        CollectionAssert.AreEqual(new[] { 0.0, 40, 80, 120, 180, 220, 260 }, Times(0, 40, 80, 120, 180, 220, 260));
    }

    /// <summary>The second picture of a video does not wait for the reserve, and no step at the start is much longer than the others.</summary>
    [TestMethod]
    [DataRow(24.0)]
    [DataRow(30.0)]
    [DataRow(60.0)]
    public void TheReserveOfAVideoGrowsSlowly(double rate)
    {
        var shows = Enumerable.Range(0, (int)(rate * 2)).Select(n => n / rate + VideoFrames.Filled(n / rate, VideoFrames.Reserve)).ToArray();
        Assert.AreEqual(0, shows[0]);
        Assert.IsLessThan(1.11 / rate, Steps(shows, 0).Max());
        Assert.IsGreaterThanOrEqualTo(0.999 / rate, Steps(shows, 0).Min());
        for (int n = (int)Math.Ceiling(rate * 0.51); n < shows.Length; n++) Assert.AreEqual(n / rate + VideoFrames.Reserve, shows[n], 1e-9);
    }

    /// <summary>In a transition between two slides with the same video, both show the same frames until the last one leaves.</summary>
    [TestMethod]
    public void TwoSlidesOfAnOutputShareTheFramesOfAVideo()
    {
        using CanvasDevice device = new(), other = new();
        var frames = new VideoFrames(device, 16, 9);
        Assert.IsFalse(frames.Join(other));
        Assert.IsTrue(frames.Join(device));
        frames.Dispose();
        Assert.IsFalse(frames.IsDone, "the new slide still shows them");
        frames.Dispose();
        Assert.IsTrue(frames.IsDone);
        Assert.IsFalse(frames.Join(device));
    }

    /// <summary>A DispatcherQueueTimer in a control holds its page forever, and each garbage collection then stops the outputs for longer.</summary>
    [TestMethod]
    public void NoControlHasATimerThatHoldsItsPage()
    {
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        var controls = typeof(MainWindow).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Microsoft.UI.Xaml.UIElement))).ToList();
        Assert.IsGreaterThan(20, controls.Count);
        var bad = controls.SelectMany(t => t.GetFields(own)).Where(f => f.FieldType == typeof(Microsoft.UI.Dispatching.DispatcherQueueTimer)).Select(f => $"{f.DeclaringType!.Name}.{f.Name}");
        Assert.AreEqual("", string.Join(", ", bad), "Use Ui.Pause for these.");
    }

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
