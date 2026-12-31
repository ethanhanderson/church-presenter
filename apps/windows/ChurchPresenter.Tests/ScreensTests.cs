using System.Numerics;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Windows.Graphics;

namespace ChurchPresenter.Tests;

/// <summary>
/// The screens and their outputs, with displays that the test connects and disconnects. The windows on the displays need a real
/// desktop, so no test opens one.
/// </summary>
[TestClass, DoNotParallelize]
public sealed class ScreensTests
{
    static readonly Display Desk = new("path-desk", "Desk", 1, new RectInt32(0, 0, 1920, 1080), true);
    static readonly Display Wall = new("path-wall", "Projector", 2, new RectInt32(1920, 0, 1920, 1080), false);
    static readonly Display Side = new("path-side", "Side monitor", 3, new RectInt32(3840, 0, 1280, 720), false);

    static LiveState Live => LiveState.Current;
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([Desk, Wall, Side]);
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Displays.Set([]);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    void Restart()
    {
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
    }

    static ScreenOutput On(Display d) => new(Guid.CreateVersion7(), OutputKind.Display, d.Id, d.Name);
    static Screen Screen(string key) => Live.Screens.First(s => s.Key == key);
    static string Shown() => ContentJson.Write(Live.ScreenStates);
    static Task<JsonNode> Run(string command, params string[] args) => AgentCommands.Run(new(command, args.Where(a => !a.StartsWith("--")).ToArray(), args.Where(a => a.StartsWith("--")).ToDictionary(a => a[2..], _ => "true"), []));
    static Task<JsonNode> Set(params string[] values) => Run("set", ["setting", "screens", .. values]);
    static async Task<string> Refused(string code, Func<Task> work)
    {
        var e = await Assert.ThrowsExactlyAsync<CommandException>(work);
        Assert.AreEqual(code, e.Code, e.Message);
        return e.Message;
    }

    [TestMethod]
    public void ScreensAndOutputsStayAfterANewStart()
    {
        var added = Live.AddScreen(ScreenGroup.Stage);
        Live.RenameScreen(added, "Choir");
        Live.SetOutputs(added, [On(Side), new(Guid.CreateVersion7(), OutputKind.Window)]);
        Live.SetOutputs(Screen("main"), [On(Wall)]);
        Live.RenameScreen(Screen("lobby"), "Foyer");
        Live.SetOutputs(Screen("main"), Screen("main").Outputs.Select(o => o with { Corners = new CornerPin().With(1, -0.05, 0.02), Color = new(Red: 0.9, Gamma: 1.2), Bits = 10 }).ToList());
        Screen("main").Arrangement = new(PictureFit.Bars, true, 0.1, 2);
        Screen("lobby").Background = "#00B140";
        var before = Shown();
        Restart();
        Assert.AreEqual(before, Shown());
    }

    /// <summary>A library from before screens could be added has rows with a key, a look and a switch only.</summary>
    [TestMethod]
    public void AnUndoGivesEveryScreenItsOutputsBack()
    {
        Live.SetOutputs(Screen("lobby"), [On(Side)]);
        Live.SetOutputs(Screen("main"), [On(Wall)]);
        var before = Shown();
        Live.EditOutputs("Add output", Screen("main"), [On(Wall), On(Side)]);
        Assert.IsEmpty(Screen("lobby").Outputs, "one display shows one screen");
        UndoStack.Edit.Undo();
        Assert.AreEqual(before, Shown());
    }

    [TestMethod]
    public void AnOldLibraryKeepsItsScreens()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        AppLibrary.Store!.Write(db =>
        {
            db.Settings.Single(s => s.Key == "screens").Json = """[{"Key":"main","Look":"Clean feed","Enabled":false},{"Key":"lobby","Look":"Full","Enabled":true},{"Key":"stage","Look":"Pastor","Enabled":true}]""";
            db.Settings.Remove(db.Settings.Single(s => s.Key == "outputs"));
        });
        Restart();
        Assert.AreEqual("Main projectors Clean feed False, Lobby Full True, Stage monitor Pastor True", string.Join(", ", Live.Screens.Select(s => $"{s.Name} {s.Look} {s.IsEnabled}")));
        Assert.IsTrue(Live.Screens.All(s => s.Outputs.Count == 0));
    }

    /// <summary>A library from before the color depth could be chosen says nothing about it.</summary>
    [TestMethod]
    public void AnOldOutputHas8Bits()
    {
        Live.SetOutputs(Screen("main"), [On(Wall) with { Bits = 10 }]);
        Assert.IsTrue(AppLibrary.SaveNow());
        AppLibrary.Store!.Write(db =>
        {
            var row = db.Settings.Single(s => s.Key == "outputs");
            StringAssert.Contains(row.Json, ",\"Bits\":10");
            row.Json = row.Json.Replace(",\"Bits\":10", "");
        });
        Restart();
        Assert.AreEqual(8, Screen("main").Outputs[0].Bits);
    }

    [TestMethod]
    public void AScreenWaitsForItsOwnDisplay()
    {
        var main = Screen("main");
        Live.SetOutputs(main, [On(Wall)]);
        Assert.IsEmpty(Live.ScreensWithoutDisplay);

        // The display goes, and another one gets its number.
        Displays.Set([Desk, Side with { Number = 2 }]);
        Assert.AreSame(main, Live.ScreensWithoutDisplay.Single());
        Assert.IsNull(main.Outputs[0].Connected);
        Assert.AreEqual("Projector", main.MissingDisplays);
        Restart();
        Assert.AreEqual("Projector", Screen("main").MissingDisplays, "after a new start");

        Displays.Set([Desk, Side, Wall with { Number = 5 }]);
        Assert.IsEmpty(Live.ScreensWithoutDisplay);
        Assert.AreEqual(5, Screen("main").Outputs[0].Connected!.Number);
    }

    [TestMethod]
    public void ADisplayShowsOneScreen()
    {
        Live.SetOutputs(Screen("main"), [On(Wall), On(Side)]);
        Live.SetOutputs(Screen("stage"), [On(Side)]);
        Assert.AreEqual(Wall.Id, Screen("main").Outputs.Single().Display);
        Assert.AreSame(Screen("stage"), Live.ScreenOn(Side.Id));
    }

    [TestMethod]
    public void ARemovedScreenComesBackDark()
    {
        var stage = Screen("stage");
        Live.SetOutputs(stage, [On(Side), On(Wall)]);
        Live.PreviewScreen = stage;
        Assert.IsTrue(Live.RemoveScreen(stage));
        Assert.AreNotSame(stage, Live.PreviewScreen);
        Live.SetOutputs(Screen("main"), [On(Side)]);
        Trash.Undo();
        Assert.AreSame(stage, Live.Screens[2]);
        Assert.IsFalse(stage.IsEnabled);
        Assert.AreEqual(Wall.Id, stage.Outputs.Single().Display, "the other display has another screen now");
    }

    [TestMethod]
    public void TheLastScreenStays()
    {
        foreach (var s in Live.Screens.Skip(1).ToList()) Assert.IsTrue(Live.RemoveScreen(s));
        Assert.IsFalse(Live.RemoveScreen(Live.Screens[0]));
        Assert.HasCount(1, Live.Screens);
    }

    /// <summary>A macro has the name of the screen from the day it was made.</summary>
    [TestMethod]
    public void AMacroFindsARenamedScreen()
    {
        var lobby = Screen("lobby");
        Live.RenameScreen(lobby, "Foyer");
        Live.RunMacro(new Macro { Name = "Test", Steps = { new LookStep { Screen = "Lobby", Look = "Clean feed" }, new ScriptStep { Code = "screen(\"Lobby\", true)" } } }, "test");
        Assert.AreEqual("Clean feed", lobby.Look);
        Assert.IsTrue(lobby.IsEnabled);
        // Another screen that takes the name is the one that the name means now.
        var next = Live.AddScreen(ScreenGroup.Audience);
        Live.RenameScreen(next, "Lobby");
        Assert.AreSame(next, Live.FindScreen("Lobby"));
    }

    [TestMethod]
    public void ScreensCanStartOff()
    {
        Live.ScreensOnAtStart = false;
        Assert.IsTrue(Live.Screens.Any(s => s.IsEnabled));
        Restart();
        Assert.IsFalse(Live.ScreensOnAtStart);
        Assert.IsFalse(Live.Screens.Any(s => s.IsEnabled));
    }

    /// <summary>A demo must not put its sample words on the projector of the church.</summary>
    [TestMethod]
    public void ADemoShowsOnNoDisplay()
    {
        Live.SetOutputs(Screen("main"), [On(Wall)]);
        var before = Shown();
        Live.Load("Many screens");
        Assert.IsTrue(Live.Screens.All(s => s.Outputs.Count == 0));
        Live.Load(LiveState.Scenarios[0]);
        Assert.AreEqual(before, Shown());
    }

    [TestMethod]
    public async Task AnAgentAddsAndRemovesAScreen()
    {
        var before = Shown();
        await Set("""Screens[+]={"Name":"Overflow","Group":"Audience"}""");
        var added = Live.Screens[^1];
        Assert.AreEqual("Overflow Audience False", $"{added.Name} {added.Group} {added.IsEnabled}");
        // The screen is off, so its display is not a live action. To turn it on is one.
        await Set("""Screens[Overflow].Outputs=[{"Kind":"Display","Display":"2"}]""");
        Assert.AreEqual(Wall.Id, added.Outputs.Single().Display);
        await Refused("denied", () => Set("Screens[Overflow].Enabled=true"));
        await Run("undo");
        await Run("undo");
        Assert.AreEqual(before, Shown());

        await Refused("denied", () => Set("""Screens[main].Outputs=[{"Kind":"Window"}]"""));
        await Refused("denied", () => Set("""Screens=[{"Key":"lobby"}]"""));
        AgentAccess.CanGoLive = true;
        await Set("""Screens[main].Outputs=[{"Kind":"Display","Display":"Projector"},{"Kind":"Window"}]""");
        Assert.HasCount(2, Screen("main").Outputs);
        var kept = Screen("main").Outputs;
        await Set("Screens[main].Name=Projectors");
        Assert.IsTrue(kept.SequenceEqual(Screen("main").Outputs), "a new name leaves the outputs, so the windows stay open");
        await Set("""Screens=[{"Key":"main"}]""");
        Assert.HasCount(1, Live.Screens);
        await Run("undo");
        Assert.HasCount(3, Live.Screens);
    }

    [TestMethod]
    public async Task AnAgentLearnsWhatIsWrongWithAScreen()
    {
        AgentAccess.CanGoLive = true;
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[main].Outputs=[{"Display":"9"}]""")), "Display 2 · Projector");
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[+]={"Name":"Overflow"}""")), "Group");
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[+]={"Name":"Lobby","Group":"Audience"}""")), "two screens");
        StringAssert.Contains(await Refused("invalid", () => Set("Screens[main].Group=Stage")), "cannot change");
        StringAssert.Contains(await Refused("invalid", () => Set("Screens=[]")), "at least one");
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[main].Outputs=[{"Display":"2"}]""", """Screens[lobby].Outputs=[{"Display":"2"}]""")), "one screen");
        // A display that is away keeps its place through another change.
        await Set("""Screens[main].Outputs=[{"Display":"2"}]""");
        Displays.Set([Desk]);
        await Set("Screens[main].Look=Clean feed");
        Assert.AreEqual("Projector", Screen("main").MissingDisplays);
    }

    /// <summary>Two equal projectors with a 20 % overlap: the parts meet, and the last one ends where the picture ends.</summary>
    [TestMethod]
    public void AWallHasNoGap()
    {
        var main = Screen("main");
        Live.SetOutputs(main, [On(Desk), On(Wall)]);
        Assert.AreEqual(new PictureSlice(16 / 9.0), main.Slice(main.Outputs[1]), "the same picture on each display");
        main.Arrangement = new(IsWide: true, Overlap: 0.2);
        var (a, b) = (main.Slice(main.Outputs[0]), main.Slice(main.Outputs[1]));
        const double one = 16 / 9.0;
        Assert.AreEqual(one * 1.8, a.Shape, 1e-9);
        Assert.AreEqual((0, 0, one * 0.2), (a.X, a.FadeLeft, Math.Round(a.FadeRight, 9) == Math.Round(one * 0.2, 9) ? one * 0.2 : -1));
        Assert.AreEqual(one * 0.8, b.X, 1e-9);
        Assert.AreEqual(b.Shape, b.X + one, 1e-9);
        Assert.AreEqual(0, b.FadeRight);

        // The first projector goes away. The second one keeps its part of the picture.
        Displays.Set([Wall, Side]);
        Assert.AreEqual(b, main.Slice(main.Outputs[1]));

        // An ultra-wide display goes away. The app remembers its shape, so nothing moves on the other one, also after an agent wrote the outputs.
        var wide = new Display("wide", "Edge", 4, new(0, 0, 2560, 720), false);
        Displays.Set([Wall, wide]);
        Live.SetOutputs(main, [On(Wall), On(wide)]);
        a = main.Slice(main.Outputs[0]);
        Displays.Set([Wall]);
        Assert.AreEqual(a, main.Slice(main.Outputs[0]));
        main.Outputs = main.Outputs.Select(o => o with { Shape = 0 }).ToList();
        Assert.AreEqual(a, main.Slice(main.Outputs[0]));
    }

    /// <summary>A wall of 2 × 2: every edge meets the next display, and all of the picture shows. An odd number leaves a short row in the middle.</summary>
    [TestMethod]
    public void AWallCanHaveRows()
    {
        var all = Enumerable.Range(0, 5).Select(i => new Display($"d{i}", $"Panel {i}", i + 1, new(i % 2 * 1920, i / 2 * 1080, 1920, 1080), false)).ToArray();
        Displays.Set(all);
        var main = Screen("main");
        const double one = 16 / 9.0;
        // They stand as 2 × 2 in Windows, in another order than they were added.
        Live.SetOutputs(main, [On(all[3]), On(all[0]), On(all[2]), On(all[1])]);
        var (outputs, rows) = main.AsTheyStand();
        Assert.AreEqual("d0 d1 d2 d3, 2", $"{string.Join(" ", outputs.Select(o => o.Display))}, {rows}");
        Live.SetOutputs(main, outputs);
        main.Arrangement = new(IsWide: true, Rows: 2);
        Assert.AreEqual(new PictureSlice(one, High: 2), main.Slice(main.Outputs[0]));
        Assert.AreEqual(new PictureSlice(one, one, Y: 1, High: 2), main.Slice(main.Outputs[3]));
        Assert.AreEqual((1, 0), main.PlaceOf(main.Outputs[2]));

        main.Arrangement = new(IsWide: true, Overlap: 0.25, Rows: 2);
        var last = main.Slice(main.Outputs[3]);
        Assert.AreEqual((one, 0.75, 0.25, 0d, 1.75), (Math.Round(last.Shape, 9) == Math.Round(one, 9) ? one : 0, last.Y, last.FadeTop, last.FadeBottom, last.High));
        Assert.AreEqual((last.FadeLeft, 0d), (one * 0.25, last.FadeRight));

        // Five displays in two rows are three and two, and the two are in the middle.
        Live.SetOutputs(main, [.. all.Select(On)]);
        main.Arrangement = new(IsWide: true, Rows: 2);
        Assert.AreEqual(one * 0.5, main.Slice(main.Outputs[3]).X, 1e-9);
        Assert.AreEqual(one * 1.5, main.Slice(main.Outputs[0]).Shape, 1e-9);
        // Displays that do not make even rows are one row, and more rows than displays are as many rows as displays.
        Assert.AreEqual(3, main.AsTheyStand().Rows);
        Live.SetOutputs(main, [On(all[4]), On(all[0]), On(all[2]), On(all[3])]);
        Assert.AreEqual(1, main.AsTheyStand().Rows);
        Live.SetOutputs(main, [On(all[0]), On(all[1])]);
        main.Arrangement = new(IsWide: true, Rows: 4);
        Assert.AreEqual(new PictureSlice(one / 2, Y: 1, High: 2), main.Slice(main.Outputs[1]));
    }

    /// <summary>Every mix of corners at their limits gives a real picture: each corner lands on its place, and nothing turns over.</summary>
    [TestMethod]
    public void TheCornersLandWhereTheyArePut()
    {
        const double w = 1920, h = 1080;
        Vector2 To(Matrix4x4 m, double x, double y) { var v = Vector4.Transform(new Vector4((float)x, (float)y, 0, 1), m); Assert.IsGreaterThan(0, v.W); return new(v.X / v.W, v.Y / v.W); }
        (double X, double Y)[] at = [(0, 0), (w, 0), (w, h), (0, h)];
        for (int mix = 0; mix < 256; mix++)
        {
            var pin = new CornerPin();
            // One is outside the limits on each side, so With has to stop it.
            for (int i = 0; i < 4; i++) pin = pin.With(i, (mix >> i * 2 & 1) == 0 ? -1 : 1, (mix >> i * 2 + 1 & 1) == 0 ? -1 : 1);
            Assert.IsTrue(pin.IsValid);
            var m = pin.Matrix(w, h);
            for (int i = 0; i < 4; i++)
            {
                var p = To(m, at[i].X, at[i].Y);
                Assert.AreEqual(at[i].X + pin.All[i].X * w, p.X, 0.5);
                Assert.AreEqual(at[i].Y + pin.All[i].Y * h, p.Y, 0.5);
            }
            var (tl, tr, br, bl) = (To(m, 0, 0), To(m, w, 0), To(m, w, h), To(m, 0, h));
            Vector2[] q = [tl, tr, br, bl];
            for (int i = 0; i < 4; i++) { var (a, b, c) = (q[i], q[(i + 1) % 4], q[(i + 2) % 4]); Assert.IsGreaterThan(0, (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X)); }
        }
        Assert.AreEqual(Matrix4x4.Identity, new CornerPin().Matrix(w, h));
    }

    [TestMethod]
    public async Task AnAgentSetsThePictureOfAnOutput()
    {
        AgentAccess.CanGoLive = true;
        await Set("""Screens[main].Outputs=[{"Display":"2"},{"Display":"3"}]""");
        var id = Screen("main").Outputs[0].Id;
        await Set("""Screens[main].Outputs=[{"Display":"2","Color":{"Red":0.8},"Corners":{"TopLeft":{"X":0.1,"Y":0}}},{"Display":"3"}]""", """Screens[main].Arrangement={"IsWide":true,"Overlap":0.1}""", "Screens[main].Background=#00b140");
        var o = Screen("main").Outputs[0];
        Assert.AreEqual((id, 0.8, 1.0, 0.1), (o.Id, o.Color!.Red, o.Color.Green, o.Corners!.TopLeft.X));
        Assert.AreEqual("True 0.1 2.2 #00B140", $"{Screen("main").IsWall} {Screen("main").Arrangement.Overlap} {Screen("main").Arrangement.Curve} {Screen("main").Background}");
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[main].Outputs=[{"Display":"2","Corners":{"TopLeft":{"X":0.5,"Y":0}}}]""")), "corner");
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[main].Outputs=[{"Display":"2","Color":{"Gamma":9}}]""")), "Gamma");
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[main].Arrangement={"Overlap":0.9}""")), "Overlap");
        StringAssert.Contains(await Refused("invalid", () => Set("""Screens[main].Arrangement={"IsWide":true,"Rows":5}""")), "Rows");
        StringAssert.Contains(await Refused("invalid", () => Set("Screens[main].Background=green")), "#RRGGBB");
        AgentAccess.CanGoLive = false;
        await Refused("denied", () => Set("""Screens[main].Outputs=[{"Display":"2"},{"Display":"3"}]"""));
    }
}
