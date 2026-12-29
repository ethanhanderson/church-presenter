using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>The saved styles of letters and of fills, and the objects that use them.</summary>
[TestClass, DoNotParallelize]
public sealed class StyleTests
{
    static readonly Color Red = Color.FromArgb(255, 200, 0, 0), Blue = Color.FromArgb(255, 0, 0, 200);
    static LiveState Live => LiveState.Current;
    static UndoStack Undo => UndoStack.Edit;
    static Look Third => LookCatalog.Find("Lower third");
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
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    /// <summary>A song in the library and not in the service, so that a restart does not read it at once.</summary>
    static ServiceItem Song(string name)
    {
        var song = SongEdit.FromText(name, ItemKind.Song, "Praise God, from whom all blessings flow", false)!;
        Library.Add(song);
        return song;
    }

    static CanvasObject Words(ServiceItem song) => song.Slides[0].Objects.First(o => o.IsSlideText);

    /// <summary>A style from an object, which then uses it.</summary>
    static SavedStyle Save(CanvasObject from, SavedStyles.Slot slot, string name)
    {
        var style = SavedStyles.From(from, slot, name);
        SavedStyles.Save(style, slot, [from]);
        return style;
    }

    [TestMethod]
    public void AChangeOfAStyleLeavesTheOwnValuesOfAnObject()
    {
        CanvasObject one = Words(Song("One")), two = Words(Song("Two"));
        (one.FontSize, one.Italic, one.FontFamily) = (70, true, "Georgia");
        var style = Save(one, SavedStyles.Text, "Verse");
        two.TextStyle = style.Name;
        SavedStyles.Put(two, SavedStyles.Text, style, _ => false);
        Assert.AreEqual((70.0, true, "Georgia"), (two.FontSize, two.Italic, two.FontFamily));
        Assert.IsEmpty(SavedStyles.OwnOf(two));

        two.FontSize = 50;
        CollectionAssert.AreEqual(new[] { "FontSize" }, two.StyleOwn.ToArray());
        style.Text = style.Text with { FontSize = 90, Italic = false };
        Assert.AreEqual((90.0, false), (one.FontSize, one.Italic));
        Assert.AreEqual((50.0, false), (two.FontSize, two.Italic));
        CollectionAssert.AreEqual(new[] { "FontSize" }, two.StyleOwn.ToArray());
    }

    [TestMethod]
    public void AFillStyleSetsTheBoxTheWordsAndTheBorder()
    {
        var o = Words(Song("One"));
        o.TextColor = Red;
        var style = Save(o, SavedStyles.TextColor, "Warm");
        o.FillStyle = style.Name;
        SavedStyles.Put(o, SavedStyles.Fill, style, _ => false);
        Assert.AreEqual(Red, o.Paints(PaintPart.Box).Single().Color);
        style.Fills = new[] { FillUse.Of(Blue) };
        Assert.AreEqual((Blue, Blue), (o.TextColor, o.Paints(PaintPart.Box).Single().Color!.Value));
        Assert.IsNull(SavedStyles.Find(StyleUse.Text, "Warm"), "a style of fills is not for letters");
    }

    [TestMethod]
    public void AnUpdateIsOneStepAndPutsBackWhatEachObjectHad()
    {
        CanvasObject one = Words(Song("One")), two = Words(Song("Two")), three = Words(Song("Three"));
        var style = Save(one, SavedStyles.Text, "Verse");
        two.TextStyle = three.TextStyle = style.Name;
        two.VersionFor(Third).FontSize = 40;
        three.FontSize = 120;
        one.FontSize = 120;
        SavedStyles.Update(style, one, SavedStyles.Text);
        Assert.AreEqual((120.0, 40.0, 120.0), (two.FontSize, two.In(Third).FontSize, style.Text.FontSize));
        Assert.IsEmpty(SavedStyles.OwnOf(one));
        Undo.Undo();
        Assert.AreEqual((96.0, 96.0, 40.0), (style.Text.FontSize, two.FontSize, two.In(Third).FontSize));
        Assert.AreEqual((120.0, 120.0), (one.FontSize, three.FontSize), "these were own values");
        Undo.Redo();
        Assert.AreEqual((120.0, 120.0), (style.Text.FontSize, two.FontSize));
        Undo.Undo();
        Undo.Undo();
        Assert.AreEqual((0, ""), (SavedStyles.All.Count, one.TextStyle), "the style is gone, and the look stays");
        Assert.AreEqual(120, one.FontSize);
    }

    [TestMethod]
    public void APresentationThatIsNotOpenGetsTheChangeWhenItOpens()
    {
        var song = Song("One");
        var o = Words(song);
        var style = Save(o, SavedStyles.Text, "Verse");
        o.Italic = true;
        o.VersionFor(Third).FontSize = 44;
        AppLibrary.Close();
        Open();
        var now = SavedStyles.All.Single();
        Assert.AreEqual((style.Id, "Verse"), (now.Id, now.Name));
        Assert.IsFalse(AppLibrary.Loaded().Any(x => x is ServiceItem i && i.Id == song.Id), "nobody opened it yet");
        now.Text = now.Text with { FontSize = 60, Italic = false, FontFamily = "Georgia" };
        ContentLists.Rename(now, "Chorus");

        var again = Words(Library.Open(Library.Find(song.Id)!)!);
        Assert.AreEqual((60.0, "Georgia", true, "Chorus"), (again.FontSize, again.FontFamily, again.Italic, again.TextStyle), "the italic was its own");
        Assert.AreEqual((44.0, "Georgia"), (again.In(Third).FontSize, again.In(Third).FontFamily));
        AppLibrary.Close();
        Open();
        again = Words(Library.Open(Library.Find(song.Id)!)!);
        Assert.AreEqual((60.0, true, 44.0), (again.FontSize, again.Italic, again.In(Third).FontSize));
        CollectionAssert.AreEquivalent(new[] { "Italic", "Lower third/Italic", "Lower third/FontSize" }, again.StyleOwn.ToArray());
    }

    [TestMethod]
    public void AnObjectKeepsItsLookWhenItsStyleGoes()
    {
        var o = Words(Song("One"));
        o.FontSize = 77;
        var style = Save(o, SavedStyles.Text, "Verse");
        ContentLists.Rename(style, "Big");
        Assert.AreEqual("Big", o.TextStyle);
        ContentLists.Delete(style);
        Assert.AreEqual((77.0, 0), (o.FontSize, SavedStyles.All.Count));
        Trash.Undo();
        style.Text = style.Text with { FontSize = 88 };
        Assert.AreEqual(("Big", 88.0), (o.TextStyle, o.FontSize));
    }

    [TestMethod]
    public async Task AnAgentUsesAStyle()
    {
        var song = Song("One");
        _ = song.Slides[0].Objects;
        SavedStyles.All.Add(new() { Name = "Verse", Text = new() { FontSize = 64, Weight = 700, FontFamily = "Georgia" } });
        ContentNames.Sync();
        var kind = Kinds.All.First(k => k.ContentType == typeof(ServiceItem)).Key;
        Task<object?> Set(string value) => Run("set", kind, "One", value);

        await Set("Slides[0].Objects=[{\"Kind\":\"Text\",\"Name\":\"Words\",\"IsSlideText\":true,\"W\":1600,\"H\":400,\"TextStyle\":\"Verse\",\"FontSize\":50}]");
        Assert.AreEqual((50.0, 700, "Georgia"), (Words(song).FontSize, Words(song).ShownWeight, Words(song).FontFamily));
        CollectionAssert.AreEqual(new[] { "FontSize" }, Words(song).StyleOwn.ToArray());
        await Run("set", "style", "Verse", "Text.FontFamily=Arial");
        await Run("set", "style", "Verse", "Text.FontSize=70");
        Assert.AreEqual((50.0, "Arial"), (Words(song).FontSize, Words(song).FontFamily));

        var error = await Assert.ThrowsExactlyAsync<CommandException>(() => Set("Slides[0].Objects[0].TextStyle=No such style"));
        StringAssert.Contains(error.Message, "No such style");
        Live.AddItem(song);
        Live.TakeItem(song);
        error = await Assert.ThrowsExactlyAsync<CommandException>(() => Run("set", "style", "Verse", "Text.FontSize=80"));
        StringAssert.Contains(error.Message, "screens");
        Assert.AreEqual(70, SavedStyles.All.Single().Text.FontSize);

        static async Task<object?> Run(string verb, params string[] args) => await AgentCommands.Run(new(verb, args, [], []));
    }
}
