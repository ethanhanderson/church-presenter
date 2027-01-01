using System.IO.Compression;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace ChurchPresenter.Tests;

// Playlists that become services. Each file has only the fields that the test needs.
public sealed partial class ProPresenterTests
{
    static byte[] Named(string name) => Of((2, name));
    static byte[] Act(int type, int field, byte[] data, bool on = true) => Of((1, Id(Guid.NewGuid().ToString())), (6, on), (9, type), (field, data));
    static byte[] Until(double time) => Of((2, Of((1, time))));
    static byte[] Url(string file) => Of((4, Of((1, 10), (2, $"Media/Assets/{file}"))));

    /// <summary>A picture: layer 0 is the background and 1 the foreground. Scale 0 is fit and 1 is fill.</summary>
    static byte[] Shows(string file, int layer = 0, int scale = 1, int w = 200, int h = 100, (double L, double T, double R, double B)? crop = null)
    {
        var drawing = Of([(1, scale), (5, Of((1, (double)w), (2, (double)h))), .. crop is { } c ? new (int, object)[] { (13, true), (14, Of((1, c.L), (2, c.R), (3, c.T), (4, c.B))) } : []]);
        return Act(2, 20, Of((5, Of((5, Of((1, drawing), (3, Of((1, Of((1, Url(file)))))))))), (10, layer)));
    }

    static byte[] CueItem(string name, params byte[][] actions) => Of((2, name), (5, Of([(1, Id(Guid.NewGuid().ToString())), (2, name), (12, true), .. actions.Select(a => (10, (object)a))])));
    static byte[] Header(string name, Color color) => Of((2, name), (3, Of((1, Paint(color)))));
    static byte[] Plays(string path, string arrangement = "") => Of((2, "Its name there"), (4, Of([(1, Of((4, Of((1, 10), (2, $"Libraries/{path}.pro"))))), .. arrangement.Length > 0 ? new (int, object)[] { (2, Id(arrangement)) } : []])));

    static byte[] Png(int w = 200, int h = 100)
    {
        using var picture = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), w, h, 96);
        using (var ds = picture.CreateDrawingSession()) { ds.Clear(Gold); ds.FillRectangle(0, 0, w / 2f, h, Blue); }
        using var to = new MemoryStream();
        picture.SaveAsync(to.AsRandomAccessStream(), CanvasBitmapFileFormat.Png).AsTask().Wait();
        return to.ToArray();
    }

    string Playlist(string file, (string Name, byte[] Data)[] files, params (string Name, byte[][] Items)[] playlists)
    {
        var lists = playlists.Select(p => (1, (object)Of((1, Id(p.Name)), (2, p.Name), (13, Of([.. p.Items.Select(i => (1, (object)i))])))));
        var data = Of((2, 1), (3, Of((2, "All"), (12, Of((1, Of((2, "Services"), (12, Of([.. lists])))))))));
        var path = Path.Combine(_root, file + ProPresenterPlaylistFile.Extension);
        Directory.CreateDirectory(_root);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, bytes) in files.Prepend(("data", data))) { using var to = zip.CreateEntry(name).Open(); to.Write(bytes); }
        return path;
    }

    static (string, byte[]) Pro(string path, params (int, object)[] fields) => ($"Libraries/{path}.pro", Of([(1, Of((1, 1))), .. fields]));

    static byte[] Welcome(string file) => CueItem("Loop", Act(8, 30, Of((1, Named("Starts soon")), (3, Of((3, Of((1, Until(34200)))), (5, "Start"))))), Act(5, 26, Of((2, 5))), Act(18, 37, Of((1, Named("Usual")))), Shows(file));

    static string Doing(ServicePlan plan, int section, int item = 0) =>
        string.Join(" · ", Library.Open(Library.Find(plan.Sections[section].Items[item].Presentation)!).Slides[0].Actions.Steps.Select(SlideActions.TextOf));

    static async Task<JsonObject> Bring(string file, Action<PlaylistImport>? choose = null, bool dryRun = false)
    {
        using var import = await PlaylistImport.OpenAsync(file);
        import.Time = new(9, 30, 0);
        choose?.Invoke(import);
        return await import.RunAsync(dryRun);
    }

    static int Count(JsonObject result, string what) => result["created"]![what] is JsonArray a ? a.Count : (int)result["created"]![what]!;

    [TestMethod]
    public async Task APlaylistBecomesAService()
    {
        Png(); // The device starts once.
        int plans = Plans.All.Count, media = MediaBin.Items.Count;
        var files = new[] { Pro("Choir/Doxology", Hymn()), Pro("Sermons/Good news", (13, CueWith("c1", [(10, Shows("point.png", 1, 0, 300, 300)), (10, Act(6, 28, Of((3, Named("Verse")))))]))), ("Media/Assets/gold.png", Png()), ("Media/Assets/blue.png", Png(100)), ("Media/Assets/point.png", Png(300, 300)) };
        var path = Playlist("one", files, ("December 28, 2031",
        [
            Header("Start", Blue), Welcome("gold.png"),
            Header("Music", Gold), CueItem("Loop", Act(5, 26, Of((2, 7))), Shows("blue.png"), Act(23, 40, Of((1, Named("Go")))), Act(25, 43, Of((1, Of((1, Named("Stream"))))), on: false)), Plays("Choir/Doxology", "a1"),
            Header("Sermon", Gold), Plays("Sermons/Good news"), CueItem("Picture", Shows("point.png", 1)),
        ]));
        using (var import = await PlaylistImport.OpenAsync(path))
        {
            CollectionAssert.Contains(import.NotHere.ToArray(), "message Starts soon");
            CollectionAssert.Contains(import.NotHere.ToArray(), "macro Go");
            foreach (var l in import.Services[0].Lines) l.IsOn = false;
            Assert.AreEqual(0, import.NotHere.Count, "only what comes in counts");
        }
        Assert.AreEqual((1, 1), (Count(await Bring(path, dryRun: true), "services"), plans - Plans.All.Count + 1), "a dry run adds nothing");
        var result = await Bring(path);
        Assert.AreEqual((1, 1, 4, 3), (Count(result, "services"), Count(result, "songs"), Count(result, "presentations"), Count(result, "media")));
        var plan = Plans.All.Single(p => p.Date == new DateTime(2031, 12, 28, 9, 30, 0));
        Assert.AreEqual(("Sunday service", "Choir"), (plan.Name, plan.SongFolderName));
        CollectionAssert.AreEqual(new[] { $"Start {Blue}", $"Music {Gold}", $"Sermon {Gold}" }, plan.Sections.Select(s => $"{s.Name} {s.Color}").ToArray());
        CollectionAssert.AreEqual(new[] { "Loop (Start)", "Loop (Music)", "Doxology", "Good news", "Picture" }, plan.Sections.SelectMany(s => s.Items).Select(i => i.Title).ToArray());
        Assert.AreEqual("Short", Library.Open(Library.All.Single(e => e.Title == "Doxology")).Arrangements.Single(a => a.Id == plan.Sections[1].Items[1].Arrangement).Name);
        Assert.AreEqual("Start timer Start to 9:30 AM · Show message Starts soon · Clear Slide · Look Usual · Play gold", Doing(plan, 0));
        Assert.IsFalse(Library.Open(Library.All.Single(e => e.Title == "Loop (Music)")).Slides[0].Actions.Steps.Last().IsEnabled, "an action that is off stays off");

        var sermon = Library.All.Single(e => e.Title == "Good news");
        Assert.AreEqual(("Sermons", ItemKind.Presentation), (sermon.Folder, sermon.Kind));
        var (slide, picture) = (Library.Open(sermon).Slides[0], Library.Open(sermon).Slides[0].Objects.Single(o => o.Kind == CanvasKind.Media));
        Assert.AreEqual(("point", 420.0, 0.0, 1080.0, 1080.0), (picture.MediaFile, picture.X, picture.Y, picture.W, picture.H), "the whole picture shows");
        Assert.AreEqual("Verse", ((PropStep)slide.Actions.Steps.Single()).Prop);
        Assert.AreEqual(ItemKind.Presentation, Library.All.Single(e => e.Title == "Picture").Kind, "a picture over the background is a slide");
        StringAssert.Contains(result["notHere"]!.ToJsonString(), "message: Starts soon");

        UndoStack.Edit.Undo();
        Assert.AreEqual((plans, media, 0), (Plans.All.Count, MediaBin.Items.Count, Library.All.Count), "one undo step");
    }

    [TestMethod]
    public async Task TheNextPlaylistUsesWhatIsHere()
    {
        var files = new[] { Pro("Choir/Doxology", Hymn()), ("Media/Assets/gold.png", Png()) };
        byte[][] items = [Header("Start", Blue), Welcome("gold.png"), Plays("Choir/Doxology")];
        await Bring(Playlist("one", files, ("December 21, 2031", items)));
        int media = MediaBin.Items.Count, library = Library.All.Count;
        Library.Open(Library.All.Single(e => e.Title == "Doxology")).Slides[1].Text = "My own words";
        AppLibrary.SaveNow();

        var result = await Bring(Playlist("two", files, ("December 21, 2031", items), ("December 28, 2031", [.. items, Header("End", Blue), Welcome("gold.png")]), ("Youth, 28 Dec 2031", [Plays("Choir/Unknown"), .. items])), i => i.Services[2].Lines[^1].IsOn = false);
        Assert.AreEqual((2, 0, 0, 0), (Count(result, "services"), Count(result, "songs"), Count(result, "presentations"), Count(result, "media")));
        Assert.AreEqual("already here", (string?)result["services"]![0]!["result"]);
        Assert.AreEqual((media, library), (MediaBin.Items.Count, Library.All.Count));
        Assert.AreEqual("My own words", Library.Open(Library.All.Single(e => e.Title == "Doxology")).Slides[1].Text, "a song that is here stays");
        var plans = Plans.All.Where(p => p.Date.Date == new DateTime(2031, 12, 28)).ToDictionary(p => p.Name);
        CollectionAssert.AreEquivalent(new[] { "Sunday service", "Youth" }, plans.Keys);
        Assert.AreEqual(plans["Sunday service"].Sections[0].Items[0].Presentation, plans["Sunday service"].Sections[1].Items[0].Presentation, "the same cue");
        Assert.AreEqual(1, plans["Youth"].Sections.Single().Items.Length, "without the one that was not in the file, and the one that the user left out");
    }

    [TestMethod]
    public async Task APictureComesInWithItsCrop()
    {
        var path = Playlist("crop", [("Media/Assets/gold.png", Png())], ("Evening", [CueItem("Cut", Shows("gold.png", 1, 0, crop: (100, 10, 20, 50)))]));
        await Bring(path);
        var item = MediaBin.Items.Single(i => i.Name == "gold");
        using var made = await CanvasBitmap.LoadAsync(CanvasDevice.GetSharedDevice(), item.File);
        Assert.AreEqual((80u, 40u), (made.SizeInPixels.Width, made.SizeInPixels.Height));
        Assert.AreEqual(Gold, made.GetPixelColors()[0], "the blue half is cut off");
        var box = Library.Open(Library.All.Single(e => e.Title == "Cut")).Slides[0].Objects.First(o => o.Kind == CanvasKind.Media);
        Assert.AreEqual((1920.0, 960.0), (box.W, box.H));
        Assert.IsTrue(Plans.All.Single(p => p.Name == "Evening").Date > DateTime.Now, "a playlist with no date gets the next free Sunday");
    }

    [TestMethod]
    public async Task ABadPlaylistChangesNothing()
    {
        Directory.CreateDirectory(_root);
        var text = Path.Combine(_root, "text.proplaylist");
        System.IO.File.WriteAllText(text, "no playlist");
        await Assert.ThrowsExactlyAsync<ProPresenterError>(() => PlaylistImport.OpenAsync(text));
        await Assert.ThrowsExactlyAsync<ProPresenterError>(() => PlaylistImport.OpenAsync(Playlist("empty", [], ("December 28, 2031", []))));

        // A file that is not in the playlist file comes as an item that says so, and a broken presentation stays out.
        var result = await Bring(Playlist("lost", [("Libraries/Choir/Bad.pro", [1, 2, 3])], ("December 28, 2031", [Welcome("lost.png"), Plays("Choir/Bad")])));
        Assert.AreEqual("lost", (string?)result["missingFiles"]![0]);
        Assert.IsTrue(MediaBin.Items.Single(i => i.Name == "lost").IsMissing);
        Assert.AreEqual(1, Plans.All.Single(p => p.Date.Date == new DateTime(2031, 12, 28)).Sections.Sum(s => s.Items.Length));
    }

    [TestMethod]
    public void ADateInANameIsTheDayOfTheService()
    {
        foreach (var (text, name, day) in new[] { ("December 27, 2026", "", "2026-12-27"), ("Evening - Dec 24th, 2026", "Evening", "2026-12-24"), ("2026-01-04 Morning", "Morning", "2026-01-04"), ("Psalm 23", "Psalm 23", ""), ("Easter 2026", "Easter 2026", "") })
            Assert.AreEqual((name, day), PlaylistImport.DateIn(text) is var (n, d) ? (n, d?.ToString("yyyy-MM-dd") ?? "") : default, text);
    }
}
