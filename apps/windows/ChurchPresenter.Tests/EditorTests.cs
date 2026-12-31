using System.Collections.ObjectModel;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>What the editor canvas does with objects: their boxes, the snap lines, and the edits of a selection.</summary>
[TestClass, DoNotParallelize]
public sealed class EditorTests
{
    static CanvasObject Shape(string name, double x, double y, double w = 100, double h = 100) => new() { Kind = CanvasKind.Shape, Name = name, X = x, Y = y, W = w, H = h };

    static (ObjectSelection Selection, ObservableCollection<CanvasObject> All) Canvas(params CanvasObject[] objects)
    {
        var all = new ObservableCollection<CanvasObject>(objects);
        return (new() { Objects = all }, all);
    }

    static string Names(IEnumerable<CanvasObject> all) => string.Join(" ", all.Select(o => o.Name));

    [TestMethod]
    public void AHandleMovesItsSideAndTheOtherSideStays()
    {
        var box = new TurnedBox(100, 100, 200, 100);
        Assert.AreEqual(new TurnedBox(100, 100, 250, 100), box.Resized((1, 0.5), 50, 30, false, false));
        Assert.AreEqual(new TurnedBox(150, 120, 150, 80), box.Resized((0, 0), 50, 20, false, false));
        Assert.AreEqual(new TurnedBox(50, 100, 300, 100), box.Resized((1, 0.5), 50, 0, false, true), "from the center");
        Assert.AreEqual(new TurnedBox(100, 100, 400, 200), box.Resized((1, 1), 200, 20, true, false), "the same shape");
        Assert.AreEqual(16, box.Resized((1, 0.5), -900, 0, false, false).W, "never away");
        var line = new TurnedBox(100, 100, 200, 4);
        Assert.AreEqual((250, 4), (line.Resized((1, 0.5), 50, 0, false, false) is var longer ? (longer.W, longer.H) : default), "a line stays thin");
        Assert.AreEqual(4, line.Resized((0.5, 1), 0, -900, false, false).H);

        // On a turned box, the corner that is across from the handle stays at its place on the screen.
        var turned = box with { Angle = 30 };
        var to = turned.Resized((1, 1), 80, 40, false, false);
        var (was, now) = (turned.Out(0, 0), to.Out(0, 0));
        Assert.AreEqual(was.X, now.X, 0.01);
        Assert.AreEqual(was.Y, now.Y, 0.01);
    }

    [TestMethod]
    public void ATurnedBoxKnowsItsPointsAndItsOuterBox()
    {
        var box = new TurnedBox(100, 100, 200, 100, 90);
        Assert.IsTrue(box.Contains(200, 60), "the box stands upright now");
        Assert.IsFalse(box.Contains(110, 150));
        var outer = box.Outer;
        Assert.AreEqual(150, outer.X, 0.01);
        Assert.AreEqual(50, outer.Y, 0.01);
        Assert.AreEqual(100, outer.W, 0.01);
        Assert.AreEqual(170, new TurnedBox(0, 0, 10, 10, -170).Turned(-20, 5, 5).Angle);
        var round = new TurnedBox(0, 0, 100, 100).Turned(90, 200, 50);
        Assert.AreEqual((150d, -150d), (round.X, round.Y), "it goes around the point");
    }

    [TestMethod]
    public void ANumberCanBeAChange()
    {
        double? Do(string text, double from) => NumberField.StepOf(text)?.Invoke(from);
        Assert.AreEqual("50 30 80 20 20 30", string.Join(" ", Do("+10", 40), Do("-=10", 40), Do(" *2", 40), Do("/2", 40), Do("/=2", 40), Do("+ -10", 40)));
        foreach (var value in new[] { "-10", "10+5", "", "+", "+x", "*1e999" }) Assert.IsNull(NumberField.StepOf(value), value);
        Assert.AreEqual(40, Do("/0", 40) ?? 40);
        Assert.AreEqual("50 45 100 5 0", string.Join(" ", EditorCanvas.Percent(null, 5), EditorCanvas.Percent(4, 5), EditorCanvas.Percent(null, 0), EditorCanvas.Percent(0, 5), EditorCanvas.Percent(0, 0)));
    }

    [TestMethod]
    public void TheArrowsFollowTheDirectionOfTheWords()
    {
        const string mixed = "Amen\n\u05D0\u05DE\u05DF 12\nPeace";
        Assert.AreEqual("False False True True True False", string.Join(" ", new[] { 0, 4, 5, 8, 11, 12 }.Select(i => WordsCursor.RunsLeft(mixed, i))));
        Assert.AreEqual((CursorStep.Right, CursorStep.WordLeft, CursorStep.Up), (WordsCursor.Mirrored(CursorStep.Left), WordsCursor.Mirrored(CursorStep.WordRight), WordsCursor.Mirrored(CursorStep.Up)));
    }

    [TestMethod]
    public void HideAndLockAreSteps()
    {
        CanvasObject a = Shape("a", 0, 0), b = Shape("b", 200, 0);
        var (edit, _) = Canvas(a, b);
        b.IsHidden = true;
        edit.Flag(new[] { a, b }, hide: true);
        Assert.AreEqual((true, true), (a.IsHidden, b.IsHidden));
        UndoStack.Edit.Undo();
        Assert.AreEqual((false, true), (a.IsHidden, b.IsHidden), "b was hidden before");
        edit.Flag(new[] { a }, locks: true);
        Assert.AreEqual("Lock a", UndoStack.Edit.UndoName);
        UndoStack.Edit.Undo();
        Assert.IsFalse(a.IsLocked);
        edit.Flag(new[] { a }, locks: false);
        Assert.AreNotEqual("Unlock a", UndoStack.Edit.UndoName, "nothing changed, so no step");
    }

    /// <summary>The slides of a theme take the look of their words from its box, so that box cannot go.</summary>
    [TestMethod]
    public void AThemeSlideKeepsItsWords()
    {
        CanvasObject words = new() { Kind = CanvasKind.Text, Name = "Words" }, more = new() { Kind = CanvasKind.Text, Name = "More" }, box = Shape("box", 0, 0);
        var (edit, all) = Canvas(words, more, box);
        edit.NeedsText = true;
        edit.Set(words);
        Assert.IsTrue(edit.CanDelete, "another object has words");
        edit.SelectAll();
        edit.Delete();
        Assert.AreEqual("Words", Names(all));
        edit.Set(words);
        Assert.IsFalse(edit.CanDelete);
        edit.Cut();
        Assert.AreEqual("Words", Names(all));
        UndoStack.Edit.Undo();
        Assert.AreEqual("Words More box", Names(all));
    }

    [TestMethod]
    public void TheKeysGoThroughTheObjects()
    {
        CanvasObject a = Shape("a", 0, 0), b = Shape("b", 200, 0), c = Shape("c", 400, 0);
        b.IsLocked = true;
        var (edit, _) = Canvas(a, b, c);
        Assert.IsFalse(edit.Next(true), "nothing is selected, so the key goes on");
        edit.Set(a);
        Assert.IsTrue(edit.Next(true));
        Assert.AreEqual("c", edit.Main!.Name, "not the locked one");
        Assert.IsFalse(edit.Next(true), "the last one");
        Assert.IsTrue(edit.Next(false));
        Assert.AreEqual("a", edit.Main!.Name);
    }

    [TestMethod]
    public void AStyleGoesFromOneCanvasToAnother()
    {
        var from = Shape("from", 0, 0);
        from.StrokeWidth = 7;
        var (one, _) = Canvas(from);
        one.Set(from);
        one.CopyStyle();
        CanvasObject to = Shape("to", 5, 5);
        var (two, _) = Canvas(to);
        Assert.IsFalse(two.CanPasteStyle, "nothing is selected");
        two.Set(to);
        two.PasteStyle();
        Assert.AreEqual((7, 5), (to.StrokeWidth, to.X));
        UndoStack.Edit.Undo();
        Assert.AreEqual(0, to.StrokeWidth);
    }

    [TestMethod]
    public void APasteInPlaceDoesNotMove()
    {
        var (edit, all) = Canvas(Shape("a", 100, 100));
        edit.SelectAll();
        var text = edit.Copy();
        edit.Paste(text, inPlace: true);
        edit.Paste(text);
        Assert.AreEqual("100 100 140", string.Join(" ", all.Select(o => o.X)));
        Assert.IsNull(EditorCanvas.WordsOf(" \r\n "));
        Assert.AreEqual("a\nb", EditorCanvas.WordsOf("a\r\nb\r\n")!.Text);
    }

    [TestMethod]
    public void BoldGoesOnForAllAndThenOffForAll()
    {
        CanvasObject a = new() { Kind = CanvasKind.Text, Name = "a" }, b = new() { Kind = CanvasKind.Text, Name = "b" };
        (a.ShownWeight, b.ShownWeight) = (900, 300);
        var (edit, _) = Canvas(a, b);
        edit.SelectAll();
        void Bold() => edit.Turn("Change weight", o => o.ShownWeight, (o, v) => o.ShownWeight = v, w => w >= 600, 600, 400);
        Bold();
        Assert.AreEqual((600, 600), (a.ShownWeight, b.ShownWeight));
        Bold();
        Assert.AreEqual((400, 400), (a.ShownWeight, b.ShownWeight));
        UndoStack.Edit.Undo();
        UndoStack.Edit.Undo();
        Assert.AreEqual((900, 300), (a.ShownWeight, b.ShownWeight));
    }

    /// <summary>What waits for a pause is a step before the next one, and it does not get lost.</summary>
    [TestMethod]
    public void AWaitingChangeIsAStepBeforeTheNextOne()
    {
        var a = Shape("a", 0, 0);
        bool waits = true;
        a.X = 50;
        void Settle() { if (waits) { waits = false; UndoStack.Edit.Record("Move a", () => a.X = 50, () => a.X = 0); } }
        UndoStack.Edit.Settling += Settle;
        try { UndoStack.Edit.Do("Rename", () => a.Name = "b", () => a.Name = "a"); }
        finally { UndoStack.Edit.Settling -= Settle; }
        UndoStack.Edit.Undo();
        Assert.AreEqual(("a", 50), (a.Name, a.X));
        UndoStack.Edit.Undo();
        Assert.AreEqual(0, a.X);
        UndoStack.Edit.Redo();
        UndoStack.Edit.Redo();
        Assert.AreEqual(("b", 50), (a.Name, a.X));
    }

    [TestMethod]
    public void AMoveSnapsToLinesAndToEqualDistances()
    {
        var snap = new Snapping([new(100, 300, 100, 100), new(300, 300, 100, 100)], 8);
        Assert.AreEqual(300, snap.Move(new(700, 305, 90, 100)).Box.Y, "the top edge of the others");
        Assert.AreEqual(705, snap.Move(new(705, 700, 90, 90)).Box.X, "nothing is near");
        Assert.AreEqual(915, snap.Move(new(910, 700, 90, 90)).Box.X, "the center of the screen");
        var (box, guides) = snap.Move(new(504, 300, 100, 100));
        Assert.AreEqual(500, box.X, "the same distance as between the other two");
        Assert.AreEqual(2, guides.Count(g => g.Length == 100));
        var lines = new List<Guide>();
        Assert.AreEqual(1920, snap.Edge(1915, true, lines));
        Assert.HasCount(1, lines);
        Assert.HasCount(4, Snapping.Distances(new(100, 100, 50, 50), SlideSize.Normal.Box));
    }

    [TestMethod]
    public void GuidesAreForAllScreensOrForOneSet()
    {
        var before = CanvasGuides.Now;
        try
        {
            CanvasGuides.Now = new(true, [new(300, true), new(5000, true)]);
            Assert.HasCount(1, CanvasGuides.All, "a guide out of the frame is no use");
            CanvasGuide own = new(700, false, "a set"), moved = own with { At = 720 };
            CanvasGuides.Put(null, own);
            CanvasGuides.Put(own, moved);
            Assert.AreEqual("300 720", string.Join(" ", CanvasGuides.For("a set").Select(g => g.At)));
            Assert.AreEqual("300", string.Join(" ", CanvasGuides.For("").Select(g => g.At)));
            UndoStack.Edit.Undo();
            Assert.IsTrue(CanvasGuides.All.Contains(own));
            UndoStack.Edit.Redo();

            var snap = new Snapping([], 8, CanvasGuides.For("a set").ToList());
            var box = snap.Move(new(304, 613, 100, 100)).Box;
            Assert.AreEqual((300.0, 620.0), (box.X, box.Y), "an edge goes to each guide");
            CanvasGuides.Clear("other");
            Assert.AreEqual(moved, CanvasGuides.All.Single(), "the guides of other screens stay");
            CanvasGuides.IsOn = false;
            Assert.IsEmpty(CanvasGuides.For("a set"), "a guide that does not show does not pull");
        }
        finally { CanvasGuides.Now = before; UndoStack.Edit.Clear(); }
    }

    [TestMethod]
    public void TheNumbersOfARulerHaveRoom()
    {
        for (double zoom = 0.05; zoom < 16; zoom *= 1.3) Assert.IsGreaterThanOrEqualTo(60, RulerBar.StepAt(zoom) * zoom, $"{zoom}");
        Assert.AreEqual(100, RulerBar.StepAt(0.8));
    }

    [TestMethod]
    public void TheCheckFindsWhatDoesNotFit()
    {
        static CanvasObject Text(string name, double x, double y, double w, double h, string words) => new() { Kind = CanvasKind.Text, Name = name, X = x, Y = y, W = w, H = h, Text = words, FontSize = 96, FontFamily = "Segoe UI" };
        var high = Text("High", 200, 200, 600, 100, "Praise God, from whom all blessings flow");
        high.ScaleToFit = false;
        var small = Text("Small", 200, 400, 600, 100, "Praise God, from whom all blessings flow");
        small.ScaleToFit = true;
        CanvasObject good = Text("Good", 200, 600, 1200, 300, "Amen"), edge = Text("Edge", 0, 600, 400, 300, "Amen"), away = Shape("Away", 2000, 0), hidden = Shape("Hidden", 2000, 0);
        edge.Align = TextAlign.Left;
        hidden.IsHidden = true;
        CanvasObject[] all = [high, small, good, edge, away, hidden];
        List<CanvasProblem> Find(bool safe) => CanvasCheck.Places(all, null, safe, new PlanBuilder(_ => new(1.33, 1.08), _ => 0));
        Assert.AreEqual("High Small Edge Away", string.Join(" ", Find(true).Select(p => p.Name)), string.Join("; ", Find(true)));
        Assert.AreEqual("High Small Away", string.Join(" ", Find(false).Select(p => p.Name)), "a stage screen shows all of the picture");
    }

    [TestMethod]
    public void TheCheckMeasuresWordsAgainstThePicture()
    {
        // The left half of the picture is almost white, and the right half is black.
        const int w = 96, h = 54;
        var pixels = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++) for (int c = 0; c < 4; c++) pixels[i * 4 + c] = (byte)(c == 3 ? 255 : i % w < w / 2 ? 240 : 0);
        Color[] white = [Color.FromArgb(255, 255, 255, 255)];
        Assert.IsNotNull(CanvasCheck.Reads(pixels, w, h, new(100, 100, 700, 200), white, 3), "white on white");
        Assert.IsNull(CanvasCheck.Reads(pixels, w, h, new(1100, 100, 700, 200), white, 3), "white on black");
        Assert.IsNotNull(CanvasCheck.Reads(pixels, w, h, new(500, 100, 900, 200), white, 3), "half of the words do not read");
        Assert.IsNotNull(CanvasCheck.Reads(pixels, w, h, new(1100, 100, 700, 200), [Color.FromArgb(40, 255, 255, 255)], 3), "words that are almost clear");
        Assert.IsNull(CanvasCheck.Reads(pixels, w, h, new(3000, 100, 700, 200), white, 3), "nothing is in the picture");
    }

    [TestMethod]
    public void EachEditOfSeveralObjectsIsOneStep()
    {
        var (s, all) = Canvas(Shape("A", 0, 0), Shape("B", 300, 50), Shape("C", 700, 90), new() { Kind = CanvasKind.Shape, Name = "Locked", IsLocked = true, X = 5 });
        s.SelectAll();
        Assert.AreEqual("A B C", Names(s.All), "a locked object is not picked");
        int steps = 0;
        void One(string name, Action edit, Func<string> state)
        {
            string before = state();
            edit();
            string after = state();
            Assert.AreNotEqual(before, after, name);
            Assert.AreEqual(name, UndoStack.Edit.UndoName);
            UndoStack.Edit.Undo();
            Assert.AreEqual(before, state(), $"undo {name}");
            UndoStack.Edit.Redo();
            Assert.AreEqual(after, state(), $"redo {name}");
            UndoStack.Edit.Undo();
            steps++;
        }
        string Places() => string.Join(" ", all.Select(o => $"{o.Name}:{o.X},{o.Y}"));
        One("Align 2 objects", () => s.Align(AlignTo.Top), Places);
        One("Distribute B", () => s.Distribute(true), Places);
        One("Duplicate 3 objects", s.Duplicate, () => Names(all));
        One("Delete 3 objects", () => { s.SelectAll(); s.Delete(); }, () => Names(all));
        s.Set(all[0]);
        One("Bring to front A", () => s.Order(true, true), () => Names(all));
        One("Bring forward A", () => s.Order(true, false), () => Names(all));
        Assert.AreEqual(6, steps);
    }

    [TestMethod]
    public void ADragInThePanelIsOneStepForAllObjects()
    {
        CanvasObject a = Shape("A", 0, 0), b = Shape("B", 100, 100);
        (a.W, a.H, b.W, b.H) = (400, 200, 100, 300);
        List<CanvasObject> on = [a, b];
        var steps = new PropertySteps();
        // A new width with the proportions of each object, from the size before the drag, so that rounding does not add up.
        foreach (double w in new[] { 210.0, 333, 200 })
            steps.Change("w", "Change width", on, o => (o.W, o.H), (o, v) => (o.W, o.H) = v, (_, was) => (w, Math.Round(w * was.H / was.W)));
        Assert.IsTrue(steps.IsOpen("w"));
        Assert.AreEqual((200.0, 100.0, 200.0, 600.0), (a.W, a.H, b.W, b.H));
        // Another property ends the step.
        steps.Change("x", "Change X", on, o => o.X, (o, v) => o.X = v, (_, _) => 50);
        Assert.AreEqual("Change width", UndoStack.Edit.UndoName);
        Assert.IsTrue(steps.Close());
        Assert.IsFalse(steps.Close());
        Assert.AreEqual("Change X", UndoStack.Edit.UndoName);
        UndoStack.Edit.Undo();
        Assert.AreEqual((0.0, 100.0, 200.0), (a.X, b.X, b.W));
        UndoStack.Edit.Undo();
        Assert.AreEqual((400.0, 200.0, 100.0, 300.0), (a.W, a.H, b.W, b.H));
        UndoStack.Edit.Redo();
        Assert.AreEqual((200.0, 600.0), (a.W, b.H));
        // The value that is there already is no step.
        steps.Change("x", "Change X", [a], o => o.X, (o, v) => o.X = v, (_, _) => 0);
        Assert.IsFalse(steps.Close());
        UndoStack.Edit.Undo();
    }

    [TestMethod]
    public void ACopyOfANumberedObjectGetsTheNextNumber()
    {
        var (s, all) = Canvas(Shape("Text", 0, 0), Shape("Text 2", 300, 0));
        s.Set(all[1]);
        s.Duplicate();
        Assert.AreEqual("Text 3", s.Main!.Name);
        UndoStack.Edit.Undo();
    }

    [TestMethod]
    public void ACopyIsItsOwnObjectAndTheWordsOfASlideStay()
    {
        var slide = new Slide { Text = "Amazing grace" };
        var words = CanvasObject.SlideText(slide);
        var (s, all) = Canvas(words, Shape("Box", 100, 100));
        s.Set(words);
        s.Delete();
        Assert.HasCount(2, all, "the words stay on the slide");
        s.Duplicate();
        var copy = s.Main!;
        Assert.AreEqual("Words 2", copy.Name);
        Assert.IsFalse(copy.IsSlideText);
        copy.Text = "Other";
        Assert.AreEqual("Amazing grace", slide.Text);
        Assert.AreNotEqual(words.X, copy.X, "it does not hide the first one");

        s.Set(all.First(o => o.Name == "Box"));
        string text = s.Copy();
        s.Paste(text);
        Assert.AreEqual("Box 2", s.Main!.Name);
        int count = all.Count;
        s.Paste("not objects");
        s.Takes = _ => false;
        s.Paste(text);
        Assert.HasCount(count, all);
    }

    [TestMethod]
    public void TwoObjectsKeepTheirOrderWhenTheyMoveTogether()
    {
        var (s, all) = Canvas(Shape("A", 0, 0), Shape("B", 0, 0), Shape("C", 0, 0), Shape("D", 0, 0));
        s.Set(all[0], all[1]);
        s.Order(true, false);
        Assert.AreEqual("C A B D", Names(all));
        s.Order(true, false);
        s.Order(true, false);
        Assert.AreEqual("C D A B", Names(all), "at the top they stay");
        s.Order(false, true);
        Assert.AreEqual("A B C D", Names(all));
        s.Toggle(all[0]);
        all.RemoveAt(1);
        s.Keep();
        Assert.IsEmpty(s.All);
    }

    [TestMethod]
    public void AGroupOfObjectsGrowsWithItsBox()
    {
        TurnedBox a = new(0, 0, 100, 100), b = new(300, 100, 100, 100), all = TurnedBox.Around([a, b]);
        Assert.AreEqual(new TurnedBox(0, 0, 400, 200), all);
        var to = all.Resized((1, 1), 400, 200, false, false);
        Assert.AreEqual(new TurnedBox(0, 0, 200, 200), to.Carry(all, a));
        Assert.AreEqual(new TurnedBox(600, 200, 200, 200), to.Carry(all, b));
    }
}
