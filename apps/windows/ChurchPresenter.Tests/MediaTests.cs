using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Tests;

/// <summary>What happens at the end of a video or a song, the service that goes on by itself, and the list of media that nothing uses.</summary>
[TestClass, DoNotParallelize]
public sealed class MediaTests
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
        (Live.Continuous, Live.PlayThrough, Live.Shuffle, MediaSettings.Current) = (false, false, false, MediaSettings.Default);
    }

    [TestCleanup]
    public void Stop()
    {
        foreach (var t in Live.Transport) t.IsPlaying = false;
        foreach (var l in Live.Layers) (l.IsOn, l.IsLocked) = (false, false);
        (Live.Continuous, Live.PlayThrough, Live.Shuffle, MediaSettings.Current) = (false, false, false, MediaSettings.Default);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", "Samples", name);

    /// <summary>Windows starts each round of a loop at 0, but the first picture of these files comes later. The numbers are those of ffprobe.</summary>
    [TestMethod]
    [DataRow("Clouds loop.mp4", 0.0833, 10)]
    [DataRow("Countdown 5 min.mp4", 1, 300)]
    [DataRow("Welcome bumper.mp4", 0.0833, 8)]
    public void AVideoPlaysFromItsFirstPictureToItsLast(string name, double first, double length)
    {
        using var file = File.OpenRead(Sample(name));
        var item = new BinItem { Name = name, Kind = MediaKind.Video, FileSeconds = length };
        var whole = PlayerFiles.PartOf(file, item)!.Value;
        Assert.AreEqual(0, file.Position);
        Assert.AreEqual(first, whole.Start, 0.001);
        Assert.AreEqual(length, whole.Seconds, 0.001);
        (item.Start, item.End) = (3, 6);
        Assert.AreEqual((3, 3), PlayerFiles.PartOf(file, item));
        item.End = 0;
        var rest = PlayerFiles.PartOf(file, item)!.Value;
        Assert.AreEqual(3, rest.Start);
        Assert.AreEqual(first + length, rest.Start + rest.Seconds, 0.001);
    }

    /// <summary>The samples have no WMV file, so Windows makes one. It says that the file is longer than its pictures.</summary>
    [TestMethod]
    public async Task AWmvFilePlaysFromItsFirstPictureToItsLast()
    {
        Directory.CreateDirectory(_root);
        var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(_root);
        var made = await folder.CreateFileAsync("Red.wmv", Windows.Storage.CreationCollisionOption.ReplaceExisting);
        var film = new Windows.Media.Editing.MediaComposition();
        film.Clips.Add(Windows.Media.Editing.MediaClip.CreateFromColor(Windows.UI.Color.FromArgb(255, 200, 0, 0), TimeSpan.FromSeconds(2)));
        var profile = Windows.Media.MediaProperties.MediaEncodingProfile.CreateWmv(Windows.Media.MediaProperties.VideoEncodingQuality.Qvga);
        Assert.AreEqual(Windows.Media.Transcoding.TranscodeFailureReason.None, await film.RenderToFileAsync(made, Windows.Media.Editing.MediaTrimmingPreference.Fast, profile));

        var times = FilePictures.Read(made.Path)!;
        Assert.AreEqual(2, times.Length, 0.02);
        Assert.AreEqual(times, FilePictures.Read(made.Path));
        using var file = File.OpenRead(made.Path);
        Assert.AreEqual((times.First, times.Length), PlayerFiles.PartOf(file, new BinItem { Name = "Red", Kind = MediaKind.Video, File = made.Path, FileSeconds = 9 }));
    }

    [TestMethod]
    public void ASongOrAnUnknownFilePlaysAsItIs()
    {
        using var song = File.OpenRead(Sample("Soft chime.m4a"));
        Assert.IsNull(Mp4Pictures.Read(song));
        Assert.IsNull(PlayerFiles.PartOf(song, new BinItem { IsAudio = true, Kind = MediaKind.Audio, FileSeconds = 2 }));
        using var text = new MemoryStream([.. Enumerable.Range(0, 300).Select(i => (byte)(i * 7))]);
        Assert.IsNull(PlayerFiles.PartOf(text, new BinItem { Kind = MediaKind.Video, FileSeconds = 9 }));
        Assert.AreEqual((2, 4), PlayerFiles.PartOf(text, new BinItem { Kind = MediaKind.Video, FileSeconds = 9, Start = 2, End = 6 }));
    }

    /// <summary>One second of blue, 96 by 54, as an MKV file. The samples have none, and Windows cannot make one.</summary>
    const string BlueMkv = """
        GkXfo6NChoEBQveBAULygQRC84EIQoKIbWF0cm9za2FCh4EEQoWBAhhTgGcBAAAAAAACeRFNm3TAv4SCodXdTbuLU6uEFUmpZlOsgaFNu4tTq4QWVK5rU6yBzE27jFOrhBJUw2dTrIIBbE27jFOrhBxTu2tTrIICXewBAAAAAAAAUwAAAAAA
        AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAFUmpZqa/hFqKZDUq17GDD0JATYCETGF2ZldBhExhdmZEiYhAj0AAAAAAABZUrmtAmr+EguBpgK4B
        AAAAAAAAi9eBAXPFiAAAAAAAAAABnIEAIrWcg3VuZIiBAIaPVl9NUEVHNC9JU08vQVZDg4EBI+ODhAvrwgDgkLCBYLqBNpqBAlWwhFW5gQFV7oEA7AEAAAAAAAACAABjorABZAAK/+EAG2dkAAqscgRGJ+bARAAAAwAEAAADACg8SJYRgAEA
        BmjoQ48si/34+AASVMNn17+E+lpsqXNzzmPAi2PFiAAAAAAAAAABZ8iZRaOHRU5DT0RFUkSHjExhdmMgbGlieDI2NGfIoUWjiERVUkFUSU9ORIeTMDA6MDA6MDEuMDAwMDAwMDAwAB9DtnVAj7+ESS+loueBAKO0gQAAgAAAACxliIEAAl/+
        6Mn8yy21rvUUtlk6a9pxzCPR0w6vTwWHN/14OzeA2GZj5e3TJaOUgQMgAAAAAAxBmgiNiH///qmWWkCjkoEBkAAAAAAKQZ4QRxBD/wDkgaORgQDIAAAAAAkBnhgmiH//Aa2jkYECWAAAAAAJAZ4YbUh//wGtHFO7a5e/hBptaYu7j7OBALeK
        94EB8YIByPCBCQ==
        """;

    /// <summary>The properties that Windows has of an MKV or a WebM file are only its length.</summary>
    [TestMethod]
    public void AnMkvFileHasItsSizeAndOnlyADamagedOneCannotBeRead()
    {
        Directory.CreateDirectory(_root);
        var whole = Convert.FromBase64String(BlueMkv);
        (string Line, MediaFacts Facts) Read(string name, byte[] bytes)
        {
            var file = Path.Combine(_root, name);
            File.WriteAllBytes(file, bytes);
            var facts = MediaProbe.Read(file, new LibraryPaths(_root), out _);
            return (new BinItem { Name = name, Kind = MediaKind.Video, File = file, FileSeconds = facts.Seconds, Width = facts.Width, Height = facts.Height }.Meta, facts);
        }
        var (line, good) = Read("Blue.mkv", whole);
        Assert.AreEqual((96, 54), (good.Width, good.Height));
        Assert.AreEqual(1, good.Seconds, 0.05);
        Assert.AreEqual("Video · 96×54", line);
        Assert.AreEqual(("Video · cannot be read", new MediaFacts()), Read("Damaged.mkv", whole[..200]));
        // An item from before has its length and no size.
        Assert.IsFalse(new BinItem { Name = "Old", Kind = MediaKind.Video, File = Path.Combine(_root, "Blue.mkv"), FileSeconds = 1 }.IsUnreadable);
    }

    /// <summary>An import of many files makes the stills after it, and somebody can rename a file before its turn.</summary>
    [TestMethod]
    public async Task AFileThatGetsANewNameMeanwhileStillGetsItsStill()
    {
        var store = AppLibrary.Store!;
        // An empty box at the end makes them other files than the samples that a new library has.
        var cues = new[] { "Clouds loop.mp4", "Welcome bumper.mp4" }.Select(n =>
        {
            var own = Path.Combine(_root, "My " + n);
            File.WriteAllBytes(own, [.. File.ReadAllBytes(Sample(n)), 0, 0, 0, 8, .. "free"u8]);
            return AppLibrary.Media!.Import(own, null, probe: f => MediaProbe.Read(f, store.Paths, out _));
        }).ToList();
        var stills = MediaProbe.FillCacheAsync(store); // It has its list of files now, and works on the first one.
        AppLibrary.Media!.Update(cues[1].Id, c => c.Name = "Bumper");
        Assert.IsTrue(await stills);
        foreach (var f in store.Read(db => db.Files.ToList()).Where(f => cues.Any(c => c.FileId == f.Id))) Assert.IsTrue(File.Exists(MediaProbe.StillOf(store.Paths, f.Sha256)), f.Path);
    }

    static BinItem Add(string name, MediaType type = MediaType.Video, Guid? folder = null, EndAction end = EndAction.Hold)
    {
        var file = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N") + (type switch { MediaType.Audio => ".mp3", MediaType.Image => ".png", _ => ".mp4" }));
        File.WriteAllText(file, Guid.NewGuid().ToString());
        var cue = AppLibrary.Media!.Import(file, folder, name, probe: _ => new() { Seconds = type == MediaType.Image ? 0 : 60, Width = 1920, Height = 1080 }, setUp: c => c.AtEnd = end);
        File.Delete(file);
        MediaBin.Reload();
        var item = MediaBin.Items.Single(i => i.Id == cue.Id);
        Assert.AreEqual(name, item.Name);
        return item;
    }

    static TransportSource On(string layer) => Live.Transport.Single(t => t.LayerKey == layer);
    static string Plays(string layer) => Live.L(layer).IsOn ? Live.CueOn(layer)?.Source ?? "" : "";
    static void EndOf(string layer) { var t = On(layer); Live.PlayedOut(t, t.CueOrder); }

    // ---- Speed and flip ----

    [TestMethod]
    public void ASlowVideoTakesLongerAndKeepsItsPart()
    {
        var a = Add("Clouds");
        MediaBin.Change(a, c => (c.Speed, c.StartSeconds, c.EndSeconds, c.Flip) = (0.5, 10, 30, Flip.Horizontal));
        Assert.AreEqual((20.0, 40.0, "0:40", 0.5, Flip.Horizontal), (a.PartSeconds, a.Seconds, a.Length, a.Speed, a.Flip));
        using var text = new MemoryStream(new byte[300]);
        Assert.AreEqual((10, 20), PlayerFiles.PartOf(text, a), "the player gets the time in the file");
        Live.Cue("media", a.ToCue());
        Assert.AreEqual(40, On("media").Duration);
        // The library keeps it, and a flip of the object on a flipped item is none.
        MediaBin.Reload();
        Assert.AreEqual((0.5, Flip.Horizontal), (a.Speed, a.Flip));
        Assert.AreEqual(Flip.Vertical, a.Flip ^ Flip.Both);
    }

    /// <summary>The sound of a slow video asks for more samples of each second, at a rate that no device has.</summary>
    [TestMethod, DataRow(0.25), DataRow(0.7), DataRow(4.0)]
    public void TheSoundOfAVideoHasItsSpeed(double speed)
    {
        long Count(double at)
        {
            int rate = (int)Math.Round(48000 / at);
            using var sound = new SoundFile(Sample("Soft chime.m4a"), rate);
            var block = new float[rate / 10 * sound.Channels];
            long all = 0;
            for (int got; (got = sound.Take(all, block)) > 0;) all += got;
            return all;
        }
        Assert.AreEqual(1 / speed, Count(speed) / (double)Count(1), 0.02 / speed);
    }

    // ---- End actions ----

    [TestMethod]
    public void EachEndActionDoesWhatItSays()
    {
        var folder = Library.Folders.First(f => f.Kind == FolderKind.Media).Id;
        var (a, b) = (Add("Video A", folder: folder), Add("Video B", folder: folder));
        Add("Other folder");

        Live.Cue("media", a.ToCue());
        EndOf("media");
        Assert.AreEqual(("Video A", false), (Plays("media"), On("media").IsPlaying), "hold keeps the last picture");

        MediaBin.Change(a, c => c.AtEnd = EndAction.Stop);
        Live.Cue("media", a.ToCue());
        EndOf("media");
        Assert.IsFalse(Live.L("media").IsOn, "stop clears the layer");

        MediaBin.Change(a, c => c.AtEnd = EndAction.Next);
        Live.Cue("media", a.ToCue());
        EndOf("media");
        Assert.AreEqual(("Video B", true), (Plays("media"), On("media").IsPlaying), "next is the next one of the folder");
        MediaBin.Change(b, c => c.AtEnd = EndAction.Next);

        MediaBin.Change(a, c => c.AtEnd = EndAction.Loop);
        Live.Cue("media", a.ToCue());
        EndOf("media");
        Assert.AreEqual(("Video A", true), (Plays("media"), On("media").IsPlaying), "a loop has no end");
    }

    /// <summary>The Show page gives controls to what an operator follows. A loop behind the words only has its name there.</summary>
    [TestMethod]
    public void ThePlayerHasWhatEndsAndNotTheBackground()
    {
        string Names(IEnumerable<TransportSource> of) => string.Join(", ", of.Select(t => t.Title));
        void Shows(string players, string loops, string why) => Assert.AreEqual((players, loops), (Names(Live.Players()), Names(Live.Backgrounds())), why);
        Live.ClearAll();
        Shows("", "", "nothing is on");
        var clouds = Add("Clouds", end: EndAction.Loop);
        Live.Cue("media", clouds.ToCue());
        Shows("", "Clouds", "a loop is a background");
        Live.Cue("audio", Add("Song", MediaType.Audio).ToCue());
        Shows("Song", "Clouds", "a song that ends has controls");
        On("media").AtEnd = EndAction.Hold;
        Shows("Clouds, Song", "", "a loop that the operator ends is one to follow; the order is that of the layers");
        On("audio").AtEnd = EndAction.Loop;
        Shows("Clouds", "Song", "music that plays again and again is in the background");
        MediaBin.Change(clouds, c => c.Foreground = true);
        Live.Cue("media", clouds.ToCue());
        Shows("Clouds", "Song", "a picture that takes the room is never in the background");
        Live.Cue("media", Add("Photo", MediaType.Image).ToCue());
        Shows("", "Song", "an image has no time");
        Live.Clear("audio");
        Shows("", "", "a layer that is off has none");
    }

    [TestMethod]
    public void WhatIsOverStartsAgain()
    {
        var song = Add("Again", MediaType.Audio);
        Live.Cue("audio", song.ToCue());
        On("audio").GoOn(20);
        Live.Cue("audio", song.ToCue());
        Assert.AreEqual(20, On("audio").Position, "it plays on while it plays");
        EndOf("audio");
        Live.Cue("audio", song.ToCue());
        Assert.AreEqual((0.0, true), (On("audio").Position, On("audio").IsPlaying));
        EndOf("audio");
        On("audio").IsPlaying = true;
        Assert.AreEqual(0.0, On("audio").Position, "Play starts it again");
    }

    [TestMethod]
    public void OneEndCountsOnce()
    {
        var folder = Library.Folders.First(f => f.Kind == FolderKind.Media).Id;
        Add("End 1", folder: folder, end: EndAction.Next); Add("End 2", folder: folder, end: EndAction.Next); Add("End 3", folder: folder, end: EndAction.Next);
        Live.Cue("media", MediaBin.Find("End 1")!.ToCue());
        var t = On("media");
        int first = t.CueOrder;
        Live.PlayedOut(t, first);
        Live.PlayedOut(t, first);
        Live.Tick();
        Assert.AreEqual("End 2", Plays("media"), "the event of the player and the tick saw the same end");
    }

    [TestMethod]
    public void ALockedLayerIsNotCleared()
    {
        Live.Cue("media", Add("Locked one", end: EndAction.Stop).ToCue());
        Live.L("media").IsLocked = true;
        EndOf("media");
        Assert.AreEqual("Locked one", Plays("media"));
    }

    [TestMethod]
    public void ReadyShowsWithoutPlaying()
    {
        Live.Cue("media", Add("Ready one").ToCue(), ready: true);
        Assert.AreEqual(("Ready one", false, 0.0), (Plays("media"), On("media").IsPlaying, On("media").Position));
    }

    [TestMethod]
    public void AForegroundItemTakesTheWordsOff()
    {
        var item = Add("Front");
        void Words() => Live.TakeSlide(Live.Slides.ToList().FindIndex(s => s is { IsMedia: false, IsEnabled: true, Item.IsAnnouncements: false }));
        Words();
        Live.Cue("media", item.ToCue());
        Assert.IsTrue(Live.L("slide").IsOn, "a background plays under the words");

        MediaBin.Change(item, c => c.Foreground = true);
        Live.Cue("audio", Add("Pad", MediaType.Audio).ToCue());
        Live.Cue("media", item.ToCue());
        Assert.AreEqual((false, true), (Live.L("slide").IsOn, Live.L("audio").IsOn));

        MediaSettings.Current = MediaSettings.Default with { ForegroundStopsAudio = true };
        Live.Cue("media", item.ToCue());
        Assert.IsFalse(Live.L("audio").IsOn);

        Words();
        Live.L("slide").IsLocked = true;
        Live.Cue("media", item.ToCue());
        Assert.IsTrue(Live.L("slide").IsOn, "a locked layer stays");
    }

    [TestMethod]
    public void AVideoThatCannotPlayIsAProblemUntilItIsOff()
    {
        Add("Broken", MediaType.Video);
        Add("Good", MediaType.Video);
        Live.Cue("media", MediaBin.Find("Broken")!.ToCue());
        var t = On("media");
        int changes = 0;
        void Changed() => changes++;
        Live.OutputChanged += Changed;
        Live.PlayFailed(t, t.CueOrder, "Broken cannot play");
        Live.OutputChanged -= Changed;
        Assert.AreEqual("Broken cannot play", Live.NotPlaying.Single().Why);
        Assert.IsGreaterThan(0, changes, "the window hears of it");
        Assert.IsTrue(t.IsPlaying, "its time goes on");
        Live.Cue("media", MediaBin.Find("Good")!.ToCue());
        Assert.IsEmpty(Live.NotPlaying, "something else plays now");
        t = On("media");
        Live.PlayFailed(t, t.CueOrder, "Good cannot play");
        Live.Clear("media");
        Assert.IsEmpty(Live.NotPlaying, "it is off");
    }

    [TestMethod]
    public void ASongThatCannotPlayDoesNotStopThePlaylistForEver()
    {
        var names = new[] { "Song 1", "Song 2", "Song 3" };
        foreach (var n in names) Add(n, MediaType.Audio);
        var list = new AudioPlaylist { Name = "Broken" };
        foreach (var n in names) list.Tracks.Add(n);
        Live.Playlists.Add(list);
        Live.PlayThrough = true;
        Assert.IsTrue(Live.CueTrack(list, "Song 1"));
        int tries = 0;
        for (; tries < 20 && On("audio").IsPlaying; tries++) Live.PlayFailed(On("audio"), On("audio").CueOrder, "cannot play");
        Assert.IsLessThanOrEqualTo(3, tries);
        Assert.AreEqual((false, false), (On("audio").IsPlaying, Live.L("audio").IsOn));
        Assert.IsTrue(Live.CueTrack(list, "Song 1"));
        Assert.IsTrue(On("audio").IsPlaying, "a click tries again");
    }

    // ---- The service that goes on ----

    /// <summary>Adds a media card to the open service, as a drop from the bin does.</summary>
    static void Card(string name, MediaKind kind = MediaKind.Video)
    {
        var item = LiveState.MediaItem(name, new(kind, name));
        Library.Keep(item);
        Live.Service[0].Add(item);
        Live.RebuildSlides();
    }

    /// <summary>Adds cards one after the other. Returns the place of each one's slide.</summary>
    static int[] Service(params BinItem[] cards)
    {
        foreach (var c in cards) Card(c.Name, c.Kind);
        return [.. cards.Select(c => Live.Slides.ToList().FindIndex(s => s.IsMedia && s.Media!.Name == c.Name))];
    }

    [TestMethod]
    public void TheServiceGoesOnOnlyWhereSomethingEnds()
    {
        var (video, audio, image, last) = (Add("Bumper"), Add("Prelude", MediaType.Audio), Add("Notice", MediaType.Image), Add("Outro"));
        var at = Service(video, audio, image, last);

        Live.TakeSlide(at[0]);
        EndOf("media");
        Assert.AreEqual(at[0], Live.LiveSlideIndex, "it waits when the choice is off");

        Live.Continuous = true;
        Live.TakeSlide(at[0]);
        EndOf("media");
        Assert.AreEqual((at[1], "Prelude"), (Live.LiveSlideIndex, Plays("audio")));
        EndOf("audio");
        Assert.AreEqual((at[2], "Notice"), (Live.LiveSlideIndex, Plays("media")));
        for (int i = 0; i < 5; i++) Live.Tick();
        Assert.AreEqual(at[2], Live.LiveSlideIndex, "an image has no end");

        // A video from the bin that ends over the service must not move the service.
        Live.Cue("media", Add("From the bin").ToCue());
        EndOf("media");
        Assert.AreEqual(at[2], Live.LiveSlideIndex);
    }

    [TestMethod]
    public void NextStaysInTheServiceAndEndsWithIt()
    {
        var folder = Library.Folders.First(f => f.Kind == FolderKind.Media).Id;
        var (first, second, last) = (Add("Card one", folder: folder, end: EndAction.Next), Add("Card two", folder: folder), Add("Card last", folder: folder, end: EndAction.Next));
        Add("Not chosen", folder: folder);
        var at = Service(first, second);
        var card = LiveState.MediaItem(last.Name, new(MediaKind.Video, last.Name));
        Library.Keep(card);
        Live.Service[^1].Add(card);
        Live.RebuildSlides();

        Live.TakeSlide(at[0]);
        EndOf("media");
        Assert.AreEqual((at[1], "Card two"), (Live.LiveSlideIndex, Plays("media")));
        int end = Live.Slides.Count - 1;
        Live.TakeSlide(end);
        Assert.AreEqual("Card last", Plays("media"));
        EndOf("media");
        Assert.AreEqual((end, "Card last", false), (Live.LiveSlideIndex, Plays("media"), On("media").IsPlaying), "the last picture stays");
    }

    [TestMethod]
    public void AllRulesOnMakeOneStep()
    {
        var folder = Library.Folders.First(f => f.Kind == FolderKind.Audio).Id;
        var (song, next, card) = (Add("Hymn", MediaType.Audio, folder, EndAction.Next), Add("Hymn after", MediaType.Audio, folder), Add("Card after"));
        var list = new AudioPlaylist { Name = "All" };
        list.Tracks.Add("Hymn"); list.Tracks.Add("Hymn after");
        Live.Playlists.Add(list);
        (Live.Continuous, Live.PlayThrough) = (true, true);
        var at = Service(song, card);

        Live.TakeSlide(at[0]);
        EndOf("audio");
        Assert.AreEqual((at[1], "Card after", "Hymn"), (Live.LiveSlideIndex, Plays("media"), Plays("audio")), "the song of a card belongs to the service");

        Live.TakeSlide(at[0]);
        Assert.IsTrue(Live.CueTrack(list, "Hymn"));
        EndOf("audio");
        Assert.AreEqual((at[0], next.Name), (Live.LiveSlideIndex, Plays("audio")), "the song of a playlist belongs to the playlist");
    }

    [TestMethod]
    public void TheServiceWaitsWhenNobodyIsThere()
    {
        var at = Service(Add("Alone"), Add("Alone 2"));
        Live.Continuous = true;
        Live.TakeSlide(at[0]);
        Live.IsAttended = false;
        try { EndOf("media"); Assert.AreEqual(at[0], Live.LiveSlideIndex); }
        finally { Live.IsAttended = true; }
    }

    // ---- Unused media ----

    static List<string> Unused()
    {
        var found = UnusedMedia.Find();
        Assert.AreEqual("", found.Problem);
        return [.. found.Items.Select(i => i.Name)];
    }

    void Restart()
    {
        AppLibrary.Close();
        Live.History.Clear();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
    }

    /// <summary>Each place that can name a media item. The item is unused before, used after, and still used after a new start.</summary>
    static IEnumerable<object[]> Places => Uses.Keys.Select(k => new object[] { k });
    static readonly Dictionary<string, Action<string>> Uses = new()
    {
        ["slide media"] = n => Song().Slides[0].Media = new SlideMedia(MediaKind.Video, n),
        ["object on a slide"] = n => { var s = Song().Slides[0]; s.Objects.Add(new CanvasObject { MediaFile = n }); },
        ["theme"] = n => ThemeCatalog.All[0].Slides[0].Objects.Add(new CanvasObject { MediaFile = n }),
        ["theme media action"] = n => ThemeCatalog.All[0].Slides[0].MediaAction = n,
        ["shader"] = n => ShaderCatalog.All.First(s => s.Use == ShaderUse.Background).Layers.Add(new CanvasObject { MediaFile = n }),
        ["macro cue"] = n => NewMacro(new CueStep { Source = n }),
        ["macro script play"] = n => NewMacro(new ScriptStep { Code = $"play(\"{n}\")" }),
        ["macro script ready"] = n => NewMacro(new ScriptStep { Code = $"x = 1\nif x == 1\nready( \"{n}\" )\nend" }),
        ["macro script layer"] = n => NewMacro(new ScriptStep { Code = $"layer(\"media\", \"{n}\")" }),
        ["macro script part of a name"] = n => NewMacro(new ScriptStep { Code = $"n = 2\nplay(\"{n[..5]}\" + n)" }),
        ["macro variable"] = n => NewMacro(new SetVariableStep { Name = "clip", Value = $"\"{n}\"" }, new ScriptStep { Code = "play(clip)" }),
        ["slide action"] = n => Song().Slides[0].Actions.Add(new CueStep { Source = n }),
        ["custom layer"] = n => Live.ArrangeLayers([new("mine", "Mine", LayerKind.Video, n, 1), .. Live.Layers.Select(l => new LayerSetting(l.Key, l.Name, l.Kind, l.Content, l.Opacity))]),
        ["audio playlist"] = n => Live.Playlists[0].Tracks.Add(n),
        ["service card"] = n => Card(n),
        ["message text"] = n => Live.Messages[0].Template += $" {n}",
    };
    static ServiceItem Song() => Live.Items.First(i => i.Slides.Count > 0 && !i.Slides[0].IsMedia);
    static void NewMacro(params MacroStep[] steps) { var m = new Macro { Name = $"M {Guid.NewGuid():N}" }; foreach (var s in steps) m.Steps.Add(s); Live.Macros.Add(m); }

    [TestMethod, DynamicData(nameof(Places))]
    public void MediaInUseIsNeverInTheList(string place)
    {
        const string name = "Café (A & B) <1>’ä";
        Add(name);
        Add("Nobody has this");
        CollectionAssert.IsSubsetOf(new[] { name, "Nobody has this" }, Unused(), "both start unused");
        Uses[place](name);
        var now = Unused();
        Assert.DoesNotContain(name, now, place);
        Assert.Contains("Nobody has this", now);
        Restart();
        Assert.DoesNotContain(name, Unused(), $"{place}, after a new start");
        Assert.Contains("Nobody has this", Unused());
    }

    [TestMethod]
    public void DeletedContentStillProtectsItsMedia()
    {
        Add("Kept by a macro");
        NewMacro(new CueStep { Source = "Kept by a macro" });
        Assert.IsTrue(AppLibrary.SaveNow());
        Live.Macros.RemoveAt(Live.Macros.Count - 1);
        Assert.DoesNotContain("Kept by a macro", Unused(), "Recently deleted can bring the macro back");
        Restart();
        Assert.DoesNotContain("Kept by a macro", Unused());
    }

    [TestMethod]
    public void ARenameKeepsTheUse()
    {
        var item = Add("Before");
        NewMacro(new CueStep { Source = "Before" });
        Assert.IsTrue(AppLibrary.SaveNow());
        MediaBin.Rename(item, "Quite another name");
        Assert.DoesNotContain("Quite another name", Unused());
    }

    [TestMethod]
    public void WhatWasOnTheScreensIsInUse()
    {
        Live.Cue("media", Add("On now").ToCue());
        Assert.DoesNotContain("On now", Unused());
        Live.Cue("media", Add("On later").ToCue());
        Assert.DoesNotContain("On now", Unused(), "the history can bring it back");
        Live.L("media").IsOn = false;
        Assert.DoesNotContain("On later", Unused());
    }

    [TestMethod]
    public void NoListWhenTheAppCannotKnow()
    {
        Add("Unknown");
        Assert.IsTrue(AppLibrary.SaveNow());
        AppLibrary.Store!.Write(db => { db.Documents.First(d => d.Kind == ContentKind.Theme).Json = "{ not json"; });
        AppLibrary.Store.Dispose();
        AppLibrary.Open(new LibraryPaths(_root));
        var found = UnusedMedia.Find();
        Assert.IsEmpty(found.Items);
        Assert.AreNotEqual("", found.Problem);
    }

    [TestMethod]
    public void ACleanUpComesBackAsOne()
    {
        var items = new[] { Add("Gone 1"), Add("Gone 2", MediaType.Audio), Add("Gone 3", MediaType.Image) };
        var twin = MediaBin.Duplicate(items[0]);
        Assert.AreEqual(items[1].Bytes, UnusedMedia.Bytes([items[0], items[1]]), "the twin still plays the file");
        Assert.AreEqual(items[0].Bytes, UnusedMedia.Bytes([items[0], twin]), "one file counts once");
        var files = items.ToDictionary(i => i.Id, i => File.ReadAllText(i.File));
        MediaBin.Delete(items);
        Assert.IsTrue(items.All(i => MediaBin.Items.All(x => x.Id != i.Id)));
        CollectionAssert.IsSubsetOf(items.Select(i => i.Id).ToList(), AppLibrary.RecentlyDeleted().Select(d => d.Id).ToList());
        Assert.IsNotNull(Trash.Undo("media"));
        foreach (var i in items) Assert.AreEqual(files[i.Id], File.ReadAllText(MediaBin.Items.Single(x => x.Id == i.Id).File), i.Name);
    }

    // ---- Settings ----

    [TestMethod]
    public void TheChoicesComeBackAfterAStart()
    {
        var media = new MediaSettings(new(true, "Fit"), new(true, "Stretch", EndAction.Stop), true);
        (Live.Continuous, MediaSettings.Current) = (true, media);
        AppLibrary.Close();
        (Live.Continuous, MediaSettings.Current) = (false, MediaSettings.Default);
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual((true, media), (Live.Continuous, MediaSettings.Current));

        StoredCue New(string name, MediaType type) { var c = new StoredCue { Name = name }; media.Apply(c, type); return c; }
        var (video, loop, image, song) = (New("Bumper", MediaType.Video), New("Clouds Loop", MediaType.Video), New("Loop", MediaType.Image), New("Hymn", MediaType.Audio));
        Assert.AreEqual((true, "Stretch", EndAction.Stop), (video.Foreground, video.Scale, video.AtEnd));
        Assert.AreEqual(EndAction.Loop, loop.AtEnd);
        Assert.AreEqual((true, "Fit", EndAction.Hold), (image.Foreground, image.Scale, image.AtEnd));
        Assert.AreEqual((false, EndAction.Hold), (song.Foreground, song.AtEnd));
    }

    [TestMethod]
    public void AnAudioDeviceThatIsNotThereStaysTheChoice()
    {
        var audio = AudioSetup.Current;
        var main = audio.Output("main");
        try
        {
            var usb = new AudioDevice("USB mixer", 8);
            audio.SetHardware([new("Speakers", 2), usb]);
            main.Device = main.Devices.Single(d => d.Name == "USB mixer");
            main.AutoRoute();
            var before = ContentJson.Write(LibrarySettings.Audio);
            audio.SetHardware([new("Speakers", 2)]);
            Assert.AreEqual(("USB mixer", false, 8), (main.Device.Name, main.Device.IsConnected, main.DeviceChannels));
            Assert.AreEqual(before, ContentJson.Write(LibrarySettings.Audio), "the setup stays as the user made it");
            LibrarySettings.Apply(LibrarySettings.Audio);
            Assert.AreEqual(before, ContentJson.Write(LibrarySettings.Audio), "also after a load");
            audio.SetHardware([new("Speakers", 2), usb]);
            Assert.IsTrue(main.Device.IsConnected);

            // A name that only the app's own samples had. Nobody chose it.
            main.Want("Headphones", 2);
            audio.SetHardware([new("Speakers", 2)]);
            Assert.AreEqual("Windows default", main.Device.Name);
        }
        finally { audio.SetHardware([]); main.Device = main.Devices[0]; main.AutoRoute(); }
    }

    /// <summary>A layer is as loud as Main, and silent when Main is off, muted, without a device or a route, or when the source is off.</summary>
    [TestMethod]
    public void TheLevelFollowsMain()
    {
        var audio = AudioSetup.Current;
        var main = audio.Output("main");
        double volume = main.Volume;
        try
        {
            (main.Volume, main.IsMuted) = (40, false);
            Assert.AreEqual(0.4, audio.LevelOf("audio", main), 1e-9);
            main.IsMuted = true;
            Assert.AreEqual(0, audio.LevelOf("audio", main));
            main.IsMuted = false;
            main.ClearRoutes();
            Assert.AreEqual(0, audio.LevelOf("audio", main));
        }
        finally { (main.Volume, main.IsMuted) = (volume, false); main.AutoRoute(); }
    }

    /// <summary>An output of the user is in the library with its name and its sources. Without its device it is silent, and Main is not.</summary>
    [TestMethod]
    public void AnAddedOutputComesBackAndIsNeverHeardElsewhere()
    {
        var audio = AudioSetup.Current;
        var main = audio.Output("main");
        try
        {
            audio.ChannelCount = 8;
            audio.SetHardware([new("Speakers", 2), new("USB", 2)]);
            Assert.IsFalse(audio.HasMore);
            var lobby = audio.Add("USB", audio.Connected[1]);
            Assert.AreEqual("USB 2", audio.Add("USB", audio.Connected[1]).Title);
            audio.Remove(audio.Outputs.Single(o => o.Title == "USB 2"));
            lobby.Title = "Lobby";
            CollectionAssert.AreEqual(new[] { "Main", "Lobby", "Preview", "SDI and NDI" }, audio.Outputs.Select(o => o.Title).ToArray());
            // The songs are on channels 3 and 4 or above, and the device has two.
            Assert.AreEqual(2, SoundPath.Of(lobby, 3).Routes.Length);
            Assert.AreEqual((1d, 0d), (audio.LevelOf("audio", main), audio.LevelOf("audio", lobby)), "nothing plays there before the user says so");
            var song = audio.Sources(Live.Layers).Single(s => s.Key == "audio");
            song.Outputs = ["main", lobby.Key];
            (lobby.Volume, lobby.DelayMs) = (50, 120);
            Assert.AreEqual((1d, 0.5), (audio.LevelOf("audio", main), audio.LevelOf("audio", lobby)));
            Assert.AreEqual(("Main and Lobby", "Nowhere"), (audio.NamesOf(song.Outputs), audio.NamesOf([])));
            Assert.IsEmpty(audio.Deaf(song.Outputs, song.Pair));
            lobby.ClearRoutes();
            Assert.AreEqual(lobby, audio.Deaf(song.Outputs, song.Pair).Single());
            lobby.AutoRoute();

            AppLibrary.Close();
            LibrarySettings.Apply(new AudioSettings(8, [], 0, [], []));
            Assert.IsFalse(audio.HasMore);
            Assert.AreEqual("Main", audio.NamesOf(song.Outputs));
            AppLibrary.Open(new LibraryPaths(_root));
            lobby = audio.Outputs.Single(o => o.IsAdded);
            Assert.AreEqual(("Lobby", "USB", 50d, 120d, true), (lobby.Title, lobby.Device.Name, lobby.Volume, lobby.DelayMs, lobby.IsUsual));
            Assert.AreEqual(0.5, audio.LevelOf("audio", lobby));

            // The cable is out. The room must not hear what was for the lobby.
            main.Choose(main.Devices.Single(d => d.Name == "USB"));
            audio.SetHardware([new("Speakers", 2)]);
            Assert.AreEqual((1d, 0d, 0d), (audio.LevelOf("audio", main), audio.LevelOf("audio", lobby), AudioSetup.ToneLevelOf(lobby)));
            Assert.Contains("it is silent", lobby.Summary);
            Assert.Contains("the Windows default plays", main.Summary);

            // Without its output, a source that plays only there is silent. It is heard again when the output comes back.
            song = audio.Sources(Live.Layers).Single(s => s.Key == "audio");
            song.Outputs = [lobby.Key];
            audio.Remove(lobby);
            Assert.IsEmpty(audio.On(audio.PlaysOn("audio")));
            Assert.IsTrue(audio.NeedsChoice(song.Outputs) && !audio.NeedsChoice(null), "the page still lets the user choose Main again");
            audio.Put(lobby, 1);
            Assert.AreEqual(lobby, audio.On(audio.PlaysOn("audio")).Single());
        }
        finally
        {
            LibrarySettings.Apply(new AudioSettings(16, [], 0, [], []));
            audio.SetHardware([]); main.Device = main.Devices[0]; main.AutoRoute();
        }
    }

    /// <summary>A song plays on each output of its source, and the time goes on when it plays on none. The volume is so low that nobody hears the test.</summary>
    [TestMethod]
    public void ASongPlaysOnEachOutputOfItsSource()
    {
        var audio = AudioSetup.Current;
        var main = audio.Output("main");
        double volume = main.Volume;
        try
        {
            var lobby = audio.Add("Lobby", AudioDevice.Default);
            main.Volume = lobby.Volume = 0.001;
            lobby.DelayMs = 80;
            var source = audio.Sources(Live.Layers).Single(s => s.Key == "audio");
            using var song = new SpreadSound(leads => new MixedSound(rate => new Tone(rate), 0, 0, leads));
            bool isSilent = false;
            song.First.Failed += _ => isSilent = true;
            void Tell() => song.Tell(true, true, 1, "audio");
            Tell();
            Assert.HasCount(1, song.All);
            source.Outputs = ["main", lobby.Key];
            Tell();
            Assert.HasCount(2, song.All);
            Assert.IsTrue(SpinWait.SpinUntil(() => isSilent || song.All[1].Now > 0.8, 5000));
            if (isSilent) Assert.Inconclusive("This computer has no sound device.");
            Assert.AreEqual(0.08, song.All[0].Now - song.All[1].Now, 0.04);
            source.Outputs = [];
            Tell();
            Assert.HasCount(1, song.All);
            double was = song.Position;
            Assert.IsTrue(SpinWait.SpinUntil(() => song.Position > was + 0.3, 3000), "the song goes on in silence");
        }
        finally
        {
            LibrarySettings.Apply(new AudioSettings(16, [], 0, [], []));
            main.Volume = volume; main.AutoRoute();
        }
    }

    /// <summary>Preview starts without a device, so a file never plays in the room by surprise. An old library has another name for that.</summary>
    [TestMethod]
    public void PreviewPlaysOnlyOnADeviceThatTheUserChose()
    {
        var audio = AudioSetup.Current;
        var preview = audio.Output("preview");
        try
        {
            Assert.IsFalse(preview.HasDevice || preview.TakesSources);
            preview.Want("Listen on Main", 2);
            Assert.AreEqual((AudioDevice.None, 0d), (preview.Device, AudioSetup.LevelOf(preview)));
            audio.SetHardware([new("Headset", 2)]);
            preview.Choose(preview.Devices.Single(d => d.Name == "Headset"));
            Assert.AreEqual(1d, AudioSetup.LevelOf(preview));
            Assert.IsTrue(SoundPath.Of(preview, 0) is { IsPrivate: true, IsMain: false, Routes.Length: 2 });
            audio.SetHardware([]);
            Assert.AreEqual(0d, AudioSetup.LevelOf(preview));
        }
        finally { audio.SetHardware([]); preview.Device = AudioDevice.None; preview.AutoRoute(); }
    }

    /// <summary>A sound that follows another one stays beside it, also with a delay, after a jump and in a loop. The routes name no channel of a device, so nobody hears the test.</summary>
    [TestMethod]
    public void ASoundFollowsAnotherOne()
    {
        const double length = 1.2;
        MixedSound New(Func<double>? leads) => new(rate => new Tone(rate), 0, length, leads);
        using var first = New(null);
        using var second = New(() => first.Now);
        bool isSilent = false;
        first.Failed += _ => isSilent = true;
        first.Wish = new(true, true, 1, 0, new(null, [(0, 99)], "main"));
        second.Wish = new(true, true, 1, 0.1, new(null, [(0, 99)], "own-test"));
        void Check()
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => isSilent || !double.IsNaN(second.Now), 5000));
            if (isSilent) Assert.Inconclusive("This computer has no sound device.");
            Thread.Sleep(700);
            for (int i = 0; i < 20; i++, Thread.Sleep(20))
            {
                double off = first.Now - second.Now - 0.1;
                Assert.AreEqual(0, off - Math.Round(off / length) * length, 0.05);
            }
        }
        Check();
        first.Seek(0.5);
        second.Seek(0.5);
        Assert.IsTrue(double.IsNaN(first.Now));
        Check();
    }

    /// <summary>
    /// Each side of a source goes to the channels that the routes name, on devices of each size. A sound with one channel goes to both sides,
    /// and is not louder where they meet. The numbers are in the order of XAudio2: for each device channel, all channels of the sound.
    /// </summary>
    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    [DataRow(8)]
    [DataRow(16)]
    public void TheRoutesSendEachChannel(int device)
    {
        var path = new SoundPath(null, [(0, device), (1, 1), (1, 99)]);
        var stereo = path.Levels(2, device);
        Assert.AreEqual(2 * device, stereo.Length);
        CollectionAssert.AreEquivalent(new[] { (device - 1) * 2, 1 }, stereo.Index().Where(l => l.Item == 1).Select(l => l.Index).ToArray());
        Assert.AreEqual(2, stereo.Sum(), "a channel that the device does not have gets nothing");
        var mono = path.Levels(1, device);
        CollectionAssert.AreEquivalent(new[] { 0, device - 1 }, mono.Index().Where(l => l.Item == 1).Select(l => l.Index).ToArray());
        CollectionAssert.AreEqual(new[] { 1f, 0 }, new SoundPath(null, [(0, 1), (1, 1)]).Levels(1, 2));
        CollectionAssert.AreEqual(new[] { 1f, 1, 0, 0 }, new SoundPath(null, [(0, 1), (1, 1)]).Levels(2, 2), "left and right add up");
    }

    /// <summary>A source uses the routes of its own pair. Mute, solo of another channel, and Off take channels away, also from the test tone.</summary>
    [TestMethod]
    public void TheChoicesOfMainMakeThePath()
    {
        var audio = AudioSetup.Current;
        var main = audio.Output("main");
        try
        {
            audio.SetHardware([new("Desk", 4)]);
            main.Device = main.Devices.First(d => d.Name == "Desk");
            main.AutoRoute();
            CollectionAssert.AreEquivalent(new[] { (0, 1), (1, 2) }, SoundPath.Of(main, 0).Routes);
            CollectionAssert.AreEquivalent(new[] { (0, 3), (1, 4) }, SoundPath.Of(main, 1).Routes);
            Assert.AreEqual(0, SoundPath.Of(main, -1).Routes.Length);
            main.SetRoute(1, 4, true);
            main.SetChannelTone(1, true);
            CollectionAssert.AreEquivalent(new[] { (0, 1), (0, 4) }, SoundPath.OfTone(main).Routes);
            main.SetChannelMuted(1, true);
            CollectionAssert.AreEquivalent(new[] { (1, 2) }, SoundPath.Of(main, 0).Routes);
            Assert.AreEqual(0, SoundPath.OfTone(main).Routes.Length);
            main.SetChannelMuted(1, false);
            main.SetChannelSolo(3, true);
            Assert.AreEqual(0, SoundPath.Of(main, 0).Routes.Length);
            CollectionAssert.AreEquivalent(new[] { (0, 3) }, SoundPath.Of(main, 1).Routes);
        }
        finally
        {
            main.SetChannelTone(1, false); main.UnmuteAll(); main.ClearSolo();
            audio.SetHardware([]); main.Device = main.Devices[0]; main.AutoRoute();
        }
    }

    /// <summary>
    /// The times of the tracks that belong together, from the edit lists. The clip of the sync pattern has pictures out of order. A sound starts with
    /// the 1024 samples that an AAC encoder adds.
    /// </summary>
    [TestMethod]
    public void TheFileSaysWhenItsSoundStarts()
    {
        using var song = File.OpenRead(Sample("Soft chime.m4a"));
        var times = Mp4Pictures.Times(song)!;
        Assert.AreEqual((0, 0, 0.0232), (times.Length, times.PictureStart, Math.Round(times.SoundStart, 4)));
        using var video = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Assets", "Sync.mp4"));
        times = Mp4Pictures.Read(video)!;
        Assert.AreEqual((0.0333, 0.0213), (Math.Round(times.PictureStart, 4), Math.Round(times.SoundStart, 4)));
        Assert.AreEqual(1, times.SoundTracks.Length);
        // The player sees a file without a sound, and the pictures are the same.
        var silent = Mp4Pictures.Read(new SilentStream(video, times.SoundTracks))!;
        Assert.AreEqual((0, times.First, times.Length), (silent.SoundEnd, silent.First, silent.Length));
    }

    /// <summary>A library from before end actions: its loops stay loops, and the rest holds the last picture.</summary>
    [TestMethod]
    public void AnOldLibraryKeepsItsLoops()
    {
        Add("Old loop", end: EndAction.Loop); Add("Old once"); Add("Old song loop", MediaType.Audio, end: EndAction.Loop);
        AppLibrary.Close();
        using (var store = new LibraryStore(new LibraryPaths(_root)))
            store.Write(db =>
            {
                db.Database.ExecuteSqlRaw("ALTER TABLE Cues DROP COLUMN Foreground");
                db.Database.ExecuteSqlRaw("ALTER TABLE Cues RENAME COLUMN AtEnd TO Loop");
                db.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_EndActions'");
            });
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.IsTrue(AppLibrary.Store!.Report.Upgraded);
        Assert.AreEqual((EndAction.Loop, EndAction.Hold, EndAction.Loop), (MediaBin.Find("Old loop")!.AtEnd, MediaBin.Find("Old once")!.AtEnd, MediaBin.Find("Old song loop")!.AtEnd));
        Assert.IsTrue(MediaBin.Items.All(i => !i.Foreground));
    }
}
