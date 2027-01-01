using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.Graphics.Canvas;
using Windows.Media.Playback;

namespace ChurchPresenter.Tests;

/// <summary>Video inputs: their place in the media bin, in the live state and in the plans, and the test picture in a real player. No test turns a camera on.</summary>
[TestClass, DoNotParallelize]
public sealed class InputTests
{
    static LiveState Live => LiveState.Current;
    static Screen Main => Live.ScreensIn(ScreenGroup.Audience).First();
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

    static VideoInput Add(string name)
    {
        var input = new VideoInput { Name = name, DeviceName = "Pulpit camera", Device = "id-1" };
        VideoInputs.All.Add(input);
        ContentLists.Publish(input);
        return input;
    }

    static PlanItem Item(Func<string, int>? clip) => new PlanBuilder(_ => new(1.33, 1.08), _ => 0, null, clip).Build(Live.Snapshot(), Main, 16 / 9.0).Layers.First(l => l.Key == "media").Items[0];

    [TestMethod]
    public void AnInputOnALayerIsLiveOnTheOutputsAndACardElsewhere()
    {
        var input = Add("Camera 1");
        Live.Cue("media", MediaBin.Find("Camera 1")!.ToCue());
        Assert.AreEqual(7, (Item(name => name == "Camera 1" ? 7 : 0) as VideoItem)?.Video);
        // Black here would be solid in the key, and cover the camera of a video mixer.
        Assert.AreEqual((byte?)0, (Item(_ => 0) as BoxItem)?.Fill.A.A, "clear while there is no picture");
        Assert.AreEqual((byte?)0, (Item(_ => 7) as VideoItem)?.Paint.A.A, "clear until the first picture");
        Assert.IsInstanceOfType<GroupItem>(Item(null));

        // A rename reaches what is live, and the layer goes on.
        ContentLists.Rename(input, "Pulpit");
        Assert.IsTrue(Live.L("media").IsOn);
        Assert.AreEqual(7, (Item(name => name == "Pulpit" ? 7 : 0) as VideoItem)?.Video);
    }

    /// <summary>A preview that shows only the still of a video looks like a video that does not start.</summary>
    [TestMethod]
    public void ALivePreviewPlaysTheVideosAndASnapshotShowsTheStill()
    {
        bool live = true;
        Live.Cue("media", new LayerCue("Countdown", MediaKind.Video, 60));
        var builder = PlanBuilder.ForPreview(_ => new(1.33, 1.08), () => live, layer => layer == "media" ? 7 : 0, _ => 0, _ => true);
        PlanLayer Layer() => builder.Build(Live.Snapshot(), Main, 16 / 9.0).Layers.First(l => l.Key == "media");
        Assert.AreEqual(7, (Layer().Items[0] as VideoItem)?.Video);
        Assert.AreEqual(0.45, Layer().Opacity, 0.001);
        live = false;
        Assert.IsNotInstanceOfType<VideoItem>(Layer().Items[0]);
        Assert.AreEqual(1, Layer().Opacity);
    }

    [TestMethod]
    public void TheLibraryKeepsAnInputAndTheSlideThatUsesIt()
    {
        var added = Add("Camera 1");
        (added.Filters, added.DelayMs) = ([new("Blur", ShaderValues.None)], 120);
        var item = Live.Items.First(i => i.Slides.Count > 0);
        var slide = item.Slides[0];
        slide.Media = new(MediaKind.Input, "Camera 1");
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        var id = MediaBin.Find("Camera 1")!.Id;
        ContentLists.Rename((VideoInput)MediaBin.Find("Camera 1")!.Content!, "Pulpit");
        Assert.AreEqual("Pulpit", slide.Media.Name);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        Open();
        var back = MediaBin.Find("Pulpit");
        Assert.AreEqual(id, back?.Id);
        Assert.AreEqual((VideoSource.Device, "id-1", "Pulpit camera"), ((VideoInput)back!.Content!).From);
        Assert.AreEqual("Blur", back.Filters.Single().Name);
        Assert.AreEqual(120, ((VideoInput)back.Content!).DelayMs);
        Assert.AreEqual("Pulpit camera", back.Meta);
        Assert.IsFalse(back.IsMissing);
    }

    [TestMethod]
    public void AnInputSharesItsNamesWithTheMediaItems()
    {
        Add("Camera 1");
        var other = Add("Camera 2");
        ContentLists.Rename(other, "camera 1");
        Assert.AreEqual("camera 1 2", other.Name);
        ContentLists.Delete(other);
        Assert.IsNull(MediaBin.Find("camera 1 2"));
        Trash.Undo();
        Assert.AreSame(other, MediaBin.Find("camera 1 2")?.Content);
    }

    [TestMethod]
    public void AnInputFindsItsDeviceByTheIdAndThenByTheName()
    {
        VideoDevice[] all = [new("usb-1", "Pulpit camera"), new("usb-2", "Pulpit camera"), new("usb-3", "Capture card HDMI")];
        Assert.AreEqual("usb-2", VideoDevices.Match(all, new() { Device = "USB-2", DeviceName = "Pulpit camera" })?.Id);
        Assert.AreEqual("usb-1", VideoDevices.Match(all, new() { Device = "gone", DeviceName = "Pulpit camera" })?.Id);
        Assert.AreEqual("usb-3", VideoDevices.Match(all, new() { DeviceName = "capture card" })?.Id);
        Assert.IsNull(VideoDevices.Match(all, new() { Device = "gone", DeviceName = "Wide" }));
        Assert.IsNull(VideoDevices.Match(all, new()));
    }

    [TestMethod]
    public void TheLargestSmoothPictureUpToFullHdIsUsed()
    {
        static string? Best(params (uint W, uint H, double Rate)[] all) => InputFeed.Best(all.Select(f => $"{f.W} {f.H} {f.Rate}"), t => t.Split(' ') is var p ? (uint.Parse(p[0]), uint.Parse(p[1]), double.Parse(p[2])) : default);
        Assert.AreEqual("1920 1080 60", Best((640, 480, 30), (3840, 2160, 30), (1920, 1080, 5), (1920, 1080, 30), (1920, 1080, 60), (1280, 720, 90)));
        Assert.AreEqual("1280 720 30", Best((1920, 1080, 5), (1280, 720, 30)));
        Assert.IsNull(Best((160, 120, 5)));
    }

    /// <summary>Two outputs get the same frames, one of them with a delay. The line of the test picture says how far apart they are.</summary>
    [TestMethod]
    public async Task ADelayShowsAnEarlierPictureAndCostsOnlyWhatItNeeds()
    {
        const double later = 0.3;
        using var device = new CanvasDevice();
        using var player = new MediaPlayer { IsVideoFrameServerEnabled = true, RealTimePlayback = true, IsMuted = true };
        using var feed = await InputFeed.OpenAsync(new() { Source = VideoSource.TestPicture }, false, _ => { });
        using VideoFrames now = new(device, 640, 360), late = new(device, 640, 360);
        double wait = later, apart = double.NaN;
        int frames = 0;
        TaskCompletionSource delayed = new(), ended = new();
        // Only the line is white in the row of the bars, and it goes 632 points in 119 pictures.
        static int Line(CanvasBitmap? picture) { var row = picture!.GetPixelBytes(0, 100, 640, 1); return Enumerable.Range(0, 640).First(x => row[x * 4] > 215 && row[x * 4 + 1] > 215 && row[x * 4 + 2] > 215); }
        player.VideoFrameAvailable += (p, _) =>
        {
            double at = FrameClock.Now;
            now.Take(p, at, 0);
            late.Take(p, at, Volatile.Read(ref wait));
            int n = Interlocked.Increment(ref frames);
            if (n is not (45 or 55)) return;
            using (device.Lock()) apart = (Line(now.At(at)) - Line(late.At(at))) * 119.0 / 632 / 30;
            if (n == 45) delayed.TrySetResult(); else ended.TrySetResult();
        };
        player.Source = feed.Source;
        player.Play();
        await delayed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(later, apart, 0.07);
        Assert.AreEqual(4, now.Count);
        Assert.IsInRange(9, 16, late.Count, "30 pictures each second for 0.3 seconds, and a few more");
        Volatile.Write(ref wait, 0);
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, apart, 0.07, "without a delay again, it shows the picture of now");
        player.Source = null;
    }

    /// <summary>A preview copies what the player shows now, and only when something new came, so it moves and costs the outputs nothing.</summary>
    [TestMethod]
    public async Task APreviewOfAVideoMovesAndCopiesEachPictureOnce()
    {
        using var device = new CanvasDevice();
        using var player = new MediaPlayer { IsVideoFrameServerEnabled = true, RealTimePlayback = true, IsMuted = true };
        using var feed = await InputFeed.OpenAsync(new() { Source = VideoSource.TestPicture }, false, _ => { });
        int came = 0, copies = 0;
        using var frames = VideoFrames.ForPreview(device, 3840, 2160, () => Volatile.Read(ref came), f => { copies++; f.Take(player, 0, 0); });
        TaskCompletionSource first = new(), later = new();
        player.VideoFrameAvailable += (_, _) => { int n = Interlocked.Increment(ref came); if (n == 10) first.TrySetResult(); else if (n == 30) later.TrySetResult(); };
        player.Source = feed.Source;
        player.Play();
        await first.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, copies, "nothing is copied for a preview that does not draw");
        byte[] Shown() { using (device.Lock()) return frames.At(0)!.GetPixelBytes(); }
        var one = Shown();
        Assert.HasCount(1280 * 720 * 4, one, "a preview takes a small copy");
        await later.Task.WaitAsync(TimeSpan.FromSeconds(10));
        player.Pause();
        await Task.Delay(200);
        var two = Shown();
        Assert.IsFalse(one.AsSpan().SequenceEqual(two), "the picture moves");
        // The player can tell of the same picture all the time until it is copied, as seen on a locked PC. One that it tells of during a copy gives one more copy.
        Shown();
        int before = copies;
        Shown();
        Assert.AreEqual(before, copies, "a video that stands still is not copied again");
        player.Source = null;
    }

    [TestMethod]
    public void APreviewKeepsTheShapeOfAVideo()
    {
        Assert.AreEqual((1280, 720), VideoFrames.PreviewSize(1920, 1080));
        Assert.AreEqual((720, 1280), VideoFrames.PreviewSize(1080, 1920));
        Assert.AreEqual((1022, 574), VideoFrames.PreviewSize(1022, 574));
    }

    /// <summary>The player of an output shows it, the right way up and with the right colors, and it moves.</summary>
    [TestMethod]
    public async Task TheTestPicturePlaysAsALiveSource()
    {
        using var device = new CanvasDevice();
        using var into = new CanvasRenderTarget(device, 640, 360, 96);
        using var player = new MediaPlayer { IsVideoFrameServerEnabled = true, RealTimePlayback = true, IsMuted = true };
        using var feed = await InputFeed.OpenAsync(new() { Source = VideoSource.TestPicture }, false, _ => { });
        int frames = 0;
        var enough = new TaskCompletionSource();
        var pictures = new List<byte[]>();
        player.MediaFailed += (_, e) => enough.TrySetException(new InvalidOperationException($"{e.Error} {e.ErrorMessage}"));
        player.VideoFrameAvailable += (p, _) =>
        {
            using (device.Lock()) p.CopyFrameToVideoSurface(into);
            int n = Interlocked.Increment(ref frames);
            if (n is 10 or 40) lock (pictures) pictures.Add(into.GetPixelBytes());
            if (n == 40) enough.TrySetResult();
        };
        player.Source = feed.Source;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        player.Play();
        await enough.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsGreaterThan(0.8, clock.Elapsed.TotalSeconds, "a live picture runs with the clock");
        player.Source = null;
        (byte B, byte G, byte R) At(byte[] p, int x, int y) => (p[(y * 640 + x) * 4], p[(y * 640 + x) * 4 + 1], p[(y * 640 + x) * 4 + 2]);
        // The white line is 8 pixels wide and starts where the clock says, so it can cover one of the two places, but not both.
        (byte B, byte G, byte R) Darker(int x, int y) { var (one, two) = (At(pictures[1], x, y), At(pictures[1], x + 20, y)); return one.R < two.R ? one : two; }
        var (b, g, r) = Darker(590, 20);
        Assert.IsTrue(b > 150 && g < 50 && r < 50, $"the last bar is blue, at the top: {r} {g} {b}");
        Assert.IsLessThan(60, Darker(10, 350).R, "the dark end of the ramp is at the bottom");
        Assert.IsFalse(pictures[0].AsSpan().SequenceEqual(pictures[1]), "the line moves");
    }
}
