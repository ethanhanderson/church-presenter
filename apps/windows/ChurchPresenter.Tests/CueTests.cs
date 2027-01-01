using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>Cues, the headers of a service, and the steps that a cue uses.</summary>
[TestClass, DoNotParallelize]
public sealed class CueTests
{
    static LiveState Live => LiveState.Current;
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        Open();
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }
    void Restart() { AppLibrary.SaveNow(); AppLibrary.Close(); Open(); }

    [TestCleanup]
    public void Stop()
    {
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static ServiceItem Song => Live.Items.First(i => i.IsSong);
    static int At(ServiceItem item) => Live.Slides.FindIndex(s => s.Item == item);

    /// <summary>A cue right after the first song.</summary>
    static ServiceItem CueAfterSong(params MacroStep[] steps)
    {
        var cue = LiveState.CueItem("Test cue", steps);
        var under = Live.Service.First(s => s.Contains(Song));
        Live.AddItem(cue, under);
        Live.MoveItem(cue, under, under.IndexOf(Song) + 1);
        return cue;
    }

    [TestMethod]
    public void ACueLeavesTheLayersThatItDoesNotName()
    {
        var timer = Live.Timers[0];
        var cue = CueAfterSong(new TimerStep { Timer = timer.Name, Op = TimerOp.Restart, Length = 90 }, new StageMessageStep { Text = "Go" });
        int last = At(cue) - 1;
        Live.TakeSlide(last);
        var words = Live.L("slide").Content;
        Live.TakeSlide(Live.TakenIndex + 1, step: true);
        Assert.IsTrue(Live.L("slide").IsOn, "the words stay");
        Assert.AreEqual(words, Live.L("slide").Content);
        Assert.AreEqual((TimerKind.Countdown, 90.0, true), (timer.Kind, timer.Duration, timer.IsRunning));
        Assert.AreEqual("Go", Live.StageMessage);
        Assert.AreEqual(cue, Live.TakenItem, "the cue is the place in the service");
        Assert.AreEqual(last, Live.Snapshot().LiveSlide, "the outputs show the slide before it");
        Live.TakeSlide(Live.TakenIndex + 1, step: true);
        Assert.AreEqual(At(cue) + 1, Live.TakenIndex);
        Live.TakeSlide(Live.TakenIndex - 1, step: true);
        Assert.AreEqual(cue, Live.TakenItem);
        Live.TakeSlide(Live.TakenIndex - 1, step: true);
        Assert.AreEqual(last, Live.TakenIndex);
    }

    [TestMethod]
    public void UndoTakesACueBackAndClearTakesTheWordsOff()
    {
        var cue = CueAfterSong(new ClearStep { Layers = ["slide"] });
        Live.TakeSlide(At(cue) - 1);
        var before = Live.History[0];
        Live.TakeItem(cue);
        Assert.IsFalse(Live.L("slide").IsOn);
        Live.Undo();
        Assert.IsTrue(Live.L("slide").IsOn, "it was a clear, so Ctrl+Z brings the words back");
        Assert.AreEqual(cue, Live.TakenItem);
        Live.Restore(before);
        Assert.AreEqual(Song, Live.TakenItem);
        Assert.AreEqual(-1, Live.Snapshot().Cued);
    }

    [TestMethod]
    public void AnEditOfTheServiceKeepsThePlaceOfTheCue()
    {
        var cue = CueAfterSong(new StageMessageStep { Text = "One" });
        Live.TakeSlide(At(cue) - 1);
        Live.TakeItem(cue);
        Live.MoveItem(Live.Items.Last(), Live.Service[0], 0);
        Assert.AreEqual(cue, Live.TakenItem);
        Assert.AreEqual(At(cue), Live.TakenIndex);
        Assert.IsTrue(Live.L("slide").IsOn);
    }

    [TestMethod]
    public void TheHistoryGoesBackToASlideNotToAPlace()
    {
        var song = Song;
        Live.TakeItem(song);
        var (slide, before) = (Live.LiveSlide, Live.History[0]);
        var other = Live.Items.Last(i => i.HasWords && i != song);
        Live.TakeItem(other);
        Live.MoveItem(other, Live.Service[0], 0);
        Assert.AreEqual(other, Live.LiveItem, "the live slide stays through an edit");
        Assert.AreEqual(slide, before.After.SlideOn("slide"), "the picture of that moment has the same words");
        Live.Restore(before);
        Assert.AreEqual((slide, At(song)), (Live.LiveSlide, Live.TakenIndex));

        // It is not in the service any more: it comes back, and Next goes on after its old place.
        Live.TakeItem(other);
        Live.RemoveItem(song);
        Live.Restore(before);
        Assert.AreEqual((slide, -1), (Live.LiveSlide, Live.TakenIndex));
    }

    [TestMethod]
    public void AnItemToDoKeepsAPlaceAndARealItemTakesIt()
    {
        var song = Song;
        var section = Live.SectionOf(song)!;
        var todo = LiveState.ToDoItem("Special music");
        Live.AddItem(todo, section, section.IndexOf(song) + 1);
        Live.TakeSlide(At(todo) - 1);
        Assert.AreNotEqual(todo, Live.Slides[Live.SlideBeside(1)!.Value].Item, "Next passes it");
        Live.TakeItem(todo);
        Assert.AreEqual(song, Live.TakenItem, "a click on it changes nothing");
        Assert.IsTrue(SetupChecks.Find().Any(p => p.Item == todo), "the Settings page names it");
        Restart();
        var kept = Live.Items.Single(i => i.Title == "Special music");
        Assert.IsTrue(kept.IsToDo && !kept.Slides[0].IsEnabled);

        // The real one takes its place, and one Undo brings the first back.
        section = Live.SectionOf(kept)!;
        int at = section.IndexOf(kept), count = Live.Items.Count();
        var real = LiveState.CueItem("Solo", new ClearStep { Layers = ["slide"] });
        Live.AddItem(real, Live.Service[^1]);
        Live.Replace(kept, real);
        Assert.AreEqual((real, count), (section[at], Live.Items.Count()));
        Assert.IsNull(Live.SectionOf(kept));
        UndoStack.Edit.Undo();
        Assert.AreEqual((kept, count), (section[at], Live.Items.Count()));
        Assert.IsNull(Live.SectionOf(real));
        UndoStack.Edit.Redo();
        Assert.AreEqual((real, count), (section[at], Live.Items.Count()));
    }

    [TestMethod]
    public void TheWordsOfAReplacedItemStayUntilNext()
    {
        var song = Song;
        var section = Live.SectionOf(song)!;
        int at = section.IndexOf(song);
        Live.TakeItem(song);
        var slide = Live.LiveSlide;
        var cue = LiveState.CueItem("Solo", new StageMessageStep { Text = "Go" });
        Live.AddItem(cue, section, 0);
        Live.Replace(song, cue);
        Assert.AreEqual(cue, section[at]);
        Assert.AreEqual(slide, Live.LiveSlide);
        UndoStack.Edit.Undo();
        Assert.AreEqual((song, song, slide), (section[at], Live.TakenItem, Live.LiveSlide));
    }

    [TestMethod]
    public void NextGoesOnWhereTheRemovedItemStood()
    {
        var items = Live.Items.Where(i => i.HasWords).ToList();
        var (gone, after) = (items[^2], Live.Items.SkipWhile(i => i != items[^2]).Skip(1).First());
        Live.TakeItem(gone);
        Live.Clear("slide");
        Live.RemoveItem(gone);
        Assert.AreEqual(after, Live.Slides[Live.SlideBeside(1)!.Value].Item);
        Assert.AreEqual(Live.SlideBeside(1) - 1, Live.SlideBeside(-1));
        // Another edit in between does not lose the place, and an undo brings the item back as the place.
        Live.MoveItem(Live.Items.First(), Live.Service[0], 1);
        Assert.AreEqual(after, Live.Slides[Live.SlideBeside(1)!.Value].Item);
        Trash.Undo("service");
        Assert.AreEqual(gone, Live.TakenItem);
    }

    [TestMethod]
    public void AMessageComesBackAsAMessage()
    {
        var m = Live.Messages[0];
        m.AutoHide = 20;
        Live.ShowMessage(m);
        var up = Live.History[0];
        Live.Clear("msg");
        Assert.IsFalse(m.IsShowing);
        Live.Undo();
        Assert.IsTrue(m.IsShowing, "undo of the clear");
        Live.Tick();
        Assert.AreEqual(19, m.HideLeft);
        Live.HideMessage();
        Live.Restore(up);
        Assert.AreEqual((true, 20.0), (m.IsShowing, m.HideLeft), "the history");
    }

    [TestMethod]
    public void ALayerThatIsGoneStopsNoUndoAndNoStep()
    {
        var layer = Live.AddLayer("Note", LayerKind.Text);
        Live.SetLayer(layer.Key, "Hello");
        Live.TakeItem(Song);
        Live.Clear("slide", layer.Key);
        Live.RemoveLayer(layer.Key);
        Live.Undo();
        Assert.IsTrue(Live.L("slide").IsOn);

        var cue = CueAfterSong(new ClearStep { Layers = [layer.Key, "slide"] }, new StageMessageStep { Text = "After" });
        Live.TakeItem(cue);
        Assert.AreEqual((false, "After"), (Live.L("slide").IsOn, Live.StageMessage));
        // A layer that is off is prepared, and does not come on by itself.
        var next = Live.AddLayer("Next", LayerKind.Text);
        Live.PrepareLayer(next.Key, "Soon");
        Assert.AreEqual((false, "Soon"), (next.IsOn, next.Content));
    }

    [TestMethod]
    public void TimersKeepTheirCountThroughAnEditAndAStall()
    {
        var t = new ShowTimer { Name = "Sermon", Duration = 300 };
        Live.AddTimer(t);
        t.Start();
        Live.Tick(seconds: 60);
        Assert.AreEqual("04:00", t.Text, "a stall costs no time");
        Live.EditTimer(t, new("Message", TimerKind.Countdown, 600, default, 0, false));
        Assert.AreEqual(("Message", "09:00", true), (t.Name, t.Text, t.IsRunning));
        UndoStack.Edit.Undo();
        Assert.AreEqual(("Sermon", "04:00"), (t.Name, t.Text));
        t.AddTime(120);
        Assert.AreEqual("06:00", t.Text);
        t.Reset();
        Assert.AreEqual("05:00", t.Text, "the length itself did not change");
        t.AllowOverrun = false;
        Live.Tick(seconds: 400);
        Assert.IsFalse(t.IsRunning);
        t.AddTime(60);
        Assert.AreEqual(("01:00", true), (t.Text, t.IsRunning));

        var until = new ShowTimer { Name = "Start", Kind = TimerKind.CountdownTo, Target = DateTime.Now.AddMinutes(10).TimeOfDay };
        until.AddTime(-60);
        Assert.AreEqual(540, until.Value(DateTime.Now), 2);
        until.Reset();
        Assert.AreEqual(600, until.Value(DateTime.Now), 2);
        UndoStack.Edit.Undo();
        Assert.IsFalse(Live.Timers.Contains(t));
    }

    [TestMethod]
    public void AnEditOfAMessageUndoesWithWhatWasTyped()
    {
        var m = new ShowMessage { Name = "Child" };
        m.SetTemplate("Child {Number} please");
        Live.AddMessage(m);
        m.Fields[0].Value = "42";
        Live.ShowMessage(m);
        Live.EditMessage(m, "Parents", "Come to the {Place}", 10);
        Assert.AreEqual("Come to the …", Live.L("msg").Content);
        UndoStack.Edit.Undo();
        Assert.AreEqual(("Child", "Child 42 please", 0.0), (m.Name, Live.L("msg").Content, m.AutoHide));
        UndoStack.Edit.Undo();
        Assert.IsFalse(Live.L("msg").IsOn || Live.Messages.Contains(m));
    }

    [TestMethod]
    public void AReferenceNeverBecomesAnotherOne()
    {
        Assert.IsNull(Scripture.Match("Isaiah 9:6", out _));
        Assert.IsNull(Scripture.Match("John 3:99", out _));
        var p = Scripture.Match("jn3:16, 18-19", out var verses)!;
        CollectionAssert.AreEqual(new[] { 16, 18, 19 }, verses.Select(v => v.Number).ToArray());
        Assert.AreEqual("John 3:16, 18–19", Scripture.Reference(p, verses));
        Assert.ThrowsExactly<ArgumentException>(() => Live.AddScripture("Isaiah 9:6", "KJV", verses));
    }

    [TestMethod]
    public void ACuePlaysMediaAndStaysAfterARestart()
    {
        var name = MediaBin.Items.First(i => i is { Kind: MediaKind.Image, IsMissing: false }).Name;
        var cue = CueAfterSong(new CueStep { Source = name }, new ClearGroupStep { Group = Live.ClearGroups[0].Name }, new CueStep { Source = "Not here" });
        Assert.IsTrue(cue.HasMissingFile);
        Assert.IsNotNull(cue.CuePicture);
        Live.EditCue(cue, "Renamed", [new CueStep { Source = name }]);
        Assert.AreEqual("Renamed", cue.Title);
        Assert.IsFalse(cue.HasMissingFile);
        UndoStack.Edit.Undo();
        Assert.AreEqual(("Test cue", 3), (cue.Title, cue.Slides[0].Actions.Count));
        UndoStack.Edit.Redo();
        Restart();
        var again = Live.Items.Single(i => i.Kind == ItemKind.Cue && i.Title == "Renamed");
        Assert.IsInstanceOfType<CueStep>(again.Slides.Single().Actions.Steps.Single());
        Live.TakeItem(again);
        Assert.AreEqual(name, Live.CueOn("media")?.Source);
    }

    /// <summary>Ctrl+Z after songs were added takes the songs away again. It must not put cleared content back on the screens.</summary>
    [TestMethod]
    public void UndoTakesTheNewestThingFirstAndNeverAnOldClear()
    {
        Live.TakeItem(Song);
        Live.ClearAll();
        var before = Live.Items.ToList();
        var first = Live.AddToService(Library.All[0]);
        var second = Live.AddToService(Library.All[0]);
        var psalm = Live.AddScripture("Psalm 23:1", "KJV", [new() { Number = 1, Text = "The LORD is my shepherd; I shall not want." }]);
        CollectionAssert.AreEqual(new[] { first, second, psalm }, Live.Items.Except(before).ToArray());
        Live.UndoLast();
        Assert.IsFalse(Live.Items.Contains(psalm));
        Live.UndoLast();
        Live.UndoLast();
        CollectionAssert.AreEqual(before, Live.Items.ToList());
        for (int i = 0; i < 5; i++) Live.UndoLast();
        Assert.IsFalse(Live.L("slide").IsOn, "edits came after the clear");
        Assert.IsTrue(Live.CanUndo, "the menu can still take the clear back");
        for (int i = 0; i < 3; i++) Live.RedoLast();
        Assert.HasCount(before.Count + 3, Live.Items.ToList());

        Live.TakeItem(Song);
        Live.ClearAll();
        Live.UndoLast();
        Assert.IsTrue(Live.L("slide").IsOn, "a clear that is the last thing comes back");
    }

    [TestMethod]
    public void UndoOfAnItemThatIsLiveKeepsTheScreen()
    {
        var psalm = Live.AddScripture("Psalm 23:1", "KJV", [new() { Number = 1, Text = "The LORD is my shepherd; I shall not want." }]);
        Live.TakeItem(psalm);
        var shown = Live.Snapshot().LiveSlide;
        string words = Live.LiveSlide!.Text;
        Live.UndoLast();
        Assert.IsFalse(Live.Items.Contains(psalm));
        Assert.IsTrue(Live.L("slide").IsOn);
        Assert.AreEqual(words, Live.LiveSlide?.Text);
        Live.RedoLast();
        Assert.IsTrue(Live.Items.Contains(psalm));
        Live.TakeItem(psalm);
        Assert.AreEqual(shown, Live.Snapshot().LiveSlide);
    }

    [TestMethod]
    public void ClearAllByHandStopsTheMacrosThatRun()
    {
        var macro = new Macro { Name = "Slow" };
        macro.Steps.Add(new WaitStep { Seconds = 60 });
        macro.Steps.Add(new StageMessageStep { Text = "Late" });
        Live.Macros.Add(macro);
        Live.TakeItem(Song);
        Live.RunMacro(macro);
        Assert.IsTrue(macro.IsRunning);
        Live.ClearAll();
        Assert.AreEqual((false, false), (macro.IsRunning, Live.L("slide").IsOn));

        var clears = new Macro { Name = "Clears" };
        clears.Steps.Add(new ClearStep { Layers = ["slide"] });
        clears.Steps.Add(new WaitStep { Seconds = 60 });
        Live.Macros.Add(clears);
        Live.RunMacro(clears);
        Assert.IsTrue(clears.IsRunning, "a clear in a macro stops nothing");
        Live.StopMacro(clears);
    }

    [TestMethod]
    public void AMediaCardIsLiveOnlyWhileItsMediaShows()
    {
        var card = Live.AddMedia(MediaBin.Items.First(i => i is { Kind: MediaKind.Image, IsMissing: false }));
        Live.TakeItem(card);
        int at = Live.TakenIndex;
        Assert.AreEqual((true, false), (Live.IsLiveAt(at), Live.IsPlaceAt(at)));
        Live.ClearAll();
        Assert.AreEqual((false, true), (Live.IsLiveAt(at), Live.IsPlaceAt(at)), "it is still the place in the service");
        Assert.IsTrue(Live.CanRemoveItem(card));
    }

    static string Order() => string.Join("|", Live.Service.Select(s => string.Join(",", s.Select(i => i.Title))));

    [TestMethod]
    public void SeveralItemsMoveAsOneStep()
    {
        var end = Live.AddSection("End");
        var made = new[] { "A", "B", "C", "D" }.Select(n => { var i = LiveState.CueItem(n); Live.AddItem(i, end); return i; }).ToList();
        var first = Live.Service[0];
        var before = Order();
        Live.MoveItems([made[0], made[2]], first, 1);
        Assert.AreEqual((made[0], made[2]), (first[1], first[2]));
        Assert.AreEqual("B,D", string.Join(",", end.Select(i => i.Title)));
        Assert.AreEqual(first.Name, made[2].Section);
        UndoStack.Edit.Undo();
        Assert.AreEqual(before, Order());
        UndoStack.Edit.Redo();
        Assert.AreEqual(made[2], first[2]);
        UndoStack.Edit.Undo();
        // The index counts without the items that move, so these stay where they are.
        var steps = UndoStack.Edit.UndoTime;
        Live.MoveItems([made[1], made[2]], end, 1);
        Assert.AreEqual((before, steps), (Order(), UndoStack.Edit.UndoTime));
        Live.MoveItems([made[0], made[1]], end, 2);
        Assert.AreEqual("C,D,A,B", string.Join(",", end.Select(i => i.Title)));
    }

    [TestMethod]
    public void SeveralItemsGoAndComeBackTogether()
    {
        var before = Order();
        var all = Live.Items.ToList();
        var onAir = Song;
        Live.TakeItem(onAir);
        var go = Live.Removable(all);
        Assert.IsFalse(go.Contains(onAir), "it is on the screens");
        NoteLine? said = null;
        void Hear(NoteLine line) => said = line;
        Live.Noted += Hear;
        Live.RemoveItems(all);
        Live.Noted -= Hear;
        Assert.AreEqual(onAir, Live.Items.Single());
        Assert.AreEqual(("Deleted " + go.Count + " items", NoteKind.Undo), (said!.Text, said.Kind));
        Trash.Undo("service");
        Assert.AreEqual(before, Order());
        Live.ClearAll();
        Live.RemoveItems(all);
        Assert.IsTrue(Live.Items.Single().HasWords, "the editors need an item with words");
        Trash.Undo("service");
        Assert.AreEqual(before, Order());
    }

    [TestMethod]
    public void ANewItemGoesRightAfterAnother()
    {
        var section = Live.SectionOf(Song)!;
        int at = section.IndexOf(Song) + 1;
        var added = Live.AddToService(Library.All.First(e => e.Kind == ItemKind.Song), section, at);
        Assert.AreEqual(added, section[at]);
        var verse = Live.AddScripture("John 3:16", "KJV", [new() { Number = 16, Text = "For God so loved the world" }], null, section, at);
        Assert.AreEqual((verse, added), (section[at], section[at + 1]));
        var made = Pages.Edit.DocumentChooser.AddToService(Pages.Edit.DocumentChooser.NewItem("", SlideSize.Normal, null), "New presentation", section, at);
        Assert.AreEqual(made, section[at]);
        UndoStack.Edit.Undo();
        Assert.IsNull(Live.SectionOf(made));
        UndoStack.Edit.Redo();
        Assert.AreEqual(made, section[at]);
    }

    [TestMethod]
    public void ACueWithNoActionsIsAReminder()
    {
        var cue = CueAfterSong();
        Restart();
        cue = Live.Items.Single(i => i.Title == "Test cue");
        Live.TakeSlide(At(cue) - 1);
        var words = Live.L("slide").Content;
        Live.TakeSlide(Live.TakenIndex + 1, step: true);
        Assert.AreEqual((cue, words), (Live.TakenItem, Live.L("slide").Content));
        Live.TakeSlide(Live.TakenIndex + 1, step: true);
        Assert.AreEqual(At(cue) + 1, Live.TakenIndex);
    }

    [TestMethod]
    public void HeadersKeepTheirColorAndGiveTheirItemsAway()
    {
        var red = Windows.UI.Color.FromArgb(255, 200, 30, 30);
        var made = Live.AddSection("Sermon prep", red, Live.Service[0]);
        Assert.AreEqual(1, Live.Service.IndexOf(made));
        Live.AddItem(LiveState.CueItem("In it", new StageMessageStep()), made);
        Live.MoveSection(made, -1);
        Assert.AreEqual(0, Live.Service.IndexOf(made));
        Restart();
        var back = Live.Service[0];
        Assert.AreEqual(("Sermon prep", (Windows.UI.Color?)red, 1), (back.Name, back.Color, back.Count));
        var item = back[0];
        int count = Live.Items.Count();
        Live.RemoveSection(back);
        Assert.AreEqual(count, Live.Items.Count());
        Assert.AreEqual(Live.Service[0].Name, item.Section);
        Assert.AreEqual(item, Live.Service[0][0], "it stays the first item");
        UndoStack.Edit.Undo();
        Assert.AreSame(back, Live.Service[0]);
        Assert.AreEqual(item, back.Single());
        while (Live.Service.Count > 1) Live.RemoveSection(Live.Service[^1]);
        Live.RemoveSection(Live.Service[0]);
        Assert.HasCount(1, Live.Service);
        Assert.AreEqual(count, Live.Items.Count());
    }

    [TestMethod]
    public void NamesInTheNewStepsFollowARename()
    {
        var group = Live.ClearGroups[0];
        var macro = new Macro { Name = "Names" };
        macro.Steps.Add(new ClearGroupStep { Group = group.Name });
        macro.Steps.Add(new ScriptStep { Code = $"cleargroup(\"{group.Name}\")" });
        Live.Macros.Add(macro);
        AppLibrary.SaveNow();
        group.Name = "Everything low";
        ContentNames.Sync();
        Assert.AreEqual("Everything low", ((ClearGroupStep)macro.Steps[0]).Group);
        Assert.AreEqual("cleargroup(\"Everything low\")", ((ScriptStep)macro.Steps[1]).Code);
    }

    [TestMethod]
    public void AClockTriggerKeepsToItsDays()
    {
        var t = new MacroTrigger { Kind = TriggerKind.ClockTime, Value = "9:00 AM", Days = new[] { DayOfWeek.Sunday } };
        Assert.IsTrue(t.IsOnDay(DayOfWeek.Sunday));
        Assert.IsFalse(t.IsOnDay(DayOfWeek.Monday));
        Assert.IsTrue(new MacroTrigger { Kind = TriggerKind.ClockTime }.IsOnDay(DayOfWeek.Monday));
        var macro = new Macro { Name = "Weekly" };
        macro.Triggers.Add(t);
        var read = ContentJson.Read<Macro>(ContentJson.Write(macro));
        CollectionAssert.AreEqual(new[] { DayOfWeek.Sunday }, read.Triggers[0].Days.ToArray());
    }

    static async Task<JsonNode> Run(string command, string[] args, params string[] inputs) =>
        await AgentCommands.Run(new(command, args, [], inputs.Select((t, i) => ($"input[{i}]", t)).ToArray()));

    [TestMethod]
    public async Task AgentsMakeACueAndPutItUnderAColoredHeader()
    {
        await Run("apply", [], """{"kind":"presentation","name":"Loop and timer","content":{"Kind":"Cue","Slides":[{"Actions":[{"$type":"stage","Text":"Pray"},{"$type":"timer","Timer":"X","Op":"Restart","Length":300}]}]}}""");
        await Run("apply", [], """{"kind":"playlist","name":"Midweek","content":{"Date":"2027-01-06T19:00:00","Sections":[{"Name":"Start","Color":"#FF4477AA","Items":[{"Title":"Loop and timer"}]}]}}""");
        var plan = await Run("get", ["playlist", "Midweek"]);
        Assert.AreEqual("#FF4477AA", plan["content"]!["Sections"]![0]!["Color"]!.ToString());
        var e = await Assert.ThrowsExactlyAsync<CommandException>(() => Run("apply", [], """{"kind":"presentation","name":"Bad","content":{"Kind":"Cue","Slides":[{"Text":"words"}]}}"""));
        StringAssert.Contains(e.Message, "a cue has one slide");
    }
}
