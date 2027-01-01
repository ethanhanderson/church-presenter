using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.Data.Sqlite;

namespace ChurchPresenter.Tests;

/// <summary>One song with a version for each music group.</summary>
[TestClass, DoNotParallelize]
public sealed class SongVersionTests
{
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(_root));
        Empty();
    }

    /// <summary>A new library has some presentations to try, and a service with them.</summary>
    static void Empty()
    {
        LiveState.Current.RemoveItems(LiveState.Current.Items.ToList());
        foreach (var sample in Library.All.ToList()) Library.Delete(sample);
        UndoStack.Edit.Clear();
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    const string Grace = "Verse 1\nAmazing grace how sweet the sound\nThat saved a wretch like me\n\nVerse 2\nI once was lost but now am found\nWas blind but now I see";
    const string MoreGrace = Grace + "\n\nVerse 3\nThrough many dangers toils and snares\nI have already come";
    const string Tie = "Verse 1\nBlest be the tie that binds\nOur hearts in Christian love";

    static Guid Folder(string name) => (Library.FoldersOf(FolderKind.Presentations).FirstOrDefault(f => f.Name == name) ?? Library.AddFolder(FolderKind.Presentations, name)).Id;

    static LibraryEntry Add(string title, string words, string folder, SongInfo? info = null)
    {
        var song = SongEdit.FromText(title, ItemKind.Song, words, headings: true, start: new(IsPlain: true))!;
        song.Info = info;
        return Library.Add(song, folder.Length > 0 ? Folder(folder) : null);
    }

    static (LibraryEntry Choir, LibraryEntry Band) Joined()
    {
        var (choir, band) = (Add("Amazing Grace", Grace, "Choir"), Add("Amazing Grace", MoreGrace, "Band"));
        SongVersions.Join(choir, band);
        return (choir, band);
    }

    static string Slides(LibraryEntry e) => string.Join("\n", Library.Open(e).Slides.Select(s => ContentJson.Write(s)));
    static string Songs(string query) => string.Join(", ", LibrarySearch.FindSongs(query).Select(h => $"{h.Entry.Title}/{h.Entry.Folder}"));
    static ServiceItem InService(LibraryEntry e) { var item = Library.ForService(e.Id, e.Title); LiveState.Current.AddItem(item, LiveState.Current.LastSection, LiveState.Current.LastSection.Count); return item; }
    static string Service => string.Join(", ", LiveState.Current.Items.Where(i => i.IsSong).Select(i => Library.Find(i.Id)!.Folder));

    // ---- Which songs are one ----

    [TestMethod]
    public void TheWordsDecideAndNotTheTitle()
    {
        var (a, b) = (Add("Amazing Grace", Grace, "Choir"), Add("AMAZING  grace!", MoreGrace, "Band"));
        var other = Add("Amazing Grace", Tie, "Youth");
        var named = Add("Grace that saved", Grace, "Youth");
        Assert.AreEqual((true, false, false), (SongVersions.AreOne(a, b), SongVersions.AreOne(a, other), SongVersions.AreOne(a, named)));
        Assert.AreEqual(1, SongVersions.Agreement(a, b), "all of the shorter one");
        var group = SongVersions.SureGroups().Single();
        CollectionAssert.AreEquivalent(new[] { a, b }, group);
        var likely = SongVersions.Likely();
        Assert.AreEqual((1, 2), (likely.Count(p => p.IsSure), likely.Count(p => !p.IsSure && p.SameTitle)));
        Assert.AreEqual(2, likely.Count(p => !p.SameTitle), "the same words with another title");
    }

    // ---- Join and split ----

    [TestMethod]
    public void AJoinChangesNoSlideAndIsOneUndoStep()
    {
        var (a, b) = (Add("Amazing Grace", Grace, "Choir", new() { Author = "John Newton" }), Add("Grace Modern", MoreGrace, "Band", new() { Number = "22025", Author = "J. Newton" }));
        var before = (Slides(a), Slides(b));
        SongVersions.Join(a, b);
        Assert.AreEqual(before, (Slides(a), Slides(b)));
        Assert.AreEqual(("Amazing Grace", "Amazing Grace"), (a.Title, b.Title));
        Assert.AreEqual(("Choir", "Band · Grace Modern"), (SongVersions.Label(a), SongVersions.Label(b)), "the old title is not lost");
        Assert.AreEqual(("John Newton", "22025", "J. Newton", "22025"), (Library.Open(a).Info!.Author, Library.Open(a).Info!.Number, Library.Open(b).Info!.Author, Library.Open(b).Info!.Number), "only blanks are filled");
        Assert.AreEqual(2, SongVersions.Of(b).Count);

        UndoStack.Edit.Undo();
        Assert.AreEqual(("Grace Modern", 1, ""), (b.Title, SongVersions.Of(b).Count, Library.Open(a).Info!.Number));
        UndoStack.Edit.Redo();
        Assert.IsTrue(AppLibrary.SaveNow());
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        b = Library.Find(b.Id)!;
        Assert.AreEqual((2, "Band · Grace Modern"), (SongVersions.Of(b).Count, SongVersions.Label(b)));
        Assert.AreEqual(before.Item2, Slides(b));
    }

    [TestMethod]
    public void ASplitAndANewVersionCanBeUndone()
    {
        var (choir, band) = Joined();
        SongVersions.Split(band);
        Assert.AreEqual((1, 1, "Amazing Grace"), (SongVersions.Of(choir).Count, SongVersions.Of(band).Count, band.Title));
        UndoStack.Edit.Undo();
        Assert.AreEqual(2, SongVersions.Of(choir).Count);

        var tie = Add("The Tie", Tie, "Choir");
        var made = SongVersions.Make(tie, Folder("Band"));
        Assert.AreEqual(("The Tie", "Band", 2), (made.Title, made.Folder, SongVersions.Of(tie).Count));
        Library.Open(made).Slides[0].Text = "Other words";
        Assert.AreNotEqual("Other words", Library.Open(tie).Slides[0].Text, "an edit of one version stays there");
        UndoStack.Edit.Undo();
        Assert.AreEqual((1, null), (SongVersions.Of(tie).Count, tie.Song));
        UndoStack.Edit.Redo();
        Assert.AreEqual(2, SongVersions.Of(tie).Count);
    }

    [TestMethod]
    public void ARenameAndTheDetailsReachEachVersion()
    {
        var (choir, band) = Joined();
        Library.Rename(band, "Grace");
        Assert.AreEqual(("Grace", "Grace"), (choir.Title, Library.Open(choir).Title));
        SongVersions.SetInfo(Library.Open(choir), new() { Author = "John Newton" });
        Assert.AreEqual("John Newton", Library.Open(band).Info!.Author);
        UndoStack.Edit.Undo();
        Assert.IsNull(Library.Open(band).Info);
        Assert.AreEqual(null, Library.Open(Library.Duplicate(band)).Song, "a copy is a song of its own");
    }

    [TestMethod]
    public void TwoVersionsOfOneFolderHaveTwoLabels()
    {
        var (choir, _) = Joined();
        var second = SongVersions.Make(choir, Folder("Choir"));
        CollectionAssert.AreEquivalent(new[] { "Choir", "Choir 2" }, new[] { SongVersions.Label(choir), SongVersions.Label(second) });
        SongVersions.Name(second, "Easter");
        Assert.AreEqual(("Choir", "Choir · Easter"), (SongVersions.Label(choir), SongVersions.Label(second)));
    }

    // ---- Find and add ----

    [TestMethod]
    public void ASearchHasOneRowForEachSong()
    {
        var (choir, band) = Joined();
        Assert.AreEqual("Amazing Grace/Choir", Songs("amazing"), "nothing says which, so the first folder in the list");
        Assert.AreEqual("Amazing Grace/Band", Songs("amazing band"));
        Assert.AreEqual("Amazing Grace/Band", Songs("dangers toils"), "only this version has the words");
        InService(Add("The Tie", Tie, "Band"));
        Assert.AreEqual("Amazing Grace/Band", Songs("amazing"), "the group of the other songs");
        SongVersions.UseFolder(Plans.Current, choir.FolderId);
        Assert.AreEqual("Amazing Grace/Choir", Songs("amazing"), "the group that the operator chose");
        Assert.AreEqual(2, LibrarySearch.Find("amazing").Count, "every version");
        Add("Amazed", Tie, "Youth");
        Add("Amazing Love", Tie, "Choir");
        Assert.AreEqual("Amazing Grace/Choir, Amazing Love/Choir, Amazed/Youth", Songs("amaz"), "the group of the service comes first");
        CollectionAssert.AreEqual(new[] { "Choir", "Band" }, SongVersions.Groups().Select(f => f.Name).ToList(), "Youth has no version of a song");
        Assert.IsTrue(SongVersions.Of(choir).Contains(band));
    }

    [TestMethod]
    public void AServiceChangesTheVersionOfASongInItsPlace()
    {
        var (choir, band) = Joined();
        foreach (var e in new[] { choir, band }) Library.Open(e).Arrangements.Add(new() { Name = "Short", Order = { "Verse 1" } });
        var item = InService(choir);
        item.Arrangement = "Short";
        InService(Add("The Tie", Tie, "Choir"));
        int steps = LiveState.Current.Items.Count();
        LiveState.Current.TakeItem(item);

        var next = LiveState.Current.ChangeVersion(item, band)!;
        Assert.AreEqual(("Band, Choir", "Short"), (Service, next.Arrangement));
        Assert.AreEqual(steps, LiveState.Current.Items.Count());
        Assert.AreSame(item, LiveState.Current.LiveSlide!.Item, "the screens keep the old one until the next slide");
        UndoStack.Edit.Undo();
        Assert.AreEqual("Choir, Choir", Service);
        Assert.IsNull(LiveState.Current.ChangeVersion(item, choir));
    }

    [TestMethod]
    public void TheMusicGroupOfAServiceChoosesTheVersions()
    {
        var (choir, band) = Joined();
        InService(choir);
        InService(Add("The Tie", Tie, "Choir"));
        var plan = Plans.Current;
        Assert.AreEqual(1, SongVersions.CountFor(plan, Folder("Band")));
        Assert.AreEqual(1, SongVersions.UseFolder(plan, Folder("Band")));
        Assert.AreEqual(("Band, Choir", "Band"), (Service, plan.SongFolderName), "a song without a version there stays");
        UndoStack.Edit.Undo();
        Assert.AreEqual(("Choir, Choir", ""), (Service, plan.SongFolderName));
        UndoStack.Edit.Redo();
        Assert.IsTrue(AppLibrary.SaveNow());
        var copy = Plans.Create("Next", plan.Date.AddDays(7), plan);
        Assert.AreEqual(1, SongVersions.UseFolder(copy, Folder("Choir")), "a service that is not open");
        Assert.AreEqual(choir.Id, copy.Sections.SelectMany(s => s.Items).First(i => i.Title == "Amazing Grace").Presentation);
        Assert.AreEqual("Band, Choir", Service);
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("Band", Plans.Current.SongFolderName);
    }

    [TestMethod]
    public void DeletingOneVersionKeepsTheOthers()
    {
        var (choir, band) = Joined();
        Library.Delete(band);
        Assert.AreEqual((1, 1), (Library.All.Count, SongVersions.Of(choir).Count));
        Library.Rename(choir, "Grace");
        Library.PutBack(band);
        Assert.AreEqual(("Grace", 2), (band.Title, SongVersions.Of(choir).Count), "it comes back with the title of the song");
        Library.Delete(SongVersions.Of(choir));
        Assert.AreEqual(0, Library.All.Count);
    }

    // ---- Agents and packages ----

    static async Task<JsonNode> Ask(string command, params string[] args) =>
        await AgentCommands.Run(new(command, args.Where(a => !a.StartsWith("--")).ToArray(), args.Where(a => a.StartsWith("--")).Select(a => a[2..].Split('=')).ToDictionary(a => a[0], a => a.Length > 1 ? a[1] : "true"), []));

    [TestMethod]
    public async Task AnAgentJoinsSplitsAndMakesVersions()
    {
        var (a, b) = (Add("Amazing Grace", Grace, "Choir"), Add("Amazing Grace", MoreGrace, "Band"));
        Add("Amazing Grace", Tie, "Youth");
        var list = await Ask("versions");
        Assert.AreEqual((0, 3), (list["songs"]!.AsArray().Count, list["maybeOneSong"]!.AsArray().Count));
        await Ask("versions", "join", "--all", "--dry-run");
        Assert.AreEqual(0, (await Ask("versions", "join", "--all", Library.Find(a.Id)!.Folder))["items"]!.AsArray().Count, "one folder has one version of the song");
        Assert.IsNull(a.Song);
        Assert.AreEqual(2, (await Ask("versions", "join", "--all"))["items"]!.AsArray().Count);
        Assert.AreEqual(2, SongVersions.Of(a).Count);
        await Ask("undo");
        Assert.IsNull(a.Song);
        await Ask("versions", "join", a.Id.ToString(), b.Id.ToString());
        await Ask("versions", "split", a.Id.ToString());
        Assert.IsNull(a.Song);
        await Ask("versions", "new", a.Id.ToString(), "--folder=Band");
        Assert.AreEqual(2, SongVersions.Of(a).Count);

        var one = (JsonObject)await Ask("get", "presentation", a.Id.ToString());
        one["name"] = "Grace";
        one["content"]!["VersionName"] = "Old";
        await AgentCommands.Run(new("apply", [], [], [("a", one.ToJsonString())]));
        Assert.IsTrue(SongVersions.Of(a).All(e => e.Title == "Grace"), "one title");
        var wrong = new JsonObject { ["kind"] = "presentation", ["name"] = "Other", ["content"] = new JsonObject { ["Kind"] = "Song", ["Song"] = a.Song.ToString(), ["Slides"] = new JsonArray(new JsonObject { ["Group"] = "Verse 1", ["Text"] = "A" }) } };
        StringAssert.Contains((await Assert.ThrowsExactlyAsync<CommandException>(() => AgentCommands.Run(new("apply", [], [], [("a", wrong.ToJsonString())])))).Message, "one title");
        wrong["name"] = "Grace";
        await AgentCommands.Run(new("apply", [], [], [("a", wrong.ToJsonString())]));
        Assert.AreEqual(3, SongVersions.Of(a).Count);
    }

    [TestMethod]
    public async Task APackageBringsTheVersionsAndTheMusicGroup()
    {
        var (choir, band) = Joined();
        InService(choir);
        SongVersions.UseFolder(Plans.Current, choir.FolderId);
        Assert.IsTrue(AppLibrary.SaveNow());
        var file = Path.Combine(_root, "songs.cppackage");
        await new PackageExport([(Kinds.Presentation, choir.Id.ToString()), (Kinds.Presentation, band.Id.ToString()), (Kinds.Of("playlist"), Plans.Current.Id.ToString())]).WriteAsync(file);
        AppLibrary.Close();
        SqliteConnection.ClearAllPools();
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        AppLibrary.Open(new LibraryPaths(_root));
        Empty();
        var import = await PackageImport.OpenAsync(file);
        Assert.AreEqual("", string.Join(" ", import.Items.Select(i => i.Problem).Where(p => p.Length > 0)));
        await import.RunAsync();
        var mine = Library.Find(choir.Id)!;
        CollectionAssert.AreEquivalent(new[] { "Choir", "Band" }, SongVersions.Of(mine).Select(SongVersions.Label).ToArray());
        Assert.IsTrue(Plans.All.Any(p => p.SongFolderName == "Choir"));
        Assert.IsTrue((await PackageImport.OpenAsync(file)).Items.Where(i => i.Kind == Kinds.Presentation).All(i => i.State == PackageState.Same));

        // The same package as copies: they get other titles, so they are songs of their own.
        SongVersions.Split(mine);
        Library.Open(mine).Slides[0].Text = "Mine";
        import = await PackageImport.OpenAsync(file);
        foreach (var i in import.Items.Where(i => i.Choices.Contains(PackageChoice.Both) && i.Kind == Kinds.Presentation)) i.Choice = PackageChoice.Both;
        import.Check();
        await import.RunAsync();
        Assert.IsTrue(Library.All.Where(e => e.Title != "Amazing Grace").All(e => e.Song is null));
    }
}
