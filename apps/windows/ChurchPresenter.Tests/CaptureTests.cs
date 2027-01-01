using System.Net;
using System.Net.Sockets;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI;
using Windows.Foundation;

namespace ChurchPresenter.Tests;

/// <summary>Recordings and streams: the real encoder of Windows, a real file, and a server in the test. No test sends to the network or opens a microphone.</summary>
[TestClass, DoNotParallelize]
public sealed class CaptureTests
{
    static LiveState Live => LiveState.Current;
    static readonly CaptureFormat Small = new(640, 360, 30, 1_000_000, false, 128_000);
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
        // Runs do not end with the library, so a test must not leave one.
        foreach (var r in Live.CaptureRuns.ToList()) Live.CaptureSays(r, new(false, true, "", "", "", 0, 0));
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static OutputPlan Picture() =>
        new(new(1920, 1080, 1920, 1080, PictureFit.Fill, Colors.Black, [new PlanLayer("a", 1, 0, [new BoxItem(new Rect(0, 0, 1920, 1080), new Paint(Colors.CornflowerBlue))])], 0), new(16 / 9.0), true, 0, null, null);

    static CapturedSound Beep() => new("Beep", () => new TestBeep());

    // ---- Sound ----

    /// <summary>A tone that a device with another clock gives in parts of 10 ms. The answer is the mix on the clock of the app.</summary>
    static float[] Mixed(SoundLine line, double fast, double seconds, Func<double, bool>? sends = null)
    {
        const int rate = 48000, part = 480;
        var mix = new List<float>();
        double heard = 0;
        for (int n = 0; n * 0.01 / fast < seconds; n++)
        {
            double end = (n + 1) * 0.01 / fast;
            var samples = new float[part];
            for (int i = 0; i < part; i++) samples[i] = (float)Math.Sin((end - 0.01 / fast + i / (rate * fast)) * 440 * 2 * Math.PI);
            if (sends?.Invoke(end) ?? true) line.Write(samples, end);
            for (; heard + 0.02 <= end - 0.2; heard += 0.02) { var to = new float[1920]; line.Mix(to, heard, heard + 0.02, 1, 1); mix.AddRange(to.Where((_, i) => i % 2 == 0)); }
        }
        return [.. mix];
    }

    [TestMethod, DataRow(1.0), DataRow(1.0003), DataRow(0.9997)]
    public void SoundStaysWithThePicture(double fast)
    {
        // Ten minutes. A clock that is 0.03 % wrong would be 180 ms off at the end.
        var mix = Mixed(new(48000, 1), fast, 600);
        const double turn = 440 * 2 * Math.PI / 48000;
        // Where the tone is in the last second, against the tone that was sent.
        double sine = 0, cosine = 0;
        for (int i = mix.Length - 48000; i < mix.Length; i++) { sine += mix[i] * Math.Sin(i * turn); cosine += mix[i] * Math.Cos(i * turn); }
        double off = Math.Atan2(cosine, sine) / (440 * 2 * Math.PI);
        Assert.IsTrue(Math.Abs(off) < 0.001, $"the sound is off by {off * 1000:0.00} ms");
        // Three samples of a clean tone follow this rule, and a click does not.
        double click = 0;
        for (int i = 48000 * 5; i < mix.Length - 1; i++) click = Math.Max(click, Math.Abs(mix[i - 1] - 2 * Math.Cos(turn) * mix[i] + mix[i + 1]));
        Assert.IsTrue(click < 0.005, $"a click of {click:0.0000}");
    }

    /// <summary>A sound whose samples say where they are: each second is a tenth of the full level.</summary>
    sealed class Ramp(int rate) : ISamples
    {
        public int Channels => 2;
        public int Take(long at, Span<float> to) { for (int i = 0; i < to.Length; i++) to[i] = (at + i / 2) / (rate * 10f); return to.Length / 2; }
        public void Dispose() { }
    }

    /// <summary>
    /// A recording has what Main plays, at the moment when the room hears it, and nothing of another output. The routes name no channel of a
    /// device, so nobody hears the test.
    /// </summary>
    [TestMethod]
    public void ARecordingHasOnlyTheSoundOfMain()
    {
        static MixedSound New(double start, string output) =>
            new(rate => new Ramp(rate), start, 0) { Wish = new(true, false, 1, 0, new(null, [(0, 99), (1, 99)], output)) };
        using var main = New(0, "main");
        using var others = New(3, "own-test");
        using var preview = New(4, "preview");
        Assert.IsFalse(MainSound.IsHeard);
        using var capture = new CaptureSound([new("The app", null)]);
        capture.Hear();
        Assert.IsTrue(MainSound.IsHeard);
        if (!SpinWait.SpinUntil(() => main.Now > 0.5, 5000)) Assert.Inconclusive("This computer has no sound device.");
        for (int i = 0; i < 40; i++, Thread.Sleep(15)) capture.Hear();
        double now = FrameClock.Now, place = main.Now, from = now - 0.4;
        var mix = new float[48000 / 5 * 2];
        capture.Mix(mix, from, from + 0.2);
        for (int i = 0; i < mix.Length / 2; i += 100)
        {
            Assert.AreEqual(place - 0.4 + i / 48000d, mix[i * 2] * 10, 0.03, "the sound is at its place");
            Assert.AreEqual(mix[i * 2], mix[i * 2 + 1], 1e-6);
            if (i > 0) Assert.AreEqual(100 / 48000d, (mix[i * 2] - mix[(i - 100) * 2]) * 10, 0.002, "no part is missing or comes twice");
        }
    }

    [TestMethod]
    public void ASourceThatPausesComesBackAtTheRightTime()
    {
        var mix = Mixed(new(48000, 1), 1, 6, end => end is < 2 or > 3.5);
        Assert.IsTrue(mix.Skip(48000 * 5 / 2).Take(48000 / 2).All(s => Math.Abs(s) < 0.001), "silent in the pause");
        for (int i = 48000 * 4; i < 48000 * 5; i++) Assert.AreEqual(Math.Sin(i / 48000.0 * 440 * 2 * Math.PI), mix[i], 0.1, $"sample {i}");
    }

    // ---- Files ----

    [TestMethod]
    public void ARecordingIsGoodAlsoWhenTheAppStopsInTheMiddle()
    {
        CaptureReport? last = null;
        var worker = new CaptureWorker("test", Small, () => new FileTarget(_root, FileTarget.NameOf("Test: 1/2"), Small), [Beep()], r => last = r);
        worker.Show(Picture());
        for (int i = 0; i < 100 && last is not { Seconds: > 2.6 }; i++) Thread.Sleep(50);
        // A copy now is what a power cut would leave.
        byte[] cut;
        using (var file = new FileStream(last!.Place, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { cut = new byte[file.Length]; file.ReadExactly(cut); }
        worker.Stop();
        Assert.IsTrue(worker.Join(8000));
        Assert.AreEqual((true, ""), (last.IsOver, last.Problem));

        var early = new Mp4Fragments().Feed(cut);
        Assert.IsTrue(early.Count(s => s.IsPicture) >= 30, $"{early.Count(s => s.IsPicture)} pictures before the end");
        var all = new Mp4Fragments();
        var samples = all.Feed(File.ReadAllBytes(last.Place));
        var pictures = samples.Where(s => s.IsPicture).ToList();
        Assert.IsTrue(pictures.Count >= 70);
        Assert.AreEqual(0, last.Lost, "lost pictures");
        for (int i = 0; i < pictures.Count; i++) { Assert.AreEqual(i / 30.0, pictures[i].Time, 0.001); Assert.AreEqual(i % 60 == 0, pictures[i].IsKey, $"picture {i}"); }
        Assert.AreEqual(pictures.Count / 30.0, samples.Count(s => !s.IsPicture) * 1024 / 48000.0, 0.1, "the sound is as long as the picture");
        Assert.AreEqual(1, all.PictureSetup![0]);
        CollectionAssert.AreEqual(new byte[] { 0x11, 0x90 }, all.SoundSetup![..2], "AAC-LC, 48 kHz, stereo");
    }

    [TestMethod]
    public void AFolderThatTakesNoFileStopsWithTheReason()
    {
        File.WriteAllText(Path.Combine(_root, "taken"), "");
        CaptureReport? last = null;
        var worker = new CaptureWorker("test", Small, () => new FileTarget(Path.Combine(_root, "taken"), "a", Small), [], r => last = r);
        worker.Show(Picture());
        Assert.IsTrue(worker.Join(8000));
        Assert.IsTrue(last!.IsOver);
        StringAssert.Contains(last.Problem, "takes no file");
    }

    // ---- Streams ----

    /// <summary>A server of a video service on this computer. It takes one stream after the other.</summary>
    sealed class Server : IDisposable
    {
        readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        readonly CancellationTokenSource _stop = new();
        public readonly List<List<RtmpMessage>> Streams = [];
        public string? Refuses;
        /// <summary>Closes the first connection after this many pictures.</summary>
        public int BreaksAfter = int.MaxValue;
        public string Key = "";
        public bool Left;

        public Server() { _listener.Start(); _ = Task.Run(RunAsync); }
        public string Address => $"rtmp://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/live";

        async Task RunAsync()
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                try { await ServeAsync(new(client.GetStream())); }
                catch (Exception e) when (e is IOException or EndOfStreamException) { }
            }
        }

        async Task ServeAsync(RtmpLink link)
        {
            await link.GreetAsync(true, _stop.Token);
            var got = new List<RtmpMessage>();
            lock (Streams) Streams.Add(got);
            Task Say(params object?[] words) => link.SendAsync(3, new(20, 0, 0, RtmpLink.Pack(words)), _stop.Token);
            await link.GrowAsync(_stop.Token);
            while (true)
            {
                var m = await link.ReadAsync(_stop.Token);
                if (m.Kind != 20) { lock (Streams) got.Add(m); if (Streams.Count == 1 && got.Count(x => x.Kind == 9) > BreaksAfter) return; continue; }
                var words = RtmpLink.Unpack(m.Body);
                switch (words[0])
                {
                    case "connect": await Say("_result", words[1], null, new List<(string, object?)> { ("code", "NetConnection.Connect.Success") }); break;
                    case "createStream": await Say("_result", words[1], null, 1); break;
                    case "publish":
                        Key = (string)words[3]!;
                        await Say("onStatus", 0, null, new List<(string, object?)> { ("level", Refuses is null ? "status" : "error"), ("code", Refuses is null ? "NetStream.Publish.Start" : "NetStream.Publish.BadName"), ("description", Refuses ?? "") });
                        break;
                    case "deleteStream": Left = true; return;
                }
            }
        }

        public void Dispose() { _stop.Cancel(); _listener.Dispose(); }
    }

    static (CaptureWorker, List<CaptureReport>) Stream(Server server)
    {
        var said = new List<CaptureReport>();
        var address = server.Address;
        var worker = new CaptureWorker("test", Small, () => new StreamTarget(address, "dummy-key", Small), [Beep()], r => { lock (said) said.Add(r); });
        worker.Show(Picture());
        return (worker, said);
    }

    [TestMethod]
    public void AStreamStartsWithTheSetupAndAWholePicture()
    {
        using var server = new Server();
        var (worker, said) = Stream(server);
        Thread.Sleep(4000);
        worker.Stop();
        Assert.IsTrue(worker.Join(8000));
        Assert.AreEqual("", said[^1].Problem);
        Assert.AreEqual("dummy-key", server.Key);
        Assert.IsTrue(server.Left, "it told the server that it ends");
        var media = server.Streams.Single().Where(m => m.Kind is 8 or 9).ToList();
        CollectionAssert.AreEqual(new byte[] { 0x17, 0 }, media[0].Body[..2]);
        CollectionAssert.AreEqual(new byte[] { 0xAF, 0 }, media[1].Body[..2]);
        CollectionAssert.AreEqual(new byte[] { 0x17, 1 }, media[2].Body[..2]);
        foreach (int kind in new[] { 8, 9 }) { var times = media.Where(m => m.Kind == kind).Select(m => (int)m.Time).ToList(); Assert.IsTrue(times.Zip(times.Skip(1)).All(t => t.Second >= t.First && t.Second - t.First < 60), $"even times of kind {kind}"); }
        Assert.IsTrue(media.Count(m => m.Kind == 9) > 90);
    }

    [TestMethod]
    public void AStreamComesBackAfterTheConnectionBroke()
    {
        using var server = new Server { BreaksAfter = 25 };
        var (worker, said) = Stream(server);
        for (int i = 0; i < 200 && !(server.Streams.Count > 1 && server.Streams[1].Count > 20); i++) Thread.Sleep(50);
        worker.Stop();
        Assert.IsTrue(worker.Join(8000));
        Assert.AreEqual("", said[^1].Problem);
        Assert.IsTrue(said.Exists(r => r.Trouble.Contains("connection broke")), string.Join("|", said.Select(r => r.Trouble).Distinct()));
        var again = server.Streams[1].Where(m => m.Kind is 8 or 9).ToList();
        CollectionAssert.AreEqual(new byte[] { 0x17, 0 }, again[0].Body[..2], "the setup comes again");
        CollectionAssert.AreEqual(new byte[] { 0x17, 1 }, again[2].Body[..2], "it goes on with a whole picture");
    }

    [TestMethod]
    public void AWrongKeyStopsTheStreamAndIsNotInTheMessage()
    {
        using var server = new Server { Refuses = "Nobody knows dummy-key here" };
        var (worker, said) = Stream(server);
        Assert.IsTrue(worker.Join(10000));
        StringAssert.Contains(said[^1].Problem, "refused");
        Assert.IsFalse(said[^1].Problem.Contains("dummy-key"));
    }

    // ---- The live state and the library ----

    static CapturePreset Add(CapturePreset preset) { ContentLists.Add("Add", preset); return preset; }

    [TestMethod]
    public void ACaptureRunsUntilItIsStopped()
    {
        var preset = Add(new() { Name = "Recording" });
        Live.StartCapture(preset);
        Live.StartCapture(preset);
        var run = Live.CaptureRuns.Single();
        Assert.AreEqual(CaptureState.Starting, run.State);
        Assert.AreEqual("running now", ContentLists.Kept(preset));
        preset.VideoMbit = 40;
        Assert.AreEqual(6, run.Settings.VideoMbit, "a change counts from the next start");
        Live.CaptureSays(run, new(true, false, "", "the network is slow", "a.mp4", 61, 0));
        Assert.AreEqual("Recording · 1:01 · the network is slow", run.Line);
        Live.StopCapture(preset);
        Assert.AreEqual(CaptureState.Stopping, run.State);
        Live.CaptureSays(run, new(false, true, "", "", "a.mp4", 62, 0));
        Assert.AreEqual(0, Live.CaptureRuns.Count);
        Live.StartCapture(preset);
        Live.CaptureSays(Live.CaptureRuns[0], new(false, true, "the disk is full", "", "a.mp4", 5, 0));
        Assert.AreEqual((CaptureState.Failed, false), (Live.CaptureRuns[0].State, Live.IsCapturing(preset)));
        Live.StartCapture(preset);
        Assert.AreEqual(CaptureState.Starting, Live.CaptureRuns.Single().State, "a new start forgets the failure");
    }

    [TestMethod]
    public void AStreamIsLiveOnlyWhenItReachedItsServer()
    {
        var preset = Add(new() { Name = "Stream", To = CaptureTo.File });
        Live.StartCapture(preset);
        var run = Live.CaptureRuns.Single();
        run.Settings.To = CaptureTo.Stream;
        Live.CaptureSays(run, new(false, false, "", "example.com does not answer", "", 12, 0));
        Assert.AreEqual((CaptureState.Starting, "Connects… · example.com does not answer"), (run.State, run.Line));
        Live.CaptureSays(run, new(true, false, "", "", "", 15, 0));
        Assert.AreEqual((CaptureState.On, "Live · 0:15"), (run.State, run.Line));
        Live.CaptureSays(run, new(true, false, "", "the connection broke", "", 20, 0));
        Assert.AreEqual("Live · 0:20 · the connection broke", run.Line);
    }

    [TestMethod]
    public void ADoubleClickOnStartDoesNotStopTheRecording()
    {
        var preset = Add(new() { Name = "Recording" });
        for (int i = 0; i < 4; i++) Live.PressCapture(preset);
        Assert.AreEqual(CaptureState.Starting, Live.CaptureRuns.Single().State);
        Thread.Sleep(700);
        Live.PressCapture(preset);
        Assert.AreEqual(CaptureState.Stopping, Live.CaptureRuns.Single().State, "a later click stops it");
    }

    [TestMethod]
    public void AStreamWithoutAnAddressOrAKeyDoesNotStart()
    {
        var preset = Add(new() { Name = "Stream", To = CaptureTo.Stream });
        StringAssert.Contains(preset.Missing(), "server address");
        preset.Server = "https://example.com/live";
        StringAssert.Contains(preset.Missing(), "server address");
        preset.Server = "rtmp://example.com";
        StringAssert.Contains(preset.Missing(), "the part after the name of the server");
        preset.Server = "rtmps://example.com/live";
        StringAssert.Contains(preset.Missing(), "stream key");
        preset.Screen = "no-such-screen";
        StringAssert.Contains(preset.Missing(), "its screen is deleted");
        Live.StartCapture(preset);
        var run = Live.CaptureRuns.Single();
        Assert.AreEqual((CaptureState.Failed, false, true), (run.State, Live.IsCapturing(preset), run.NeverStarted));
        StringAssert.StartsWith(run.Line, "Did not start: it needs a screen");
        Live.ForgetCapture(run);
    }

    [TestMethod]
    public void AMacroStartsACaptureAndFollowsItsName()
    {
        var preset = Add(new() { Name = "Recording" });
        var macro = new Macro { Name = "Begin", Steps = { new CaptureStep { Capture = "Recording" }, new ScriptStep { Code = "capture(\"Recording\", false)" } } };
        Live.Macros.Add(macro);
        AppLibrary.SaveNow();
        ContentLists.Rename(preset, "Sunday file");
        Assert.AreEqual("Sunday file", ((CaptureStep)macro.Steps[0]).Capture);
        Assert.AreEqual("capture(\"Sunday file\", false)", ((ScriptStep)macro.Steps[1]).Code);
        AppLibrary.SaveNow();
        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("Sunday file", Captures.All.Single().Name);
        Assert.IsInstanceOfType<CaptureStep>(Live.Macros.First(m => m.Name == "Begin").Steps[0]);
    }

    [TestMethod, DataRow(1080, 16 / 9.0, 1920, 1080), DataRow(2160, 16 / 9.0, 3840, 2160), DataRow(1080, 32 / 9.0, 3840, 1080), DataRow(2160, 32 / 9.0, 4096, 1152), DataRow(1080, 1324 / 993.0, 1440, 1080)]
    public void ThePictureHasTheShapeOfTheScreen(int height, double shape, int width, int high) =>
        Assert.AreEqual((width, high), new CapturePreset { Height = height }.SizeFor(shape));

    [TestMethod]
    public void WordsOfACommandComeBack()
    {
        var back = RtmpLink.Unpack(RtmpLink.Pack("connect", 1, null, true, new List<(string, object?)> { ("app", "live"), ("n", 2.5) }));
        Assert.AreEqual(5, back.Count);
        Assert.AreEqual(("connect", 1.0, null, true), (back[0], back[1], back[2], back[3]));
        Assert.AreEqual("live", ((Dictionary<string, object?>)back[4]!)["app"]);
    }
}
