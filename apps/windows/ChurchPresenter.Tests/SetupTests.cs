using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>The first start of a new library, what the Settings page finds wrong before a service, and how the search finds a setting.</summary>
[TestClass, DoNotParallelize]
public sealed class SetupTests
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
        Displays.Set([]);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---- The first start ----

    void Again(bool samples = false)
    {
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root), samples);
        Assert.AreEqual("", AppLibrary.Problem);
    }

    void StartEmpty()
    {
        AppLibrary.Close();
        _root = Path.Combine(_root, "empty");
        Again();
    }

    static Display Screen(string id, int number) => new(id, $"Panel {id}", number, new(1920 * number, 0, 1920, 1080), number == 1);

    [TestMethod]
    public void ANewLibraryIsEmptyAndWaitsForTheSetup()
    {
        Assert.IsFalse(Setup.IsWaiting, "a library that gets the samples at once asks nothing");
        StartEmpty();
        Assert.IsTrue(Setup.IsWaiting && Setup.OffersSamples);
        Assert.IsEmpty(Library.All);
        Assert.IsEmpty(MediaBin.Items.Where(i => i.Kind is MediaKind.Video or MediaKind.Image));
        Assert.IsEmpty(Live.Macros);
        Assert.IsEmpty(Live.Items);
        Assert.IsTrue(ThemeCatalog.All.Count == 2 && GroupCatalog.All.Count > 0 && StageLayout.All.Count > 0 && LookPresets.All.Count > 0 && Live.ClearGroups.Count > 0);
        Assert.AreEqual("Worship", ThemeCatalog.ForNew?.Name);
        Assert.IsEmpty(SetupChecks.Find([], []));
        Again();
        Assert.IsTrue(Setup.IsWaiting, "a stop in the middle of the setup brings it back");
        Setup.IsWaiting = false;
        Again();
        Assert.IsFalse(Setup.IsWaiting);
        Assert.AreEqual(1, Plans.All.Count);
    }

    [TestMethod]
    public async Task TheSamplesJoinWhatIsThere()
    {
        var songs = Library.All.Select(e => e.Title).ToList();
        var (media, services) = (MediaBin.Items.Count, Plans.All.Count);
        StartEmpty();
        Live.Timers.Add(new ShowTimer { Name = "Sermon", Kind = TimerKind.Countdown, Duration = 60 });
        ThemeCatalog.All.Remove(ThemeCatalog.All.First(t => t.Name == "Clean"));
        await AppLibrary.AddSamplesAsync();
        CollectionAssert.AreEqual(songs, Library.All.Select(e => e.Title).ToList());
        Assert.AreEqual((media, services), (MediaBin.Items.Count, Plans.All.Count), "the empty service of the start is gone");
        Assert.AreEqual("Sunday 9:00", Live.ServiceName);
        Assert.IsNotEmpty(Live.Slides);
        Assert.AreEqual(60, Live.Timers.Single(t => t.Name == "Sermon").Duration);
        Assert.AreEqual("", Library.All.First(e => e.Title == "Doxology").Theme, "its theme is deleted");
        Assert.IsFalse(Setup.OffersSamples);
        Assert.IsEmpty(SetupChecks.Find([], []));
        Again();
        Assert.AreEqual(songs.Count, Library.All.Count);
        Assert.AreEqual("Sunday 9:00", Live.ServiceName);
    }

    [TestMethod]
    public async Task AServiceOfTheUserStaysBesideTheSamples()
    {
        StartEmpty();
        Live.AddItem(SongEdit.FromText("Our song", ItemKind.Song, "Praise God", false)!, Live.Service[0]);
        await AppLibrary.AddSamplesAsync();
        Assert.IsTrue(Plans.All.Any(p => p.Name == "New service" && p.Sections.Any(s => s.Items.Any(i => i.Title == "Our song"))));
    }

    [TestMethod]
    public void TheSetupGivesEachDisplayAScreen()
    {
        Display a = Screen("a", 1), b = Screen("b", 2), c = Screen("c", 3);
        Displays.Set([a, b, c]);
        Assert.AreEqual("", string.Concat(Setup.Suggest(Displays.All, "a").Values), "a later visit proposes nothing");
        Setup.IsWaiting = true;
        var first = Setup.Suggest(Displays.All, "a");
        Assert.AreEqual(("", "main", "stage"), (first["a"], first["b"], first["c"]));
        Assert.AreEqual("", Setup.Suggest([a], "a")["a"]);
        var main = Live.FindScreen("main")!;
        var lobby = Live.FindScreen("lobby")!;
        var window = new ScreenOutput(Guid.NewGuid(), OutputKind.Window);
        var away = new ScreenOutput(Guid.NewGuid(), OutputKind.Display, "gone", "Old projector");
        Live.SetOutputs(main, new[] { window, away });
        main.IsEnabled = false;
        Setup.Connect(first);
        CollectionAssert.AreEqual(new[] { "", "gone", "b" }, main.Outputs.Select(o => o.Display).ToArray());
        Assert.IsTrue(main.IsEnabled);
        // The second time it shows what is set, and a display that moves leaves its first screen.
        var then = Setup.Suggest(Displays.All, "a");
        Assert.AreEqual(("", "main", "stage"), (then["a"], then["b"], then["c"]));
        var kept = main.Outputs[^1];
        then["c"] = "lobby";
        Setup.Connect(then);
        Assert.AreSame(kept, main.Outputs[^1]);
        Assert.AreEqual("c", lobby.Outputs.Single().Display);
        Assert.IsTrue(lobby.IsEnabled);
        Assert.IsEmpty(Live.FindScreen("stage")!.Outputs);
    }

    [TestMethod]
    public void NewPresentationsStartWithTheChosenTheme()
    {
        Assert.AreEqual("", SongEdit.FromText("A", ItemKind.Song, "Praise God", false)!.Theme, "no theme is chosen");
        var (worship, clean) = (ThemeCatalog.All.First(t => t.Name == "Worship"), ThemeCatalog.All.First(t => t.Name == "Clean"));
        ThemeCatalog.SetForNew(worship);
        var song = SongEdit.FromText("B", ItemKind.Song, "Praise God", false)!;
        Assert.AreEqual(("Worship", 96.0), (song.Theme, song.Slides[0].Objects.First(o => o.IsSlideText).FontSize));
        var verse = Live.AddScripture("John 3:16", "KJV", Verses());
        Assert.AreEqual(("Worship", 56.0), (verse.Theme, verse.Slides[0].Objects.First(o => o.IsSlideText).FontSize));
        ThemeCatalog.SetForNew(clean);
        Assert.AreSame(clean, ThemeCatalog.All.Single(t => t.ForNew));
        Assert.IsFalse(ContentLists.Duplicate(clean).ForNew);
        UndoStack.Edit.Undo();
        Assert.AreSame(clean, ThemeCatalog.ForNew, "only the copy is gone");
        UndoStack.Edit.Undo();
        Assert.AreSame(worship, ThemeCatalog.ForNew);
        AppLibrary.SaveNow();
        Again();
        Assert.AreEqual("Worship", ThemeCatalog.ForNew?.Name);
        ThemeCatalog.SetForNew(null);
        Assert.IsNull(ThemeCatalog.ForNew);
    }

    // ---- What needs attention ----

    static IList<Verse> Verses() { Scripture.Match("John 3:16", out var verses); return verses; }

    static List<SetupProblem> Of(SetupArea area) => SetupChecks.Find([], []).Where(p => p.Area == area).ToList();

    [TestMethod]
    public void ANewLibraryNeedsNoAttention()
    {
        var found = SetupChecks.Find([], []);
        Assert.IsEmpty(found, string.Join("|", found.Select(p => $"{p.Text}: {p.Detail}")));
    }

    [TestMethod]
    public void AMissingFileSaysWhetherTheServiceNeedsIt()
    {
        var files = MediaBin.Items.Where(i => i is { Kind: MediaKind.Video or MediaKind.Image, IsMissing: false }).Take(2).ToList();
        foreach (var i in Live.Items.ToList()) Live.RemoveItem(i);
        files[0].IsMissing = true;
        var one = Of(SetupArea.Library).Single();
        Assert.AreEqual($"The file of {files[0].Name} is missing", one.Text);
        StringAssert.Contains(one.Detail, "does not play it");
        Live.AddItem(LiveState.CueItem("Cue", [new CueStep { Source = files[1].Name }]), Live.Service[0]);
        files[1].IsMissing = true;
        var two = Of(SetupArea.Library).Single();
        Assert.AreEqual(("2 media files are missing", $"{Live.ServiceName} plays {files[1].Name}."), (two.Text, two.Detail));
    }

    [TestMethod]
    public void ADisplayACameraAndAStreamThatAreNotThere()
    {
        var camera = new VideoInput { Name = "Left camera", DeviceName = "Cam Link" };
        var sound = new AudioInput { Name = "Pulpit" };
        VideoInputs.All.Add(camera);
        AudioInputs.All.Add(sound);
        Captures.All.Add(new CapturePreset { Name = "Sunday stream", To = CaptureTo.Stream });
        Assert.IsEmpty(SetupChecks.Find(null, null).Where(p => p.Area is SetupArea.Inputs or SetupArea.Audio), "the devices are not listed yet");
        var left = Of(SetupArea.Inputs).Single();
        Assert.AreEqual(("Cam Link is not connected", "The video input Left camera needs it.", (object)camera), (left.Text, left.Detail, left.Item));
        Assert.AreEqual("Pulpit has no device", Of(SetupArea.Audio).Single().Text);
        Assert.AreEqual("Sunday stream cannot start", Of(SetupArea.Captures).Single().Text);
        Assert.IsEmpty(SetupChecks.Find([new VideoDevice("x", "Cam Link 4K")], null).Where(p => p.Area == SetupArea.Inputs));
        Assert.IsEmpty(Of(SetupArea.Screens));
    }

    [TestMethod]
    public void TheRowOfAStepSaysThatItDoesNothing()
    {
        var step = new RunMacroStep { Macro = "Nobody" };
        var row = Pages.Macros.StepRow.For(step);
        row.Warn();
        Assert.AreEqual("This step does nothing: there is no macro Nobody.", row.Warning);
        StringAssert.EndsWith(row.RowName, ", does nothing");
        Live.Macros.Add(new Macro { Name = "Nobody" });
        row.Warn();
        Assert.AreEqual("", row.Warning, "the macro is there now");
    }

    [TestMethod]
    public void AMacroThatCannotRunAndAKeyWithTwoUses()
    {
        var m = new Macro { Name = "Broken" };
        m.Steps.Add(new StageMessageStep { Text = "x" });
        m.Steps.Add(new IfStep { Condition = "on(" });
        m.Steps.Add(new EndStep());
        Live.Macros.Add(m);
        var found = Of(SetupArea.Macros).Single();
        Assert.AreEqual(("Broken has a step that cannot run", (object)m), (found.Text, found.Item));
        Assert.AreEqual(1, found.Step, "the page opens at this step");
        StringAssert.StartsWith(found.Detail, "Step 2: ");
        m.Steps[1].IsEnabled = false;
        Assert.IsEmpty(Of(SetupArea.Macros), "a step that is off does not run");
        m.Steps.Clear();
        m.Steps.Add(new RunMacroStep { Macro = "Nobody" });
        StringAssert.Contains(Of(SetupArea.Macros).Single().Detail, "there is no macro Nobody");
        m.Steps[0] = new CueStep { Source = "Nothing" };
        StringAssert.Contains(Of(SetupArea.Macros).Single().Detail, "Nothing has no file");
        m.Steps.Clear();
        m.Steps.Add(new RepeatStep());
        Assert.AreEqual("Broken cannot run as a whole", Of(SetupArea.Macros).Single().Text);
        m.Steps.Clear();

        var other = new Macro { Name = "Other", Shortcut = "Ctrl+Shift+F11" };
        m.Shortcut = "Ctrl+Shift+F11";
        Live.Macros.Add(other);
        var key = Of(SetupArea.Shortcuts).Single();
        Assert.AreEqual("Ctrl+Shift+F11 has two uses", key.Text);
        StringAssert.Contains(key.Detail, "Other");
    }

    [TestMethod]
    public void AStepThatNamesADeletedThingIsFound()
    {
        var m = new Macro { Name = "Old names" };
        Live.Macros.Add(m);
        void Finds(MacroStep step, string? why)
        {
            m.Steps.Clear();
            m.Steps.Add(step);
            ContentNames.Sync();
            var found = Of(SetupArea.Macros).ToList();
            if (why is null) Assert.IsEmpty(found, string.Join("|", found.Select(f => f.Detail))); else StringAssert.Contains(found.Single().Detail, why);
        }
        Finds(new TimerStep { Timer = Live.Timers[0].Name }, null);
        Finds(new TimerStep { Timer = "Old timer" }, "there is no timer Old timer");
        Finds(new LookStep { Look = "Old look" }, "there is no look Old look");
        Finds(new LookStep { Screen = "old-screen", Look = LookCatalog.All[0].Name }, "its screen is deleted");
        Finds(new ClearGroupStep { Group = "Old group" }, "there is no clear group Old group");
        Finds(new ScriptStep { Code = "show(\"Old message\")" }, "there is no message Old message");
        var song = Live.Items.First(i => i.IsSong);
        Finds(new ScriptStep { Code = $"goto(\"{song.Title}\", \"{GroupCatalog.All[0].Name}\")" }, null);
        Finds(new ScriptStep { Code = "layer(\"color\", \"#000000\")" }, null);
        // A deleted item keeps its name for an undo, and it is still gone.
        var message = new ShowMessage { Name = "Nursery" };
        Live.Messages.Add(message);
        Finds(new MessageStep { Message = message.Name }, null);
        Live.Messages.Remove(message);
        Finds(new MessageStep { Message = message.Name }, "there is no message");
        m.Steps.Clear();
        song.Slides[0].Actions.Add(new PropStep { Prop = "Old prop" });
        var action = Of(SetupArea.Service).Single();
        Assert.AreEqual((song.Title + " has an action that does nothing", (object)song), (action.Text, action.Item));
    }

    [TestMethod]
    public async Task TheListTellsOnlyOfAChange()
    {
        int told = 0;
        void Told() => told++;
        await SetupChecks.LookAsync();
        SetupChecks.Changed += Told;
        try
        {
            await SetupChecks.LookAsync();
            Assert.AreEqual(0, told);
            Live.Macros.Add(new Macro { Name = "Broken", Steps = { new RunMacroStep { Macro = "Nobody" } } });
            await SetupChecks.LookAsync();
            await SetupChecks.LookAsync();
            Assert.AreEqual((1, 1), (told, SetupChecks.Found.Count));
            Live.Macros.RemoveAt(Live.Macros.Count - 1);
            await SetupChecks.LookAsync();
            Assert.AreEqual((2, 0), (told, SetupChecks.Found.Count));
        }
        finally { SetupChecks.Changed -= Told; }
    }

    [TestMethod]
    public void TheSearchFindsASettingByItsNameAndByOtherWords()
    {
        static string[] Hits(string text) => SettingsNav.Places.Where(p => p.Fits(text) is not null).OrderBy(p => p.Fits(text)).Select(p => p.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "Audio" }, Hits("micro"));
        CollectionAssert.AreEqual(new[] { "Library" }, Hits("Backup"));
        Assert.AreEqual("Video inputs", Hits("cam")[0]);
        Assert.AreEqual("Stage layouts", Hits("stage")[0]);
        Assert.IsEmpty(Hits("zz"));
        Assert.IsNull(SettingsNav.Places[0].Fits("di"), "two letters find names only");
        foreach (var page in SettingsNav.Places.Select(p => p.Page).Distinct()) Assert.IsTrue(SettingsNav.RelatedTo(page).All(r => r.Page != page), page.Name);
    }
}
