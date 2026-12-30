using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>What MIDI signals do, what the app sends, and what the library keeps of both. No device is needed: the bytes go in and out here.</summary>
[TestClass, DoNotParallelize]
public sealed class MidiTests
{
    static LiveState Live => LiveState.Current;
    string _root = "";
    readonly List<string> _out = [];
    static long _now = Environment.TickCount64;

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        Open();
        Midi.Out = (device, raw) => { lock (_out) _out.Add($"{device} {Convert.ToHexString(raw)}"); return device != "Gone"; };
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }
    void Restart() { AppLibrary.SaveNow(); AppLibrary.Close(); Midi.SetControls([]); Midi.SetDevices([], []); Open(); }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        (Midi.Out, Midi.Learn) = (null, null);
        Midi.SetControls([]);
        Midi.SetDevices([], []);
        Midi.SetHardware(null);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    /// <summary>A message that comes one second after the one before it.</summary>
    static void Hear(params byte[] raw) => Midi.Take(raw, "Pad", _now += 1000);
    static Macro Say(string text, string signal)
    {
        var m = new Macro { Name = $"Say {text}" };
        m.Steps.Add(new StageMessageStep { Text = text });
        m.Triggers.Add(new() { Kind = TriggerKind.Midi, Value = signal });
        Live.Macros.Add(m);
        return m;
    }

    // ---- Signals ----
    [TestMethod]
    [DataRow("Note 36", "Note 36")]
    [DataRow("control 7 , Channel 16", "Control 7, channel 16")]
    [DataRow("Program 127, from Pad, the red one", "Program 127, from Pad, the red one")]
    [DataRow("Note 0, channel 1, from Pad (2)", "Note 0, channel 1, from Pad (2)")]
    public void ASignalReadsItsOwnText(string text, string same) => Assert.AreEqual(same, MidiSignal.Parse(text)?.ToString());

    [TestMethod]
    [DataRow("")]
    [DataRow("Note 128")]
    [DataRow("Note 3, channel 0")]
    [DataRow("Note 3, channel 17")]
    [DataRow("Clock 3")]
    [DataRow("Note C3")]
    public void AnotherTextIsNoSignal(string text) => Assert.IsNull(MidiSignal.Parse(text));

    [TestMethod]
    public void AMessageThatStartsNothingIsLeftOut()
    {
        foreach (var raw in new byte[][] { [0xF8], [0xFE], [0xD0, 5], [0xE0, 1, 2], [0xA0, 1, 2], [0xF0, 1, 0xF7], [0x90, 1] }) Assert.IsNull(MidiEvent.Read(raw, ""), Convert.ToHexString(raw));
        Assert.AreEqual(new MidiEvent(MidiKind.Note, 60, 0, 3, "Pad"), MidiEvent.Read([0x82, 60, 64], "Pad"));
        Assert.AreEqual(new MidiEvent(MidiKind.Program, 5, 127, 16, "Pad"), MidiEvent.Read([0xCF, 5], "Pad"));
    }

    [TestMethod]
    public void ASignalFitsEveryChannelAndDeviceUnlessItNamesOne()
    {
        var e = new MidiEvent(MidiKind.Note, 36, 100, 10, "Pad");
        foreach (var good in new[] { "Note 36", "Note 36, channel 10", "Note 36, from Pad" }) Assert.IsTrue(MidiSignal.Parse(good)!.Fits(e), good);
        foreach (var bad in new[] { "Note 37", "Control 36", "Note 36, channel 9", "Note 36, from Pedal" }) Assert.IsFalse(MidiSignal.Parse(bad)!.Fits(e), bad);
        Assert.IsTrue(MidiSignal.Parse("Note 36, channel 10")!.Meets(MidiSignal.Parse("Note 36, from Pad")!));
        Assert.IsFalse(MidiSignal.Parse("Note 36, channel 10")!.Meets(MidiSignal.Parse("Note 36, channel 9")!));
    }

    // ---- What comes in ----
    [TestMethod]
    public void AKeyGoesToTheNextSlideOnceForEachPress()
    {
        Midi.SetControls([new("Note 36", "SlideNext"), new("Note 37", "SlidePrevious"), new("Note 38", "ClearAll")]);
        Hear(0x99, 36, 100);
        Assert.AreEqual((0, "Next slide"), (Live.TakenIndex, Midi.LastDid));
        Hear(0x89, 36, 0);
        Hear(0x99, 36, 0);
        Assert.AreEqual((0, ""), (Live.TakenIndex, Midi.LastDid), "a release does nothing");
        Hear(0x99, 36, 1);
        Assert.AreEqual(1, Live.TakenIndex);
        Hear(0x99, 37, 1);
        Assert.AreEqual(0, Live.TakenIndex);
        Live.TakeItem(Live.Items.First(i => i.IsSong));
        Assert.IsTrue(Live.L("slide").IsOn);
        Hear(0x99, 38, 1);
        Assert.IsFalse(Live.L("slide").IsOn);
    }

    [TestMethod]
    public void EveryCommandOfTheListWorks()
    {
        foreach (var id in Midi.Commands)
        {
            Assert.IsNotNull(Midi.NameOf(id), id);
            Assert.IsTrue(Live.RunCommand(id), id);
        }
        Assert.IsFalse(Live.RunCommand("Search"));
    }

    [TestMethod]
    public void APedalCountsOnTheWayDownAndAPadWithNoReleaseEachTime()
    {
        int runs = 0;
        var m = Say("go", "Control 64");
        m.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Macro.LastRun)) runs++; };
        foreach (byte place in new byte[] { 10, 40, 63, 64, 90, 127 }) Hear(0xB0, 64, place);
        Assert.AreEqual(1, runs, "one way down");
        foreach (byte place in new byte[] { 100, 20, 0, 127 }) Hear(0xB0, 64, place);
        Assert.AreEqual(2, runs, "up and down again");
        Hear(0xB0, 64, 127);
        Assert.AreEqual(3, runs, "a pad that sends no release");
    }

    [TestMethod]
    public void AMacroStartsFromItsSignalAndKnowsHowHardThePressWas()
    {
        var m = Say("hello", "Note 40, channel 2");
        m.Steps.Add(new SetVariableStep { Name = "hard", Value = "midi()" });
        Hear(0x90, 40, 90);
        Assert.AreEqual("", Live.StageMessage, "another channel");
        Hear(0x91, 40, 90);
        Assert.AreEqual(("hello", 90.0, "Run Say hello"), (Live.StageMessage, Live.Variable("hard"), Midi.LastDid));
        StringAssert.Contains(m.LastReason, "Note 40, value 90, channel 2, from Pad");
        Live.SetStageMessage("");
        m.Triggers[0].IsEnabled = false;
        Hear(0x91, 40, 90);
        Assert.AreEqual("", Live.StageMessage, "the trigger is off");
        m.Triggers[0] = new() { Kind = TriggerKind.Midi };
        Hear(0x91, 40, 90);
        Assert.AreEqual("", Live.StageMessage, "no signal was chosen");
    }

    [TestMethod]
    public void AKnobSetsALevelAtEachPlace()
    {
        var main = AudioSetup.Current.Outputs[0];
        double before = main.Volume;
        Midi.SetControls([new("Control 1", "opacity:slide"), new("Control 2", "volume:main")]);
        try
        {
            Hear(0xB0, 1, 0);
            Assert.AreEqual(0, Live.L("slide").Opacity);
            Hear(0xB0, 1, 127);
            Assert.AreEqual(1, Live.L("slide").Opacity);
            Hear(0xB0, 2, 32);
            Assert.AreEqual((25.0, "Volume of Main: 25%"), (main.Volume, Midi.LastDid));
        }
        finally { main.Volume = before; }
    }

    [TestMethod]
    public void ALongRunOfAFaderIsThinnedButNoPressIsLost()
    {
        (byte[], string, long) M(byte place, string device = "Pad", byte number = 1) => (new byte[] { 0xB0, number, place }, device, 0);
        string Of(params (byte[] Raw, string, long)[] all) => string.Join(" ", Midi.Thin([.. all]).Select(m => m.Raw[2]));
        Assert.AreEqual("30 90 5", Of(M(10), M(20), M(30), M(70), M(80), M(90), M(5)));
        Assert.AreEqual("127 127", Of(M(127), M(127)), "two presses of a pad with no release");
        Assert.AreEqual("10 20 30", Of(M(10), M(20, "Other"), M(30, "Pad", 2)));
    }

    [TestMethod]
    public void NothingHappensWhileADialogLearnsOrWithNoWindow()
    {
        Say("hello", "Note 40");
        var heard = new List<MidiEvent>();
        Midi.Learn = heard.Add;
        Hear(0x90, 40, 90);
        Assert.AreEqual(("", 1), (Live.StageMessage, heard.Count));
        Midi.Learn = null;
        Live.IsAttended = false;
        try { Hear(0x90, 40, 90); Assert.AreEqual("", Live.StageMessage); }
        finally { Live.IsAttended = true; }
    }

    // ---- What goes out ----
    static MidiStep Step(MidiSend message, int number = 60, int value = 127, int channel = 1, string output = "", string data = "") =>
        new() { Message = message, Number = number, Value = value, Channel = channel, Output = output, Data = data };

    [TestMethod]
    public void AStepSendsItsBytesToTheOutputsThatAreOn()
    {
        Midi.SetDevices([], ["Desk", "Lights"]);
        Assert.IsNull(Midi.Send(Step(MidiSend.Control, 7, 100, 2)));
        Assert.IsNull(Midi.Send(Step(MidiSend.Program, 5, output: "Lights")));
        Assert.IsNull(Midi.Send(Step(MidiSend.NoteOff, 5, channel: 16, output: "Lights")));
        Assert.IsNull(Midi.Send(Step(MidiSend.Bytes, output: "Desk", data: "f0 7f 7f 06 02 f7")));
        Assert.AreEqual("Desk B10764, Lights B10764, Lights C005, Lights 8F0500, Desk F07F7F0602F7", string.Join(", ", _out));
        StringAssert.Contains(Midi.Send(Step(MidiSend.Program, output: "Pad")), "Pad is not on");
        Midi.SetDevices([], ["Gone"]);
        StringAssert.Contains(Midi.Send(Step(MidiSend.Program)), "Gone is not connected");
        Midi.SetDevices([], []);
        StringAssert.Contains(Midi.Send(Step(MidiSend.Program)), "no MIDI output is on");
    }

    [TestMethod]
    public async Task APressComesUpAgain()
    {
        Midi.SetDevices([], ["Desk"]);
        Assert.IsNull(Midi.Send(Step(MidiSend.Press, 60, 80, 3)));
        for (int i = 0; i < 50 && _out.Count < 2; i++) await Task.Delay(20);
        Assert.AreEqual("Desk 923C50, Desk 823C00", string.Join(", ", _out));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("3C 7F")]
    [DataRow("90 3C")]
    [DataRow("90 3C 80")]
    [DataRow("F0 01 02")]
    [DataRow("9")]
    [DataRow("note")]
    public void BytesThatAreNoWholeMessageDoNotGoOut(string data)
    {
        Midi.SetDevices([], ["Desk"]);
        var step = Step(MidiSend.Bytes, data: data);
        Assert.IsNotNull(step.Problem);
        Assert.IsNotNull(Midi.Send(step));
        Assert.IsEmpty(_out);
        Assert.IsNotNull(SetupChecks.ProblemOf(step));
    }

    [TestMethod]
    public void AMacroSendsAndItsDryRunDoesNot()
    {
        Midi.SetDevices([], ["Desk"]);
        var m = new Macro { Name = "Lights" };
        m.Steps.Add(Step(MidiSend.Control, 1, 2));
        m.Steps.Add(new ScriptStep { Code = "sendmidi(\"Program\", 9)\nsendmidi(\"F8\")" });
        Live.Macros.Add(m);
        Live.DryRun(m);
        Assert.IsEmpty(_out);
        Assert.IsEmpty(Live.DrySkips);
        Live.RunMacro(m);
        Assert.AreEqual("Desk B00102, Desk C009, Desk F8", string.Join(", ", _out));
        Midi.SetDevices([], []);
        Live.DryRun(m);
        Assert.IsNotEmpty(Live.DrySkips, "the dry run says that no output is on");
    }

    [TestMethod]
    public void ASlideSendsWhenItGoesLive()
    {
        Midi.SetDevices([], ["Desk"]);
        Live.Slides[1].Actions.Add(Step(MidiSend.Program, 3));
        Live.TakeSlide(1);
        Assert.AreEqual("Desk C003", string.Join(", ", _out));
    }

    /// <summary>A device that sends back what it gets would start the same macro again and again.</summary>
    [TestMethod]
    public void AnEchoOfWhatTheAppSentStartsNothing()
    {
        Midi.SetDevices(["Desk"], ["Desk"]);
        Say("again", "Control 1");
        Midi.Send(Step(MidiSend.Control, 1, 127));
        _now = Environment.TickCount64;
        Midi.Take([0xB0, 1, 127], "Desk", _now);
        Assert.AreEqual("", Live.StageMessage);
        Hear(0xB0, 1, 127);
        Assert.AreEqual("again", Live.StageMessage, "a person pressed it later");
    }

    // ---- The list of controls ----
    [TestMethod]
    public void AChangeOfAControlIsOneStepOfUndo()
    {
        var m = Say("hello", "Note 40");
        Midi.Change("Add", null, new(MidiKind.Note, 36), "SlideNext");
        Midi.Change("Add", null, new(MidiKind.Note, 41), m);
        string All() => string.Join(", ", Midi.Uses().Select(u => $"{u.Signal}: {u.Name}"));
        Assert.AreEqual("Note 36: Next slide, Note 40: Run Say hello, Note 41: Run Say hello", All());
        // From a command to a macro.
        Midi.Change("Change", Midi.Uses()[0], new(MidiKind.Note, 36), m);
        Assert.AreEqual("Note 40: Run Say hello, Note 41: Run Say hello, Note 36: Run Say hello", All());
        UndoStack.Edit.Undo();
        Assert.AreEqual("Note 36: Next slide, Note 40: Run Say hello, Note 41: Run Say hello", All());
        UndoStack.Edit.Redo();
        Midi.Change("Remove", Midi.Uses()[1], null, null);
        Assert.AreEqual("Note 40: Run Say hello, Note 36: Run Say hello", All());
        UndoStack.Edit.Undo();
        Assert.AreEqual("Note 40: Run Say hello, Note 41: Run Say hello, Note 36: Run Say hello", All());
        // Another signal for a trigger that is off: it stays off, in its place.
        m.Triggers[1].IsEnabled = false;
        Midi.Change("Change", Midi.Uses()[1], new(MidiKind.Note, 99), m);
        Assert.AreEqual(("Note 99", false), (m.Triggers[1].Value, m.Triggers[1].IsEnabled));
    }

    // ---- What the library keeps ----
    [TestMethod]
    public void TheLibraryKeepsTheChoices()
    {
        Midi.SetDevices(["Pad"], ["Desk"]);
        Midi.SetControls([new("Control 1", "opacity:slide")]);
        var m = Say("hello", "Note 40, from Pad");
        m.Steps.Add(Step(MidiSend.Bytes, output: "Desk", data: "F8"));
        Restart();
        Assert.AreEqual("Pad Desk Control 1 opacity:slide", $"{Midi.Inputs.Single()} {Midi.Outputs.Single()} {Midi.Controls.Single().Signal} {Midi.Controls.Single().Does}");
        m = Live.Macros.Single(x => x.Name == "Say hello");
        Assert.AreEqual("When MIDI Note 40, from Pad comes", m.Triggers.Single().Summary);
        Assert.AreEqual("Send MIDI F8 to Desk", m.Steps[1].Summary);
        Hear(0x90, 40, 1);
        Assert.AreEqual("hello", Live.StageMessage);
    }

    [TestMethod]
    public void AChosenDeviceThatIsGoneNeedsAttention()
    {
        List<SetupProblem> Found() => SetupChecks.Find([], []).Where(p => p.Area == SetupArea.Midi).ToList();
        Midi.SetDevices(["Pad"], []);
        Assert.IsEmpty(Found(), "Windows has not listed the devices yet");
        Midi.SetHardware([]);
        Assert.AreEqual("Pad is not connected", Found().Single().Text);
        Midi.SetHardware([new("Pad", true, true)]);
        Assert.IsEmpty(Found());
    }

    [TestMethod]
    public async Task AnAgentSetsAControlAndATrigger()
    {
        async Task<string> Run(params string[] words) => (await AgentCommands.Run(new(words[0], [.. words.Skip(1)], [], []))).ToJsonString();
        await Run("set", "setting", "midi", """Controls=[{"Signal":"control 3","Does":"opacity:media"},{"Signal":"Note 5","Does":"SlideNext"}]""");
        Assert.AreEqual("Control 3", Midi.Controls[0].Signal);
        foreach (var bad in new[] { """{"Signal":"Note 200","Does":"SlideNext"}""", """{"Signal":"Note 1","Does":"Search"}""", """{"Signal":"Note 1","Does":"opacity:slide"}""", """{"Signal":"Control 1","Does":"opacity:nothing"}""" })
            await Assert.ThrowsExactlyAsync<CommandException>(() => Run("set", "setting", "midi", $"Controls=[{bad}]"));
        Assert.HasCount(2, Midi.Controls);
        var text = await Run("get", "setting", "midi");
        StringAssert.Contains(text, "devices");
    }
}
