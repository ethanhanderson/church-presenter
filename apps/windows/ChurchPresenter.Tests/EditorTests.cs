using System.Collections.ObjectModel;
using ChurchPresenter.Data;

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
        Assert.HasCount(4, Snapping.Distances(new(100, 100, 50, 50), TurnedBox.Frame));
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
