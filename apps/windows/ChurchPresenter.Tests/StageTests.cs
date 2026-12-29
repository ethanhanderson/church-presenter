using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Tests;

/// <summary>Stage layouts as canvases: their live words and pictures, the rule for when an object shows, and the change of an old library.</summary>
[TestClass, DoNotParallelize]
public sealed class StageTests
{
    static LiveState Live => LiveState.Current;
    static Screen Main => Live.ScreensIn(ScreenGroup.Audience).First();
    static Screen Stage => Live.ScreensIn(ScreenGroup.Stage).First();
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        Open();
        Live.ClearAll();
    }

    [TestMethod]
    public void TheNameOfALiveObjectFollowsWhatItShows()
    {
        CanvasObject Shows(string name) => new() { Kind = CanvasKind.Live, Name = name, Source = LiveParts.CurrentSlide };
        Assert.AreEqual("Next slide", LiveParts.NameFor(Shows("Current slide"), LiveParts.NextSlide, []));
        Assert.AreEqual("Next slide 2", LiveParts.NameFor(Shows("Current slide 3"), LiveParts.NextSlide, ["Next slide"]));
        Assert.AreEqual(Main.Name, LiveParts.NameFor(Shows("Current slide"), LiveParts.ScreenPrefix + Main.Key, []));
        Assert.AreEqual("For the band", LiveParts.NameFor(Shows("For the band"), LiveParts.NextSlide, []), "a name of the user stays");
        Assert.AreEqual("Current slide big", LiveParts.NameFor(Shows("Current slide big"), LiveParts.NextSlide, []));
    }

    [TestMethod]
    public void ALayerSetThatOnlyALookUsesIsNotUnused()
    {
        var set = new Look("Quiet", "");
        ContentLists.Add("Add", set);
        CollectionAssert.Contains(LookEdits.Unused, set);
        var look = new LookPreset("Prayer", "", new() { [Main.Key] = "Quiet" });
        ContentLists.Add("Add", look);
        CollectionAssert.DoesNotContain(LookEdits.Unused, set);
        LookEdits.Give(look, new[] { Main }, null);
        CollectionAssert.Contains(LookEdits.Unused, set);
        var before = Main.Look;
        Main.Look = "Quiet";
        CollectionAssert.DoesNotContain(LookEdits.Unused, set);
        Main.Look = before;
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static StageLayout Layout(params CanvasObject[] objects)
    {
        var layout = new StageLayout { Name = "Test" };
        foreach (var o in objects) layout.Objects.Add(o);
        ContentLists.Add("Add layout", layout);
        Stage.Look = "Test";
        return layout;
    }

    static CanvasObject Words(string text) => new() { Kind = CanvasKind.Text, Name = text, Text = text, X = 100, Y = 100, W = 900, H = 200, FontSize = 60 };
    static PlanBuilder Builder() => new(_ => new(1.33, 1.08), _ => 0);
    static List<PlanLayer> Built(Screen screen, double shape = 16 / 9.0) => [.. Builder().Build(Live.Snapshot(), screen, shape).Layers];
    static IEnumerable<PlanItem> Flat(IEnumerable<PlanItem> all) => all.SelectMany(i => i is GroupItem g ? Flat(g.Items) : i is FrameItem f ? Flat(f.Frame.Layers.SelectMany(l => l.Items)).Prepend(f) : new[] { i });
    static string[] Texts(Screen screen) => [.. Flat(Built(screen).Where(l => l.Opacity > 0).SelectMany(l => l.Items)).OfType<TextItem>().Where(t => t.Words.Length > 0).Select(t => t.Words)];

    static (Slide First, Slide Second) Song()
    {
        var at = Enumerable.Range(0, Live.Slides.Count - 1).First(i => Live.Slides[i].Item.Kind == ItemKind.Song && Live.Slides[i + 1].Item == Live.Slides[i].Item);
        return (Live.Slides[at], Live.Slides[at + 1]);
    }

    [TestMethod]
    public void AfterACueTheStageShowsWhatComesAfterTheCue()
    {
        ServiceItem Item(string title, ItemKind kind, params string[] texts)
        {
            var item = new ServiceItem { Title = title, Kind = kind };
            foreach (var text in texts) item.Slides.Add(new() { Item = item, Number = item.Slides.Count + 1, Text = text, Group = "Slide", IsMedia = kind == ItemKind.Cue });
            return item;
        }
        Live.Service.Add(new("Test", [Item("Loop", ItemKind.Cue, ""), Item("Doxology", ItemKind.Presentation, "Praise God"), Item("Lights", ItemKind.Cue, ""), Item("Sermon", ItemKind.Presentation, "In the beginning")]));
        Live.RebuildSlides();
        Layout(Words("{next}"));
        int at = Live.Slides.Count - 4;
        string Next(int slide) { Live.TakeSlide(at + slide); return string.Join("|", Texts(Stage)); }

        Assert.AreEqual("Next item: Doxology\nPraise God", Next(0), "no words show yet");
        Assert.AreEqual("Next item: Lights", Next(1));
        Assert.AreEqual("Next item: Sermon\nIn the beginning", Next(2), "the words of the slide before are still there");
        Assert.AreEqual("End of service", Next(3));
    }

    [TestMethod]
    public void TheWordsOfAnObjectFollowTheShow()
    {
        var (first, second) = Song();
        first.Notes = "Softly";
        Live.SetStageMessage("");
        Layout(Words("{words}"), Words("Next: {next}"), Words("{notes}"), Words("{title} {slide}/{slides}"), Words("{unknown} {clock:yyyy}"), Words("{message}"));
        Live.TakeSlide(Live.Slides.IndexOf(first));
        var said = Texts(Stage);
        Assert.AreEqual(first.Text, said[0]);
        Assert.AreEqual($"Next: {second.Text.Replace('\n', ' ')}", said[1]);
        Assert.AreEqual("Softly", said[2]);
        Assert.AreEqual($"{first.Item.Title} 1/{Live.Slides.Count(s => s.Item == first.Item)}", said[3]);
        Assert.AreEqual($"{{unknown}} {DateTime.Now:yyyy}", said[4]);
        Assert.HasCount(5, said, "an empty message has no words");
        Live.Clear("slide");
        Assert.IsFalse(Texts(Stage).Contains(first.Text));
        Assert.IsTrue(Texts(Stage).Contains("Next: "));
    }

    [TestMethod]
    public void AnObjectShowsByItsRule()
    {
        var message = LiveParts.Message(0, 990, 1920, 90);
        var timer = Live.Timers[0];
        var clock = LiveParts.Timer(timer.Name, 0, 0, 600, 200);
        (clock.Show, clock.ShowFor) = (ShowRule.TimerRuns, timer.Name);
        Live.SetStageMessage("");
        timer.Reset();
        Layout(message, clock);
        Assert.IsTrue(Built(Stage).TrueForAll(l => l.Opacity == 0));
        Live.SetStageMessage("Wrap up");
        Assert.AreEqual("Wrap up", Texts(Stage).Single());
        Live.SetStageMessage("");
        timer.Start();
        Assert.AreEqual(Live.TimerText(timer.Name), Texts(Stage).Single());
        // The names in the words and in the rule follow a new name.
        timer.Name = "Until we start";
        ContentNames.Sync();
        Assert.AreEqual(("{timer:Until we start}", "Until we start"), (clock.Text, clock.ShowFor));
        Assert.HasCount(1, Texts(Stage));
        // An editor shows both, because nobody could select an object that is not there.
        Assert.AreEqual(2, Builder().Card(StageLayout.Find("Test")!)!.Layers.Count(l => l.Opacity > 0));
    }

    [TestMethod]
    public void AScreenInAScreenEnds()
    {
        var prop = PropCatalog.All[0];
        prop.Objects.Clear();
        prop.Objects.Add(LiveParts.Picture(LiveParts.ScreenPrefix + Stage.Key, Stage.Shape));
        Layout(LiveParts.Picture(LiveParts.ScreenPrefix + Main.Key, Main.Shape), Words("On the stage"));
        Live.ShowProp(prop.Name);
        var all = Flat(Built(Stage).SelectMany(l => l.Items)).ToList();
        Assert.HasCount(1, all.OfType<FrameItem>().ToList(), "the main screen, with a black box where the stage would come again");
        Assert.AreEqual(1, all.OfType<TextItem>().Count(t => t.Words == "On the stage"));
        // A slide that shows the slide has it once.
        var (first, _) = Song();
        first.Objects.Add(LiveParts.Picture(LiveParts.CurrentSlide, 16 / 9.0));
        Live.TakeSlide(Live.Slides.IndexOf(first));
        Assert.IsNotEmpty(Built(Main));
    }

    [TestMethod]
    public void TheNextSlideShowsAsAPicture()
    {
        var (first, second) = Song();
        Layout(LiveParts.Picture(LiveParts.NextSlide, 16 / 9.0));
        Live.TakeSlide(Live.Slides.IndexOf(first));
        var frame = Flat(Built(Stage).SelectMany(l => l.Items)).OfType<FrameItem>().Single();
        Assert.AreEqual(second.Objects.First(o => o.IsSlideText).ShownText, Flat(frame.Frame.Layers.SelectMany(l => l.Items)).OfType<TextItem>().First().Words);
        // The box stretches with the screen, and the slide in it keeps its shape.
        var wide = Flat(Built(Stage, 4 / 3.0).SelectMany(l => l.Items)).OfType<FrameItem>().Single();
        Assert.AreEqual(16 / 9.0, wide.Area.Width / wide.Area.Height, 0.001);
    }

    [TestMethod]
    public void ACameraOnTheStageHasNoSoundInTheRoom()
    {
        var sound = new AudioInput { Name = "Desk" };
        AudioInputs.All.Add(sound);
        VideoInputs.All.Add(new() { Name = "Back camera", DeviceName = "Back", Device = "id-2", Sound = "Desk" });
        MediaBin.ShowContent();
        Layout(new CanvasObject { Kind = CanvasKind.Media, Name = "Camera", MediaFile = "Back camera", W = 640, H = 360 });
        Stage.IsEnabled = true;
        Assert.Contains("Back camera", Live.Clips());
        Assert.DoesNotContain("Back camera", Live.RoomClips());
        Assert.IsFalse(Live.IsHeard(sound));
        Stage.IsEnabled = false;
        Assert.DoesNotContain("Back camera", Live.Clips());
    }

    [TestMethod]
    public void TextHasSpacingAndASoftShadow()
    {
        var o = Words("Some words");
        (o.ScaleToFit, o.LetterSpacing, o.Shadow, o.ShadowBlur, o.ShadowDistance) = (false, 4, true, 48, 8);
        Layout(o);
        TextItem Item() => Flat(Built(Stage).SelectMany(l => l.Items)).OfType<TextItem>().Single();
        var (before, spacing, blur) = (Item().Pitch, Item().Spacing, Item().ShadowBlur);
        Assert.AreEqual((4.0, 30.0), (spacing, blur), "a shadow grows with the letters, from 96 pixels");
        o.LineSpacing = 1.5;
        Assert.AreEqual(before * 1.5, Item().Pitch, 0.001);
        var copy = Words("Other");
        copy.CopyStyleFrom(o, false);
        Assert.AreEqual((4.0, 48.0, 1.5), (copy.LetterSpacing, copy.ShadowBlur, copy.LineSpacing));
    }

    [TestMethod]
    public void AnOldLayoutBecomesACanvas()
    {
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        const string Old = """[{"Kind":"Current","X":60,"Y":60,"W":1800,"H":560},{"Kind":"Timer","X":1280,"Y":820,"W":580,"H":140},{"Kind":"Notes","X":60,"Y":660,"W":1180,"H":300},{"Kind":"Message","X":0,"Y":990,"W":1920,"H":90}]""";
        using (var store = new LibraryStore(new LibraryPaths(_root)))
            store.Write(db =>
            {
                db.Database.ExecuteSqlRaw("UPDATE Documents SET Json = json_remove(json_set(Json, '$.Content.Regions', json({0})), '$.Content.Objects') WHERE Kind = 5 AND Name = 'Band'", Old);
                db.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_CanvasStage'");
            });
        Open();
        Assert.IsTrue(AppLibrary.Store!.Report.Upgraded);
        Assert.IsEmpty(AppLibrary.Unreadable);
        var band = StageLayout.Find("Band")!;
        CollectionAssert.AreEqual(new[] { "{words}", "{timer}", "{timer name}", "{notes}", "{message}" }, band.Objects.Select(o => o.Text).ToArray());
        Assert.AreEqual(ContentJson.Write(LiveParts.Slide(60, 60, 1800, 560)), ContentJson.Write(band.Objects[0]));
        Assert.AreEqual(ContentJson.Write(LiveParts.Message(0, 990, 1920, 90)), ContentJson.Write(band.Objects[4]));
        Assert.AreEqual(ContentJson.Write(LiveParts.Notes(60, 660, 1180, 300)), ContentJson.Write(band.Objects[3]));
        Assert.IsTrue(StageLayout.All.TrueForAll(l => l.Objects.Count > 0), "the others have their objects still");
    }
}
