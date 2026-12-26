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
        Assert.IsInstanceOfType<BoxItem>(Item(_ => 0), "black until the first picture");
        Assert.IsInstanceOfType<GroupItem>(Item(null));

        // A rename reaches what is live, and the layer goes on.
        ContentLists.Rename(input, "Pulpit");
        Assert.IsTrue(Live.L("media").IsOn);
        Assert.AreEqual(7, (Item(name => name == "Pulpit" ? 7 : 0) as VideoItem)?.Video);
    }

    [TestMethod]
    public void TheLibraryKeepsAnInputAndTheSlideThatUsesIt()
    {
        Add("Camera 1").Filters = [new("Blur", ShaderValues.None)];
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
        var (b, g, r) = At(pictures[1], 600, 20);
        Assert.IsTrue(b > 150 && g < 50 && r < 50, $"the last bar is blue, at the top: {r} {g} {b}");
        Assert.IsLessThan(60, At(pictures[1], 20, 350).R, "the dark end of the ramp is at the bottom");
        Assert.IsFalse(pictures[0].AsSpan().SequenceEqual(pictures[1]), "the line moves");
    }
}
