using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>Props with many objects, several of them on the screens, and the change of the props of an old library.</summary>
[TestClass, DoNotParallelize]
public sealed class PropTests
{
    static LiveState Live => LiveState.Current;
    static Screen Main => Live.ScreensIn(ScreenGroup.Audience).First();
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        Open();
        Live.ClearProp();
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static List<PlanLayer> Built(double shape = 16 / 9.0) => [.. new PlanBuilder(_ => new(1.33, 1.08), _ => 0).Build(Live.Snapshot(), Main, shape).Layers.Where(l => l.Key.StartsWith("props ", StringComparison.Ordinal))];
    static void On(params string[] names) => CollectionAssert.AreEqual(names, Live.PropsOn.ToArray());
    static string Name(int i) => PropCatalog.All[i].Name;

    [TestMethod]
    public void PropsShowTogetherAndLeaveOneByOne()
    {
        Live.ShowProp(Name(0));
        Live.ShowProp(Name(1));
        On(Name(0), Name(1));
        Assert.HasCount(2, Built());
        Live.ClearProp(Name(0));
        On(Name(1));
        var gone = Built().Single(l => l.Id == PropCatalog.All[0].Id.ToString());
        Assert.AreEqual((0.0, true), (gone.Opacity, gone.Fade > 0 && gone.Items.Count > 0), "it fades with its picture");
        Live.ShowProp(Name(2), alone: true);
        On(Name(2));
        Live.ClearProp(Name(1));
        On(Name(2));
        Live.ClearProp(Name(2));
        On();
        Assert.IsFalse(Live.L("props").IsOn);
        Live.ShowProp(Name(0));
        On(Name(0));
        Live.ToggleProp(Name(0));
        On();
    }

    [TestMethod]
    public void AClearOfTheLayerCanGoBack()
    {
        Live.ShowProp(Name(0));
        Live.ShowProp(Name(1));
        Live.Clear("props");
        On();
        Live.Undo();
        On(Name(0), Name(1));
        var both = Live.History[0];
        Live.ClearProp(Name(1));
        Live.Restore(both);
        On(Name(0), Name(1));
    }

    [TestMethod]
    public void EachPropHasItsOwnCountdown()
    {
        PropCatalog.All[0].AutoClear = 2;
        Live.ShowProp(Name(0));
        Live.ShowProp(Name(1));
        Live.Tick();
        On(Name(0), Name(1));
        Assert.AreEqual((1.0, 0.0), (Live.PropClearLeft(Name(0)), Live.PropClearLeft(Name(1))));
        Live.Tick();
        On(Name(1));
        // A new time counts from now, and a prop that never clears stops.
        Live.SetPropAutoClear(Name(1), 5);
        Assert.AreEqual(5, Live.PropClearLeft(Name(1)));
        Live.SetPropAutoClear(Name(1), 0);
        for (int i = 0; i < 9; i++) Live.Tick();
        On(Name(1));
        // A prop without a video has nothing to wait for.
        Live.SetPropAutoClear(Name(1), 0, atEnd: true);
        Assert.AreEqual(0, Live.PropClearLeft(Name(1)));
    }

    [TestMethod]
    public void AStepShowsAddsAndClears()
    {
        void Do(params MacroStep[] steps) { var m = new Macro { Name = "M" }; foreach (var s in steps) m.Steps.Add(s); Live.RunMacro(m, "test"); }
        Do(new PropStep { Prop = Name(0) }, new PropStep { Prop = Name(1), Mode = PropMode.Show });
        On(Name(0), Name(1));
        Do(new PropStep { Prop = Name(0), Mode = PropMode.Clear });
        On(Name(1));
        Do(new ScriptStep { Code = $"prop(\"{Name(2)}\", true)" });
        On(Name(1), Name(2));
        Do(new ScriptStep { Code = $"prop(\"{Name(1)}\", false)\nprop(\"{Name(0)}\")" });
        On(Name(0));
        Do(new PropStep());
        On();
        // A step of an old library has no mode, and shows the prop in place of the others as it did.
        Assert.AreEqual(PropMode.Only, ((PropStep)ContentJson.Read<MacroStep>(ContentJson.Write(new Macro { Steps = { new PropStep { Prop = "A" } } }) is var json ? System.Text.Json.Nodes.JsonNode.Parse(json)!["Steps"]![0]!.ToJsonString() : "")).Mode);
    }

    [TestMethod]
    public void ANameFollowsAndTheScreensStay()
    {
        Live.ShowProp(Name(0));
        Live.ShowProp(Name(1));
        ContentLists.Rename(PropCatalog.All[0], "Corner, small");
        On("Corner, small", Name(1));
        Assert.AreEqual($"Corner, small, {Name(1)}", Live.L("props").Content);
        Assert.HasCount(2, Built());
    }

    [TestMethod]
    public void APropKeepsItsCornerOnAWideScreen()
    {
        PropCatalog.All.Add(PropCatalog.Box("Corner", "", Color.FromArgb(255, 255, 0, 0), 1700, 900, 200, 160, HorizontalAlignment.Right, VerticalAlignment.Bottom));
        Live.ShowProp("Corner");
        Rect At(double shape) => Built(shape).Single(l => l.Opacity > 0).Items[0] switch { BoxItem b => b.Area, GroupItem g => g.Area, var other => throw new AssertFailedException(other.GetType().Name) };
        Assert.AreEqual(new Rect(1700, 900, 200, 160), At(16 / 9.0));
        Assert.AreEqual(20, 1080 * 2.4 - At(2.4).Right, 0.01);
        // A lower third has its words at the bottom, and the prop goes above them.
        LookCatalog.Find(Main.Look).LowerThird = true;
        Assert.AreEqual(700, At(16 / 9.0).Y);
    }

    [TestMethod]
    public void AnOldPropBecomesABoxWhereItWas()
    {
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        var before = ContentJson.Write(PropCatalog.All.First(p => p.Name == "LIVE bug"));
        AppLibrary.Close();
        const string Old = """{"W":22,"H":10,"Place":"0,10,10,0","HAlign":"Right","VAlign":"Top","Mark":"LIVE","FillColor":"#FFDC2626","MarkColor":"#FFFFFFFF","Filters":[{"Name":"Blur"}]}""";
        using (var store = new LibraryStore(new LibraryPaths(_root)))
            store.Write(db =>
            {
                foreach (var (name, value) in System.Text.Json.Nodes.JsonNode.Parse(Old)!.AsObject())
                    db.Database.ExecuteSqlRaw("UPDATE Documents SET Json = json_set(Json, '$.Content.' || {0}, json({1})) WHERE Kind = 4 AND Name = 'LIVE bug'", name, value!.ToJsonString());
                db.Database.ExecuteSqlRaw("UPDATE Documents SET Json = json_remove(Json, '$.Content.Objects') WHERE Kind = 4 AND Name = 'LIVE bug'");
                db.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_CanvasProps'");
            });
        Open();
        Assert.IsTrue(AppLibrary.Store!.Report.Upgraded);
        Assert.IsEmpty(AppLibrary.Unreadable);
        var prop = PropCatalog.All.First(p => p.Name == "LIVE bug");
        Assert.HasCount(1, prop.Objects);
        Assert.AreEqual("Blur", prop.Objects[0].Filters.Single().Name);
        prop.Objects[0].Filters = [];
        Assert.AreEqual(before, ContentJson.Write(prop), "the box is the same one that a new library has");
        Assert.IsTrue(PropCatalog.All.TrueForAll(p => p.Objects.Count == 1), "the others have their objects still");
    }

    [TestMethod]
    public void WordsOfAPropAndASlideShowATimer()
    {
        var timer = Live.Timers[0];
        PropCatalog.All[0].Objects[0].Text = $"In {{timer:{timer.Name}}}";
        ContentLists.Publish(PropCatalog.All[0]);
        Live.ShowProp(Name(0));
        static IEnumerable<PlanItem> Flat(IEnumerable<PlanItem> all) => all.SelectMany(i => i is GroupItem g ? Flat(g.Items) : [i]);
        TextItem Words() => Flat(Built().Single(l => l.Opacity > 0).Items).OfType<TextItem>().First();
        Assert.AreEqual($"In {Live.TimerText(timer.Name)}", Words().Words);
        timer.Name = "Until we start";
        ContentNames.Sync();
        Assert.AreEqual("In {timer:Until we start}", PropCatalog.All[0].Objects[0].Text);
    }
}
