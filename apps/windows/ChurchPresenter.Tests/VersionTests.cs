using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>Objects that look different on the screens of a layer set.</summary>
[TestClass, DoNotParallelize]
public sealed class VersionTests
{
    static LiveState Live => LiveState.Current;
    static UndoStack Undo => UndoStack.Edit;
    static Look Third => LookCatalog.Find("Lower third");
    static Look Full => LookCatalog.Find("Full");
    string _root = "";
    ServiceItem _song = null!;
    Slide Slide => _song.Slides[0];
    CanvasObject Words => Slide.Objects.First(o => o.IsSlideText);

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        _song = SongEdit.FromText("Praise from all", ItemKind.Song, "Praise God, from whom all blessings flow", false)!;
        Library.Add(_song);
        Live.AddItem(_song);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static PlanBuilder Builder() => new(_ => new(1.33, 1.08), _ => 0);

    /// <summary>What the slide layer has on a screen with this layer set.</summary>
    static IReadOnlyList<PlanItem> On(Look set)
    {
        var screen = Live.ScreensIn(ScreenGroup.Audience).First();
        screen.Look = set.Name;
        return Builder().Build(Live.Snapshot(), screen, 16 / 9.0).Layers.First(l => l.Key == "slide").Items;
    }

    [TestMethod]
    public void AVersionHasOnlyWhatDiffers()
    {
        var o = Words;
        var third = o.VersionFor(Third);
        Assert.AreSame(third, o.VersionFor(Third));
        Assert.AreSame(o, o.In(Third), "nothing differs, so a drawing takes the object itself");

        third.FontSize = 40;
        third.Filters = new FilterUse[] { new("Blur") };
        Assert.AreEqual((96.0, 40.0, 0), (o.FontSize, o.In(Third).FontSize, o.Filters.Count));
        CollectionAssert.AreEquivalent(new[] { "FontSize", "Filters" }, o.Versions.In("Lower third").ToArray());

        o.FontSize = 80;
        o.X = 200;
        Assert.AreEqual((40.0, 200.0), (third.FontSize, third.X), "the version follows in all the rest");
        Assert.AreEqual(200, o.VersionFor(Full).X);

        third.Text = "Praise Him";
        Assert.AreEqual("Praise Him", Slide.Text, "the words are the same everywhere");
        Slide.Text = "Amen";
        Assert.AreEqual("Amen", third.Text);

        third.FontSize = 80;
        o.Versions = o.Versions.Without("Lower third", "Filters");
        Assert.AreEqual((0, 0), (o.Versions.Count, third.Filters.Count));
        Assert.AreSame(o, o.In(Third));
    }

    [TestMethod]
    public void VersionsAreStoredAndFollowNames()
    {
        var third = Words.VersionFor(Third);
        (third.Y, third.Align, third.TextColor) = (800, TextAlign.Left, Color.FromArgb(255, 1, 2, 3));
        third.Values = ShaderValues.None.With("Speed", "0.5");
        var again = ContentLinks.Unpack<ServiceItem>(ContentLinks.Pack(_song).Json).Slides[0].Objects[0];
        Assert.AreEqual(Words.Versions, again.Versions);
        Assert.AreEqual((800.0, TextAlign.Left), (again.In(Third).Y, again.In(Third).Align));

        Third.Name = "Stream";
        ContentNames.Sync();
        CollectionAssert.AreEqual(new[] { "Stream" }, Words.Versions.Sets.ToArray());
        Assert.AreEqual(800, third.Y);
        third.Y = 820;
        Assert.AreEqual(820, Words.In(LookCatalog.Find("Stream")).Y, "the version is still the same object");
        Assert.AreEqual(1, Words.Versions.Count);
    }

    [TestMethod]
    public void EachScreenDrawsItsVersion()
    {
        Live.TakeItem(_song);
        Assert.IsTrue(On(Third)[0] is TextItem { Size: 56 }, "the plate of the layer set");
        Words.VersionFor(Third).FontSize = 44;
        Assert.AreEqual(44, On(Third).OfType<TextItem>().Single().Size, "a slide with a version goes before the plate");
        Assert.AreEqual(96, On(Full).OfType<TextItem>().Single().Size);

        // The theme slide of a layer set can have a version of its own.
        Words.Versions = ObjectVersions.None;
        var theme = ThemeCatalog.All[0];
        var box = theme.Slides[0].TextBox;
        Third.Theme = ThemeCatalog.PathOf(theme, theme.Slides[0]);
        box.VersionFor(Third).FontSize = 33;
        Assert.AreEqual(33, On(Third).OfType<TextItem>().Single().Size);
        ThemeCatalog.ApplyTo(_song, theme, theme.Slides[0]);
        Assert.AreEqual((box.FontSize, 33.0), (Words.FontSize, Words.In(Third).FontSize), "a theme gives its versions to the slides");
        Undo.Undo();
        Assert.AreEqual(0, Words.Versions.Count);
    }

    [TestMethod]
    public void AnObjectCanBeOnSomeScreensOnly()
    {
        var all = Slide.Objects;
        var list = VersionList.Of(all, Third);
        var edit = new ObjectSelection { Objects = list };
        Assert.AreSame(list, VersionList.Of(all, Third));

        var logo = new CanvasObject { Kind = CanvasKind.Shape, Name = "Logo", Fill = Color.FromArgb(255, 9, 9, 9) };
        Undo.Do("Add", () => list.Add(logo), () => list.Remove(logo));
        Assert.HasCount(2, all);
        Assert.AreEqual((ShowRule.Never, ShowRule.Always), (all[1].Show, list[1].Show));
        Assert.AreSame(logo, list[1], "undo steps can hold it");
        Live.TakeItem(_song);
        Assert.AreEqual((0, 1), (On(Full).OfType<BoxItem>().Count(), On(Third).OfType<BoxItem>().Count()));
        Undo.Undo();
        Assert.HasCount(1, all);
        Undo.Redo();
        Assert.HasCount(2, all);
        Assert.AreSame(logo, list[1]);

        // A delete here takes the words off these screens only, and a delete of the logo takes it away.
        edit.Set(list.ToArray());
        Assert.IsTrue(edit.CanDelete);
        edit.Delete();
        Assert.HasCount(1, all);
        Assert.AreEqual((ShowRule.Always, ShowRule.Never), (Words.Show, Words.In(Third).Show));
        Assert.HasCount(0, On(Third));
        Undo.Undo();
        Assert.AreEqual("Words Logo", string.Join(" ", list));
        Assert.AreEqual((ShowRule.Always, 2), (Words.In(Third).Show, edit.All.Count));

        // The order is the same on every screen.
        edit.Only(logo);
        edit.Order(false, true);
        Assert.AreEqual("Logo Words", string.Join(" ", all));
        edit.Objects = all;
        Assert.AreSame(logo.Whole, edit.Main, "the same object stays selected");
    }

    [TestMethod]
    public void AnEditOfAVersionIsAStepLikeOthers()
    {
        var steps = new PropertySteps();
        var third = Words.VersionFor(Third);
        List<CanvasObject> on = [third];
        for (double v = 95; v >= 50; v -= 5) steps.Change("size", "Change text size", on, o => o.FontSize, (o, x) => o.FontSize = x, (_, _) => v);
        Assert.IsTrue(steps.Close());
        Assert.AreEqual((50.0, 96.0), (third.FontSize, Words.FontSize));
        Undo.Undo();
        Assert.AreEqual((96.0, 0), (third.FontSize, Words.Versions.Count));
        Undo.Redo();
        Assert.AreEqual(50, Words.In(Third).FontSize);
    }

    [TestMethod]
    public async Task AnAgentCanWriteVersions()
    {
        _ = Slide.Objects;
        var kind = Kinds.All.First(k => k.ContentType == typeof(ServiceItem)).Key;
        await AgentCommands.Run(new("set", [kind, "Praise from all", "Slides[0].Objects=[{\"Kind\":\"Text\",\"Name\":\"Words\",\"IsSlideText\":true,\"W\":1600,\"H\":400,\"Versions\":{\"Lower third\":{\"FontSize\":48}}}]"], [], []));
        Assert.AreEqual(48, Words.In(Third).FontSize);
        var error = await Assert.ThrowsExactlyAsync<CommandException>(() => AgentCommands.Run(new("set", [kind, "Praise from all", "Slides[0].Objects[0].Versions={\"No such set\":{\"FontSize\":48}}"], [], [])));
        StringAssert.Contains(error.Message, "No such set");
        error = await Assert.ThrowsExactlyAsync<CommandException>(() => AgentCommands.Run(new("set", [kind, "Praise from all", "Slides[0].Objects[0].Versions={\"Full\":{\"Text\":\"Other words\"}}"], [], [])));
        StringAssert.Contains(error.Message, "Text");
    }
}
