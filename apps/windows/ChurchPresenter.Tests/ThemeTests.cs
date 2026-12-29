using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>A whole theme gives each slide the theme slide that is for its group or its kind.</summary>
[TestClass, DoNotParallelize]
public sealed class ThemeTests
{
    static LiveState Live => LiveState.Current;
    string _root = "";
    Theme _theme = null!;

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        Open();
        _theme = new Theme { Name = "Seasons" };
        foreach (var (name, size) in new[] { ("Plain", 40.0), ("Verses", 50), ("Refrain", 60), ("Second", 70), ("Bible", 80) })
        {
            var s = new ThemeSlide { Name = name };
            s.Objects.Add(new CanvasObject { Kind = CanvasKind.Text, Name = "Words", X = 100, Y = 100, W = 900, H = 300, FontSize = size });
            _theme.Slides.Add(s);
        }
        _theme.Slides[1].Groups = new[] { "Verse" };
        _theme.Slides[2].Groups = new[] { "Chorus" };
        _theme.Slides[3].Groups = new[] { "Verse 2" };
        _theme.Slides[4].Kinds = new[] { ItemKind.Scripture };
        ThemeCatalog.All.Add(_theme);
        ContentNames.Sync(); // As ContentLists does after each new item.
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }

    [TestCleanup]
    public void Stop()
    {
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static ServiceItem Song(params string[] groups)
    {
        var item = LiveState.Make("Doxology again", ItemKind.Song, Library.SectionName, "", [.. groups.Select((g, i) => (g, $"Words {i}"))]);
        SongEdit.EnsureArrangements(item);
        return Library.Open(Library.Add(item));
    }

    static string Sizes(ServiceItem item) => string.Join(" ", item.Slides.Select(s => s.Objects.First(o => o.IsSlideText).FontSize));

    [TestMethod]
    public void EachSlideTakesTheThemeSlideOfItsGroup()
    {
        var song = Song("Verse 1", "Verse 2", "Chorus", "Bridge");
        var before = Sizes(song);
        ThemeCatalog.ApplyTo(song, _theme, null);
        Assert.AreEqual("50 70 60 40", Sizes(song), "a group with its number, a group without it, and the default");
        Assert.AreEqual("Seasons", song.Theme);
        CollectionAssert.Contains(ThemeCatalog.UsedBy(_theme, _theme.Slides[2]).Append(song).ToList(), song);
        UndoStack.Edit.Undo();
        Assert.AreEqual(before, Sizes(song));

        ThemeCatalog.ApplyTo(song, _theme, _theme.Slides[2]);
        Assert.AreEqual("60 60 60 60", Sizes(song));
        Assert.AreEqual("Seasons/Refrain", song.Theme);
    }

    /// <summary>The kind counts after the group. A reference is scripture also inside a talk.</summary>
    [TestMethod]
    public void TheKindDecidesWhenNoGroupDoes()
    {
        ThemeSlide Of(ItemKind kind, string group) => ThemeCatalog.Match(_theme, LiveState.Make("x", kind, "", "", [(group, "words")]).Slides[0]);
        Assert.AreEqual("Bible", Of(ItemKind.Scripture, "Slide").Name);
        Assert.AreEqual("Refrain", Of(ItemKind.Scripture, "Chorus").Name);
        Assert.AreEqual("Bible", Of(ItemKind.Presentation, "John 3:16").Name);
        Assert.AreEqual("Plain", Of(ItemKind.Presentation, "Slide").Name);
    }

    /// <summary>A slide with a choice of its own keeps it when the whole theme comes again, and takes the one with that name in another theme.</summary>
    [TestMethod]
    public void AChoiceForOneSlideStays()
    {
        var song = Song("Verse 1", "Chorus");
        ThemeCatalog.ApplyTo(song, _theme, null);
        ThemeCatalog.ApplyTo([song.Slides[0]], _theme, _theme.Slides[4]);
        Assert.AreEqual("80 60", Sizes(song));
        Assert.AreEqual("Seasons", song.Theme, "one slide does not change the presentation");
        ThemeCatalog.ApplyTo(song, _theme, null);
        Assert.AreEqual("80 60", Sizes(song));

        ContentLists.Rename(_theme, "Year");
        Assert.AreEqual("Year", song.Theme);
        Assert.AreEqual("Year/Bible", song.Slides[0].Theme);

        ThemeCatalog.ApplyTo([song.Slides[0]], _theme, null);
        Assert.AreEqual("50 60", Sizes(song), "back to what the presentation gives");
        Assert.AreEqual("", song.Slides[0].Theme);
    }

    [TestMethod]
    public void ASlideInAnotherGroupGetsTheLookOfThatGroup()
    {
        var song = Song("Verse 1", "Chorus");
        ThemeCatalog.ApplyTo(song, _theme, null);
        var before = SongEdit.Take(song);
        SongEdit.SetGroup(song, song.Slides[0], "Chorus");
        Assert.AreEqual("60 60", Sizes(song));
        var after = SongEdit.Take(song);
        SongEdit.Restore(song, before);
        Assert.AreEqual("50 60", Sizes(song));
        SongEdit.Restore(song, after);
        Assert.AreEqual("60 60", Sizes(song));

        SongEdit.ApplyReflow(song, "[Verse 1]\na\n\n[Chorus]\nb\n\n[Verse 2]\nc\n\n[Bridge]\nd");
        Assert.AreEqual("50 60 70 40", Sizes(song), "new slides take the look of their group, not of the slide before");
    }

    /// <summary>A restart keeps what a theme slide is for, and a rename reaches a presentation that is not loaded.</summary>
    [TestMethod]
    public void TheUsesAreStored()
    {
        var song = Song("Verse 1", "Chorus");
        ThemeCatalog.ApplyTo(song, _theme, null);
        ContentLists.Rename(_theme, "Year");
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        AppLibrary.Close();
        Open();
        var theme = ThemeCatalog.All.First(t => t.Id == _theme.Id);
        Assert.AreEqual("All other slides | Verse | Chorus | Verse 2 | Scripture", string.Join(" | ", theme.Slides.Select(s => ThemeCatalog.UseText(theme, s))));
        Assert.AreEqual("Year", Library.Open(song.Id, song.Title).Theme);
    }

    [TestMethod]
    public void OnlyOneThemeSlideIsForAGroup()
    {
        ThemeCatalog.SetUse(_theme, _theme.Slides[0], new[] { "Chorus", "Bridge" }, new[] { ItemKind.Scripture });
        Assert.IsFalse(_theme.Slides[2].HasUse);
        Assert.IsFalse(_theme.Slides[4].HasUse);
        Assert.AreSame(_theme.Slides[0], ThemeCatalog.Default(_theme), "a use does not move the default to another one");
        UndoStack.Edit.Undo();
        Assert.AreEqual("Chorus", _theme.Slides[2].Groups.Single());
        Assert.IsFalse(_theme.Slides[0].HasUse);

        ThemeCatalog.SetDefault(_theme, _theme.Slides[1]);
        Assert.AreEqual("Verse, all other slides", ThemeCatalog.UseText(_theme, _theme.Slides[1]));
        Assert.AreEqual("Only when chosen", ThemeCatalog.UseText(_theme, _theme.Slides[0]));
        UndoStack.Edit.Undo();
        Assert.AreSame(_theme.Slides[0], ThemeCatalog.Default(_theme));
    }

    /// <summary>The background was only in the pictures of the theme, and the media action did nothing.</summary>
    [TestMethod]
    public void TheBackgroundAndTheMediaActionReachTheSlides()
    {
        var plain = _theme.Slides[0];
        plain.Background = Color.FromArgb(255, 20, 40, 60);
        plain.MediaAction = SourceCatalog.All.First(e => e.Layer == "media").Name;
        var song = Song("Bridge", "Chorus");
        var own = song.Slides[1].Media = new SlideMedia(MediaKind.Video, "Own");
        ThemeCatalog.ApplyTo(song, _theme, null);
        Assert.AreEqual(plain.Background, song.Slides[0].Objects[0].Fill);
        Assert.IsTrue(song.Slides[0].Objects[0].FromTheme);
        Assert.AreEqual(plain.MediaAction, song.Slides[0].Media?.Name);
        Assert.AreEqual(own, song.Slides[1].Media, "a slide keeps a file that no theme gave it");

        ThemeCatalog.ApplyTo(song, _theme, _theme.Slides[1]);
        Assert.HasCount(1, song.Slides[0].Objects, "the background goes with its theme slide");
        Assert.IsNull(song.Slides[0].Media);
        Assert.AreEqual(own, song.Slides[1].Media);
    }

    [TestMethod]
    public void ALayerSetWithAWholeThemeFollowsTheSlide()
    {
        var song = Song("Verse 1", "Chorus");
        Live.AddItem(song);
        Live.TakeItem(song);
        int first = Live.TakenIndex;
        var screen = Live.ScreensIn(ScreenGroup.Audience).First();
        LookCatalog.Find(screen.Look).Theme = "Seasons";
        double Size() => new PlanBuilder(_ => new(1.33, 1.08), _ => 0).Build(Live.Snapshot(), screen, 16 / 9.0).Layers.First(l => l.Key == "slide").Items.OfType<TextItem>().First().Size;
        Assert.AreEqual(50, Size());
        Live.TakeSlide(first + 1);
        Assert.AreEqual(60, Size());
    }

    [TestMethod]
    public async Task AnAgentCanGiveAWholeTheme()
    {
        var song = Song("Verse 1", "Chorus");
        await AgentCommands.Run(new("apply-theme", ["Seasons", song.Title], [], []));
        Assert.AreEqual("50 60", Sizes(Library.Open(song.Id, song.Title)));
        Assert.AreEqual("Seasons", Library.Open(song.Id, song.Title).Theme);
    }

    [TestMethod]
    public void NextAndPreviousPassDisabledSlides()
    {
        var song = Song("Verse 1", "Verse 2", "Chorus");
        Live.AddItem(song);
        Live.TakeItem(song);
        int first = Live.TakenIndex;
        song.Slides[1].IsEnabled = false;
        Assert.AreEqual(first + 2, Live.SlideBeside(1));
        Live.TakeSlide(first + 1);
        Assert.AreEqual(first + 1, Live.TakenIndex, "a click still shows it");
        Live.TakeSlide(first + 2);
        Assert.AreEqual(first, Live.SlideBeside(-1));
        Assert.IsNull(Live.SlideBeside(1));
    }
}
