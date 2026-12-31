using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>
/// The library as the pages use it: the same calls as the buttons make, a save, and a new start. The app has one library
/// and one show, so these tests run one at a time.
/// </summary>
[TestClass, DoNotParallelize]
public sealed class AppLibraryTests
{
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { } // A still can be in use for a moment; the temp folder is cleaned anyway.
    }

    /// <summary>Six runs each time. For a long search, set CP_SEEDS to a range, for example 100-160.</summary>
    static IEnumerable<object[]> Seeds
    {
        get
        {
            var range = (Environment.GetEnvironmentVariable("CP_SEEDS") ?? "1-6").Split('-').Select(int.Parse).ToArray();
            return Enumerable.Range(range[0], range[1] - range[0] + 1).Select(n => new object[] { n });
        }
    }

    static LiveState Live => LiveState.Current;

    void Restart()
    {
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.IsEmpty(AppLibrary.Unreadable);
    }

    /// <summary>All that the user can see of the library, as text by item.</summary>
    static SortedDictionary<string, string> Shown()
    {
        ContentNames.Sync();
        AppLibrary.ReadCurrentPlan();
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int n = 0;
        foreach (var e in Library.All) Library.Open(e);
        // An item that is in no list and in no service is garbage, and the next start removes it.
        foreach (var x in AppLibrary.Loaded().OfType<IContent>().Where(x => x is not ServiceItem || Library.Find(x.Id) is not null || Live.Items.Any(i => i.Id == x.Id))) all[$"{x.GetType().Name} {x.Id}"] = $"{ContentJson.Write(x)} means {string.Join(", ", ContentLinks.Pack(x).Links.Select(l => $"{l.Kind} {l.Name}={l.Id}"))}";
        foreach (var kind in AppLibrary.Loaded().OfType<IContent>().GroupBy(x => x.GetType())) all[$"order {kind.Key.Name}"] = kind.Key == typeof(ServiceItem) ? "" : string.Join(" ", kind.Select(x => x.Id));
        foreach (var e in Library.All) { all[$"entry {e.Id}"] = $"{e.Title}|{e.FolderId}"; }
        foreach (var f in Library.Folders) all[$"folder {f.Id}"] = $"{f.Kind}|{f.Name}|{f.Order}";
        foreach (var i in MediaBin.Items) all[$"cue {i.Id}"] = $"{++n}|{i.Name}|{i.FolderId}|{i.IsMissing}";
        all["service"] = string.Join(" ", Live.Service.Select(s => $"[{s.Name}: {string.Join(", ", s.Select(i => $"{i.Id} {i.Arrangement}"))}]"));
        return all;
    }

    static void Same(SortedDictionary<string, string> before, SortedDictionary<string, string> after, string when)
    {
        foreach (var k in before.Keys.Union(after.Keys))
            Assert.AreEqual(before.GetValueOrDefault(k, "(not there)"), after.GetValueOrDefault(k, "(not there)"), $"{when}: {k}");
    }

    /// <summary>The reference rows are the links in the stored content, no more and no less.</summary>
    static void ReferencesAgree(string when)
    {
        var rows = AppLibrary.Store!.Read(db => db.Documents.ToList());
        var refs = AppLibrary.Store.Read(db => db.References.ToList()).ToLookup(r => r.DocumentId);
        foreach (var d in rows)
        {
            Assert.AreNotEqual("", d.Json, $"{when}: {d.Kind} {d.Name} {d.Id} deleted {d.DeletedAt} listed {d.InLibrary}");
            using var json = System.Text.Json.JsonDocument.Parse(d.Json);
            var links = json.RootElement.TryGetProperty("Links", out var l) ? l.EnumerateArray().Select(x => $"{x.GetProperty("Kind")} {x.GetProperty("Id")}").Distinct().Order().ToList() : [];
            var stored = refs[d.Id].Select(r => $"{r.TargetKind} {r.TargetId}").Distinct().Order().ToList();
            // A service names its items by id, not by a link.
            if (d.Kind == ContentKind.Playlist)
                links = json.RootElement.GetProperty("Content").GetProperty("Sections").EnumerateArray().SelectMany(s => s.GetProperty("Items").EnumerateArray()).Select(i => $"Presentation {i.GetProperty("Presentation")}").Distinct().Order().ToList();
            CollectionAssert.AreEqual(links, stored, $"{when}: {d.Kind} {d.Name}");
        }
    }

    /// <summary>A library that nobody changes is not written: a second look finds nothing to save.</summary>
    [TestMethod]
    public void NothingIsSavedTwice()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        var at = AppLibrary.Store!.Read(db => db.Documents.ToDictionary(d => d.Id, d => d.ModifiedAt));
        for (int i = 0; i < 3; i++) Assert.IsTrue(AppLibrary.SaveNow());
        Restart();
        Assert.IsTrue(AppLibrary.SaveNow());
        foreach (var d in AppLibrary.Store!.Read(db => db.Documents.ToList()).Where(d => at.ContainsKey(d.Id))) Assert.AreEqual(at[d.Id], d.ModifiedAt, d.Name);
    }

    /// <summary>
    /// What is not on screen counts as deleted, so a save in the middle of a load would delete the rest of the library. Each
    /// event that a load raises can lead to a save; here every one of them does.
    /// </summary>
    [TestMethod]
    public void ASaveDuringALoadChangesNothing()
    {
        var other = Plans.Create("Another service", DateTime.Today.AddDays(3), Plans.Current);
        Assert.IsTrue(AppLibrary.SaveNow());
        var backup = AppLibrary.Store!.Backup();
        var before = Shown();
        int asked = 0;
        void Save() { asked++; AppLibrary.SaveNow(); AppLibrary.Tick(); }
        void SaveOn(object? s, EventArgs e) => Save();
        MediaBin.Changed += Save; Library.Changed += Save; Trash.Changed += Save; Live.OutputChanged += Save;
        Live.Timers.CollectionChanged += SaveOn; Live.Playlists.CollectionChanged += SaveOn; ThemeCatalog.All.CollectionChanged += SaveOn;
        try
        {
            AppLibrary.Restore(backup);
            Same(before, Shown(), "restore");
            Live.Load(LiveState.Scenarios[1]);
            Live.Load(LiveState.Scenarios[0]);
            Same(before, Shown(), "after a scenario");
            var home = Plans.Current;
            Live.OpenPlan(Plans.All.Single(p => p.Id == other.Id));
            Assert.AreEqual(other.Items, Plans.Current.Items);
            Live.OpenPlan(home);
            Same(before, Shown(), "after another service");
        }
        finally
        {
            MediaBin.Changed -= Save; Library.Changed -= Save; Trash.Changed -= Save; Live.OutputChanged -= Save;
            Live.Timers.CollectionChanged -= SaveOn; Live.Playlists.CollectionChanged -= SaveOn; ThemeCatalog.All.CollectionChanged -= SaveOn;
        }
        Assert.IsGreaterThan(10, asked);
        Restart();
        Same(before, Shown(), "restart");
    }

    /// <summary>A save that the disk refuses says so, and the work is saved when the disk takes it again.</summary>
    [TestMethod]
    public void ARefusedSaveIsSaidAndTriedAgain()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_root, "library.db")}");
        other.Open();
        void Run(string sql) { using var q = other.CreateCommand(); q.CommandText = sql; q.ExecuteNonQuery(); }
        Run("CREATE TRIGGER full BEFORE UPDATE ON Documents BEGIN SELECT RAISE(ABORT, 'disk full'); END");
        Library.Rename(Library.All[0], "Kept through a full disk");
        Assert.IsFalse(AppLibrary.SaveNow());
        Assert.Contains("disk full", AppLibrary.SaveError);
        Assert.IsFalse(AppLibrary.SaveNow(), "the second try must not think that it is saved");
        Run("DROP TRIGGER full");
        Assert.IsTrue(AppLibrary.SaveNow());
        Assert.AreEqual("", AppLibrary.SaveError);
        Restart();
        Assert.IsTrue(Library.All.Any(e => e.Title == "Kept through a full disk"));
    }

    /// <summary>A newer version of the app can add a kind of content. This one shows none of it, and must not delete it.</summary>
    [TestMethod]
    public void AKindOfANewerVersionStays()
    {
        var id = Guid.CreateVersion7();
        AppLibrary.Store!.Write(db => { db.Documents.Add(new() { Id = id, Kind = (ContentKind)97, Name = "From later", Json = "{\"New\":1}", CreatedAt = DateTime.UtcNow, ModifiedAt = DateTime.UtcNow }); });
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("From later", AppLibrary.Unreadable.Single().Name);
        Library.Rename(Library.All[0], "A change");
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        var row = AppLibrary.Store!.Read(db => db.Documents.Single(d => d.Id == id));
        Assert.IsNull(row.DeletedAt);
        Assert.AreEqual("{\"New\":1}", row.Json);
    }

    /// <summary>With many open presentations, the save of each second looks at some of them. An edit of any one is saved all the same.</summary>
    [TestMethod]
    public void AnEditOfOneOfManyOpenItemsIsSaved()
    {
        var made = Enumerable.Range(1, 90).Select(n => Library.Add(new ServiceItem { Title = $"Song {n}", Slides = { new Slide() } })).ToList();
        foreach (var e in made) Library.Open(e);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        for (int i = 0; i < 3; i++) AppLibrary.Tick();
        bool Has(LibraryEntry e, string text) => AppLibrary.Store!.Read(db => db.Documents.Single(d => d.Id == e.Id).Json.Contains(text));
        // A step of the undo list is saved with the next tick, and a change that nothing announces a little later.
        var slide = Library.Open(made[77]).Slides[0];
        UndoStack.Edit.Do("Edit", () => slide.Text = "Grace", () => slide.Text = "");
        AppLibrary.Tick();
        Assert.IsTrue(TickUntil(() => Has(made[77], "Grace")));
        Library.Open(made[88]).Slides[0].Text = "Mercy";
        Assert.IsTrue(TickUntil(() => Has(made[88], "Mercy")));
    }

    [TestMethod]
    public void NumbersInTitlesCount()
    {
        foreach (var t in new[] { "Zz Psalm 10", "zz psalm 2", "Zz Psalm 1" }) Library.Add(new ServiceItem { Title = t, Slides = { new Slide() } });
        string[] Order() => Library.All.Select(e => e.Title).Where(t => t.StartsWith("zz", StringComparison.OrdinalIgnoreCase)).ToArray();
        var wanted = new[] { "Zz Psalm 1", "zz psalm 2", "Zz Psalm 10" };
        CollectionAssert.AreEqual(wanted, Order());
        Restart();
        CollectionAssert.AreEqual(wanted, Order());
        CollectionAssert.AreEqual(Library.All.Select(e => e.Title).Order(Library.ByName).ToList(), Library.All.Select(e => e.Title).ToList());
    }

    /// <summary>The timer of the window saves by itself, also after a save failed.</summary>
    [TestMethod]
    public void TheTimerTriesARefusedSaveAgain()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        using (var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_root, "library.db")};Pooling=False"))
        {
            other.Open();
            void Run(string sql) { using var q = other.CreateCommand(); q.CommandText = sql; q.ExecuteNonQuery(); }
            Run("CREATE TRIGGER full BEFORE UPDATE ON Documents BEGIN SELECT RAISE(ABORT, 'disk full'); END");
            Library.Rename(Library.All[0], "Saved by the timer");
            Assert.IsTrue(TickUntil(() => AppLibrary.SaveError.Length > 0));
            Run("DROP TRIGGER full");
        }
        Assert.IsTrue(TickUntil(() => AppLibrary.SaveError.Length == 0));
        Assert.IsTrue(AppLibrary.Store!.Read(db => db.Documents.Any(d => d.Name == "Saved by the timer")));
    }

    static bool TickUntil(Func<bool> done)
    {
        for (int n = 0; n < 100 && !done(); n++) { AppLibrary.Tick(); Thread.Sleep(100); }
        return done();
    }

    static void DeletedDaysAgo(Guid id, int days) => AppLibrary.Store!.Write(db =>
    {
        foreach (var d in db.Documents.Where(d => d.Id == id)) d.DeletedAt = DateTime.UtcNow.AddDays(-days);
        foreach (var c in db.Cues.Where(c => c.Id == id)) c.DeletedAt = DateTime.UtcNow.AddDays(-days);
    });

    /// <summary>The 30 days: what is used stays, what nobody uses goes, also when it only uses itself or another deleted item.</summary>
    [TestMethod]
    public void DeletedItemsGoAfterThirtyDays()
    {
        Macro New(string name, string runs) { var m = new Macro { Name = name }; m.Steps.Add(new RunMacroStep { Macro = runs }); Live.Macros.Add(m); return m; }
        var self = New("Self", "Self");
        var (one, two) = (New("One", "Two"), New("Two", "One"));
        var used = New("Used", "Used");
        var user = New("User", "Used");
        var recent = New("Recent", "Recent");
        var theme = ThemeCatalog.All.First(t => AppLibrary.UsedBy(t.Id).Count > 0);
        var cue = MediaBin.Duplicate(MediaBin.Items[0]);
        var usedCue = MediaBin.Items.First(i => MediaBin.UsedBy(i).Count > 0);
        Assert.IsTrue(AppLibrary.SaveNow());
        foreach (var m in new[] { self, one, two, used, recent }) Live.Macros.Remove(m);
        ContentLists.Delete(theme);
        MediaBin.Delete([cue, usedCue]);
        Assert.IsTrue(AppLibrary.SaveNow());
        foreach (var id in new[] { self.Id, one.Id, two.Id, used.Id, theme.Id, cue.Id, usedCue.Id }) DeletedDaysAgo(id, 31);
        DeletedDaysAgo(recent.Id, 29);
        Restart();
        var left = AppLibrary.RecentlyDeleted().Select(d => d.Id).ToHashSet();
        foreach (var id in new[] { used.Id, recent.Id, theme.Id, usedCue.Id }) Assert.Contains(id, left);
        foreach (var id in new[] { self.Id, one.Id, two.Id, cue.Id }) Assert.DoesNotContain(id, left);
        Assert.IsTrue(Live.Macros.Any(m => m.Id == user.Id));
        Assert.IsEmpty(AppLibrary.Media!.Missing());
    }

    /// <summary>When the backup is in place, the pages show it, whatever happens to a media file.</summary>
    [TestMethod]
    public void ARestoreWithALockedFileShowsTheBackup()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        var backup = AppLibrary.Store!.Backup();
        var (id, was) = (Library.All[0].Id, Library.All[0].Title);
        Library.Rename(Library.All[0], "Renamed after the backup");
        MediaBin.Rename(MediaBin.Items.First(i => !i.IsAudio), "Moved after the backup");
        var file = MediaBin.Items.First(i => i.Name == "Moved after the backup").File;
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) AppLibrary.Restore(backup);
        Assert.AreEqual(was, Library.Find(id)!.Title);
        Restart();
        Assert.AreEqual(was, Library.Find(id)!.Title);
        Assert.IsEmpty(AppLibrary.Media!.Missing());
    }

    [TestMethod]
    public void ALockedFileDoesNotStopTheStart()
    {
        var file = MediaBin.Items.First(i => !i.IsAudio).File;
        var moved = Path.Combine(_root, "Media", "by hand" + Path.GetExtension(file));
        AppLibrary.Close();
        File.Move(file, moved);
        using (new FileStream(moved, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.HasCount(1, AppLibrary.Media!.Missing());
        Restart();
        Assert.IsEmpty(AppLibrary.Media!.Missing());
    }

    [TestMethod]
    public void ARefusedBackupIsSaidUntilOneWorks()
    {
        AppLibrary.Close();
        var folder = Path.Combine(_root, "Backups");
        Directory.Delete(folder, true);
        File.WriteAllText(folder, "");
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreNotEqual("", AppLibrary.BackupError);
        for (int n = 0; n < 3; n++) { AppLibrary.SaveNow(); AppLibrary.Tick(); }
        Assert.AreNotEqual("", AppLibrary.BackupError);
        File.Delete(folder);
        Restart();
        Assert.AreEqual("", AppLibrary.BackupError);
    }

    [TestMethod]
    public void BackupsGoToASecondFolderToo()
    {
        var disk = Path.Combine(_root, "other disk");
        string[] Copies() => Directory.Exists(disk) ? Directory.GetFiles(disk, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)).Order().ToArray() : [];
        void Tick() { for (int n = 0; n < 3; n++) { AppLibrary.SaveNow(); AppLibrary.Tick(); } }
        AppLibrary.SetBackupFolder(disk);
        Tick();
        Assert.AreEqual("The second backup was not made", AppLibrary.BackupErrorTitle);
        StringAssert.Contains(AppLibrary.BackupError, "is not there now");
        Directory.CreateDirectory(disk);
        AppLibrary.BackUpNow();
        Assert.AreEqual("", AppLibrary.BackupError);
        Assert.AreEqual(Path.GetFileName(AppLibrary.Store!.Backups()[0].File), Copies().Single());
        Restart();
        Assert.AreEqual(disk, AppLibrary.BackupFolder);
        for (int n = 0; n < 12; n++) AppLibrary.BackUpNow();
        Assert.HasCount(10, Copies());
        // The copy brings the library back, and any other file is refused.
        var copy = Directory.GetFiles(disk, "*.db", SearchOption.AllDirectories).Order().Last();
        var name = Live.Items.First().Title;
        Live.RenameItem(Live.Items.First(), "Changed since");
        AppLibrary.Restore(copy);
        Assert.AreEqual(name, Live.Items.First().Title);
        var strange = Path.Combine(_root, "strange.db");
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={strange}")) { c.Open(); using var q = c.CreateCommand(); q.CommandText = "CREATE TABLE T(x)"; q.ExecuteNonQuery(); }
        Assert.ThrowsExactly<InvalidDataException>(() => AppLibrary.Restore(strange));
        Assert.AreEqual(name, Live.Items.First().Title);
        AppLibrary.SetBackupFolder("");
        Restart();
        Assert.AreEqual("", AppLibrary.BackupFolder);
    }

    /// <summary>Recently deleted brings an item back, and then Ctrl+Z must not add it a second time.</summary>
    [TestMethod]
    public void AnItemComesBackOnce()
    {
        var theme = ThemeCatalog.All.First(t => ContentLists.Kept(t).Length == 0);
        var song = Library.All[0];
        ContentLists.Delete(theme);
        Library.Delete(song);
        foreach (var d in AppLibrary.RecentlyDeleted()) AppLibrary.RestoreDeleted(d);
        while (Trash.Undo() is not null) { }
        Assert.HasCount(1, ThemeCatalog.All.Where(t => t.Id == theme.Id).ToList());
        Assert.HasCount(1, Library.All.Where(e => e.Id == song.Id).ToList());
    }

    /// <summary>An undo brings back content from before a rename. Its names must be the names of now.</summary>
    [TestMethod]
    public void AnUndoFollowsARenameMadeMeanwhile()
    {
        var timer = Live.Timers[0];
        var message = new ShowMessage { Name = "Starts soon", Template = $"We start in {{timer:{timer.Name}}}" };
        Live.Messages.Add(message);
        var theme = ThemeCatalog.All[0];
        var item = Live.Items.First(i => i.Theme.StartsWith(theme.Name + "/", StringComparison.Ordinal));
        var slide = item.Theme[(theme.Name.Length + 1)..];
        Assert.IsTrue(AppLibrary.SaveNow());
        ThemeCatalog.ApplyTo(item, ThemeCatalog.All[1], ThemeCatalog.All[1].Slides[0]);
        Live.Messages.Remove(message);
        Trash.Push("messages", message.Name, () => Live.Messages.Add(message), message.Id);

        timer.Name = "Renamed timer";
        theme.Name = "Renamed theme"; // As another PC or an agent does it: no step of its own.
        Assert.IsTrue(AppLibrary.SaveNow());
        Trash.Undo();
        Assert.AreEqual("We start in {timer:Renamed timer}", message.Template);
        UndoStack.Edit.Undo();
        Assert.AreEqual("Renamed theme/" + slide, item.Theme);
    }

    /// <summary>A macro name on its way from one to another is empty, or the name of another macro, for a moment.</summary>
    [TestMethod]
    public void HalfTypedNamesChangeNothing()
    {
        var (long_, short_) = (new Macro { Name = "Camera 12" }, new Macro { Name = "Camera 1" });
        var runs = new Macro { Name = "Runs" };
        var step = new RunMacroStep { Macro = "Camera 12" };
        runs.Steps.Add(step);
        runs.Steps.Add(new ScriptStep { Code = "run(\"Camera 12\")" });
        foreach (var m in new[] { long_, short_, runs }) Live.Macros.Add(m);
        Assert.IsTrue(AppLibrary.SaveNow());
        MacroCommands.BeginName(long_);
        foreach (var typed in new[] { "Camera 1", "", "W", "Wide" }) { long_.Name = typed; Assert.IsTrue(AppLibrary.SaveNow()); Assert.AreEqual("Camera 12", step.Macro); }
        MacroCommands.EndName();
        Assert.AreEqual("Wide", step.Macro);
        Assert.AreEqual("run(\"Wide\")", ((ScriptStep)runs.Steps[1]).Code);

        MacroCommands.BeginName(long_);
        long_.Name = "";
        MacroCommands.EndName();
        Assert.AreEqual("Wide", long_.Name, "a macro always has a name");

        // The app stops while the name box is empty.
        MacroCommands.BeginName(long_);
        long_.Name = "";
        Assert.IsTrue(AppLibrary.SaveNow());
        MacroCommands.EndName("Wide");
        AppLibrary.Store!.Write(db => { var d = db.Documents.Single(d => d.Id == long_.Id); d.Name = ""; d.Json = d.Json.Replace("\"Name\":\"Wide\"", "\"Name\":\"\""); });
        AppLibrary.Store.Dispose(); // No last save.
        AppLibrary.Open(new LibraryPaths(_root));
        var again = Live.Macros.Single(m => m.Id == long_.Id);
        Assert.AreNotEqual("", again.Name);
        Assert.AreEqual(again.Name, ((RunMacroStep)Live.Macros.Single(m => m.Id == runs.Id).Steps[0]).Macro);
    }

    /// <summary>A song takes the name of a deleted one that a playlist still has a loop choice for.</summary>
    [TestMethod]
    public void ASongCanTakeTheNameOfADeletedOne()
    {
        var songs = MediaBin.Items.Where(i => i.IsAudio).Take(2).ToList();
        var (old, name) = (songs[0], songs[0].Name);
        var list = Live.Playlists[0];
        foreach (var s in songs) if (!list.Tracks.Contains(s.Name)) list.Tracks.Add(s.Name);
        list.SetLoops(songs[0].Name, false);
        list.SetLoops(songs[1].Name, true);
        MediaBin.Delete([old]);
        MediaBin.Rename(MediaBin.Items.Single(i => i.Id == songs[1].Id), name);
        Assert.IsTrue(AppLibrary.SaveNow());
        Assert.IsTrue(list.Loops(name));
        Restart();
        Assert.IsTrue(Live.Playlists.Single(p => p.Id == list.Id).Loops(name));
    }

    /// <summary>The slide of the service before stays up until another slide is taken, and never comes back after that.</summary>
    [TestMethod]
    public void AnOldServiceDoesNotComeBackOnTheScreens()
    {
        Live.TakeSlide(0);
        var first = Live.LiveSlide;
        var next = Plans.Create("Next", DateTime.Today.AddDays(9), null);
        next.Sections = [new("Service", [.. Library.All.Where(e => e.Id != first!.Item.Id).Take(3).Select(e => new PlanEntry(e.Id, e.Title))])];
        Live.OpenPlan(next);
        var opened = Live.History[0];
        Assert.AreSame(first, Live.LiveSlide);
        Live.TakeSlide(1);
        Assert.AreNotSame(first, Live.LiveSlide);
        var item = Live.LiveItem!;
        Live.Service.First(s => s.Contains(item)).Remove(item);
        Live.RebuildSlides();
        Assert.IsNull(Live.LiveSlide, "nothing is left of the live item, so the slide layer is empty");
        Assert.AreSame(first, opened.After.Carried, "the history can still go back to that moment");
    }

    /// <summary>A choice made in a design sample is not the user's.</summary>
    [TestMethod]
    public void ASampleLeavesNoTransition()
    {
        var before = TransitionSettings.All.ToDictionary();
        Live.Load(LiveState.Scenarios[1]);
        TransitionSettings.Restore(new Dictionary<string, TransitionSetting> { ["Slides"] = new(0, "Push", 3) });
        Live.Load(LiveState.Scenarios[0]);
        CollectionAssert.AreEquivalent(before, TransitionSettings.All.ToDictionary());
    }

    [TestMethod]
    public void ACopyStartsWithTheArrangementOfTheLibrary()
    {
        var item = Live.Items.First(i => i.IsSong && i.Arrangements.Count > 1);
        var marked = item.MarkedArrangement!.Name;
        item.Arrangement = item.Arrangements.First(a => a.Name != marked).Name;
        Assert.AreEqual(marked, Library.Open(Library.Duplicate(Library.Find(item.Id)!)).Arrangement);
    }

    /// <summary>Whatever happens in a demo, the library on the disk stays as it was.</summary>
    [TestMethod]
    public void ADemoWritesNothing()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        string OnDisk() => string.Join("\n", AppLibrary.Store!.Read(db => db.Documents.OrderBy(d => d.Id).Select(d => d.Id + d.Name + d.Json + d.DeletedAt + d.ModifiedAt).ToList())
            .Concat(AppLibrary.Store.Read(db => db.Settings.OrderBy(s => s.Key).Select(s => s.Key + s.Json).ToList())).Concat(AppLibrary.Store.Read(db => db.Cues.OrderBy(c => c.Id).Select(c => c.Name + c.FolderId).ToList())));
        var before = OnDisk();
        foreach (var scenario in LiveState.Scenarios.Skip(1))
        {
            Live.Load(scenario);
            Library.Rename(Library.All[0], "Demo only");
            foreach (var t in ThemeCatalog.All.ToList()) ContentLists.Delete(t);
            Live.Timers.Clear();
            Live.Screens[0].IsEnabled = !Live.Screens[0].IsEnabled;
            AppLibrary.SaveNow();
            AppLibrary.Tick();
            Assert.IsFalse(MediaBin.CanChange);
            Assert.AreEqual(before, OnDisk(), scenario);
        }
    }

    static LibraryEntry NotLoaded() => Library.All.First(e => !Library.IsLoaded(e.Id) && e.Theme.Length > 0);

    /// <summary>Content that was not in memory during a rename has the new name when it opens, also after a restart.</summary>
    [TestMethod]
    public void ARenameReachesContentThatIsNotLoaded()
    {
        // Two songs with one theme, neither of them loaded: one opens now and one after a restart.
        var pair = Library.All.Where(e => !Library.IsLoaded(e.Id) && e.Theme.Length > 0).GroupBy(e => e.Theme.Split('/')[0]).First(g => g.Count() > 1).ToList();
        var song = pair[0];
        var theme = ThemeCatalog.All.First(t => song.Theme.StartsWith(t.Name + "/", StringComparison.Ordinal));
        ContentLists.Rename(theme, "Evening");
        var wanted = "Evening/" + song.Theme[(song.Theme.IndexOf('/') + 1)..];
        Assert.AreEqual(wanted, song.Theme, "the list");
        Assert.AreEqual(wanted, Library.Open(song).Theme, "opened at once");
        Assert.IsFalse(Library.IsLoaded(pair[1].Id));
        Restart();
        Assert.StartsWith("Evening/", Library.Open(pair[1].Id, "").Theme, "opened after a restart");
    }

    /// <summary>A rename is on the disk up to a second later. What opens in that second must not bring the old name back.</summary>
    [TestMethod]
    public void ARenameStaysWhenTheSongOpensAtOnce()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        var song = NotLoaded();
        Library.Rename(song, "New name");
        Assert.AreEqual("New name", Library.Open(song).Title);
        Restart();
        Assert.AreEqual("New name", Library.Find(song.Id)!.Title);
        Assert.AreEqual("New name", Library.Open(song.Id, "").Title);
    }

    /// <summary>A picture put on a slide is a use of the media item: a rename reaches it, and the delete question names the song.</summary>
    [TestMethod]
    public void APictureOnASlideIsAUseOfTheMediaItem()
    {
        var cue = MediaBin.Items.First(i => i.Kind == MediaKind.Image);
        var entry = Library.All.First(e => e.Kind == ItemKind.Song && !AppLibrary.UsedBy(cue.Id).Contains(e.Title));
        var picture = new CanvasObject { Kind = CanvasKind.Media, Name = cue.Name, MediaFile = cue.Name };
        var words = new CanvasObject { Kind = CanvasKind.Text, Name = "Filled", TextFills = new[] { new FillUse(FillKind.Picture) { Name = cue.Name } } };
        Library.Open(entry).Slides[0].Objects.Add(picture);
        Library.Open(entry).Slides[0].Objects.Add(words);
        AppLibrary.SaveNow();
        Assert.Contains(entry.Title, AppLibrary.UsedBy(cue.Id));

        MediaBin.Rename(cue, "A new name");
        AppLibrary.SaveNow();
        Assert.AreEqual("A new name", picture.MediaFile);
        Assert.AreEqual("A new name", words.TextFills[0].Name);
        Restart();
        Assert.AreEqual("A new name", Library.Open(Library.Find(entry.Id)!).Slides[0].Objects.Single(o => o.Name == "Filled").TextFills[0].Name);
        Assert.AreEqual("A new name", Library.Open(Library.Find(entry.Id)!).Slides[0].Objects.Single(o => o.Kind == CanvasKind.Media).MediaFile);
        Assert.Contains(entry.Title, AppLibrary.UsedBy(cue.Id));
    }

    /// <summary>The Edit page closes the tab of an item that is deleted, because an edit there would be lost. Undo makes it open again.</summary>
    [TestMethod]
    public void ADeletedItemHasNoTab()
    {
        var song = Library.All.First(e => e.Kind == ItemKind.Song && Live.Items.All(i => i.Id != e.Id));
        object[] targets = [Library.Open(song), ThemeCatalog.All[^1], PropCatalog.All[^1], StageLayout.All[^1]];
        foreach (var t in targets) Pages.Edit.EditSession.Open(t);
        Library.Delete(song);
        foreach (var t in targets.Skip(1)) ContentLists.Delete((IContent)t);
        Pages.Edit.EditSession.Prune();
        Assert.IsFalse(Pages.Edit.EditSession.Documents.Any(d => targets.Contains(d.Target)));
    }

    /// <summary>A deleted folder leaves its songs, loaded or not, and undo puts all of them back in it.</summary>
    [TestMethod]
    public void AFolderComesBackWithItsSongs()
    {
        var folder = Library.AddFolder(FolderKind.Presentations, "Hymns of praise");
        var songs = new[] { NotLoaded(), Library.All.First(e => Live.Items.Any(i => i.Id == e.Id)) };
        foreach (var s in songs) Library.MoveTo(s, folder.Id);
        Assert.IsTrue(AppLibrary.SaveNow());
        Library.DeleteFolder(folder);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        Trash.Undo();
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        Restart();
        foreach (var s in songs) Assert.AreEqual(folder.Id, Library.Find(s.Id)!.FolderId, s.Title);
        Library.DeleteFolder(Library.Folders.Single(f => f.Id == folder.Id));
        Restart();
        foreach (var s in songs) Assert.IsNull(Library.Find(s.Id)!.FolderId, s.Title);
    }

    /// <summary>A screen that draws a slide does not edit it.</summary>
    [TestMethod]
    public void DrawingASlideIsNoEdit()
    {
        Assert.IsTrue(AppLibrary.SaveNow());
        var at = AppLibrary.Store!.Read(db => db.Documents.ToDictionary(d => d.Id, d => d.ModifiedAt));
        foreach (var s in Live.Items.SelectMany(i => i.Slides)) Assert.IsNotEmpty(s.Objects);
        Assert.IsTrue(AppLibrary.SaveNow());
        foreach (var d in AppLibrary.Store.Read(db => db.Documents.ToList())) Assert.AreEqual(at[d.Id], d.ModifiedAt, d.Name);

        var slide = Live.Items.SelectMany(i => i.Slides).First();
        slide.Objects[0].X += 10;
        Assert.IsTrue(AppLibrary.SaveNow());
        Restart();
        Assert.AreEqual(slide.Objects[0].X, Live.Items.SelectMany(i => i.Slides).First(s => s.Id == slide.Id).Objects[0].X);
    }

    /// <summary>
    /// Any row of things that an operator does is there after a restart, as it was, and every name in
    /// the content still means the same item.
    /// </summary>
    [TestMethod, DynamicData(nameof(Seeds))]
    public void WhatTheOperatorDidIsThereAfterARestart(int seed)
    {
        var r = new Random(seed);
        var log = new List<string>();
        T Pick<T>(IEnumerable<T> from) { var list = from.ToList(); return list[r.Next(list.Count)]; }
        string Name() => Pick(new[] { "Evening", "evening", "A / B: c?", "Zoë 日本語", "Clouds loop", "Song", "x", "Full", "Service countdown" }) + (r.Next(2) == 0 ? "" : " " + r.Next(9));
        IContent Any() => Pick(AppLibrary.Loaded().OfType<IContent>().Where(x => x is Theme or PropItem or StageLayout or Look or AudioPlaylist or SlideGroup or SlideTag or SavedStyle));
        CanvasObject? Words() => Live.Items.Where(i => i.Slides.Count > 0).ToList() is { Count: > 0 } with && Pick(Pick(with).Slides).Objects.FirstOrDefault(o => o.Kind == CanvasKind.Text) is { } words ? words : null;

        for (int round = 0; round < 6; round++)
        {
            for (int step = 0; step < 12; step++)
            {
                int what = r.Next(38);
                log.Add($"{round}.{step}: {what}");
                switch (what)
                {
                    case 0: ContentLists.Rename(Any(), Name()); break;
                    case 1: ContentLists.Duplicate(Any()); break;
                    case 2: if (Any() is var x && ContentLists.Kept(x).Length == 0) ContentLists.Delete(x); break;
                    case 3 or 4: Trash.Undo(); break;
                    case 5: Library.Rename(Pick(Library.All), Name()); break;
                    case 6: Library.Duplicate(Pick(Library.All)); break;
                    case 7: Library.Delete(Pick(Library.All)); break;
                    case 8: Library.AddFolder(Pick(Enum.GetValues<FolderKind>()), Name()); break;
                    case 9: if (Library.Folders.Count > 0) Library.RenameFolder(Pick(Library.Folders), Name()); break;
                    case 10: if (Library.Folders.Count > 0) Library.DeleteFolder(Pick(Library.Folders)); break;
                    case 11: if (Library.FoldersOf(FolderKind.Presentations).ToList() is { Count: > 0 } folders) Library.MoveTo(Pick(Library.All), Pick(folders).Id); break;
                    case 12: Live.AddToService(Pick(Library.All)); break;
                    case 13: if (Live.Items.Any()) { var item = Pick(Live.Items); if (Live.CanRemoveItem(item)) Live.RemoveItem(item); } break;
                    case 14: if (Live.Items.Any()) { var s = Pick(Live.Service); Live.MoveItem(Pick(Live.Items), s, r.Next(s.Count + 1)); } break;
                    case 15: if (Live.Items.Any(i => i.Slides.Count > 0)) Pick(Pick(Live.Items.Where(i => i.Slides.Count > 0)).Slides).Text = Name(); break;
                    case 16: MediaBin.Rename(Pick(MediaBin.Items), Name()); break;
                    case 17: MediaBin.Delete([Pick(MediaBin.Items)]); break;
                    case 18: Plans.Create(Name(), DateTime.Today.AddDays(r.Next(30)), r.Next(2) == 0 ? null : Pick(Plans.All)); break;
                    case 20: MediaBin.Duplicate(Pick(MediaBin.Items)); break;
                    case 21: if (Library.FoldersOf(FolderKind.Media).ToList() is { Count: > 0 } bins) MediaBin.Move([Pick(MediaBin.Items.Where(i => i.Kind != MediaKind.Audio))], r.Next(3) == 0 ? null : Pick(bins).Id); break;
                    case 22: if (AppLibrary.RecentlyDeleted().ToList() is { Count: > 0 } gone) AppLibrary.RestoreDeleted(Pick(gone)); break;
                    case 23: if (AppLibrary.RecentlyDeleted().ToList() is { Count: > 0 } old) { Trash.Clear(); AppLibrary.Purge([Pick(old)]); } break;
                    case 24: // A look at a demo, with changes in it that must not reach the library.
                        Live.Load(LiveState.Scenarios[1]);
                        Library.Rename(Pick(Library.All), "Demo only"); Live.Timers.Clear();
                        Live.Load(LiveState.Scenarios[0]);
                        break;
                    case 25: AppLibrary.Store!.Backup(); break;
                    case 26: if (AppLibrary.Store!.Backups() is { Count: > 0 } backups) { Trash.Clear(); AppLibrary.Restore(Pick(backups).File); } break;
                    case 27: Pick(Live.Timers.Append(new ShowTimer())).Name = Name(); break;
                    case 28: Pick(Live.Messages.Append(new ShowMessage())).Name = Name(); break;
                    case 29:
                        var macro = new Macro { Name = Name() };
                        macro.Steps.Add(new CueStep { Source = Pick(MediaBin.Items).Name });
                        macro.Steps.Add(new PropStep { Prop = Pick(PropCatalog.All).Name, Mode = PropMode.Show });
                        macro.Steps.Add(new GoToStep { Item = Pick(Library.All).Title });
                        Live.Macros.Add(macro);
                        break;
                    case 30: if (Library.All.Any(e => Live.Items.Any(i => i.Id == e.Id))) Live.AddToService(Pick(Library.All.Where(e => Live.Items.Any(i => i.Id == e.Id)))); break;
                    case 31: Plans.SaveAsTemplate(Plans.Current); break;
                    case 32: Pick(GroupCatalog.All.Append(new())).Color = Windows.UI.Color.FromArgb(255, 60, 120, (byte)(80 * r.Next(3))); break;
                    case 33: if (Live.Items.Any(i => i.Slides.Count > 0)) { var slide = Pick(Pick(Live.Items.Where(i => i.Slides.Count > 0)).Slides); SongEdit.SetGroup(slide.Item, slide, Pick(GroupCatalog.All.Select(g => g.Name).Append(Name()))); slide.SlideLabel = Pick(LabelCatalog.All.Select(l => l.Name).Append(Name())); } break;
                    case 34: GroupCatalog.All.Add(new() { Name = Library.FreeName(Name(), GroupCatalog.All.Select(g => g.Name)) }); break;
                    case 35: if (Words() is { } from) SavedStyles.Save(SavedStyles.From(from, SavedStyles.Text, Name()), SavedStyles.Text, [from]); break;
                    case 36: if (SavedStyles.All.Count > 0 && Words() is { } to) { var style = Pick(SavedStyles.All); to.TextStyle = style.Name; SavedStyles.Put(to, SavedStyles.Text, style, _ => false); if (r.Next(3) == 0) to.FontSize = 40 + r.Next(5); } break;
                    case 37: if (SavedStyles.All.Count > 0) { var style = Pick(SavedStyles.All); style.Text = style.Text with { FontSize = 40 + r.Next(5), Italic = r.Next(2) == 0 }; } break;
                    case 19: Live.OpenPlan(Pick(Plans.All.Where(p => !p.IsTemplate))); break;
                }
                if (r.Next(4) == 0) Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
            }
            Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError); // Two places of one song become equal at a save.
            var before = Shown();
            Restart();
            var when = $"seed {seed}\n{string.Join("; ", log)}\n";
            Same(before, Shown(), when);
            ReferencesAgree(when);
        }
    }
}
