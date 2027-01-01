using System.IO.Compression;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>
/// Content that moves from one library to another in a package. The app has one library open, so each test opens the libraries one after the
/// other, as two PCs would, and these tests run one at a time.
/// </summary>
[TestClass, DoNotParallelize]
public sealed class PackageTests
{
    string _root = "";
    string File(string name) => Path.Combine(_root, name);

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { } // A still can be in use for a moment; the temp folder is cleaned anyway.
    }

    void On(string pc, bool samples = false)
    {
        AppLibrary.Close();
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(File(pc)), samples);
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.IsEmpty(AppLibrary.Unreadable);
    }

    static async Task Apply(params string[] docs) => await AgentCommands.Run(new("apply", [], new() { ["force"] = "true" }, docs.Select((d, i) => ($"input[{i}]", d)).ToArray()));
    static JsonObject Get(string kind, string name) => Kinds.Of(kind).Read(Kinds.Of(kind).Find(name).Id);
    static bool Has(string kind, string name) => Kinds.Of(kind).List().Any(i => i.Name == name);
    static string[] Names(string kind) => Kinds.Of(kind).List().Select(i => i.Name).Order(StringComparer.Ordinal).ToArray();

    /// <summary>The smallest picture that Windows reads, with another color for each number.</summary>
    string Picture(string name, byte color)
    {
        var file = File(name);
        byte[] bmp = [0x42, 0x4D, 58, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0, 40, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, color, color, color, 0];
        System.IO.File.WriteAllBytes(file, bmp);
        return file;
    }

    /// <summary>A song that uses one of each thing, in a service for one Sunday.</summary>
    async Task MakeService(string folder = "Hymns", string theme = "Evening", byte color = 10)
    {
        await MediaBin.ImportAsync(new[] { Picture("Sky.bmp", color), Picture("Sea.bmp", 77) }, null, null);
        await Apply($$"""{"kind":"folder","name":"{{folder}}"}""", """{"kind":"folder","name":"Stills","content":{"Holds":"Media"}}""",
            """{"kind":"style","name":"Warm words","content":{"Use":"Text","Text":{"FontFamily":"No Such Font","FontSize":90,"Weight":700}}}""",
            """{"kind":"style","name":"Gold","content":{"Use":"Fill","Fills":[{"Color":"#FFD4A017"}]}}""");
        await Apply("""{"kind":"shader","name":"Soft","content":{"Use":"Filter","Filters":[{"Name":"Blur"}]}}""",
            $$$"""{"kind":"theme","name":"{{{theme}}}","content":{"Slides":[{"Name":"Words","Objects":[{"Kind":"Text","Text":"Words","X":100,"Y":100,"W":1700,"H":800,"FontSize":70}]}]}}""",
            """{"kind":"group","name":"Tag","content":{"Color":"#FF00AA88"}}""", """{"kind":"timer","name":"Welcome","content":{"Kind":"Countdown","Duration":300}}""",
            """{"kind":"message","name":"Parents","content":{"Template":"Child {Number}"}}""");
        await Apply("""{"kind":"shader","name":"Sky clouds","content":{"Use":"Background","Layers":[{"Kind":"Media","MediaFile":"Sea","W":1920,"H":1080,"Filters":[{"Name":"Soft"}]}]}}""",
            """{"kind":"macro","name":"Start","content":{"Steps":[{"$type":"timer","Timer":"Welcome"},{"$type":"message","Message":"Parents"}]}}""");
        await Apply($$$"""
            {"kind":"presentation","name":"Doxology","folder":"{{{folder}}}","content":{"Kind":"Song","Theme":"{{{theme}}}","Slides":[
              {"Group":"Verse 1","Text":"Praise God, from whom all blessings flow","Theme":"{{{theme}}}/Words","Media":{"Name":"Sky"},"Objects":[
                {"Kind":"Text","IsSlideText":true,"X":100,"Y":700,"W":1700,"H":300,"TextStyle":"Warm words","TextColorStyle":"Gold"}]},
              {"Group":"Tag","Text":"Amen","Shader":"Sky clouds","Actions":[{"$type":"macro","Macro":"Start"}]}]}}
            """, """{"kind":"presentation","name":"Notices","content":{"Kind":"Presentation","Slides":[{"Group":"Slides","Text":"Lunch at noon"}]}}""");
        await Apply("""{"kind":"playlist","name":"Morning","content":{"Date":"2027-01-03T09:00:00","Sections":[{"Name":"Worship","Items":[{"Title":"Doxology"},{"Title":"Notices"}]}]}}""");
        MediaBin.Move(MediaBin.Items.Where(i => i.Name == "Sky").ToList(), Library.FoldersOf(FolderKind.Media).First(f => f.Name == "Stills").Id);
        Assert.IsTrue(AppLibrary.SaveNow());
    }

    async Task<string> Export(string kind, string name, bool media = true, string file = "a.cppackage")
    {
        var export = new PackageExport(new[] { (Kinds.Of(kind), Kinds.Of(kind).Find(name).Id) });
        await export.WriteAsync(File(file), media);
        return File(file);
    }

    static void Restart(Action open) { Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError); open(); }

    [TestMethod]
    public async Task AServiceComesWithAllThatItUses()
    {
        On("a");
        await MakeService();
        var export = new PackageExport(new[] { (Kinds.Of("playlist"), Kinds.Of("playlist").Find("Morning").Id) });
        string[] want = ["group Tag", "label", "macro Start", "media Sea", "media Sky", "message Parents", "playlist Morning", "presentation Doxology", "presentation Notices", "shader Sky clouds", "shader Soft", "style Gold", "style Warm words", "theme Evening", "timer Welcome"];
        foreach (var w in want.Where(w => w != "label")) Assert.Contains(w, export.Items.Select(i => $"{i.Kind.Key} {i.Name}"));
        Assert.Contains("No Such Font", export.Fonts);
        Assert.StartsWith("Morning", export.Title);
        var kinds = export.Items.Where(i => i.Kind.Key is not ("group" or "label")).Select(i => (i.Kind.Key, i.Name)).ToList();
        var before = kinds.ToDictionary(k => k, k => Get(k.Key, k.Name));
        await export.WriteAsync(File("a.cppackage"));

        On("b");
        var import = await PackageImport.OpenAsync(File("a.cppackage"));
        Assert.IsTrue(import.Items.All(i => i.Problem.Length == 0), string.Join("\n", import.Items.Select(i => i.Problem)));
        Assert.Contains("No Such Font", import.Fonts);
        Assert.IsEmpty(import.Unknown);
        Assert.AreEqual(1, import.Items.Count(i => i.Entry.IsRoot));
        await import.RunAsync();
        foreach (var k in kinds) Assert.AreEqual(before[k].ToJsonString(), Get(k.Key, k.Name).ToJsonString(), k.ToString());
        Assert.IsFalse(MediaBin.Items.Any(i => i.IsMissing));
        Assert.AreEqual("Hymns", Library.All.First(e => e.Title == "Doxology").Folder);
        Assert.AreEqual("Stills", MediaBin.Find("Sky")!.Folder);

        // The same after a start, and nothing is left in Recently deleted or outside the library.
        Restart(() => On("b"));
        foreach (var k in kinds) Assert.AreEqual(before[k].ToJsonString(), Get(k.Key, k.Name).ToJsonString(), $"after a start: {k}");
        Assert.IsEmpty(AppLibrary.RecentlyDeleted());
        Assert.IsEmpty(AppLibrary.Media!.Unknown());

        // A second import has nothing to do.
        var again = await PackageImport.OpenAsync(File("a.cppackage"));
        Assert.IsTrue(again.Items.All(i => i.State == PackageState.Same), string.Join(", ", again.Items.Where(i => i.State != PackageState.Same).Select(i => $"{i.Kind.Key} {i.Name} {i.State}")));

        // The style still leads its objects: the new object is linked and not only a copy.
        SavedStyles.All.Find(s => s.Name == "Gold")!.Fills = [new FillUse(FillKind.Color) { Color = ContentJson.Read<Windows.UI.Color>("\"#FF112233\"") }];
        var words = PresentationKind.Open(Kinds.Presentation.Find("Doxology").Id).Slides[0].StoredObjects!.First(o => o.IsSlideText);
        Assert.AreEqual("#FF112233", ContentJson.ColorOf(words.Paints(PaintPart.Words)[0].Color!.Value));
    }

    [TestMethod]
    public async Task UndoTakesAllBackAndRedoBringsItAgain()
    {
        On("a");
        await MakeService();
        var file = await Export("playlist", "Morning");
        On("b");
        var kinds = Kinds.All.Where(k => k.Key is not ("effect" or "setting")).Select(k => k.Key).ToArray();
        string All() => string.Join("\n", kinds.Select(k => $"{k}: {string.Join(", ", Names(k))}"));
        var before = All();
        await (await PackageImport.OpenAsync(file)).RunAsync();
        var after = All();
        Assert.AreNotEqual(before, after);
        Assert.StartsWith("Import Morning", UndoStack.Edit.UndoName);
        UndoStack.Edit.Undo();
        Assert.AreEqual(before, All());
        Restart(() => { });
        UndoStack.Edit.Redo();
        Assert.AreEqual(after, All());
        Assert.IsFalse(MediaBin.Items.Any(i => i.IsMissing));
        UndoStack.Edit.Undo();
        Restart(() => On("b"));
        Assert.AreEqual(before, All());
        // The files are in Recently deleted now, and their ids are in use. The next import makes new ones.
        await (await PackageImport.OpenAsync(file)).RunAsync();
        Assert.AreEqual(after, All());
        Restart(() => On("b"));
        Assert.AreEqual(after, All());
    }

    [TestMethod]
    public async Task TheNewerOneWinsAndTheUserCanChooseAnother()
    {
        On("a");
        await MakeService();
        var file = await Export("presentation", "Doxology");
        On("b");
        await (await PackageImport.OpenAsync(file)).RunAsync();
        // The change here is newer than the package.
        await Apply("""{"kind":"timer","name":"Welcome","content":{"Kind":"Countdown","Duration":60}}""");
        Assert.IsTrue(AppLibrary.SaveNow());
        var import = await PackageImport.OpenAsync(file);
        var timer = import.Items.Single(i => i.State == PackageState.Different);
        Assert.AreEqual(("Welcome", true, PackageChoice.Leave), (timer.Name, timer.IsById, timer.Choice));

        // The change on the first PC is newer.
        On("a");
        await Task.Delay(20);
        await Apply("""{"kind":"timer","name":"Welcome","content":{"Kind":"Countdown","Duration":999}}""");
        Assert.IsTrue(AppLibrary.SaveNow());
        file = await Export("presentation", "Doxology");
        On("b");
        import = await PackageImport.OpenAsync(file);
        timer = import.Items.Single(i => i.State == PackageState.Different);
        Assert.AreEqual(PackageChoice.Replace, timer.Choice);

        // Both: the macro of the package is the same one as here, so it stays with the timer that is here.
        timer.Choice = PackageChoice.Both;
        import.Check();
        await import.RunAsync();
        Assert.Contains("Welcome 2", Names("timer"));
        Assert.AreEqual(60, Get("timer", "Welcome")["content"]!["Duration"]!.GetValue<double>());
        Assert.AreEqual(999, Get("timer", "Welcome 2")["content"]!["Duration"]!.GetValue<double>());
        UndoStack.Edit.Undo();

        import = await PackageImport.OpenAsync(file);
        await import.RunAsync();
        Assert.AreEqual(999, Get("timer", "Welcome")["content"]!["Duration"]!.GetValue<double>());
        UndoStack.Edit.Undo();
        Assert.AreEqual(60, Get("timer", "Welcome")["content"]!["Duration"]!.GetValue<double>());
    }

    [TestMethod]
    public async Task ANameThatIsTakenGoesToTheRightItem()
    {
        On("a");
        await MakeService(theme: "Evening", color: 10);
        var file = await Export("playlist", "Morning");
        On("b");
        // Another picture, another song and another theme, all with the names of the package.
        await MakeService(folder: "Songs", theme: "Evening", color: 200);
        await Apply("""{"kind":"presentation","id":"ID","name":"Doxology","content":{"Slides":[{"Group":"Verse 1","Text":"Other words","Theme":"Evening/Words","Media":{"Name":"Sky"}}]}}""".Replace("ID", Kinds.Presentation.Find("Doxology").Id),
            """{"kind":"theme","name":"Evening","content":{"Slides":[{"Name":"Words","Objects":[{"Kind":"Text","Text":"Other","X":0,"Y":0,"W":900,"H":800,"FontSize":50}]}]}}""");
        Assert.IsTrue(AppLibrary.SaveNow());
        var import = await PackageImport.OpenAsync(file);
        PackageImport.Item Of(string kind, string name) => import.Items.Single(i => i.Kind.Key == kind && i.Name == name);
        Assert.AreEqual((PackageState.Same, PackageState.Same), (Of("timer", "Welcome").State, Of("media", "Sea").State), "The same thing with another id is the same.");
        Assert.AreEqual((PackageState.Different, PackageChoice.Both), (Of("media", "Sky").State, Of("media", "Sky").Choice), "A picture with the same name is another picture.");
        Assert.AreEqual(PackageChoice.Both, Of("presentation", "Doxology").Choice);
        Assert.AreEqual(PackageChoice.Leave, Of("theme", "Evening").Choice);
        Of("theme", "Evening").Choice = PackageChoice.Both;
        await import.RunAsync();
        Assert.AreEqual("Morning 2", import.Service!.Name);

        CollectionAssert.AreEqual(new[] { "Doxology", "Doxology 2" }, Names("presentation").Where(n => n.StartsWith("Dox")).ToArray());
        Assert.AreEqual(2, Kinds.Of("playlist").List().Count(p => p.Name.StartsWith("Morning")));
        var song = PresentationKind.Open(Kinds.Presentation.Find("Doxology 2").Id);
        Assert.AreEqual(("Evening 2", "Evening 2/Words", "Sky 2"), (song.Theme, song.Slides[0].Theme, song.Slides[0].Media!.Name));
        var old = PresentationKind.Open(Kinds.Presentation.Find("Doxology").Id);
        Assert.AreEqual(("Evening", "Sky"), (old.Theme, old.Slides[0].Media!.Name));
        var plan = Plans.All.Single(p => p.Name.StartsWith("Morning") && p.Sections[0].Items.Any(i => i.Presentation == song.Id));
        Assert.AreEqual(2, plan.Items);
        // No part of the second song has the id of a part of the first.
        Assert.IsFalse(song.Slides.Select(s => s.Id).Intersect(old.Slides.Select(s => s.Id)).Any());
        Assert.AreNotEqual(MediaBin.Find("Sky")!.File, MediaBin.Find("Sky 2")!.File);
        Restart(() => On("b"));
        Assert.IsFalse(MediaBin.Items.Any(i => i.IsMissing));
    }

    [TestMethod]
    public async Task WhatIsLeftOutIsNotInTheService()
    {
        On("a");
        await MakeService();
        var file = await Export("playlist", "Morning");
        On("b");
        var import = await PackageImport.OpenAsync(file);
        import.Items.Single(i => i.Name == "Notices").Choice = PackageChoice.Leave;
        import.Items.Single(i => i.Name == "Soft").Choice = PackageChoice.Leave;
        import.Check();
        // The background has a filter that does not come, so it cannot come, and the song that shows it cannot.
        Assert.Contains("Soft", import.Items.Single(i => i.Name == "Sky clouds").Problem);
        Assert.Contains("Sky clouds", import.Items.Single(i => i.Name == "Doxology").Problem);
        import.Items.Single(i => i.Name == "Soft").Choice = PackageChoice.Add;
        import.Check();
        Assert.IsTrue(import.Items.All(i => i.Problem.Length == 0));
        await import.RunAsync();
        Assert.IsFalse(Has("presentation", "Notices"));
        Assert.AreEqual(1, Plans.All.Single(p => p.Name == "Morning").Items);
    }

    [TestMethod]
    public async Task WithoutTheFilesTheNamesStay()
    {
        On("a");
        await MakeService();
        var file = await Export("presentation", "Doxology", media: false);
        using (var zip = Package.Open(file)) Assert.HasCount(2, zip.Entries);
        On("b");
        // This library has one of the two files, under another name.
        await MediaBin.ImportAsync(new[] { Picture("Ocean.bmp", 77) }, null, null);
        var import = await PackageImport.OpenAsync(file);
        Assert.AreEqual((true, false), (import.Items.Single(i => i.Name == "Sky").IsWithoutFile, import.Items.Single(i => i.Name == "Sea").IsWithoutFile));
        await import.RunAsync();
        Assert.IsTrue(MediaBin.Find("Sky")!.IsMissing);
        Assert.AreEqual(MediaBin.Find("Ocean")!.File, MediaBin.Find("Sea")!.File);
        await MediaBin.RelinkAsync(MediaBin.Find("Sky")!, Picture("Found.bmp", 10));
        Assert.IsFalse(MediaBin.Find("Sky")!.IsMissing);
    }

    [TestMethod]
    public async Task ACancelOrABadFileLeavesNothing()
    {
        On("a");
        await MakeService();
        var file = await Export("playlist", "Morning");
        On("b");
        string Files() => string.Join("\n", Directory.EnumerateFiles(File("b"), "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".bmp")));
        var names = Names("presentation");

        using (var cancel = new CancellationTokenSource())
        {
            var import = await PackageImport.OpenAsync(file);
            await Assert.ThrowsAsync<OperationCanceledException>(() => import.RunAsync(new Now(_ => cancel.Cancel()), cancel.Token));
        }
        Assert.AreEqual("", Files());
        Assert.IsEmpty(AppLibrary.RecentlyDeleted());

        // One byte of a picture is another one.
        Change(file, "bad.cppackage", (name, bytes) => { if (name.StartsWith("media/")) bytes[^2] ^= 1; return bytes; });
        var bad = await PackageImport.OpenAsync(File("bad.cppackage"));
        var e = await Assert.ThrowsExactlyAsync<CommandException>(() => bad.RunAsync());
        Assert.Contains("damaged", e.Message);
        Assert.AreEqual("", Files());
        Assert.IsEmpty(AppLibrary.RecentlyDeleted());
        CollectionAssert.AreEqual(names, Names("presentation"));
    }

    sealed class Now(Action<(string, double)> act) : IProgress<(string File, double Part)> { public void Report((string File, double Part) p) => act(p); }

    void Change(string from, string to, Func<string, byte[], byte[]?> change)
    {
        using var old = ZipFile.OpenRead(from);
        using var zip = ZipFile.Open(File(to), ZipArchiveMode.Create);
        foreach (var e in old.Entries)
        {
            using var all = new MemoryStream();
            using (var s = e.Open()) s.CopyTo(all);
            if (change(e.FullName, all.ToArray()) is not { } bytes) continue;
            using var t = zip.CreateEntry(e.FullName).Open();
            t.Write(bytes);
        }
    }

    void ChangeText(string from, string to, string file, Func<string, string> change) =>
        Change(from, to, (name, bytes) => name == file ? System.Text.Encoding.UTF8.GetBytes(change(System.Text.Encoding.UTF8.GetString(bytes))) : bytes);

    [TestMethod]
    public async Task APackageCannotReachOutsideTheLibrary()
    {
        On("a");
        await MakeService();
        var good = await Export("playlist", "Morning");
        On("b");
        async Task<string> Refused(string file) => (await Assert.ThrowsExactlyAsync<CommandException>(() => PackageImport.OpenAsync(File(file)))).Message;

        System.IO.File.WriteAllText(File("text.cppackage"), "This is no zip file.");
        Assert.Contains("not a package", await Refused("text.cppackage"));
        ChangeText(good, "new.cppackage", "package.json", t => t.Replace("\"Format\":1", "\"Format\":2"));
        Assert.Contains("newer version", await Refused("new.cppackage"));
        // Settings, cameras and credentials of another PC never come in, whatever the file says.
        ChangeText(good, "s1.cppackage", "package.json", t => t.Replace("\"Kind\":\"message\"", "\"Kind\":\"setting\""));
        Assert.Contains("not a package", await Refused("s1.cppackage"));
        Change(good, "s2.cppackage", (name, bytes) => name.EndsWith(".json") ? System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(bytes).Replace("\"Kind\":\"message\"", "\"Kind\":\"setting\"").Replace("\"kind\":\"message\"", "\"kind\":\"setting\"")) : bytes);
        Assert.Contains("does not move", await Refused("s2.cppackage"));
        ChangeText(good, "type.cppackage", "package.json", t => t.Replace("Sky.bmp", "Sky.exe"));
        Assert.Contains("not a package", await Refused("type.cppackage"));

        // A name with a path in it is only a name.
        Change(good, "path.cppackage", (name, bytes) => name.EndsWith(".json") ? System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(bytes).Replace("Sky.bmp", @"..\\..\\..\\Sky.bmp").Replace("\"name\":\"Sky\"", "\"name\":\"..\\\\..\\\\Sky\"").Replace("\"folder\":\"Stills\"", "\"folder\":\"..\\\\..\"")) : bytes);
        var before = Directory.EnumerateFiles(_root, "*", SearchOption.TopDirectoryOnly).Count();
        await (await PackageImport.OpenAsync(File("path.cppackage"))).RunAsync();
        Assert.AreEqual(before, Directory.EnumerateFiles(_root, "*", SearchOption.TopDirectoryOnly).Count());
        Assert.IsTrue(MediaBin.Items.Where(i => i.Content is null).All(i => !i.IsMissing && Path.GetFullPath(i.File).StartsWith(File("b"), StringComparison.OrdinalIgnoreCase)));

        // A file that is longer than it says stops before it fills the disk.
        On("c");
        ChangeText(good, "long.cppackage", "package.json", t => t.Replace("\"Bytes\":58", "\"Bytes\":20"));
        var e = await Assert.ThrowsExactlyAsync<CommandException>(async () => await (await PackageImport.OpenAsync(File("long.cppackage"))).RunAsync());
        Assert.Contains("longer", e.Message);
    }

    [TestMethod]
    public async Task AnItemThatIsWrongStaysOutAndSaysWhy()
    {
        On("a");
        await MakeService();
        var good = await Export("playlist", "Morning");
        // What a newer app can write: a property that this one does not know.
        ChangeText(good, "new.cppackage", "content.json", t => t.Replace("\"Duration\":300", "\"Duration\":300,\"Sound\":\"Bell\""));
        On("b");
        var import = await PackageImport.OpenAsync(File("new.cppackage"));
        Assert.Contains("Sound", import.Items.Single(i => i.Name == "Welcome").Problem);
        Assert.Contains(("timer", "Welcome"), import.Unknown);
        await import.RunAsync();
        Assert.IsFalse(Has("timer", "Welcome"));
        Assert.IsTrue(Has("macro", "Start"));
    }

    /// <summary>The disk can be full when the content is in the app already. Then the page must not say that nothing came.</summary>
    [TestMethod]
    public async Task AnImportThatIsNotSavedYetSaysSo()
    {
        On("a");
        await MakeService();
        var file = await Export("playlist", "Morning");
        On("b");
        var import = await PackageImport.OpenAsync(file);
        using (var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(File("b"), "library.db")};Pooling=False"))
        {
            other.Open();
            void Run(string sql) { using var q = other.CreateCommand(); q.CommandText = sql; q.ExecuteNonQuery(); }
            Run("CREATE TRIGGER full BEFORE INSERT ON Documents BEGIN SELECT RAISE(ABORT, 'disk full'); END");
            Assert.AreEqual("not-saved", (await Assert.ThrowsExactlyAsync<CommandException>(() => import.RunAsync())).Code);
            Assert.IsTrue(import.IsIn);
            Assert.IsTrue(Has("presentation", "Doxology"));
            Run("DROP TRIGGER full");
        }
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        Restart(() => On("b"));
        Assert.IsTrue(Has("playlist", "Morning"));
    }

    /// <summary>
    /// A package is a file from somewhere else. Whatever stands in it, the app opens it or says what is wrong, and never fails in another way.
    /// </summary>
    [TestMethod]
    public async Task ADamagedPackageIsAlwaysRefusedInWords()
    {
        On("a");
        await MakeService();
        var good = await Export("playlist", "Morning", media: false);
        On("b");
        var r = new Random(7);
        int opened = 0, refused = 0;
        for (int n = 0; n < 250; n++)
        {
            int n1 = n;
            Change(good, $"{n}.cppackage", (name, bytes) =>
            {
                if (name != "content.json" && (name != "package.json" || n1 % 5 > 0)) return bytes;
                var root = JsonNode.Parse(bytes)!;
                var spots = new List<(JsonNode In, object At)>();
                void Walk(JsonNode? x)
                {
                    if (x is JsonObject o) foreach (var (k, v) in o) { spots.Add((o, k)); Walk(v); }
                    else if (x is JsonArray a) for (int i = 0; i < a.Count; i++) { spots.Add((a, i)); Walk(a[i]); }
                }
                Walk(root);
                var (at, key) = spots[r.Next(spots.Count)];
                JsonNode? put = r.Next(8) switch { 0 => null, 1 => -1, 2 => 1e300, 3 => "", 4 => new JsonArray(), 5 => new JsonObject(), 6 => new string('x', 5000), _ => "../../x" };
                if (key is string s) at[s] = put; else at[(int)key] = put;
                return System.Text.Encoding.UTF8.GetBytes(root.ToJsonString());
            });
            try { var import = await PackageImport.OpenAsync(File($"{n}.cppackage")); import.Check(); _ = import.Items.Count(i => i.Problem.Length > 0); opened++; }
            catch (CommandException) { refused++; }
            catch (Exception e) { Assert.Fail($"file {n1}: {e}"); }
        }
        Assert.IsGreaterThan(150, opened, "one wrong value is a problem of its item, and not of the package");
        Assert.IsGreaterThan(5, refused);
    }

    [TestMethod]
    public async Task TwoLibrariesWithTheSamplesAgree()
    {
        On("a", samples: true);
        var plan = Plans.All.First(p => !p.IsTemplate);
        var export = new PackageExport(new[] { (Kinds.Of("playlist"), plan.Id.ToString()) });
        await export.WriteAsync(File("a.cppackage"));
        On("b", samples: true);
        var import = await PackageImport.OpenAsync(File("a.cppackage"));
        Assert.IsTrue(import.Items.All(i => i.State == PackageState.Same), string.Join("\n", import.Items.Where(i => i.State != PackageState.Same).Select(i => $"{i.Kind.Key} {i.Name} {i.State} {i.Problem}")));

        // Every kind of the samples goes to an empty library.
        On("a", samples: true);
        export = new PackageExport(Kinds.All.Where(Package.Moves).SelectMany(k => k.List().Select(i => (k, i.Id)).ToList()));
        await export.WriteAsync(File("all.cppackage"));
        On("c");
        import = await PackageImport.OpenAsync(File("all.cppackage"));
        Assert.IsTrue(import.Items.All(i => i.Problem.Length == 0), string.Join("\n", import.Items.Where(i => i.Problem.Length > 0).Select(i => $"{i.Kind.Key} {i.Name}: {i.Problem}")));
        await import.RunAsync();
        Restart(() => On("c"));
        var again = await PackageImport.OpenAsync(File("all.cppackage"));
        Assert.IsFalse(again.Items.Any(i => i.State == PackageState.New), string.Join("\n", again.Items.Where(i => i.State == PackageState.New).Select(i => $"{i.Kind.Key} {i.Name}")));
    }

    [TestMethod]
    public async Task AgentsExportAndImport()
    {
        On("a");
        await MakeService();
        async Task<JsonNode> Run(string command, string[] args, Dictionary<string, string> flags) => await AgentCommands.Run(new(command, args, flags, []));
        var made = await Run("export", ["playlist", "Morning"], new() { ["out"] = File("x.cppackage") });
        Assert.AreEqual("Morning", made["items"]![0]!["name"]!.ToString());
        Assert.AreEqual("invalid", (await Assert.ThrowsExactlyAsync<CommandException>(() => Run("export", ["setting", "audio"], new() { ["out"] = File("y.cppackage") }))).Code);
        Assert.AreEqual("usage", (await Assert.ThrowsExactlyAsync<CommandException>(() => Run("export", ["playlist", "Morning"], new() { ["out"] = File("y.txt") }))).Code);
        On("b");
        var dry = await Run("import", [File("x.cppackage")], new() { ["dry-run"] = "true" });
        Assert.IsFalse(Has("presentation", "Doxology"));
        var done = await Run("import", [File("x.cppackage")], []);
        Assert.IsTrue(Has("presentation", "Doxology"));
        Assert.AreEqual(dry["items"]!.ToJsonString(), done["items"]!.ToJsonString());
        Assert.AreEqual("No Such Font", done["missingFonts"]![0]!.ToString());
        await Run("undo", [], []);
        Assert.IsFalse(Has("presentation", "Doxology"));
    }

    // ---- Fonts ----

    /// <summary>A library whose song uses a font that the library has as two files, and another font that may not be copied.</summary>
    async Task MakeFonts()
    {
        On("a");
        await Apply("""{"kind":"style","name":"Warm words","content":{"Use":"Text","Text":{"FontFamily":"Cptest Serif","FontSize":90}}}""",
            """{"kind":"style","name":"Cold words","content":{"Use":"Text","Text":{"FontFamily":"No Such Font","FontSize":90}}}""");
        await Apply("""{"kind":"presentation","name":"Doxology","content":{"Kind":"Song","Slides":[{"Group":"Verse 1","Text":"Amen","Objects":[{"Kind":"Text","IsSlideText":true,"X":100,"Y":700,"W":1700,"H":300,"TextStyle":"Warm words"},{"Kind":"Text","Text":"Amen","X":100,"Y":100,"W":1700,"H":300,"TextStyle":"Cold words"}]}]}}""");
        foreach (var style in new[] { "Regular", "Bold" })
        {
            System.IO.File.WriteAllBytes(File("font.ttf"), FontMaker.Make("Cptest Serif", style, weight: style == "Bold" ? 700 : 400));
            Assert.IsNotNull(LibraryFonts.Store!.Add(File("font.ttf")));
        }
        Assert.IsTrue(AppLibrary.SaveNow());
    }

    [TestMethod]
    public async Task AFontGoesAlongAndTheLibraryKeepsIt()
    {
        await MakeFonts();
        var file = await Export("presentation", "Doxology");
        using (var zip = ZipFile.OpenRead(file)) Assert.AreEqual(2, zip.Entries.Count(e => e.FullName.StartsWith("fonts/")));

        On("b");
        var import = await PackageImport.OpenAsync(file);
        CollectionAssert.AreEquivalent(new[] { "Cptest Serif", "No Such Font" }, import.Fonts.ToArray());
        CollectionAssert.AreEqual(new[] { "Cptest Serif" }, import.Installable.ToArray());
        Assert.IsEmpty(LibraryFonts.Store!.All(), "nothing comes before the import");
        await import.RunAsync();
        Assert.IsEmpty(import.FontProblems);
        var font = LibraryFonts.Find("Cptest Serif")!;
        Assert.AreEqual((FontPlace.Stored, 2), (font.Place, font.Files.Count), "the library has it, and nobody installed it");
        Assert.AreEqual(FontPlace.Missing, LibraryFonts.Find("No Such Font")!.Place);

        // It goes on from there, and the same files are not stored again.
        Restart(() => On("b"));
        await Export("presentation", "Doxology", file: "b.cppackage");
        On("a");
        await (await PackageImport.OpenAsync(File("b.cppackage"))).RunAsync();
        Assert.HasCount(2, LibraryFonts.Store!.All());
    }

    [TestMethod]
    public async Task AFontThatTheUserLeavesOutStaysHere()
    {
        await MakeFonts();
        LibraryFonts.LeftOut.Add("cptest serif");
        Restart(() => On("a"));
        Assert.Contains("Cptest Serif", LibraryFonts.LeftOut, "the library remembers it");
        var file = await Export("presentation", "Doxology");
        using (var zip = ZipFile.OpenRead(file)) Assert.IsFalse(zip.Entries.Any(e => e.FullName.StartsWith("fonts/")));
        var answer = await AgentCommands.Run(new("export", ["presentation", "Doxology"], new() { ["out"] = File("c.cppackage") }, []));
        Assert.Contains("Cptest Serif: left out", answer.ToJsonString());

        On("b");
        Assert.IsEmpty(LibraryFonts.LeftOut, "another library has its own list");
        var import = await PackageImport.OpenAsync(file);
        Assert.IsEmpty(import.Installable);
        await import.RunAsync();
        Assert.IsTrue(Has("presentation", "Doxology"));
    }

    [TestMethod]
    public async Task AFalseFontStaysOutAndTheContentComesIn()
    {
        await MakeFonts();
        var good = await Export("presentation", "Doxology");
        On("empty");
        static string Hash(byte[] data) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data));
        JsonObject Entry(byte[] data, string family = "Cptest Serif", string extension = ".ttf", string? hash = null, long? bytes = null) =>
            new() { ["Families"] = new JsonArray(family), ["Name"] = "Cptest", ["Extension"] = extension, ["Sha256"] = hash ?? Hash(data), ["Bytes"] = bytes ?? data.Length };
        var (font, other, paid, words) = (FontMaker.Make("Cptest Serif"), FontMaker.Make("Cptest Other"), FontMaker.Make("Cptest Serif", mark: 2), "MZ these are words"u8.ToArray());
        var cases = new (string Name, JsonObject Entry, byte[]? Data)[]
        {
            ("no font", Entry(words), words),
            ("damaged", Entry(font[..^60]), font[..^60]),
            ("other content than the hash", Entry(font), other),
            ("another family", Entry(other), other),
            ("no copies allowed", Entry(paid), paid),
            ("longer than it says", Entry(font, bytes: 100), font),
            ("too large", Entry(font, bytes: 1L << 40), font),
            ("not there", Entry(font), null),
            ("a program", Entry(words, extension: ".exe"), words),
            ("a path", Entry(font, hash: "../../../evil"), font),
            ("no family", Entry(font, family: ""), font),
        };
        int n = 0;
        foreach (var c in cases)
        {
            var file = File($"case{n}.cppackage");
            System.IO.File.Copy(good, file);
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Update))
            {
                foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("fonts/")).ToList()) e.Delete();
                var head = zip.GetEntry("package.json")!;
                JsonObject json;
                using (var s = head.Open()) json = JsonNode.Parse(s)!.AsObject();
                json["Fonts"] = new JsonArray(c.Entry);
                head.Delete();
                using (var s = zip.CreateEntry("package.json").Open()) s.Write(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()));
                if (c.Data is { } data) using (var s = zip.CreateEntry($"fonts/{c.Entry["Sha256"]}{c.Entry["Extension"]}").Open()) s.Write(data);
            }
            On($"case{n++}");
            var import = await PackageImport.OpenAsync(file);
            await import.RunAsync();
            Assert.IsTrue(Has("presentation", "Doxology"), c.Name);
            Assert.HasCount(1, import.FontProblems, c.Name);
            Assert.IsEmpty(LibraryFonts.Store!.All(), c.Name);
            Assert.IsFalse(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Any(f => f.EndsWith(".font") || f.Contains("evil")), c.Name);
            Assert.AreEqual(FontPlace.Missing, LibraryFonts.Find("Cptest Serif")!.Place, c.Name);
        }
    }
}
