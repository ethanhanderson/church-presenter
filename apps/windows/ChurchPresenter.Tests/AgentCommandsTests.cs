using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>
/// The commands of agents on a real library: the same entry as cpres.exe uses, without the pipe. The app has one library, so
/// these tests run one at a time.
/// </summary>
[TestClass, DoNotParallelize]
public sealed class AgentCommandsTests
{
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
    }

    [TestCleanup]
    public void Stop()
    {
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { } // A still can be in use for a moment; the temp folder is cleaned anyway.
    }

    static async Task<JsonNode> Run(string command, params string[] args) => await RunWith(command, args, []);

    /// <summary>Options are written as cpres takes them: --force, or --revision=x.</summary>
    static async Task<JsonNode> RunWith(string command, string[] args, params string[] inputs) => await AgentCommands.Run(new(command,
        args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray(),
        args.Where(a => a.StartsWith("--", StringComparison.Ordinal)).Select(a => a[2..].Split('=', 2)).ToDictionary(a => a[0], a => a.Length > 1 ? a[1] : "true"),
        inputs.Select((t, i) => ($"input[{i}]", t)).ToArray()));

    static async Task<string> Refused(string code, Func<Task> work)
    {
        var e = await Assert.ThrowsExactlyAsync<CommandException>(work);
        Assert.AreEqual(code, e.Code, e.Message);
        return e.Message;
    }

    /// <summary>A live command counts for this moment. One that comes while a long command runs must not happen when that one is over.</summary>
    [TestMethod]
    public async Task ALiveCommandDoesNotRunLate()
    {
        AgentAccess.CanGoLive = true;
        await AgentCommands.One.WaitAsync();
        try { await Refused("conflict", () => Run("live", "clear(\"Slides\")")); }
        finally { AgentCommands.One.Release(); }
    }

    static IEnumerable<string> Writable => Kinds.All.Where(k => k.Key != "effect").Select(k => k.Key);

    /// <summary>Everything that agents can read, by kind and id. Two equal results mean that nothing changed.</summary>
    static async Task<SortedDictionary<string, string>> Everything()
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kind in Writable)
        {
            var read = await Run("get", kind, "--all");
            foreach (var d in read as JsonArray ?? [read.DeepClone()]) all[$"{kind} {d!["id"]}"] = d.ToJsonString();
        }
        return all;
    }

    static void Same(SortedDictionary<string, string> before, SortedDictionary<string, string> after, string when)
    {
        foreach (var k in before.Keys.Union(after.Keys)) Assert.AreEqual(before.GetValueOrDefault(k, "(not there)"), after.GetValueOrDefault(k, "(not there)"), $"{when}: {k}");
    }

    void Restart()
    {
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.IsEmpty(AppLibrary.Unreadable);
    }

    static string Results(JsonNode answer) => string.Join(" ", answer["items"]!.AsArray().Select(i => i!["result"]!.ToString()).Distinct());

    [TestMethod]
    public async Task WhatIsReadCanBeAppliedAndChangesNothing()
    {
        foreach (var kind in Writable)
        {
            var read = await Run("get", kind, "--all");
            // The sample library has no item of this kind.
            if (read is JsonArray { Count: 0 }) continue;
            Assert.AreEqual("unchanged", Results(await RunWith("apply", [], read.ToJsonString())), kind);
        }
    }

    /// <summary>One edit for each kind that is a list of items: made, renamed, stored, read after a new start, and undone.</summary>
    [TestMethod]
    [DataRow("folder", """{"Holds":"Presentations"}""")]
    [DataRow("theme", """{"Slides":[{"Name":"Words","Objects":[{"Kind":"Text","Name":"Words","X":100,"Y":100,"W":1700,"H":800}]}]}""")]
    [DataRow("prop", """{"Objects":[{"Kind":"Text","Text":"LIVE","W":240,"H":96}]}""")]
    [DataRow("stage-layout", """{}""")]
    [DataRow("layer-set", """{}""")]
    [DataRow("mask", """{"Objects":[{"Kind":"Shape","Name":"Box","X":100,"Y":100,"W":800,"H":800}]}""")]
    [DataRow("input", """{"Source":"Device","DeviceName":"Pulpit camera","DelayMs":80}""")]
    [DataRow("audio-input", """{"Source":"Device","DeviceName":"Pulpit mic","Channel":2,"Mono":true,"DelayMs":80}""")]
    [DataRow("look", """{}""")]
    [DataRow("clear-group", """{"Keys":["slide"]}""")]
    [DataRow("timer", """{"Kind":"Countdown","Duration":90}""")]
    [DataRow("message", """{"Template":"Welcome"}""")]
    [DataRow("audio-playlist", """{}""")]
    [DataRow("macro", """{"Steps":[{"$type":"wait","Seconds":2}]}""")]
    [DataRow("presentation", """{"Slides":[{"Group":"Verse 1","Text":"Holy, holy, holy"}]}""")]
    [DataRow("group", """{"Color":"#3C78B4"}""")]
    [DataRow("label", """{"Color":"#3C78B4"}""")]
    [DataRow("playlist", """{"Date":"2027-03-28T09:00:00","Sections":[{"Name":"Worship","Items":[{"Title":"Doxology"}]}]}""")]
    public async Task ANewItemIsStoredAndUndoTakesItAway(string kind, string content)
    {
        var before = await Everything();
        Assert.AreEqual("created", Results(await RunWith("apply", ["--dry-run"], $$"""{"kind":"{{kind}}","name":"Made by a test","content":{{content}}}""")));
        Same(before, await Everything(), "after a dry run");

        var made = await RunWith("apply", [], $$"""{"kind":"{{kind}}","name":"Made by a test","content":{{content}}}""");
        Assert.AreEqual("created", Results(made));
        await Run("set", kind, "Made by a test", "name=Named by a test");
        var here = await Run("get", kind, "Named by a test");
        Assert.AreEqual(made["items"]![0]!["id"]!.ToString(), here["id"]!.ToString());

        await Run("undo");
        await Run("undo");
        Same(before, await Everything(), "after undo");

        await RunWith("apply", [], $$"""{"kind":"{{kind}}","name":"Kept","content":{{content}}}""");
        var kept = await Everything();
        Restart();
        Same(kept, await Everything(), "after a new start");
    }

    [TestMethod]
    public async Task ACommandWithOneMistakeChangesNothing()
    {
        var before = await Everything();
        const string good = """{"kind":"timer","name":"Good","content":{"Kind":"Countdown","Duration":60}}""";
        foreach (var bad in new[]
        {
            """{"kind":"timer","name":"Bad","content":{"Kind":"Countdown","Duration":-5}}""",
            """{"kind":"timer","name":"good","content":{"Kind":"Countdown","Duration":5}}""",
            """{"kind":"theme","name":"Bad","content":{"Slides":[{"Name":"A","Colour":"red"}]}}""",
            """{"kind":"presentation","name":"Bad","content":{"Slides":[]}}""",
            """{"kind":"prop","name":"Bad","content":{"AutoClear":5}}""",
            """{"kind":"playlist","name":"Bad","content":{"Sections":[{"Name":"A","Items":[{"Title":"No such song"}]}]}}""",
            """{"kind":"macro","name":"Bad","content":{"Steps":[{"$type":"script","Code":"goto("}]}}""",
            """{"kind":"setting","id":"layers","content":{"Layers":[]}}""",
            """{"kind":"presentation","name":"Bad","content":{"Destination":"Own","OwnLayer":"s0","Slides":[{"Group":"Slide","Text":"Grace"}]}}""",
            """{"kind":"nothing","name":"Bad","content":{}}""",
        }) await Assert.ThrowsExactlyAsync<CommandException>(() => RunWith("apply", [], good, bad), bad);
        Same(before, await Everything(), "after refused commands");
    }

    [TestMethod]
    public async Task AnOldCopyIsRefused()
    {
        var old = (await Run("get", "theme", "Worship")).ToJsonString();
        await Run("set", "theme", "Worship", "Slides[0].Objects[0].FontSize=51");
        StringAssert.Contains(await Refused("conflict", () => RunWith("apply", [], old)), "Worship");
        Assert.AreEqual("updated", Results(await RunWith("apply", ["--force"], old)));
    }

    /// <summary>Undo of an agent must never take away what a person did after it.</summary>
    [TestMethod]
    public async Task UndoStopsAtTheWorkOfThePerson()
    {
        await Run("set", "timer", "Sermon", "CueAt=700");
        LiveState.Current.Timers.First(t => t.Name == "Sermon").CueAt = 800;
        await Refused("conflict", () => Run("undo"));
        Assert.AreEqual(800, LiveState.Current.Timers.First(t => t.Name == "Sermon").CueAt);

        await Run("set", "timer", "Sermon", "CueAt=700");
        var x = 0;
        UndoStack.Edit.Do("By a person", () => x++, () => x--);
        await Refused("conflict", () => Run("undo"));
        Assert.AreEqual(1, x);
    }

    [TestMethod]
    public async Task NewItemsCanUseEachOtherInOneCommand()
    {
        await RunWith("apply", [], """
            [{"kind":"playlist","name":"Harvest","content":{"Date":"2027-09-26T10:00:00","Sections":[{"Name":"Worship","Items":[{"Title":"Harvest hymn","Arrangement":"Short"}]}]}},
             {"kind":"macro","name":"Start harvest","content":{"Steps":[{"$type":"goto","Item":"Harvest hymn"},{"$type":"timer","Timer":"Harvest time","Op":"Start"}]}},
             {"kind":"timer","name":"Harvest time","content":{"Kind":"Countdown","Duration":300}},
             {"kind":"presentation","name":"Harvest hymn","folder":"Harvest","content":{"Slides":[{"Group":"Verse 1","Text":"Come, ye thankful people, come"}],"Arrangements":[{"Name":"Short","Order":["Verse 1"]}]}},
             {"kind":"folder","name":"Harvest","content":{"Holds":"Presentations"}}]
            """);
        await Run("set", "presentation", "Harvest hymn", "name=Come, Ye Thankful People");
        StringAssert.Contains((await Run("get", "playlist", "Harvest")).ToJsonString(), "Come, Ye Thankful People");
        StringAssert.Contains((await Run("get", "macro", "Start harvest")).ToJsonString(), "Come, Ye Thankful People");
        var made = await Everything();
        Restart();
        Same(made, await Everything(), "after a new start");

        StringAssert.Contains(await Refused("in-use", () => Run("delete", "presentation", "Come, Ye Thankful People")), "Harvest");
        await Run("delete", "presentation", "Come, Ye Thankful People", "--force");
        await Run("undo");
        Same(made, await Everything(), "after a delete and undo");
    }

    /// <summary>An agent that tries a delete first must find everything where it was, and undo must still take back the change before it.</summary>
    [TestMethod]
    public async Task ADryRunOfADeleteDeletesNothing()
    {
        await Run("set", "timer", "Sermon", "CueAt=700");
        var before = await Everything();
        var deleted = AppLibrary.RecentlyDeleted().Count;
        Assert.AreEqual("""{"dryRun":true,"wouldDelete":["Sermon"]}""", (await Run("delete", "timer", "Sermon", "--dry-run", "--force")).ToJsonString());
        await Refused("in-use", () => Run("delete", "presentation", "Doxology", "--dry-run"));
        Same(before, await Everything(), "after a dry run");
        Assert.HasCount(deleted, AppLibrary.RecentlyDeleted());

        var live = LiveState.Current;
        live.TakeSlide(live.Slides.ToList().FindIndex(s => s is { IsMedia: false, IsEnabled: true, Item.IsAnnouncements: false }));
        Assert.IsNotNull((await Run("delete", "presentation", live.LiveSlide!.Item.Id.ToString(), "--dry-run", "--force"))["needsLivePermission"]);
        Assert.AreEqual("updated Sermon", (await Run("undo"))["undone"]![0]!.ToString());
    }

    /// <summary>An option that a command does not read must stop it. Before, restore --dry-run brought the item back.</summary>
    [TestMethod]
    public async Task AnOptionThatTheCommandDoesNotKnowIsRefused()
    {
        var before = await Everything();
        Assert.Contains("--force", await Refused("usage", () => Run("delete", "timer", "Sermon", "--headings")));
        Assert.Contains("no options", await Refused("usage", () => Run("undo", "--dry-run")));
        await Refused("usage", () => Run("restore", "Sermon", "--dry-run"));
        await Refused("usage", () => Run("set", "timer", "Sermon", "CueAt=700", "--folder=Songs"));
        await Refused("usage", () => Run("delete", "timer", "Sermon", "--force=no"));
        await Refused("in-use", () => Run("delete", "presentation", "Doxology", "--force=false"));
        Same(before, await Everything(), "after refused commands");

        var all = AgentProtocol.ValueFlags.Concat(AgentProtocol.Switches).ToList();
        foreach (var c in AgentProtocol.Commands) Assert.IsEmpty(c.Options.Except(all).ToList(), c.Name);
        // These are for cpres itself, for each command.
        CollectionAssert.AreEquivalent(all.Except(["data", "workspace"]).ToList(), AgentProtocol.Commands.SelectMany(c => c.Options).Distinct().ToList());
    }

    /// <summary>The icon comes from the kind, also for an item whose library has none or an old one. To open such an item is no edit.</summary>
    [TestMethod]
    [DataRow("")]
    [DataRow("X")]
    public async Task AnItemOfAnAgentHasTheIconOfItsKind(string stored)
    {
        await RunWith("set-text", ["New hymn"], "[Verse 1]\nHoly, holy, holy");
        await RunWith("apply", [], """{"kind":"presentation","name":"Card","content":{"Kind":"Presentation","Slides":[{"Group":"Slide","Text":"Welcome"}]}}""");
        AppLibrary.Close();
        using (var store = new LibraryStore(new LibraryPaths(_root)))
            store.Write(db => { foreach (var d in db.Documents.Where(d => d.Name == "New hymn" || d.Name == "Card").ToList()) { Assert.Contains("\"Glyph\":\"\"", d.Json); d.Json = d.Json.Replace("\"Glyph\":\"\"", $"\"Glyph\":\"{stored}\""); } });
        AppLibrary.Open(new LibraryPaths(_root));
        foreach (var (name, icon) in new[] { ("New hymn", "\uEC4F"), ("Card", "\uE8A5") })
        {
            var entry = Library.All.Single(e => e.Title == name);
            var edited = entry.ModifiedAt;
            Assert.AreEqual(icon, Library.Look(entry).Icon);
            var item = Library.Open(entry.Id, name);
            Assert.AreEqual((icon, icon, stored), (item.Icon, SongEdit.CopyOf(item).Icon, item.Glyph));
            Assert.IsTrue(AppLibrary.SaveNow());
            Assert.AreEqual(edited, entry.ModifiedAt);
        }
        var file = new SlideMedia(MediaKind.Video, "Loop");
        Assert.AreEqual(file.Glyph, LiveState.MediaItem("Loop", file).Icon);
    }

    [TestMethod]
    public async Task ATextWithTooManySlidesOrOtherDataIsRefused()
    {
        static string Slides(int count) => string.Join("\n\n", Enumerable.Range(1, count).Select(i => $"Line {i}"));
        await RunWith("set-text", ["Long"], Slides(SongEdit.MostSlides));
        var before = await Everything();
        foreach (var name in new[] { "Longer", "Long" }) Assert.Contains($"at most {SongEdit.MostSlides}", await Refused("invalid", () => RunWith("set-text", [name], Slides(SongEdit.MostSlides + 1))));
        Assert.Contains("UTF-8", await Refused("invalid", () => RunWith("set-text", ["Doxology"], "P\0r\0a\0i\0s\0e\0")));
        Assert.Contains("Rich Text", await Refused("invalid", () => RunWith("set-text", ["Doxology"], "{\\rtf1 Praise}")));
        Same(before, await Everything(), "after refused texts");

        // An item that is longer already must stay open for edits.
        var item = PresentationKind.Open((await Run("get", "presentation", "Long"))["id"]!.ToString());
        SongEdit.InsertAfter(item, item.Slides[^1]).Text = "One more";
        Assert.AreEqual("updated", Results(await RunWith("set-text", ["Long"], (await Run("text", "Long"))["text"]!.ToString().Replace("Line 1\n", "Line one\n"))));
    }

    [TestMethod]
    public async Task WithoutPermissionAnAgentOnlyLearnsWhy()
    {
        AgentAccess.CanEdit = false;
        StringAssert.Contains(await Refused("denied", () => Run("get", "theme", "Worship")), AgentAccess.Page);
        await Refused("denied", () => Run("set", "theme", "Worship", "name=x"));
        await Run("status");
    }

    /// <summary>The commands that change what the screens show, each without the permission and then with it.</summary>
    [TestMethod]
    public async Task TheScreensNeedThePermission()
    {
        await Refused("denied", () => Run("live", "goto(\"Doxology\")"));
        await Refused("denied", () => Run("set", "setting", "screens", "Screens[lobby].Enabled=true"));
        var dry = await Run("set", "setting", "screens", "Screens[lobby].Enabled=true", "--dry-run");
        Assert.IsNotNull(dry["needsLivePermission"]);

        AgentAccess.CanGoLive = true;
        Assert.AreEqual("updated", Results(await Run("set", "setting", "screens", "Screens[lobby].Enabled=true")));
        // The permission is checked again for undo, because that changes the screens too.
        AgentAccess.CanGoLive = false;
        await Refused("denied", () => Run("undo"));
    }

    /// <summary>To give a sound to a video input that shows turns a microphone on, also when the input is an object of a slide.</summary>
    [TestMethod]
    public async Task ASoundForAPictureOnTheScreensNeedsThePermission()
    {
        await RunWith("apply", [], """{"kind":"audio-input","name":"Pulpit","content":{"Source":"TestSound"}}""");
        await RunWith("apply", [], """{"kind":"input","name":"Camera","content":{"Source":"TestPicture"}}""");
        var live = LiveState.Current;
        live.TakeSlide(live.Slides.ToList().FindIndex(s => s is { IsMedia: false, IsEnabled: true, Item.IsAnnouncements: false }));
        live.LiveSlide!.Objects.Add(new() { Kind = CanvasKind.Media, MediaFile = "Camera" });
        await Refused("denied", () => Run("set", "input", "Camera", "Sound=Pulpit"));
        await Refused("denied", () => Run("live", "input(\"Pulpit\", true)"));
        AgentAccess.CanGoLive = true;
        await Run("set", "input", "Camera", "Sound=Pulpit");
        Assert.IsTrue(live.IsHeard(AudioInputs.Find("Pulpit")!));
        Assert.AreEqual("Camera", (await Run("status"))["audioInputs"]![0]!["onWith"]!.ToString());
        await Refused("in-use", () => Run("delete", "audio-input", "Pulpit"));
        // The volume of what the room hears is a live change too.
        AgentAccess.CanGoLive = false;
        await Refused("denied", () => Run("set", "audio-input", "Pulpit", "Volume=0.5"));
        // The picture has a sound that is not in the library yet, so a new input with that name comes on at once.
        VideoInputs.All.Single(v => v.Name == "Camera").Sound = "Lectern";
        await Refused("denied", () => RunWith("apply", [], """{"kind":"audio-input","name":"Lectern","content":{"Source":"TestSound"}}"""));
    }

    [TestMethod]
    public async Task ThePermissionsStayAfterANewStart()
    {
        AgentAccess.CanGoLive = true;
        Restart();
        Assert.IsTrue(AgentAccess.CanGoLive);
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (false, false);
        Restart();
        Assert.IsFalse(AgentAccess.CanEdit || AgentAccess.CanGoLive);
    }

    /// <summary>The disk fails during a save. The answer must say so, and the change must reach the disk later.</summary>
    [TestMethod]
    public async Task AFailedSaveIsNeverReportedAsSaved()
    {
        await Run("status");
        AppLibrary.Store!.Step = s => { if (s == "before commit") throw new IOException("The disk is full."); };
        await Refused("not-saved", () => Run("set", "timer", "Sermon", "CueAt=700"));
        await Refused("not-saved", () => Run("set", "timer", "Sermon", "CueAt=900"));
        AppLibrary.Store.Step = null;
        var here = await Everything();
        Restart();
        Same(here, await Everything(), "after a new start");
        Assert.AreEqual(700, LiveState.Current.Timers.First(t => t.Name == "Sermon").CueAt);
    }

    [TestMethod]
    public async Task ResizeMovesTheObjectsToo()
    {
        await Run("resize", "1440x1080", "Doxology");
        var item = (await Run("get", "presentation", "Doxology"))["content"]!;
        Assert.AreEqual((1440.0, null), ((double)item["Width"]!, (double?)item["Height"]), "the usual height is left out");
        await Run("undo");
        Assert.IsNull((await Run("get", "presentation", "Doxology"))["content"]!["Width"]);
        await Refused("usage", () => Run("resize", "10x10", "Doxology"));
        await Refused("usage", () => Run("resize", "4:3", "Doxology"));
        Assert.Contains("Width", await Refused("invalid", () => Run("set", "presentation", "Doxology", "Width=99999")));
    }

    /// <summary>The words of a slide keep the style of the slide, and a new slide gets the style of the one before it.</summary>
    [TestMethod]
    public async Task TheTextFormKeepsTheStyle()
    {
        await Run("apply-theme", "Worship/Lyrics lower third", "Doxology");
        var text = (await Run("text", "Doxology"))["text"]!.ToString();
        await RunWith("set-text", ["Doxology"], text + "\n\nAmen\n");
        var slides = (await Run("get", "presentation", "Doxology"))["content"]!["Slides"]!.AsArray();
        Assert.AreEqual("Amen", slides[^1]!["Text"]!.ToString());
        Assert.AreEqual(slides[0]!["Objects"]![0]!["Y"]!.ToString(), slides[^1]!["Objects"]![0]!["Y"]!.ToString());
        Assert.AreEqual(slides[0]!["Objects"]![0]!["FontSize"]!.ToString(), slides[^1]!["Objects"]![0]!["FontSize"]!.ToString());
    }

    /// <summary>A slide with only its default words has no Objects in what get gives, so adding one must keep the words.</summary>
    [TestMethod]
    public async Task APictureJoinsTheWordsOfASlide()
    {
        await RunWith("apply", [], """{"kind":"presentation","name":"Card","content":{"Slides":[{"Group":"Slide","Text":"Welcome"}]}}""");
        await Run("set", "presentation", "Card", """Slides[0].Objects[+]={"Kind":"Shape","Name":"Bar","X":0,"Y":900,"W":1920,"H":180}""");
        var objects = (await Run("get", "presentation", "Card"))["content"]!["Slides"]![0]!["Objects"]!.AsArray();
        CollectionAssert.AreEqual(new[] { "Words", "Bar" }, objects.Select(o => o!["Name"]!.ToString()).ToList());
        Assert.AreEqual("Welcome", PresentationKind.Open((await Run("get", "presentation", "Card"))["id"]!.ToString()).Slides[0].Objects[0].Text);
    }

    static string Media => MediaBin.Items.First(i => !i.IsAudio && i.Shader is null).Name;

    /// <summary>A media item keeps its filters. A new name of a preset reaches the item, also after a new start.</summary>
    [TestMethod]
    public async Task APresetOfFiltersGoesOnAMediaItem()
    {
        var before = await Everything();
        await RunWith("apply", [], """{"kind":"shader","name":"Old tape","content":{"Use":"Filter","Filters":[{"Name":"Film grain","Values":{"Strength":"0.4"}},{"Name":"Vignette"}]}}""");
        await Run("set", "media", Media, """Filters=[{"Name":"Old tape"},{"Name":"Black and white","IsOn":false}]""");
        var item = MediaBin.Find(Media)!;
        CollectionAssert.AreEqual(new[] { "Film grain", "Vignette" }, ShaderCatalog.Expand(item.Filters).Select(f => f.Filter.Name).ToList());
        await Run("set", "shader", "Old tape", "name=Home video");
        Assert.AreEqual("Home video", item.Filters[0].Name);

        var kept = await Everything();
        Restart();
        Same(kept, await Everything(), "after a new start");
        Assert.AreEqual("Home video", MediaBin.Find(Media)!.Filters[0].Name);
        Assert.HasCount(2, ShaderCatalog.Expand(MediaBin.Find(Media)!.Filters));

        await Run("set", "media", Media, """Filters=[]""");
        await Run("delete", "shader", "Home video", "--force");
        Same(before, await Everything(), "after all is taken away");
    }

    [TestMethod]
    public async Task FiltersAndShapesWithAMistakeAreRefused()
    {
        Assert.Contains("no filter has the name", await Refused("invalid", () => Run("set", "media", Media, """Filters=[{"Name":"Nothing"}]""")));
        Assert.Contains("Radius", await Refused("invalid", () => Run("set", "media", Media, """Filters=[{"Name":"Blur","Values":{"Radius":9000}}]""")));
        Assert.Contains("in itself", await Refused("invalid", () => RunWith("apply", [], """{"kind":"shader","name":"Loop","content":{"Use":"Filter","Filters":[{"Name":"Loop"}]}}""")));
        Assert.Contains("not both", await Refused("invalid", () => RunWith("apply", [], """{"kind":"shader","name":"Both","content":{"Use":"Filter","Code":"float4 Draw(float2 uv) { return 1; }","Filters":[{"Name":"Blur"}]}}""")));
        string Shape(string content) => $$$"""{"kind":"presentation","name":"Card","content":{"Slides":[{"Group":"Slide","Text":"Welcome","Objects":[{"Kind":"Shape","X":0,"Y":0,"W":500,"H":500,{{{content}}}}]}]}}""";
        Assert.Contains("no shape material", await Refused("invalid", () => RunWith("apply", [], Shape("\"Material\":\"Blur\""))));
        Assert.Contains("Refraction", await Refused("invalid", () => RunWith("apply", [], Shape("\"Material\":\"Glass\",\"Values\":{\"Refraction\":\"much\"}"))));
        await RunWith("apply", [], Shape("\"Form\":\"Star\",\"Points\":7,\"Material\":\"Glass\""));
        var glass = PresentationKind.Open((await Run("get", "presentation", "Card"))["id"]!.ToString()).Slides[0].Objects.First(o => o.Kind == CanvasKind.Shape);
        Assert.AreEqual((ShapeForm.Star, 7, "Glass"), (glass.Form, glass.Points, glass.Material));
    }

    /// <summary>A background of the app becomes a media item: its code goes into a layer of a new shader.</summary>
    [TestMethod]
    public async Task ABackgroundOfTheAppBecomesAMediaItem()
    {
        var code = (await Run("get", "effect", "Background/Aurora"))["content"]!["Code"]!.ToJsonString();
        await RunWith("apply", [], $$$"""{"kind":"shader","name":"Evening light","content":{"Use":"Background","Layers":[{"Kind":"Shader","Name":"Aurora","X":0,"Y":0,"W":1920,"H":1080,"Code":{{{code}}},"Values":{"Speed":"0.5"}}],"Filters":[{"Name":"Vignette"}]}}""");
        Assert.AreEqual(MediaKind.Shader, MediaBin.Find("Evening light")!.Kind);
        Assert.HasCount(1, MediaBin.Find("Evening light")!.Filters);
    }

    /// <summary>Loop is the name from before AtEnd. A document that still has it works.</summary>
    [TestMethod]
    public async Task LoopStillWorksForMedia()
    {
        async Task<string> Now() => (await Run("get", "media", Media))["content"]!["AtEnd"]!.ToString();
        await Run("set", "media", Media, "AtEnd=Next");
        await Run("set", "media", Media, "Loop=true");
        Assert.AreEqual("Loop", await Now());
        await Run("set", "media", Media, "Loop=false");
        Assert.AreEqual("Hold", await Now());
        await Refused("invalid", () => Run("set", "media", Media, "Loop=true", "AtEnd=Stop"));
        await Refused("invalid", () => Run("set", "media", "Mountain dusk", "AtEnd=Loop"));
        Assert.Contains("DelayMs", await Refused("invalid", () => RunWith("apply", [], """{"kind":"input","name":"Late","content":{"Source":"TestPicture","DelayMs":900}}""")));
        await Refused("invalid", () => Run("set", "setting", "media", "Videos.Scale=Zoom"));
        await Run("set", "setting", "media", "Videos.AtEnd=Stop", "ForegroundStopsAudio=true");
        Assert.AreEqual((EndAction.Stop, true), (MediaSettings.Current.Videos.AtEnd, MediaSettings.Current.ForegroundStopsAudio));
        await Run("undo");
        Assert.AreEqual(MediaSettings.Default, MediaSettings.Current);
        Assert.IsEmpty((System.Text.Json.Nodes.JsonArray)await Run("list", "media", "--unused"));
    }

    /// <summary>A library from before media items had filters opens, and its items then can have them.</summary>
    [TestMethod]
    public async Task AnOldLibraryGetsFiltersOnMedia()
    {
        var before = await Everything();
        AppLibrary.Close();
        using (var store = new LibraryStore(new LibraryPaths(_root)))
            store.Write(db =>
            {
                Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRaw(db.Database, "ALTER TABLE Cues DROP COLUMN Filters");
                Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRaw(db.Database, "DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_Filters'");
            });
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.IsTrue(AppLibrary.Store!.Report.Upgraded);
        Same(before, await Everything(), "after the update");
        await Run("set", "media", Media, """Filters=[{"Name":"Vignette"}]""");
        Assert.HasCount(1, MediaBin.Find(Media)!.Filters);
    }

    [TestMethod]
    public async Task AnAgentAddsAnAudioOutput()
    {
        var audio = AudioSetup.Current;
        try
        {
            audio.SetHardware([new("USB", 2)]);
            await Run("set", "setting", "audio", """Outputs=[{"Key":"main","Device":"Windows default"},{"Name":"Lobby","Device":"USB","Volume":60}]""");
            var lobby = audio.Outputs.Single(o => o.IsAdded);
            Assert.AreEqual(("Lobby", "USB", 60d, true, 4), (lobby.Title, lobby.Device.Name, lobby.Volume, lobby.IsUsual, audio.Outputs.Count));
            await Run("set", "setting", "audio", $$"""Plays={"audio":["{{lobby.Key}}"]}""");
            Assert.AreEqual("Lobby", audio.NamesOf(audio.PlaysOn("audio")));
            Assert.Contains("preview", await Refused("invalid", () => Run("set", "setting", "audio", """Plays={"audio":["preview"]}""")));
            Assert.Contains("Name", await Refused("invalid", () => Run("set", "setting", "audio", """Outputs=[{"Device":"USB"}]""")));
            Assert.Contains("USB", await Refused("invalid", () => Run("set", "setting", "audio", """Outputs=[{"Name":"Band","Device":"Nothing"}]""")));
            await RunWith("apply", [], $$$"""{"kind":"audio-input","name":"Click","content":{"Source":"TestSound","Outputs":["{{{lobby.Key}}}"]}}""");
            Assert.AreEqual("Lobby", audio.NamesOf(AudioInputs.All.Single().Outputs));
            await Refused("invalid", () => RunWith("apply", [], """{"kind":"audio-input","name":"Click 2","content":{"Source":"TestSound","Outputs":["own-nothing"]}}"""));
            await Run("undo");
            await Run("undo");
            Assert.AreEqual("Main", audio.NamesOf(audio.PlaysOn("audio")));
            await Run("undo");
            Assert.IsFalse(audio.HasMore);
        }
        finally
        {
            LibrarySettings.Apply(new AudioSettings(16, [], 0, [], []));
            audio.SetHardware([]);
        }
    }

    [TestMethod]
    public async Task EveryKindDescribesItsFormat()
    {
        foreach (var kind in Kinds.All)
        {
            var about = await Run("describe", kind.Key);
            Assert.IsGreaterThan(100, about.ToJsonString().Length, kind.Key);
        }
    }
}
