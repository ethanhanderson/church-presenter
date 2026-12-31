using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>Audio inputs: when they are on, how the library keeps them, and the buffer between two clocks. No test turns a microphone on or plays a sound.</summary>
[TestClass, DoNotParallelize]
public sealed class AudioInputTests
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

    [TestCleanup]
    public void Stop()
    {
        foreach (var l in Live.Layers) l.IsOn = false;
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    [TestMethod]
    public void ThePeakMarkHoldsAndThenFalls()
    {
        var mark = new Controls.PeakMark();
        Assert.AreEqual(80, mark.Step(80, 0.1), 1e-9);
        for (int i = 0; i < 15; i++) Assert.AreEqual(80, mark.Step(20, 0.1), 1e-9, "it holds");
        Assert.AreEqual(76, mark.Step(20, 0.1), 1e-6, "24 dB each second");
        Assert.AreEqual(78, mark.Step(78, 0.1), 1e-9, "a new peak takes it");
        for (int i = 0; i < 15; i++) mark.Step(0, 0.1);
        Assert.AreEqual(58, mark.Step(0, 0.5), 1e-6, "a slow UI thread does not change the fall");
        Assert.AreEqual(50, mark.Step(50, 1), 1e-9, "never below the level");
        mark.Clear();
        Assert.AreEqual(0, mark.At);
    }

    [TestMethod]
    public void EachChannelOfTheRoomHasALevelWhileMainPlays()
    {
        object song = new(), lobby = new();
        int changes = 0;
        void Count() => changes++;
        LiveSignals.RoomChanged += Count;
        try
        {
            Assert.IsFalse(LiveSignals.IsRoomOn);
            LiveSignals.Loud(lobby, 1, 1, null);
            Assert.IsFalse(LiveSignals.IsRoomOn, "Another output is not the room.");
            Assert.AreEqual(1, LiveSignals.Sound, 0.001, "A shader follows each output.");
            LiveSignals.Loud(song, 0, 0, [(0, 3), (1, 4)]);
            Assert.IsTrue(LiveSignals.IsRoomOn, "A silent song plays.");
            Assert.AreEqual(0, LiveSignals.RoomLevel(3));
            LiveSignals.Loud(song, 0.1, 1, [(0, 3), (1, 4)]);
            Assert.AreEqual(100 - 100 / 3.0, LiveSignals.RoomLevel(3), 0.001, "-20 dB on a scale of 60 dB.");
            Assert.AreEqual(100, LiveSignals.RoomLevel(4), 0.001, "Each side has its own level.");
            Assert.AreEqual(0, LiveSignals.RoomLevel(1), "The song does not go there.");
            Assert.AreEqual(1, changes);
            LiveSignals.End(song);
            Assert.IsFalse(LiveSignals.IsRoomOn);
            Assert.AreEqual(2, changes);
        }
        finally { LiveSignals.RoomChanged -= Count; LiveSignals.End(song); LiveSignals.End(lobby); }
    }

    [TestMethod]
    public void TheMetersAreTheChannelsThatMainSends()
    {
        var setup = AudioSetup.Current;
        var main = setup.Output("main");
        (int, int)[] before = [.. main.Routes];
        try
        {
            main.ClearRoutes();
            CollectionAssert.AreEqual(new[] { 1, 2 }, setup.RoomChannels.Select(c => c.Number).ToArray(), "without a route");
            foreach (int ch in new[] { 4, 3, 1 }) main.SetRoute(ch, ch == 1 ? 1 : 2, true);
            CollectionAssert.AreEqual(new[] { 1, 3, 4 }, setup.RoomChannels.Select(c => c.Number).ToArray());
            CollectionAssert.AreEquivalent(new[] { (0, 3), (1, 4) }, SoundPath.Of(main, 1).InRoom);
            CollectionAssert.AreEquivalent(new[] { (0, 1) }, SoundPath.Of(main, 0).InRoom, "channel 2 goes nowhere");
            main.SetChannelMuted(4, true);
            CollectionAssert.AreEquivalent(new[] { (0, 3) }, SoundPath.Of(main, 1).InRoom, "a channel with mute is silent, and its meter stays");
            Assert.AreEqual(3, setup.RoomChannels.Count);
            Assert.IsNull(SoundPath.Of(setup.Output("preview"), 0).InRoom);
        }
        finally
        {
            main.UnmuteAll();
            main.ClearRoutes();
            foreach (var (app, device) in before) main.SetRoute(app, device, true);
        }
    }

    [TestMethod]
    public void EachSideHasItsOwnPeak()
    {
        Assert.AreEqual((0.5f, 0.9f), MixedSound.Loudest([0.1f, -0.9f, -0.5f, 0.2f], 2));
        Assert.AreEqual((0.9f, 0.9f), MixedSound.Loudest([0.1f, -0.9f, -0.5f], 1), "one channel is on both sides");
        Assert.AreEqual((0.1f, 0.2f), MixedSound.Loudest([0.1f, 0.2f, 1], 3), "nobody hears the third one");
    }

    [TestMethod]
    public void OneMuteIsForEachInputThatIsOn()
    {
        AudioInput pulpit = Add("Pulpit"), choir = Add("Choir"), spare = Add("Spare");
        Live.TurnInput(pulpit, true);
        Live.TurnInput(choir, true);
        Live.MuteInput(choir, true);
        Live.MuteHeardInputs(true);
        Assert.IsTrue(pulpit.IsMuted && choir.IsMuted && !spare.IsMuted);
        Live.MuteHeardInputs(false);
        Assert.IsFalse(pulpit.IsMuted);
        Assert.IsTrue(choir.IsMuted, "The operator muted this one before.");
        Live.MuteInput(pulpit, true);
        Live.MuteHeardInputs(false);
        Assert.IsFalse(pulpit.IsMuted || choir.IsMuted, "Each was muted on its own, so the end is for all.");
    }

    [TestMethod]
    public void TheMeterOfAnInputRestsWhileItIsOff()
    {
        var mic = Add("Pulpit");
        var row = new Controls.AudioInputRow(mic);
        row.Update(null);
        Assert.IsNull(row.Level);
        Live.TurnInput(mic, true);
        row.Update(null);
        Assert.IsNotNull(row.Level);
        Live.TurnInput(mic, false);
        row.Update(null);
        Assert.IsNull(row.Level);
    }

    static AudioInput Add(string name)
    {
        var input = new AudioInput { Name = name, DeviceName = "Desk", Device = "id-1", Channel = 3, Mono = true, Volume = 0.5, DelayMs = 80, Pair = 1 };
        ContentLists.Add("Add audio input", input);
        return input;
    }

    static VideoInput Camera(string sound)
    {
        var input = new VideoInput { Name = "Camera 1", Source = VideoSource.TestPicture, Sound = sound };
        ContentLists.Add("Add video input", input);
        return input;
    }

    [TestMethod]
    public void AnInputIsOnOnlyByAClickOrByItsPicture()
    {
        var mic = Add("Pulpit");
        Camera("Pulpit");
        Assert.IsFalse(Live.IsHeard(mic), "new");
        Live.TurnInput(mic, true);
        Assert.IsTrue(Live.IsHeard(mic));
        Assert.AreEqual("on now", ContentLists.Kept(mic));
        Live.TurnInput(mic, false);
        Assert.IsFalse(Live.IsHeard(mic));

        Live.Cue("media", MediaBin.Find("Camera 1")!.ToCue());
        Assert.AreEqual("Camera 1", Live.PictureSounds()[mic].Name);
        // The switch of the operator is another one, so it does not take the sound of the picture away.
        Live.TurnInput(mic, true);
        Live.L("media").IsOn = false;
        Assert.IsTrue(Live.IsHeard(mic), "the operator still has it on");
        Live.TurnInput(mic, false);
        Assert.IsFalse(Live.IsHeard(mic));
    }

    [TestMethod]
    public void AMuteStaysUntilTheOperatorTurnsTheInputOnAgain()
    {
        var mic = Add("Pulpit");
        Live.TurnInput(mic, true);
        Live.MuteInput(mic, true);
        Live.TurnInput(mic, true);
        Assert.IsTrue(mic.IsMuted, "it was on");
        Live.TurnInput(mic, false);
        Live.TurnInput(mic, true);
        Assert.IsFalse(mic.IsMuted);
    }

    [TestMethod]
    public void TheLibraryKeepsAnInputAndNotThatItIsOn()
    {
        var mic = Add("Pulpit");
        var camera = Camera("Pulpit");
        var macro = new Macro { Name = "Sermon" };
        macro.Steps.Add(new ScriptStep { Code = "input(\"Pulpit\", true)\nmute(\"Pulpit\", false)" });
        Live.Macros.Add(macro);
        Live.TurnInput(mic, true);
        ContentLists.Rename(mic, "Lectern");
        Assert.AreEqual("Lectern", camera.Sound);
        Assert.AreEqual("input(\"Lectern\", true)\nmute(\"Lectern\", false)", ((ScriptStep)macro.Steps[0]).Code);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        Open();
        var back = AudioInputs.Find("Lectern")!;
        Assert.AreEqual(mic.Id, back.Id);
        Assert.AreEqual((SoundSource.Device, "id-1", "Desk", 3, true), back.From);
        Assert.AreEqual((0.5, 80, 1), (back.Volume, back.DelayMs, back.Pair));
        Assert.AreEqual("Lectern", ((VideoInput)MediaBin.Find("Camera 1")!.Content!).Sound);
        Assert.IsFalse(Live.IsHeard(back), "each start begins with every input off");
    }

    [TestMethod]
    public void AnInputThatAnUndoBringsBackIsOff()
    {
        var mic = Add("Pulpit");
        Live.TurnInput(mic, true);
        UndoStack.Edit.Undo();
        Assert.IsNull(AudioInputs.Find("Pulpit"));
        UndoStack.Edit.Redo();
        Assert.AreSame(mic, AudioInputs.Find("Pulpit"));
        Assert.IsFalse(Live.IsHeard(mic));

        ContentLists.Delete(mic);
        Assert.IsNull(AudioInputs.Find("Pulpit"));
        Trash.Undo();
        Assert.AreSame(mic, AudioInputs.Find("Pulpit"));
        ContentLists.Delete(mic);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.RestoreDeleted(AppLibrary.RecentlyDeleted().Single(d => d.Id == mic.Id));
        Assert.AreEqual(3, AudioInputs.Find("Pulpit")?.Channel);
    }

    [TestMethod]
    public void AScriptTurnsAnInputOnAndADryRunDoesNot()
    {
        var mic = Add("Pulpit");
        var macro = new Macro { Name = "Sermon" };
        macro.Steps.Add(new ScriptStep { Code = "input(\"pulpit\", true)\nmute(\"Pulpit\")\ninput(\"Choir\", true)" });
        Live.DryRun(macro);
        Assert.IsFalse(mic.IsOn || mic.IsMuted);
        CollectionAssert.AreEqual(new[] { "No audio input named Choir" }, Live.DrySkips.ToArray());
        Live.RunMacro(macro, "a test");
        Assert.IsTrue(mic is { IsOn: true, IsMuted: true });
    }

    [TestMethod]
    public void AnInputFindsItsDeviceByTheIdAndThenByTheName()
    {
        SoundInputDevice[] all = [new("a", "Desk", 2), new("b", "Desk", 8), new("c", "Capture card", 2)];
        Assert.AreEqual("b", SoundInputDevices.Match(all, new() { Device = "B", DeviceName = "Desk" })?.Id);
        Assert.AreEqual("a", SoundInputDevices.Match(all, new() { Device = "gone", DeviceName = "Desk" })?.Id);
        Assert.AreEqual("c", SoundInputDevices.Match(all, new() { DeviceName = "capture" })?.Id);
        Assert.IsNull(SoundInputDevices.Match(all, new()));
        Assert.AreEqual("{0.0.1.00000000}.{5f23ab69-6181-4f4a-81a4-45414013aac8}", MicrophoneFeed.EndpointId(@"\\?\SWD#MMDEVAPI#{0.0.1.00000000}.{5f23ab69-6181-4f4a-81a4-45414013aac8}#{2eef81be-33fa-4800-9670-1cd474972c3f}"));
    }

    /// <summary>A mute of a device channel takes it from each sound, and a tone on one needs no route.</summary>
    [TestMethod]
    public void AShortLookAtAnotherDeviceKeepsTheRoutes()
    {
        var audio = AudioSetup.Current;
        AudioDevice desk = new("Desk", 8), phones = new("Phones", 2);
        audio.SetHardware(new[] { desk, phones });
        int channels = audio.ChannelCount;
        audio.ChannelCount = 2;
        var o = audio.Add("Band", desk);
        try
        {
            o.ClearRoutes();
            o.EditRoutes("Route", () => { o.SetRoute(1, 5, true); o.SetRoute(2, 6, true); });
            o.Choose(phones);
            Assert.AreEqual(2, o.RouteCount, "the usual ones");
            o.Choose(desk);
            CollectionAssert.AreEquivalent(new[] { (1, 5), (2, 6) }, o.Routes.ToArray());
            audio.ChannelCount = 4;
            o.SetRoute(4, 8, true);
            audio.ChannelCount = 2;
            Assert.IsFalse(o.IsRouted(4, 8));
            audio.ChannelCount = 4;
            Assert.IsTrue(o.IsRouted(4, 8));
            audio.ChannelCount = 2;
            o.EditRoutes("Clear", o.ClearRoutes);
            UndoStack.Edit.Undo();
            CollectionAssert.AreEquivalent(new[] { (1, 5), (2, 6) }, o.Routes.ToArray());

            o.SetChannelTone(1, true);
            o.SetDeviceTone(3, true);
            Assert.Contains("test tone", o.Summary);
            o.StopTones();
            Assert.IsFalse(o.AnyTone);
            o.SetChannelMuted(1, true);
            Assert.Contains("muted", o.Summary);
            Assert.IsTrue(SetupChecks.Find().Any(p => p.Item == o));
        }
        finally { audio.Remove(o); audio.ChannelCount = channels; audio.SetHardware(Array.Empty<AudioDevice>()); }
    }

    [TestMethod]
    public void AChannelOfTheDeviceHasItsOwnMuteAndTone()
    {
        var audio = AudioSetup.Current;
        var main = audio.Output("main");
        try
        {
            audio.SetHardware([new("Desk", 4)]);
            main.Device = main.Devices.First(d => d.Name == "Desk");
            main.AutoRoute();
            main.SetDeviceMuted(2, true);
            CollectionAssert.AreEquivalent(new[] { (0, 1) }, SoundPath.Of(main, 0).Routes);
            main.ClearRoutes();
            main.SetDeviceTone(2, true);
            main.SetDeviceTone(4, true);
            CollectionAssert.AreEquivalent(new[] { (0, 4) }, SoundPath.OfTone(main).Routes);
            Assert.AreEqual((0d, 1d), (AudioSetup.LevelOf(main), AudioSetup.ToneLevelOf(main)));
            main.UnmuteAll();
            Assert.AreEqual(2, SoundPath.OfTone(main).Routes.Length);
            audio.SetHardware([new("Desk", 2)]);
            main.TrimRoutes();
            CollectionAssert.AreEquivalent(new[] { (0, 2) }, SoundPath.OfTone(main).Routes);
        }
        finally
        {
            for (int d = 1; d <= 4; d++) main.SetDeviceTone(d, false);
            main.UnmuteAll();
            audio.SetHardware([]);
            main.Device = main.Devices.First(d => d.Name == AudioDevice.Default.Name);
            main.AutoRoute();
        }
    }

    // ---- The buffer between two clocks ----

    /// <summary>
    /// An hour with a source whose clock is wrong by this many parts in a million, in packets of 10 ms that come up to 4 ms late, and a player
    /// that takes 10 ms at a time. The sound must never run empty, and must stay where it was.
    /// </summary>
    [TestMethod]
    [DataRow(0)]
    [DataRow(200)]
    [DataRow(-200)]
    [DataRow(1000)]
    [DataRow(-1000)]
    public void TheSoundStaysInTimeWhenTheClocksDrift(int parts)
    {
        const int rate = 48000, packet = 480, block = 240;
        const double wait = 0.03;
        var random = new Random(1);
        var buffer = new LiveBuffer(rate, 1, 1);
        var samples = new float[packet];
        var to = new float[block];
        double speed = 1, queued = 0, taken = 0, nextTake = 0.1004, late = 0, worst = 0, first = 0;
        long packets = 0, added = 0, gaps = 0;
        bool runs = false;
        double Came(long sample) => sample / (rate * (1 + parts / 1e6));
        for (double now = 0; now < 3600; now += 0.005)
        {
            while (Came((packets + 1) * packet) + late <= now)
            {
                buffer.Write(samples, Came(++packets * packet));
                late = random.NextDouble() * 0.004;
            }
            if (now < 0.1) continue;
            if (!runs) { buffer.Begin(now, wait); runs = true; }
            // The player takes a little more or less than 10 ms of the sound, by its speed.
            for (; nextTake <= now; nextTake += 0.01)
            {
                double takes = packet * speed;
                if (queued < takes) gaps++;
                takes = Math.Min(takes, queued);
                (queued, taken) = (queued - takes, taken + takes);
            }
            speed = buffer.Follow(now, (long)taken, wait);
            while (added - taken < block * 12 && buffer.Next(to)) { queued += block; added += block; }
            // The speed finds the drift in the first two minutes.
            if (now > 120) worst = Math.Max(worst, Math.Abs(buffer.Error)); else first = Math.Max(first, Math.Abs(buffer.Error));
        }
        Assert.IsLessThanOrEqualTo(1, gaps, "the first take comes before the first block");
        Assert.IsLessThan(0.01, first, "seconds off while the speed finds the drift");
        Assert.IsLessThan(0.002, worst, "seconds off after that");
        Assert.AreEqual(1 + parts / 1e6, speed, 0.0002);
        Console.WriteLine($"{parts} ppm: {first * 1000:0.0} ms off at first and then {worst * 1000:0.00} ms at most, speed {(speed - 1) * 1e6:0} ppm, {gaps} gaps");
    }

    [TestMethod]
    public void TheBufferGivesTheSampleThatWaitedAsLongAsItMust()
    {
        var buffer = new LiveBuffer(1000, 2, 1);
        for (int p = 0; p < 150; p++) buffer.Write(Enumerable.Range(p * 10, 10).SelectMany(i => new[] { i, -(float)i }).ToArray(), (p + 1) * 0.01);
        var to = new float[4];
        // The newest sample came at 1.5 s, and it is 1.52 s now.
        buffer.Begin(1.52, 0.5);
        Assert.IsTrue(buffer.Next(to));
        CollectionAssert.AreEqual(new[] { 1020f, -1020, 1021, -1021 }, to);
        buffer.Begin(1.5, 0.001);
        Assert.IsFalse(buffer.Next(to), "the second sample is not there yet");
        // Longer than the buffer holds, and before the first sample: silence.
        buffer.Begin(1.5, 1.4);
        Assert.IsTrue(buffer.Next(to));
        CollectionAssert.AreEqual(new float[4], to);
    }
}
