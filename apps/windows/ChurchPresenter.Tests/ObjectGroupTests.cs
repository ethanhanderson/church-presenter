using System.Collections.ObjectModel;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>Groups of objects, stacks, and objects that hold to a side of the screen.</summary>
[TestClass, DoNotParallelize]
public sealed class ObjectGroupTests
{
    static UndoStack Undo => UndoStack.Edit;

    static CanvasObject Shape(string name, double x, double y, double w = 100, double h = 100) =>
        new() { Kind = CanvasKind.Shape, Name = name, X = x, Y = y, W = w, H = h, Shadow = false, Fill = Color.FromArgb(255, 200, 0, 0) };

    static (ObjectSelection Selection, ObservableCollection<CanvasObject> All) Canvas(params CanvasObject[] objects)
    {
        var all = new ObservableCollection<CanvasObject>(objects);
        return (new() { Objects = all }, all);
    }

    /// <summary>The list, the lowest first, with the objects of a group in brackets after its name.</summary>
    static string Shown(IEnumerable<CanvasObject> all)
    {
        var tree = new ObjectTree(all);
        return Of(null);
        string Of(CanvasObject? g) => string.Join(" ", tree.Kids(g).Select(o => o.Kind == CanvasKind.Group ? $"{o.Name}[{Of(o)}]" : o.Name));
    }

    static string Xs(params CanvasObject[] all) => string.Join(" ", all.Select(o => o.X));

    [TestMethod]
    public void AGroupComesAndGoesInOneStep()
    {
        CanvasObject a = Shape("a", 0, 0), b = Shape("b", 200, 0), c = Shape("c", 400, 0), d = Shape("d", 600, 0);
        var (edit, all) = Canvas(a, b, c, d);
        edit.Set(a, c);
        edit.Group();
        Assert.AreEqual("b Group[a c] d", Shown(all), "at the place of the highest one");
        var group = edit.Main!;
        Assert.AreEqual((0.0, 500.0), (group.X, group.W), "the group has the box of its objects");
        CollectionAssert.AreEqual(new[] { a, c }, edit.Free);
        CollectionAssert.AreEqual(new[] { group }, edit.Units);

        edit.Set(group, d);
        edit.Group();
        Assert.AreEqual("b Group 2[Group[a c] d]", Shown(all));
        edit.Only(c);
        edit.Order(false, false);
        Assert.AreEqual("b Group 2[Group[c a] d]", Shown(all), "an object stays in its group");
        Undo.Undo();
        Undo.Undo();
        Assert.AreEqual("b Group[a c] d", Shown(all));

        edit.Only(group);
        edit.Ungroup();
        Assert.AreEqual("b a c d", Shown(all));
        CollectionAssert.AreEquivalent(new[] { a, c }, edit.All.ToArray());
        Undo.Undo();
        Undo.Undo();
        Assert.AreEqual("a b c d", Shown(all), "the order from before");
        Assert.AreEqual("", a.Within);
        Undo.Redo();
        Assert.AreEqual("b Group[a c] d", Shown(all));
    }

    [TestMethod]
    public void AClickPicksTheGroupAndADoubleClickGoesIn()
    {
        CanvasObject a = Shape("a", 0, 0), b = Shape("b", 200, 0), c = Shape("c", 400, 0);
        var (edit, all) = Canvas(a, b, c);
        edit.Set(a, b);
        edit.Group();
        var inner = edit.Main!;
        edit.Set(inner, c);
        edit.Group();
        var outer = edit.Main!;

        edit.Clear();
        Assert.AreSame(outer, edit.Tree.Reach(a, edit.Open));
        edit.Set(outer);
        Assert.IsTrue(edit.Holds(a));
        Assert.IsTrue(edit.Enter(a));
        Assert.AreSame(inner, edit.Main);
        Assert.IsTrue(edit.Enter(a));
        Assert.AreSame(a, edit.Main);
        Assert.AreSame(b, edit.Tree.Reach(b, edit.Open), "the user is in the group now");
        Assert.IsFalse(edit.Enter(a), "an object has no inside");
        edit.Leave();
        Assert.AreSame(inner, edit.Main);
        edit.Leave();
        edit.Leave();
        Assert.IsEmpty(edit.All);
    }

    [TestMethod]
    public void ACopyOfAGroupIsAGroupOfItsOwn()
    {
        CanvasObject a = Shape("a", 0, 0), b = Shape("b", 200, 0);
        var (edit, all) = Canvas(a, b);
        edit.Set(a, b);
        edit.Group();
        edit.Duplicate();
        Assert.AreEqual("Group[a b] Group 2[a 2 b 2]", Shown(all));
        Assert.AreEqual("40 240", Xs(all[3], all[4]), "all of it moves by the same distance");
        var text = edit.Copy();
        edit.Paste(text);
        Assert.AreEqual("Group[a b] Group 2[a 2 b 2] Group 3[a 3 b 3]", Shown(all));

        edit.Only(all[2]);
        edit.Delete();
        Assert.AreEqual("Group 2[a 2 b 2] Group 3[a 3 b 3]", Shown(all));
        edit.Set(all[0], all[1]);
        edit.Delete();
        Assert.AreEqual("Group 3[a 3 b 3]", Shown(all), "a group with nothing in it goes too");
        Undo.Undo();
        Undo.Undo();
        Assert.AreEqual("Group[a b] Group 2[a 2 b 2] Group 3[a 3 b 3]", Shown(all));
    }

    [TestMethod]
    public void ARowInTheListGoesIntoAndOutOfAGroup()
    {
        CanvasObject a = Shape("a", 0, 0), b = Shape("b", 200, 0), c = Shape("c", 400, 0), d = Shape("d", 600, 0);
        var (edit, all) = Canvas(a, b, c, d);
        edit.Set(b, c);
        edit.Group();
        var g = edit.Main!;
        // The rows are d, Group, c, b, a.
        edit.Drop([d], g, true, c);
        Assert.AreEqual("a Group[b c d]", Shown(all), "right under an open group is in it");
        edit.Drop([d], b, false, a);
        Assert.AreEqual("a Group[d b c]", Shown(all), "at its end, what was in it stays in it");
        edit.Drop([a], d, false, null);
        Assert.AreEqual("a Group[d b c]", Shown(all), "and what was not stays out");
        edit.Drop([a], c, false, b);
        Assert.AreEqual("Group[d b a c]", Shown(all));
        edit.Drop([a], null, false, g);
        Assert.AreEqual("Group[d b c] a", Shown(all));
        edit.Drop([g], a, false, null);
        Assert.AreEqual("Group[d b c] a", Shown(all));
        edit.Drop([g], g, true, c);
        Assert.AreEqual("Group[d b c] a", Shown(all), "a group cannot be in itself");
        Undo.Undo();
        Assert.AreEqual("Group[d b a c]", Shown(all));
    }

    [TestMethod]
    public void AStackClosesUpAndAnUndoBringsAllBack()
    {
        CanvasObject a = Shape("a", 100, 0), b = Shape("b", 230, 50), c = Shape("c", 360, 0, 50);
        var (edit, all) = Canvas(a, b, c);
        edit.Set(a, b, c);
        edit.Group();
        var g = edit.Main!;
        Assert.AreEqual(30, edit.Tree.GapOf(g, StackWay.Row));

        var steps = new PropertySteps(() => edit.Objects);
        steps.Change("stack", "Stack", [g], o => o.Stack, (o, v) => o.Stack = v, (_, _) => StackWay.Row);
        steps.Close();
        steps.Change("gap", "Gap", [g], o => o.Gap, (o, v) => o.Gap = v, (_, _) => 10);
        steps.Close();
        Assert.AreEqual("100 210 320", Xs(a, b, c));
        Assert.AreEqual((0.0, 0.0), (b.Y, c.Y), "at the top");
        Assert.AreEqual((100.0, 270.0), (g.X, g.W));

        // A wider object pushes the others, also while the value is on its way.
        foreach (var w in new double[] { 150, 300, 200 }) steps.Change("w", "Width", [a], o => o.W, (o, v) => o.W = v, (_, _) => w);
        Assert.AreEqual("100 310 420", Xs(a, b, c));
        steps.Close();
        Undo.Undo();
        Assert.AreEqual("100 210 320", Xs(a, b, c));
        Undo.Redo();
        Assert.AreEqual("100 310 420", Xs(a, b, c));
        Undo.Undo();

        // A drag past the next one changes the order. A small one goes back, and is no step.
        edit.Only(a);
        var places = edit.Places();
        a.X = 240;
        edit.Record("Move", places);
        Assert.AreEqual("210 100 320", Xs(a, b, c));
        places = edit.Places();
        a.Y = 20;
        var name = Undo.UndoName;
        int before = Undo.CanUndo ? 1 : 0;
        edit.Record("Turn", places);
        Assert.AreEqual((0.0, name, 1), (a.Y, Undo.UndoName, before));

        edit.Only(b);
        edit.Delete();
        Assert.AreEqual("100 210", Xs(a, c), "the stack starts where the group is");
        Undo.Undo();
        Assert.AreEqual("210 100 320", Xs(a, b, c));
        Undo.Undo();
        Assert.AreEqual("100 210 320", Xs(a, b, c));

        // The whole group moves with its stack.
        edit.Only(g);
        places = edit.Places();
        foreach (var (o, was) in places) was.Moved(50, 7).To(o);
        edit.Record("Move", places);
        Assert.AreEqual("150 260 370 150", Xs(a, b, c, g));
        Assert.AreEqual("Move Group", Undo.UndoName);
        g.StackAlign = StackAlign.End;
        c.H = 40;
        ObjectPlaces.Settle(all);
        Assert.AreEqual((7.0, 67.0), (a.Y, c.Y));

        // A column keeps the order of the row.
        steps.Change("stack", "Stack", [g], o => o.Stack, (o, v) => edit.Tree.Turn(o, v), (_, _) => StackWay.Column);
        steps.Close();
        Assert.AreEqual((7.0, 117.0, 227.0), (a.Y, b.Y, c.Y));
        Undo.Undo();
        Assert.AreEqual("150 260 370", Xs(a, b, c));
    }

    [TestMethod]
    public void AScreenLeavesNoHoleForWhatDoesNotShow()
    {
        CanvasObject a = Shape("a", 100, 0), b = Shape("b", 210, 0), c = Shape("c", 320, 0);
        var g = new CanvasObject { Kind = CanvasKind.Group, Name = "Row", GroupKey = "row", Stack = StackWay.Row, Gap = 10, X = 100 };
        foreach (var o in new[] { a, b, c }) o.Within = "row";
        CanvasObject[] all = [a, b, c, g];
        ObjectLayout Lay(Func<CanvasObject, bool> shows, double more = 0) => ObjectLayout.Of(all, (_, o) => shows(o), more)!;

        Assert.AreEqual((100.0, 210.0), (Lay(o => o != b).BoxOf(a).X, Lay(o => o != b).BoxOf(c).X));
        CollectionAssert.AreEqual(new[] { a, c }, Lay(o => o != b).Items.ToArray());
        g.HoldX = HoldTo.End;
        Assert.AreEqual((210.0, 320.0), (Lay(o => o != b).BoxOf(a).X, Lay(o => o != b).BoxOf(c).X), "it closes up to the side that it holds to");
        Assert.AreEqual(100, a.X, "the object does not change");
        Assert.IsEmpty(Lay(o => o != g).Items, "a group that does not show takes its objects with it");
        g.Show = ShowRule.Never;
        Assert.HasCount(3, Lay(o => o.Show != ShowRule.Never).Items, "a group that these screens do not have does nothing");
        Assert.AreEqual(320, Lay(o => o != b).BoxOf(c).X);
        Assert.IsNull(ObjectLayout.Of([Shape("x", 0, 0)], (_, _) => true, 500), "most slides need no layout");
    }

    [TestMethod]
    public void AnObjectHoldsToItsSide()
    {
        CanvasObject left = Shape("left", 100, 0), right = Shape("right", 1700, 0), both = Shape("both", 100, 900, 1720), plain = Shape("plain", 900, 0);
        (left.HoldX, right.HoldX, both.HoldX) = (HoldTo.Start, HoldTo.End, HoldTo.Both);
        var on = ObjectLayout.Of([left, right, both, plain], (_, _) => true, 1920)!;
        // The slide itself goes 960 to the right after this.
        Assert.AreEqual((100.0, 3620.0, 1860.0), (on.BoxOf(left).X + 960, on.BoxOf(right).X + 960, on.BoxOf(plain).X + 960));
        Assert.AreEqual((100.0, 3640.0), (on.BoxOf(both).X + 960, on.BoxOf(both).W));

        // A bar that gets wider with a logo that stays at its right end.
        var bar = Shape("bar", 100, 900, 1720);
        var logo = Shape("logo", 1700, 900);
        var g = new CanvasObject { Kind = CanvasKind.Group, GroupKey = "g", HoldX = HoldTo.Both };
        (bar.Within, logo.Within, bar.HoldX, logo.HoldX) = ("g", "g", HoldTo.Both, HoldTo.End);
        on = ObjectLayout.Of([bar, logo, g], (_, _) => true, 1920)!;
        Assert.AreEqual((-860.0, 3640.0, 2660.0), (on.BoxOf(bar).X, on.BoxOf(bar).W, on.BoxOf(logo).X));
        g.HoldX = HoldTo.End;
        on = ObjectLayout.Of([bar, logo, g], (_, _) => true, 1920)!;
        Assert.AreEqual((1060.0, 1720.0, 2660.0), (on.BoxOf(bar).X, on.BoxOf(bar).W, on.BoxOf(logo).X), "a group that stays as wide moves in one piece");
        logo.HoldX = HoldTo.Start;
        Assert.AreEqual(on.BoxOf(bar), ObjectLayout.Of([bar, logo, g], (_, _) => true, 1920)!.BoxOf(bar));

        // A prop on the right goes there with all its objects, but for the one with a side of its own.
        on = ObjectLayout.Of([left, plain], (_, _) => true, 1920, 0, HoldTo.End)!;
        Assert.AreEqual((100.0, 900.0), (on.BoxOf(left).X + 1920, on.BoxOf(plain).X));
    }

    static PlanBuilder Builder() => new(_ => new(1.33, 1.08), _ => 0);

    [TestMethod]
    public void AGroupWithALookIsOnePicture()
    {
        CanvasObject a = Shape("a", 100, 100), b = Shape("b", 150, 100), under = Shape("under", 0, 0);
        var (edit, all) = Canvas(under, a, b);
        edit.Set(a, b);
        edit.Group();
        var g = edit.Main!;
        var layout = new StageLayout { Name = "Test" };
        foreach (var o in all) layout.Objects.Add(o);
        List<PlanItem> Items() => [.. Builder().Card(layout)!.Layers.SelectMany(l => l.Items)];
        Assert.HasCount(3, Items().OfType<BoxItem>().ToList(), "a plain group costs nothing");

        g.Opacity = 0.5;
        var one = Items().OfType<EffectItem>().Single();
        Assert.AreEqual((0.5, 1), (one.Opacity, one.Steps.Count));
        Assert.HasCount(2, one.Steps[0].Content!.ToList());
        Assert.AreEqual((0.0, 350.0), (one.Area.X, one.Area.Width), "with room around it for a filter");
        g.Filters = new FilterUse[] { new("Blur") };
        Assert.IsGreaterThan(1, Items().OfType<EffectItem>().Single().Steps.Count);
        Assert.AreEqual(2, Builder().Canvas([], all, []).Layers.Count(l => l.Key != "behind" && l.Items.Count > 0), "the editor shows the same");

        g.IsHidden = true;
        Assert.AreEqual(1, Builder().Canvas([], all, []).Layers.Count(l => l.Key != "behind" && l.Items.Count > 0));
    }

    [TestMethod]
    public void AListWithMistakesStillDraws()
    {
        var lost = Shape("lost", 0, 0);
        lost.Within = "nobody";
        CanvasObject x = new() { Kind = CanvasKind.Group, Name = "x", GroupKey = "x", Within = "y" }, y = new() { Kind = CanvasKind.Group, Name = "y", GroupKey = "y", Within = "x" }, me = new() { Kind = CanvasKind.Group, Name = "me", GroupKey = "me", Within = "me" };
        var tree = new ObjectTree([lost, x, y, me]);
        Assert.HasCount(4, tree.InOrder());
        Assert.IsTrue(tree.Roots.Contains(lost) && tree.Roots.Contains(me));
        Assert.HasCount(1, ObjectLayout.Of([lost, x, y, me], (_, _) => true)!.Items);
    }

    [TestMethod]
    public async Task AGroupIsStoredAndHasVersions()
    {
        var root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        AppLibrary.Open(new LibraryPaths(root));
        try
        {
            Assert.AreEqual("", AppLibrary.Problem);
            var third = LookCatalog.Find("Lower third");
            var song = SongEdit.FromText("Praise", ItemKind.Song, "Praise God", false)!;
            var slide = song.Slides[0];
            CanvasObject a = Shape("a", 0, 0), b = Shape("b", 0, 200);
            slide.Objects.Add(a);
            slide.Objects.Add(b);
            var list = VersionList.Of(slide.Objects, third);
            var edit = new ObjectSelection { Objects = list };
            edit.Set(a.VersionFor(third), b.VersionFor(third));
            edit.Group();
            var g = slide.Objects.Single(o => o.Kind == CanvasKind.Group);
            Assert.AreEqual((ShowRule.Always, g.GroupKey), (g.Show, a.Within), "a group is on all screens");
            Assert.AreSame(g.VersionFor(third), edit.Main);

            // On these screens it is a row, and everywhere else the objects stay where they are.
            var steps = new PropertySteps(() => edit.Objects);
            steps.Change("stack", "Stack", [edit.Main!], o => (o.Stack, o.Gap), (o, v) => (o.Stack, o.Gap) = v, (_, _) => (StackWay.Row, 10));
            steps.Close();
            Assert.AreEqual((StackWay.None, 0.0, 110.0, 0.0), (g.Stack, b.X, b.VersionFor(third).X, b.VersionFor(third).Y));
            a.W = 300;
            ObjectPlaces.Settle(slide.Objects);
            Assert.AreEqual((0.0, 310.0), (b.X, b.VersionFor(third).X), "the version closes up too");
            Undo.Undo();
            Assert.AreEqual((0, 0), (g.Versions.Count, b.Versions.Count));

            (g.Stack, g.HoldX) = (StackWay.Column, HoldTo.Both);
            var again = ContentLinks.Unpack<ServiceItem>(ContentLinks.Pack(song).Json).Slides[0].Objects;
            Assert.AreEqual("Words Group[a b]", Shown(again));
            Assert.AreEqual((StackWay.Column, 24.0, HoldTo.Both), (again[^1].Stack, again[^1].Gap, again[^1].HoldX));

            // A slide in the right half of a screen is on a picture of 1920 by 2160. A prop at the bottom left goes along a wide screen.
            var live = LiveState.Current;
            var main = live.ScreensIn(ScreenGroup.Audience).First();
            (g.Stack, g.HoldX) = (StackWay.None, HoldTo.Usual);
            (a.HoldY, b.HoldY, b.Y, b.Within, a.Within) = (HoldTo.Start, HoldTo.End, 980, "", "");
            live.AddItem(song);
            live.TakeItem(song);
            live.SetPlace("slide", new(0.5, 0, 0.5, 1), PictureBlend.Normal);
            var plan = Builder().Build(live.Snapshot(), main, 16 / 9.0).Layers.First(l => l.Key == "slide");
            Assert.AreEqual((2160.0, "0 2060"), (plan.Height, string.Join(" ", plan.Items.OfType<BoxItem>().Select(i => i.Area.Y))));
            live.SetPlace("slide", null, PictureBlend.Normal);
            var prop = PropCatalog.All.First(p => p.HAlign == Microsoft.UI.Xaml.HorizontalAlignment.Left);
            prop.Objects.Clear();
            CanvasObject logo = Shape("logo", 100, 900), end = Shape("end", 1700, 900);
            end.HoldX = HoldTo.End;
            prop.Objects.Add(logo);
            prop.Objects.Add(end);
            live.ShowProp(prop.Name);
            var props = Builder().Build(live.Snapshot(), main, 32 / 9.0).Layers.First(l => l.Key.StartsWith("props ", StringComparison.Ordinal) && l.Opacity > 0);
            Assert.AreEqual("100 3620", string.Join(" ", props.Items.OfType<BoxItem>().Select(i => i.Area.X)));
            (a.Within, b.Within) = (g.GroupKey, g.GroupKey);
            live.Clear("slide");

            // An agent names the group of an object, and the app works out the places.
            Library.Add(song);
            var kind = Kinds.All.First(k => k.ContentType == typeof(ServiceItem)).Key;
            async Task Set(string value) => await AgentCommands.Run(new("set", [kind, "Praise", value], [], []));
            async Task Wrong(string value, string says) => StringAssert.Contains((await Assert.ThrowsExactlyAsync<CommandException>(() => Set(value))).Message, says);
            const string words = "{\"Kind\":\"Text\",\"Name\":\"Words\",\"IsSlideText\":true,\"W\":1600,\"H\":400}", one = "{\"Kind\":\"Shape\",\"Name\":\"one\",\"W\":100,\"H\":50,\"Within\":\"r\"}", two = "{\"Kind\":\"Shape\",\"Name\":\"two\",\"X\":500,\"W\":100,\"H\":50,\"Within\":\"r\"}";
            await Set($"Slides[0].Objects=[{words},{one},{two},{{\"Kind\":\"Group\",\"Name\":\"Row\",\"GroupKey\":\"r\",\"X\":60,\"Y\":900,\"Stack\":\"Row\",\"Gap\":20}}]");
            var made = slide.Objects;
            Assert.AreEqual(("Words Row[one two]", 60.0, 180.0, 900.0), (Shown(made), made[1].X, made[2].X, made[2].Y));
            await Wrong($"Slides[0].Objects=[{words},{one}]", "no group");
            await Wrong($"Slides[0].Objects=[{words},{{\"Kind\":\"Group\",\"Name\":\"Row\"}}]", "needs a GroupKey");
            await Wrong($"Slides[0].Objects=[{words},{{\"Kind\":\"Shape\",\"Name\":\"x\",\"Stack\":\"Row\"}}]", "has a Stack");
            Undo.Undo();

            // A theme slide brings its group, and the words are in it when they are in it there.
            var theme = ThemeCatalog.All[0];
            var to = theme.Slides[0];
            var bar = Shape("bar", 0, 0);
            to.Objects.Insert(to.Objects.IndexOf(to.TextBox), bar);
            var dress = new ObjectSelection { Objects = to.Objects };
            dress.Set(bar, to.TextBox);
            dress.Group();
            ThemeCatalog.ApplyTo(song, theme, to);
            Assert.AreEqual("Bar Group[bar Words]", Shown(slide.Objects.Where(o => o.FromTheme || o.IsSlideText)));
            Undo.Undo();
            Assert.AreEqual("Words Group[a b]", Shown(slide.Objects));
        }
        finally
        {
            AppLibrary.Close();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }
}
