using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>The place, the blend and the mask of a layer, and the key and the delay of an output.</summary>
[TestClass, DoNotParallelize]
public sealed class LayerTests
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
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }

    [TestCleanup]
    public void Stop()
    {
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static PlanBuilder Builder() => new(_ => new(1.33, 1.08), _ => 0);
    static PlanLayer Built(string key) => Builder().Build(Live.Snapshot(), Main, 16 / 9.0).Layers.First(l => l.Key == key);

    // ---- The live state and the plan ----

    [TestMethod]
    public void AnUntouchedLayerCoversTheScreen()
    {
        foreach (var l in Builder().Build(Live.Snapshot(), Main, 16 / 9.0).Layers) Assert.AreEqual((null, PictureBlend.Normal, null), (l.Place, l.Blend, (object?)l.Mask), l.Key);
    }

    [TestMethod]
    public void TheHistoryAndTheLibraryKeepThePlaceAndTheBlend()
    {
        var right = new LayerArea(0.5, 0, 0.5, 1);
        Live.SetPlace("media", right, PictureBlend.Screen);
        var moment = Live.History[0];
        int entries = Live.History.Count;
        Live.SetPlace("media", new(0.25, 0.25, 0.5, 0.5), PictureBlend.Screen);
        Assert.AreEqual(entries, Live.History.Count, "the steps of a spin button are one entry");
        Live.SetPlace("media", null, PictureBlend.Normal);
        Live.Restore(moment);
        Assert.AreEqual((right, PictureBlend.Screen), (Live.L("media").Area, Live.L("media").Blend));
        Assert.AreEqual(new Rect(960, 0, 960, 1080), Built("media").Place);
        // Half of a wide screen is higher than wide, and a slide still goes in it whole.
        Assert.AreEqual((1920.0, 2160.0), (Built("media").Width, Built("media").Height));

        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        Open();
        Assert.AreEqual((right, PictureBlend.Screen), (Live.L("media").Area, Live.L("media").Blend));
        Assert.IsNull(Live.L("slide").Area);
    }

    [TestMethod]
    public void AnAreaStaysOnTheScreen()
    {
        Assert.IsNull(LayerArea.Of(0.4, -3, 1, 7));
        Assert.AreEqual(new LayerArea(0.7, 0, 0.3, 0.3), LayerArea.Of(0.9, -1, 0.3, 0.3));
        Assert.IsTrue(LayerArea.Of(5, 5, 0, 0)!.IsValid);
        Assert.IsFalse(new LayerArea(0.8, 0, 0.3, 1).IsValid);
        Assert.IsFalse(new LayerArea(double.NaN).IsValid);
    }

    [TestMethod]
    public void ALayerSetCutsALayerWithItsMask()
    {
        var mask = Mask.Blank();
        ContentLists.Add("New mask", mask);
        var look = LookCatalog.Find(Main.Look);
        look.Masks["media"] = mask.Name;
        Assert.AreEqual(1, Built("media").Mask!.Count);
        Assert.IsNull(Built("slide").Mask);
        CollectionAssert.Contains(AppLibrary.UsedBy(mask.Id).ToList(), look.Name);
        mask.Name = "Middle";
        ContentLists.Publish(mask);
        mask.Objects.Clear();
        Assert.IsNull(Built("media").Mask, "a mask with nothing in it hides nothing");
    }

    [TestMethod]
    public void ALiveVideoFillsTheScreenAndALayerSetCanHideIt()
    {
        VideoInputs.All.Add(new() { Name = "Camera A", Source = VideoSource.TestPicture });
        ContentLists.Publish(VideoInputs.All[^1]);
        var camera = Live.AddLayer("Cameras", LayerKind.Video, fills: true);
        Assert.AreEqual(Live.Layers.IndexOf(Live.L("media")) + 1, Live.Layers.IndexOf(camera), "a loop covers the camera");
        Live.SetLayer(camera.Key, "Camera A");
        var built = Built(camera.Key);
        Assert.AreEqual(1, built.Opacity);
        Assert.AreEqual(new Rect(0, 0, 1920, 1080), ((GroupItem)built.Items[0]).Area);

        var look = LookCatalog.Find(Main.Look);
        look.Set(camera.Key, false);
        Assert.AreEqual(0, Built(camera.Key).Opacity);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        Open();
        Assert.IsTrue(Live.L(camera.Key).Fills);
        Assert.IsFalse(LookCatalog.Find(Main.Look).ShowsLayer(camera.Key));

        // The next layer can get the key of one that is gone. Nobody hid that one.
        Live.RemoveLayer(camera.Key);
        AppLibrary.SaveNow();
        AppLibrary.Close();
        Open();
        var next = Live.AddLayer("Cameras 2", LayerKind.Video, fills: true);
        Assert.AreEqual(camera.Key, next.Key);
        Assert.IsTrue(LookCatalog.Find(Main.Look).ShowsLayer(next.Key));
    }

    [TestMethod]
    public void AnEditOfALookIsOneStepAndACopyLeavesTheOtherScreensAlone()
    {
        LookPreset look = LookPresets.Find("Teaching")!, media = LookPresets.Find("Media only")!;
        var lobby = Live.Screens.First(s => s.Key == "lobby");
        Live.ApplyLook(look.Name);
        bool Shows(Screen s) => LookCatalog.Find(look.Layers[s.Key]).ShowsLayer("props");

        // "Full" is on both screens, so a change of one reaches the other.
        LookEdits.Change("Hide Props", look, new[] { lobby }, s => s.Set("props", false));
        Assert.IsFalse(Shows(Main) || Shows(lobby));
        UndoStack.Edit.Undo();
        Assert.IsTrue(Shows(Main) && Shows(lobby));

        LookEdits.Separate(look, new[] { lobby });
        Assert.AreEqual("Lobby in Teaching", lobby.Look, "the look is live, so the screen follows");
        LookEdits.Change("Hide Props", look, new[] { lobby }, s => s.Set("props", false));
        Assert.IsTrue(Shows(Main) && !Shows(lobby));
        Assert.AreSame(look, Live.LiveLook);
        UndoStack.Edit.Undo();
        UndoStack.Edit.Undo();
        Assert.AreEqual("Full", lobby.Look);
        Assert.IsNull(LookCatalog.All.FirstOrDefault(l => l.Name == "Lobby in Teaching"));

        // A look that is not live leaves the screens alone, and null takes a screen out of it.
        LookEdits.Give(media, new[] { Main, lobby }, "Lyrics only");
        Assert.AreEqual("Full", lobby.Look);
        LookEdits.Give(media, new[] { lobby }, null);
        Assert.IsFalse(media.Layers.ContainsKey("lobby"));
        UndoStack.Edit.Undo();
        Assert.AreEqual("Lyrics only", media.Layers["lobby"]);

        // The picture of a look has something on each layer that the look shows, also when nothing is live.
        Live.ClearAll();
        var plan = Builder().Build(LookEdits.Preview(look, Main), Main, 16 / 9.0);
        foreach (var key in new[] { "msg", "slide", "media" }) Assert.IsTrue(plan.Layers.Single(l => l.Key == key) is { Opacity: 1, Items.Count: > 0 }, key);
        Assert.IsFalse(Live.L("slide").IsOn);
    }

    [TestMethod]
    public void ALayerSetPutsAThemeOnTheWordsOfOneScreen()
    {
        var song = Live.Items.First(i => i.IsSong);
        Live.TakeItem(song);
        var before = ContentJson.Write(song);
        var theme = ThemeCatalog.All[0];
        var slide = theme.Slides.First(s => s.Objects.Count > 1);
        var look = LookCatalog.Find(Main.Look);
        look.Theme = ThemeCatalog.PathOf(theme, slide);
        TextItem Words() => Built("slide").Items.OfType<TextItem>().First();
        Assert.AreEqual(slide.TextBox.FontSize, Words().Size);
        Assert.AreEqual(slide.TextBox.ShowCase(Live.LiveSlide!.Text), Words().Words);
        Assert.HasCount(slide.Objects.Count, Built("slide").Items);
        Assert.AreEqual(before, ContentJson.Write(song), "the screen changes no presentation");

        ContentLists.Rename(theme, "Sundays");
        Assert.AreEqual(ThemeCatalog.PathOf(theme, slide), look.Theme);
        look.Theme = "Gone/Slide";
        Assert.AreNotEqual(0, Built("slide").Items.Count, "a theme that is gone leaves the words as they are");
    }

    /// <summary>The set with this name had the plate as a rule in the code. Its slides look the same after the update, also under another name.</summary>
    [TestMethod]
    public void AnOldLibraryKeepsItsLowerThird()
    {
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        using (var store = new LibraryStore(new LibraryPaths(_root)))
            store.Write(db =>
            {
                db.Database.ExecuteSqlRaw("UPDATE Documents SET Json = json_remove(Json, '$.Content.LowerThird') WHERE Kind = 6");
                Assert.AreEqual(0, db.Documents.Count(d => d.Kind == ContentKind.LayerSet && d.Json.Contains("LowerThird")));
                db.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_LayerSetPlates'");
            });
        Open();
        Assert.IsTrue(AppLibrary.Store!.Report.Upgraded);
        Assert.IsEmpty(AppLibrary.Unreadable);
        CollectionAssert.AreEqual(new[] { "Lower third" }, LookCatalog.All.Where(l => l.LowerThird).Select(l => l.Name).ToArray());
    }

    // ---- Agents ----

    static async Task<System.Text.Json.Nodes.JsonNode> Run(string command, string[] args, params string[] inputs) => await AgentCommands.Run(new(command,
        args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray(),
        args.Where(a => a.StartsWith("--", StringComparison.Ordinal)).Select(a => a[2..].Split('=', 2)).ToDictionary(a => a[0], a => a.Length > 1 ? a[1] : "true"),
        inputs.Select((t, i) => ($"input[{i}]", t)).ToArray()));

    [TestMethod]
    public async Task AnAgentSetsLayersMasksAndOutputs()
    {
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, true);
        await Run("set", ["setting", "layers", """Layers[media].Area={"X":0.5,"Width":0.5}""", "Layers[media].Blend=Multiply"]);
        Assert.AreEqual((new LayerArea(0.5, 0, 0.5, 1), PictureBlend.Multiply), (Live.L("media").Area, Live.L("media").Blend));
        await Run("undo", []);
        Assert.AreEqual((null, PictureBlend.Normal), (Live.L("media").Area, Live.L("media").Blend));

        // A mask and the set that uses it, in one command.
        await Run("apply", [], """
            [{"kind":"layer-set","name":"Round camera","content":{"Shows":["media","slide"],"LowerThird":true,"Masks":{"media":"Ring"}}},
             {"kind":"mask","name":"Ring","content":{"Objects":[{"Kind":"Shape","Name":"Circle","Form":"Ellipse","X":420,"Y":0,"W":1080,"H":1080}]}}]
            """);
        var look = LookCatalog.Find("Round camera");
        Assert.AreEqual((true, "Ring"), (look.LowerThird, look.Masks["media"]));
        await Run("set", ["mask", "Ring", "name=Round"]);
        Assert.AreEqual("Round", look.Masks["media"], "the set follows the name");

        StringAssert.Contains((await Run("apply", ["--dry-run"], """{"kind":"layer-set","name":"Other","content":{"Masks":{"media":"No such mask"}}}""")).ToJsonString(), "No mask has the name");

        string screen = Live.Screens.First(s => !s.IsEnabled && s.Group == ScreenGroup.Audience).Key;
        await Run("set", ["setting", "screens", $$"""Screens[{{screen}}].Outputs=[{"Kind":"Window","Key":"Fill"},{"Kind":"Window","Key":"Key","DelayMs":80}]"""]);
        CollectionAssert.AreEqual(new[] { (OutputKey.Fill, 0), (OutputKey.Key, 80) }, Live.Screens.First(s => s.Key == screen).Outputs.Select(o => (o.Key, o.DelayMs)).ToArray());

        foreach (var bad in new[]
        {
            """{"kind":"setting","id":"layers","content":{"Layers":[{"Key":"media","Area":{"X":0.8,"Width":0.5}}]}}""",
            """{"kind":"layer-set","name":"Bad","content":{"Masks":{"audio":"Round"}}}""",
            """{"kind":"mask","name":"Bad","content":{"Objects":[{"Kind":"Shape","Name":"A","Form":"Blob"}]}}""",
        }) await Assert.ThrowsExactlyAsync<CommandException>(() => Run("apply", [], bad), bad);
        await Assert.ThrowsExactlyAsync<CommandException>(() => Run("set", ["setting", "screens", $"Screens[{screen}].Outputs[0].DelayMs=900"]));
    }

    // ---- Pixels ----

    static readonly Color Half = Color.FromArgb(255, 128, 128, 128);
    static Items<PlanItem> Whole(Color c) => [new BoxItem(new(0, 0, 1920, 1080), new(c))];
    static PlanLayer Of(string key, Color c, double opacity = 1) => new(key, opacity, 0, Whole(c));

    static Func<int, int, Color> Draw(Items<PlanLayer> layers, OutputKey key = OutputKey.None)
    {
        using var device = new CanvasDevice();
        using var painter = new PlanPainter(device);
        using var target = new CanvasRenderTarget(device, 192, 108, 96);
        painter.Set(new(new(1920, 1080, 1920, 1080, PictureFit.Fill, Colors.Blue, layers, 0), new(PictureSlice.Normal), false, 1, null, null, key), 192, 108);
        using (var ds = target.CreateDrawingSession()) painter.Paint(ds, FrameClock.Now);
        var pixels = target.GetPixelColors();
        return (x, y) => pixels[y * 192 + x];
    }

    static void Near(Color want, Color got, string what) =>
        Assert.IsTrue(Math.Abs(want.R - got.R) <= 2 && Math.Abs(want.G - got.G) <= 2 && Math.Abs(want.B - got.B) <= 2, $"{what}: {got}, not {want}");

    [TestMethod]
    public void ALayerIsOnlyInItsPlace()
    {
        // The box is larger than the frame of the layer, and must not go outside its place.
        var at = Draw([new("a", 1, 0, [new BoxItem(new(-500, -500, 3000, 3000), new(Colors.Red))]) { Place = new(960, 540, 960, 540), Width = 1920, Height = 1080 }]);
        Near(Colors.Blue, at(94, 80), "left of it");
        Near(Colors.Blue, at(140, 52), "above it");
        Near(Colors.Red, at(98, 56), "its corner");
        Near(Colors.Red, at(190, 106), "its other corner");
    }

    [TestMethod]
    public void ALayerMixesWithTheOnesBelow()
    {
        Items<PlanLayer> With(PictureBlend blend, double opacity = 1) => [Of("a", Half), Of("b", Half, opacity) with { Blend = blend }];
        Near(Half, Draw(With(PictureBlend.Normal))(50, 50), "normal");
        Near(Color.FromArgb(255, 64, 64, 64), Draw(With(PictureBlend.Multiply))(50, 50), "multiply");
        Near(Color.FromArgb(255, 192, 192, 192), Draw(With(PictureBlend.Screen))(50, 50), "screen");
        Near(Colors.White, Draw(With(PictureBlend.Add))(50, 50), "add");
        Near(Color.FromArgb(255, 96, 96, 96), Draw(With(PictureBlend.Multiply, 0.5))(50, 50), "multiply at half");
        // The blend also works in a place.
        var at = Draw([Of("a", Half), Of("b", Half) with { Blend = PictureBlend.Multiply, Place = new(0, 0, 960, 1080), Width = 1920, Height = 2160 }]);
        Near(Color.FromArgb(255, 64, 64, 64), at(50, 50), "in the place");
        Near(Half, at(150, 50), "beside the place");
    }

    [TestMethod]
    [DataRow(PictureBlend.Normal)]
    [DataRow(PictureBlend.Screen)]
    public void AMaskCutsALayer(PictureBlend blend)
    {
        // Solid at the left, half clear in the middle, nothing at the right.
        Items<PlanItem> mask = [new BoxItem(new(0, 0, 640, 1080), new(Colors.Black)), new BoxItem(new(640, 0, 640, 1080), new(Color.FromArgb(128, 0, 255, 0)))];
        var layer = Of("b", Colors.White) with { Mask = mask, Blend = blend };
        var at = Draw([Of("a", Colors.Black), layer]);
        Near(Colors.White, at(30, 50), "where the mask is");
        Near(Half, at(96, 50), "where it is half clear");
        Near(Colors.Black, at(170, 50), "where it is not");
        at = Draw([Of("a", Colors.Black), layer with { IsInverted = true }]);
        Near(Colors.Black, at(30, 50), "inverted, where the mask is");
        Near(Colors.White, at(170, 50), "inverted, where it is not");
        at = Draw([Of("a", Colors.Black), layer with { Place = new(960, 0, 960, 1080), Width = 1920, Height = 2160 }]);
        Near(Colors.Black, at(90, 50), "left of the place");
        Near(Colors.White, at(110, 50), "the mask moves with the layer");
        Near(Colors.Black, at(180, 50), "the cut moves too");
    }

    [TestMethod]
    public void AFillAndAKeyMakeThePictureAgain()
    {
        Items<PlanLayer> layers = [new("a", 1, 0, [new BoxItem(new(0, 0, 640, 1080), new(Colors.Red)), new BoxItem(new(640, 0, 640, 1080), new(Color.FromArgb(128, 255, 0, 0)))])];
        var fill = Draw(layers, OutputKey.Fill);
        var key = Draw(layers, OutputKey.Key);
        Near(Colors.Red, fill(30, 50), "fill");
        Near(Color.FromArgb(255, 128, 0, 0), fill(96, 50), "fill, half clear: on black");
        Near(Colors.Black, fill(170, 50), "fill, no layer: not the background of the screen");
        Near(Colors.White, key(30, 50), "key");
        Near(Half, key(96, 50), "key, half clear");
        Near(Colors.Black, key(170, 50), "key, no layer");
        // A mixer adds the fill to what the key leaves of the camera. With the background as the camera, that is the normal picture.
        var normal = Draw(layers);
        foreach (var x in new[] { 30, 96, 170 })
            Near(normal(x, 50), Color.FromArgb(255, fill(x, 50).R, fill(x, 50).G, (byte)(fill(x, 50).B + 255 * (255 - key(x, 50).R) / 255)), $"mixed at {x}");
    }

    [TestMethod]
    public void ADelayedPictureWaitsForItsTime()
    {
        using var device = new CanvasDevice();
        using var late = new OutputRenderer.LatePictures(device);
        CanvasRenderTarget Add(double time) { var p = late.Take(16, 9, false); late.Add(p, time, null); return p; }
        var first = Add(1);
        Assert.IsNull(late.At(0.9));
        var second = Add(1.1);
        var third = Add(1.2);
        Assert.AreSame(first, late.At(1.05)!.Image);
        Assert.IsTrue(late.Waits);
        Assert.AreSame(third, late.At(1.3)!.Image, "a display that is behind goes to the newest one");
        Assert.IsFalse(late.Waits);
        Assert.AreSame(third, late.At(9)!.Image, "a picture that stands still stays");
        CollectionAssert.AreEquivalent(new[] { first, second }, new[] { late.Take(16, 9, false), late.Take(16, 9, false) }, "the old ones are used again");
    }
}
