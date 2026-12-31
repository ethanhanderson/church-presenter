using ChurchPresenter.Data;
using ChurchPresenter.Pages.Macros;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>How macros run, wait, stop and start each other, and the commands on their steps.</summary>
[TestClass, DoNotParallelize]
public sealed class MacroTests
{
    static LiveState Live => LiveState.Current;
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        Open();
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }
    void Restart() { AppLibrary.SaveNow(); AppLibrary.Close(); Open(); }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static Macro Add(string name, params MacroStep[] steps)
    {
        var m = new Macro { Name = name };
        foreach (var s in steps) m.Steps.Add(s);
        m.Reindent();
        Live.Macros.Add(m);
        return m;
    }

    static StageMessageStep Say(string text) => new() { Text = text };
    static SetVariableStep Put(string name, string value) => new() { Name = name, Value = value };
    static WaitUntilStep Until(string condition, double limit = 0, WaitEnd end = WaitEnd.GoOn) => new() { Condition = condition, Limit = limit, AtLimit = end };
    static double Number(string variable) => Live.Variable(variable) is double d ? d : 0;
    static ServiceItem Song => Live.Items.First(i => i.IsSong);

    // ---- Waits ----
    [TestMethod]
    public void AMacroWaitsUntilSomethingIsTrue()
    {
        Live.SetVariable("ready", 0.0);
        var m = Add("Waits", Say("one"), Until("ready == 1"), Say("two"));
        Live.RunMacro(m);
        Assert.AreEqual(("one", true, 1), (Live.StageMessage, m.IsRunning, m.CurrentStep));
        for (int i = 0; i < 5; i++) Live.Tick();
        Assert.AreEqual("one", Live.StageMessage, "no limit");
        Live.SetVariable("ready", 1.0);
        Live.Tick();
        Assert.AreEqual(("two", false), (Live.StageMessage, m.IsRunning));
        Live.RunMacro(m);
        Assert.IsFalse(m.IsRunning, "it does not wait for what is true already");
    }

    [TestMethod]
    public void TheLongestWaitEndsTheMacroOrGoesOn()
    {
        var on = Add("Goes on", Until("false", 3), Say("late"));
        var off = Add("Stops", Until("false", 3, WaitEnd.StopMacro), Put("never", "1"));
        Live.RunMacro(on);
        Live.RunMacro(off);
        Live.Tick(); Live.Tick();
        Assert.IsTrue(on.IsRunning && off.IsRunning);
        Live.Tick();
        Assert.IsFalse(on.IsRunning || off.IsRunning);
        Assert.AreEqual("late", Live.StageMessage);
        Assert.IsNull(Live.Variable("never"));
    }

    [TestMethod]
    public void AConditionWithAMistakeDoesNotHoldTheMacro()
    {
        var m = Add("Wrong", Until("on(\"nothing\")"), Say("went on"));
        Live.RunMacro(m);
        Assert.AreEqual(("went on", false), (Live.StageMessage, m.IsRunning));
        Assert.IsTrue(m.Log.Any(l => l.Contains("Step 1")), string.Join("|", m.Log));
    }

    [TestMethod]
    public void AnEditWhileAMacroWaitsSkipsNoStep()
    {
        var m = Add("Edited", Say("one"), new WaitStep { Seconds = 1 }, Put("two", "1"), Put("three", "1"));
        Live.RunMacro(m);
        m.Steps.RemoveAt(0);
        m.Steps.Insert(0, Say("new")); m.Steps.Insert(0, Say("new"));
        Assert.AreEqual(2, m.Steps.IndexOf(m.Steps.OfType<WaitStep>().Single()));
        Live.Tick();
        Assert.AreEqual((1.0, 1.0, "one"), (Number("two"), Number("three"), Live.StageMessage));
    }

    [TestMethod]
    public void OneUndoTakesBackAMacroThatStartedAgain()
    {
        var m = Add("Twice", Say("one"), new WaitStep { Seconds = 1 }, Say("two"));
        Live.SetStageMessage("before");
        Live.RunMacro(m);
        Live.RunMacro(m);
        Live.Tick();
        Assert.AreEqual("two", Live.StageMessage);
        Live.UndoMacro(Live.History.First(h => h.IsMacro));
        Assert.AreEqual("before", Live.StageMessage);
    }

    [TestMethod]
    public void APausedVideoDidNotEnd()
    {
        Live.Cue("media", new LayerCue("Clip", MediaKind.Video, Duration: 5));
        var m = Add("After", new WaitMediaStep { Layer = "media" }, Say("ended"));
        Live.RunMacro(m);
        var t = Live.Transport.First(t => t.LayerKey == "media");
        t.IsPlaying = false;
        Live.Tick(); Live.Tick();
        Assert.IsTrue(m.IsRunning);
        t.IsPlaying = true;
        for (int i = 0; i < 6; i++) Live.Tick();
        Assert.AreEqual((false, "ended"), (m.IsRunning, Live.StageMessage));
    }

    [TestMethod]
    public void ALoopThatWaitsGoesOnAndOneThatDoesNotStops()
    {
        var waits = Add("Waits", new RepeatStep { Times = "600" }, new WaitStep { Seconds = 1 }, Put("passes", "passes + 1"), new EndStep());
        Live.SetVariable("passes", 0.0);
        Live.RunMacro(waits);
        for (int i = 0; i < 600; i++) Live.Tick();
        Assert.AreEqual((600.0, false), (Number("passes"), waits.IsRunning));
        var fast = Add("Fast", new RepeatStep { Times = "1000000000000" }, Put("fast", "fast + 1"), new EndStep());
        Live.SetVariable("fast", 0.0);
        Live.RunMacro(fast);
        Assert.IsFalse(fast.IsRunning);
        Assert.IsTrue(fast.Log.Any(l => l.StartsWith("More than", StringComparison.Ordinal)), string.Join("|", fast.Log));
    }

    [TestMethod]
    public void ADryRunLeavesTheClocksOfTheSlidesAlone()
    {
        var item = Song;
        item.Seconds = 30;
        Live.TakeItem(item);
        for (int i = 0; i < 6; i++) Live.Tick();
        int? left = Live.SecondsLeft(item);
        Assert.IsTrue(left is < 30, $"{left}");
        Live.DryRun(Add("Looks", new GoToStep { Pick = SlidePick.Next }));
        Assert.AreEqual(left, Live.SecondsLeft(item));
    }

    [TestMethod]
    public void ChangesOfTheMacroListUndo()
    {
        var (a, b, c) = (Add("A"), Add("B"), Add("C"));
        a.Collections.Add("Band");
        Live.MacroCollections.Add("Band");
        var caller = Add("Caller", new RunMacroStep { Macro = "A" });
        ContentNames.Sync();
        int count = Live.Macros.Count;

        var copy = MacroCommands.Duplicate(a);
        Assert.AreEqual(Live.Macros.IndexOf(a) + 1, Live.Macros.IndexOf(copy));
        UndoStack.Edit.Undo();
        Assert.AreEqual(count, Live.Macros.Count);

        MacroCommands.BeginName(a);
        a.Name = "First";
        MacroCommands.EndName();
        Assert.AreEqual("First", ((RunMacroStep)caller.Steps[0]).Macro);
        UndoStack.Edit.Undo();
        Assert.AreEqual(("A", "A"), (a.Name, ((RunMacroStep)caller.Steps[0]).Macro));

        // The list shows only B and C, and C goes before B.
        MacroCommands.MoveAsShown(c, new[] { c, b });
        Assert.AreEqual(Live.Macros.IndexOf(b) - 1, Live.Macros.IndexOf(c));
        UndoStack.Edit.Undo();
        Assert.IsLessThan(Live.Macros.IndexOf(c), Live.Macros.IndexOf(b));

        MacroCommands.RemoveCollection("Band");
        Assert.IsEmpty(a.Collections);
        Trash.Undo("macros");
        Assert.IsTrue(Live.MacroCollections.Contains("Band") && a.Collections.Contains("Band"));
        Assert.IsTrue(MacroCommands.RenameCollection("Band", "Music"));
        UndoStack.Edit.Undo();
        Assert.IsTrue(Live.MacroCollections.Contains("Band") && a.Collections.Contains("Band"));

        a.Shortcut = "Ctrl+Shift+F9";
        CollectionAssert.AreEqual(new[] { a }, MacroCommands.Matching("Band", "shift+f9"));
    }

    [TestMethod]
    public void AStepOfALayerThatIsGoneDoesNotHoldTheMacro()
    {
        var m = Add("Old layer", new LockStep { Layer = "gone", Lock = true }, new ClearStep { Layers = ["gone"] }, new WaitMediaStep { Layer = "gone" }, Say("after"));
        Live.RunMacro(m);
        Assert.AreEqual((false, "after"), (m.IsRunning, Live.StageMessage));
        Assert.AreEqual(2, Live.DryRun(m).Notes.Count(Live.DrySkips.Contains));
    }

    [TestMethod]
    public void AConditionReadsOnlyWhatItNeeds()
    {
        Live.SetVariable("x", 0.0);
        Assert.AreEqual(false, Script.Evaluate("x != 0 and 10 / x > 2", Live));
        Assert.AreEqual(true, Script.Evaluate("x == 0 or 10 / x > 2", Live));
        Assert.ThrowsExactly<ScriptError>(() => Script.Evaluate("x == 0 or (", Live));
        Assert.ThrowsExactly<ScriptError>(() => Script.Evaluate(new string('(', 100_000), Live), "a full stack would end the app");
        Assert.ThrowsExactly<ScriptError>(() => Script.Evaluate(new string('-', 100_000) + "1", Live));
    }

    [TestMethod]
    public void AMacroWaitsForTheEndOfAnother()
    {
        var other = Add("Other", new WaitStep { Seconds = 2 }, Say("other"));
        var m = Add("Caller", new RunMacroStep { Macro = "Other", Wait = true }, Put("seen", "macro(\"Other\")"), Say("caller"));
        Live.RunMacro(m);
        Assert.IsTrue(m.IsRunning && other.IsRunning);
        for (int i = 0; i < 4 && m.IsRunning; i++) Live.Tick();
        Assert.AreEqual(("caller", false, false), (Live.StageMessage, m.IsRunning, other.IsRunning));
        Assert.AreEqual(false, Live.Variable("seen"));

        // A stop of the other macro is an end too.
        Live.RunMacro(m);
        Live.StopMacro(other);
        Live.Tick();
        Assert.IsFalse(m.IsRunning);
    }

    // ---- Stop and start again ----
    [TestMethod]
    public void AStepStopsAnotherMacroOrAllOthers()
    {
        var a = Add("A", new WaitStep { Seconds = 100 });
        var b = Add("B", new WaitStep { Seconds = 100 });
        var one = Add("Stop A", new StopMacroStep { Macro = "A" }, Say("still here"));
        Live.RunMacro(a); Live.RunMacro(b);
        Live.RunMacro(one);
        Assert.AreEqual((false, true, "still here"), (a.IsRunning, b.IsRunning, Live.StageMessage));
        Live.RunMacro(a);
        var all = Add("Stop all", new StopMacroStep(), Say("last"), new WaitStep { Seconds = 100 });
        Live.RunMacro(all);
        Assert.AreEqual((false, false, true, "last"), (a.IsRunning, b.IsRunning, all.IsRunning, Live.StageMessage));
        Live.RunMacro(Add("By script", new ScriptStep { Code = "stopmacro(\"Stop all\")" }));
        Assert.IsFalse(all.IsRunning);
        var self = Add("Itself", new StopMacroStep { Macro = "Itself" }, Say("never"));
        Live.RunMacro(self);
        Assert.AreEqual((false, "last"), (self.IsRunning, Live.StageMessage));
    }

    [TestMethod]
    public void AMacroCanStopTheOneThatStartedIt()
    {
        Add("Child", new StopMacroStep { Macro = "Parent" });
        var parent = Add("Parent", new RunMacroStep { Macro = "Child" }, Say("never"));
        Live.RunMacro(parent);
        Assert.IsFalse(parent.IsRunning);
        Assert.AreNotEqual("never", Live.StageMessage);
        Assert.IsTrue(parent.Log.Any(l => l.StartsWith("Stopped by Child", StringComparison.Ordinal)), string.Join("|", parent.Log));
    }

    [TestMethod]
    public void AMacroThatRunsStartsAgainOrNotOrTwice()
    {
        Live.SetVariable("n", 0.0);
        Live.SetVariable("done", 0.0);
        var m = Add("Counts", Put("n", "n + 1"), new WaitStep { Seconds = 2 }, Put("done", "done + 1"));
        (double, double) Twice(RunAgain again)
        {
            Live.SetVariable("n", 0.0); Live.SetVariable("done", 0.0);
            m.WhenRunning = again;
            Live.RunMacro(m);
            Live.Tick();
            Live.RunMacro(m);
            for (int i = 0; i < 5; i++) Live.Tick();
            Assert.IsFalse(m.IsRunning);
            return (Number("n"), Number("done"));
        }
        Assert.AreEqual((2.0, 1.0), Twice(RunAgain.Restart));
        Assert.AreEqual((1.0, 1.0), Twice(RunAgain.Ignore));
        Assert.AreEqual((2.0, 2.0), Twice(RunAgain.Both));
        Live.RunMacro(m); Live.RunMacro(m);
        StringAssert.Contains(m.StatusText, "2 times");
        Live.StopMacro(m);
        Assert.IsFalse(m.IsRunning, "stop ends each run");
    }

    // ---- Slides ----
    [TestMethod]
    public void AStepTakesASlideByNumberGroupAndLabel()
    {
        var song = Song;
        int first = Live.Slides.FindIndex(s => s.Item == song), count = song.Slides.Count;
        Assert.IsGreaterThan(2, count);
        void Take(GoToStep s) => Live.RunMacro(new Macro { Name = "Take", Steps = { s } });

        Take(new() { Item = song.Title, Pick = SlidePick.Number, Number = 2 });
        Assert.AreEqual(first + 1, Live.TakenIndex);
        Take(new() { Pick = SlidePick.Next });
        Assert.AreEqual(first + 2, Live.TakenIndex);
        Take(new() { Pick = SlidePick.Previous });
        Assert.AreEqual(first + 1, Live.TakenIndex);
        Take(new() { Item = song.Title, Pick = SlidePick.Number, Number = 999 });
        Assert.AreEqual(first + 1, Live.TakenIndex, "no such slide");

        // The next slide with the label, and after the last one the first again. No item is the live item.
        song.Slides[0].SlideLabel = song.Slides[2].SlideLabel = "Here";
        Take(new() { Pick = SlidePick.Label, Name = "here" });
        Assert.AreEqual(first + 2, Live.TakenIndex);
        Take(new() { Pick = SlidePick.Label, Name = "Here" });
        Assert.AreEqual(first, Live.TakenIndex);

        var group = song.Slides[^1].Group;
        int at = Enumerable.Range(first, count).First(i => i > first && Live.Slides[i].Group == group && Live.StartsGroup(i));
        Take(new() { Item = song.Title, Pick = SlidePick.Group, Name = group });
        Assert.AreEqual(at, Live.TakenIndex);
        Live.RunMacro(new Macro { Name = "Script", Steps = { new ScriptStep { Code = $"goto(\"{song.Title}\", 1)\ngoto(\"\", \"{group}\")" } } });
        Assert.AreEqual(at, Live.TakenIndex);
    }

    // ---- Steps that are off ----
    [TestMethod]
    public void AStepThatIsOffDoesNothingAndAnIfTakesItsBlockAlong()
    {
        var off = new IfStep { Condition = "true", IsEnabled = false };
        var m = Add("Off", Put("a", "1"), off, Put("b", "1"), new RepeatStep { Times = "2" }, Put("b", "2"), new EndStep(), new ElseStep(), Put("b", "3"), new EndStep(), Put("c", "1"));
        m.Steps[9].IsEnabled = false;
        m.Reindent();
        CollectionAssert.AreEqual(new[] { false, true, true, true, true, true, true, true, true, true }, m.Steps.Select(s => s.Rests).ToArray());
        Live.RunMacro(m);
        Assert.AreEqual(1.0, Live.Variable("a"));
        Assert.IsNull(Live.Variable("b"));
        Assert.IsNull(Live.Variable("c"));
        off.IsEnabled = true;
        m.Reindent();
        Assert.IsFalse(m.Steps[4].Rests);
        Live.RunMacro(m);
        Assert.AreEqual(2.0, Live.Variable("b"));

        var slide = Song.Slides[0];
        slide.Actions.Add(new StageMessageStep { Text = "off", IsEnabled = false });
        Live.TakeItem(Song);
        Assert.AreNotEqual("off", Live.StageMessage);
    }

    // ---- Triggers ----
    [TestMethod]
    public void ALookAndAVariableStartMacros()
    {
        var look = LookPresets.All.First(l => l.Name != Live.LiveLookName).Name;
        var other = LookPresets.All.First(l => l.Name != look).Name;
        var any = Add("Any look", Put("looks", "looks + 1"));
        any.Triggers.Add(new() { Kind = TriggerKind.LookLive });
        var one = Add("One look", Put("one", "one + 1"));
        one.Triggers.Add(new() { Kind = TriggerKind.LookLive, Value = look });
        var watch = Add("Watches", Put("copy", "looks * 10"));
        watch.Triggers.Add(new() { Kind = TriggerKind.VariableChanges, Value = "Looks" });
        Live.ApplyLook(look);
        Live.ApplyLook(look);
        Assert.AreEqual((1.0, 1.0, 10.0), (Number("looks"), Number("one"), Number("copy")), "the same look again is no change");
        Live.RunMacro(Add("Switch", new LookStep { Look = other }, Put("mid", "looks")));
        Assert.AreEqual((2.0, 1.0, 20.0, 1.0), (Number("looks"), Number("one"), Number("copy"), Number("mid")), "the trigger comes after the steps");
        Live.DryRun(any);
        Live.DryRun(Add("Dry", new LookStep { Look = look }));
        Assert.AreEqual((2.0, 20.0), (Number("looks"), Number("copy")), "a dry run starts nothing");
    }

    [TestMethod]
    public void MacrosThatStartEachOtherComeToAnEnd()
    {
        var a = Add("Ping", Put("ping", "ping + 1"));
        a.Triggers.Add(new() { Kind = TriggerKind.VariableChanges, Value = "pong" });
        var b = Add("Pong", Put("pong", "pong + 1"));
        b.Triggers.Add(new() { Kind = TriggerKind.VariableChanges, Value = "ping" });
        var self = Add("Self", Put("me", "me + 1"));
        self.Triggers.Add(new() { Kind = TriggerKind.VariableChanges, Value = "me" });
        Live.RunMacro(self);
        Assert.AreEqual(1.0, Number("me"));
        Live.RunMacro(a);
        Assert.IsLessThan(20.0, Number("ping") + Number("pong"));
        Assert.IsFalse(a.IsRunning || b.IsRunning);
    }

    // ---- Screens ----
    [TestMethod]
    public void OneStepSetsTheLayoutOfAStageScreen()
    {
        var stage = Live.Screens.First(s => s.Group == ScreenGroup.Stage);
        var layout = StageLayout.All.First(l => l.Name != stage.Look).Name;
        var row = (LookRow)StepRow.For(new LookStep { Screen = stage.Key, Look = layout });
        CollectionAssert.AreEqual(StageLayout.All.Select(l => l.Name).ToArray(), row.Look.Items.Select(c => c.Label).ToArray());
        bool stale = false;
        var step = new LookStep { Screen = Live.Screens.First(s => s.Group == ScreenGroup.Audience).Key, Look = LookCatalog.All[0].Name };
        var other = (LookRow)StepRow.For(step, stale: _ => stale = true);
        other.Screen.Selected = other.Screen.Items.First(c => Equals(c.Value, stage.Key));
        Assert.IsTrue(stale);
        Assert.AreEqual(StageLayout.All[0].Name, step.Look);
        Live.RunMacro(new Macro { Name = "Stage", Steps = { new LookStep { Screen = stage.Key, Look = layout } } });
        Assert.AreEqual(layout, stage.Look);
    }

    // ---- Commands on steps, and undo ----
    static string Text(Macro m) => string.Join(" ", m.Steps.Select(s => s switch { StageMessageStep x => x.Text, IfStep => "if", ElseStep => "else", RepeatStep => "repeat", _ => "end" }));

    [TestMethod]
    public void CopyDuplicateMoveAndDeleteKeepBlocksWhole()
    {
        var m = Add("Edits", Say("a"), new IfStep(), Say("b"), new ElseStep(), Say("c"), new EndStep(), Say("d"));
        var before = m.Steps.ToList();
        StepCommands.Copy(m, [before[1], before[3]]);
        Assert.HasCount(5, StepCommands.Copied);
        var pasted = StepCommands.Paste(m, null);
        Assert.AreEqual("a if b else c end d if b else c end", Text(m));
        StepCommands.Delete(m, [pasted[^1]]);
        Assert.AreEqual("a if b else c end d b c", Text(m), "the steps in the block stay");
        StepCommands.Delete(m, m.Steps.Skip(7).ToList());
        StepCommands.Duplicate(m, [before[0]]);
        Assert.AreEqual("a a if b else c end d", Text(m));
        Assert.IsNull(m.Reindent());
        StepCommands.Delete(m, [m.Steps[1]]);
        Assert.IsTrue(StepCommands.Move(m, [before[1]], -1));
        Assert.AreEqual("if b else c end a d", Text(m));
        Assert.IsFalse(StepCommands.Move(m, [before[1]], -1));
        StepCommands.Move(m, [before[1]], 1);
        Assert.AreEqual("a if b else c end d", Text(m));
        StepCommands.Copy(m, [before[5]]);
        Assert.HasCount(5, StepCommands.Copied, "an End alone is nothing to copy");
    }

    [TestMethod]
    public void EditsOfAMacroUndoAndStayAfterARestart()
    {
        var m = Add("Undo", Say("a"), Say("b"));
        var edits = new MacroEdits(m);
        edits.Record("Nothing");
        Assert.AreNotEqual("Nothing in Undo", UndoStack.Edit.UndoName);
        StepCommands.Turn([m.Steps[1]], false);
        m.Steps[1].Note = "Why";
        edits.Record("Turn off step");
        m.WhenRunning = RunAgain.Both;
        m.Triggers.Add(new() { Kind = TriggerKind.LookLive });
        edits.Record("Add trigger");
        Assert.AreEqual("Add trigger in Undo", UndoStack.Edit.UndoName);
        Macro? told = null;
        void Told(Macro x) => told = x;
        MacroEdits.Replaced += Told;
        try { Live.UndoLast(); } finally { MacroEdits.Replaced -= Told; }
        Assert.AreEqual((m, RunAgain.Restart, 0), (told, m.WhenRunning, m.Triggers.Count));
        Live.UndoLast();
        Assert.AreEqual((true, ""), (m.Steps[1].IsEnabled, m.Steps[1].Note));
        Live.RedoLast(); Live.RedoLast();
        m.Steps.Add(Until("on(\"media\")", 0, WaitEnd.StopMacro));
        m.Steps.Add(new GoToStep { Pick = SlidePick.Group, Name = "Chorus" });
        m.Steps.Add(new RunMacroStep { Macro = "Undo", Wait = true });
        m.Steps.Add(new StopMacroStep { Macro = "Undo" });
        Restart();
        var again = Live.Macros.Single(x => x.Name == "Undo");
        Assert.AreEqual((RunAgain.Both, 1, false, "Why", true), (again.WhenRunning, again.Triggers.Count, again.Steps[1].IsEnabled, again.Steps[1].Note, again.Steps[1].Rests));
        Assert.AreEqual((0.0, WaitEnd.StopMacro), (((WaitUntilStep)again.Steps[2]).Limit, ((WaitUntilStep)again.Steps[2]).AtLimit));
        Assert.AreEqual((SlidePick.Group, "Chorus", ""), (((GoToStep)again.Steps[3]).Pick, ((GoToStep)again.Steps[3]).Name, ((GoToStep)again.Steps[3]).Item));
        Assert.IsTrue(((RunMacroStep)again.Steps[4]).Wait);
    }

    [TestMethod]
    public void NewNamesReachTheNewStepsAndTriggers()
    {
        var other = Add("Old name", Say("x"));
        var group = GroupCatalog.All[0];
        var look = LookPresets.All[0];
        var m = Add("Names", new StopMacroStep { Macro = "Old name" }, Until("macro(\"Old name\")"), new ScriptStep { Code = $"goto(\"{Song.Title}\", \"{group.Name}\")" },
            new GoToStep { Pick = SlidePick.Group, Name = group.Name });
        m.Triggers.Add(new() { Kind = TriggerKind.LookLive, Value = look.Name });
        ContentNames.Sync();
        other.Name = "New name";
        group.Name = "Other group";
        look.Name = "Other look";
        ContentNames.Sync();
        Assert.AreEqual("New name", ((StopMacroStep)m.Steps[0]).Macro);
        Assert.AreEqual("macro(\"New name\")", ((WaitUntilStep)m.Steps[1]).Condition);
        Assert.AreEqual($"goto(\"{Song.Title}\", \"Other group\")", ((ScriptStep)m.Steps[2]).Code);
        Assert.AreEqual("Other group", ((GoToStep)m.Steps[3]).Name);
        Assert.AreEqual("Other look", m.Triggers[0].Value);
    }

    [TestMethod]
    public void EveryKindOfStepHasAnEditorAndCanBeFound()
    {
        var owner = Add("Owner");
        foreach (var kind in StepKind.All)
        {
            var step = kind.Make(owner);
            Assert.IsNotNull(StepRow.For(step, owner), kind.Key);
            Assert.IsTrue(kind.Matches(kind.Name));
        }
        var made = StepKind.All.Select(k => k.Make(owner).GetType()).ToHashSet();
        var missing = typeof(MacroStep).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(MacroStep)) && !made.Contains(t)).Select(t => t.Name).ToList();
        Assert.IsEmpty(missing, string.Join(", ", missing));
        Assert.AreEqual("capture", StepKind.All.Single(k => k.Matches("STOP stream")).Key);
        CollectionAssert.AreEqual(new[] { "count", "x" }, StepChecks.Assigned("count = 1\nif_ == 2\n x= 3").ToArray());
    }
}
