using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Edit;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>Slides of another size than 1920×1080: their objects, their pictures, and their guides.</summary>
[TestClass]
[DoNotParallelize]
public class SlideSizeTests
{
    static readonly SlideSize Standard = new(1440, 1080), Portrait = new(1080, 1920);
    static readonly Color Red = Color.FromArgb(255, 220, 0, 0);

    [TestInitialize]
    public void Start() => UndoStack.Edit.Clear();

    static ServiceItem Talk(SlideSize size, params CanvasObject[] objects)
    {
        var item = LiveState.Make("Talk", ItemKind.Presentation, "", "", [("Slide", "Grace"), ("Slide", "Peace")]);
        item.Size = size;
        foreach (var o in objects) item.Slides[0].Objects.Add(o);
        return item;
    }

    static string Box(CanvasObject o) => FormattableString.Invariant($"{o.X} {o.Y} {o.W} {o.H}");

    [TestMethod]
    public void ANewSizeMovesTheObjectsAndUndoBringsThemBack()
    {
        CanvasObject cover = new() { Kind = CanvasKind.Shape, W = 1920, H = 1080 }, photo = new() { Kind = CanvasKind.Media, X = 1500, Y = 0, W = 400, H = 400 },
            line = new() { Kind = CanvasKind.Text, X = 192, Y = 100, W = 960, H = 200, FontSize = 80 };
        line.Versions = ObjectVersions.None.With("a set", "X", 960d).With("a set", "FontSize", 40d);
        double? Own(string name) => line.Versions.TryGet("a set", name, out var value) ? (double?)value : null;
        var item = Talk(SlideSize.Normal, cover, photo, line);
        var words = item.Slides[0].Objects[0];
        SlideSize.Change(item, Standard);
        Assert.AreEqual(Standard, item.Size);
        Assert.AreEqual("0 0 1440 1080", Box(cover), "what covers the slide covers it again");
        Assert.AreEqual("1125 50 300 300", Box(photo), "a picture keeps its shape and its place");
        Assert.AreEqual(("144 100 720 200", 60.0), (Box(line), line.FontSize));
        Assert.AreEqual((720d, 30d), (Own("X")!.Value, Own("FontSize")!.Value), "each version moves too");
        Assert.AreEqual(("120 300 1200 480", 72.0), (Box(words), words.FontSize));
        Assert.AreEqual(Box(words), Box(item.Slides[1].Objects[0]), "a slide with the usual words has them on this size");
        UndoStack.Edit.Undo();
        Assert.AreEqual((SlideSize.Normal, "0 0 1920 1080", "1500 0 400 400", "192 100 960 200", 80.0), (item.Size, Box(cover), Box(photo), Box(line), line.FontSize));
        Assert.AreEqual(960d, Own("X"));
        Assert.AreEqual("160 300 1600 480", Box(item.Slides[1].Objects[0]));
        Assert.IsFalse(UndoStack.Edit.CanUndo, "it was one step");
    }

    [TestMethod]
    public void SeveralSizesInARowLoseNothing()
    {
        CanvasObject photo = new() { Kind = CanvasKind.Media, X = 1500, W = 400, H = 400 }, line = new() { Kind = CanvasKind.Text, X = 192, Y = 100, W = 960, H = 200, FontSize = 80 };
        var item = Talk(SlideSize.Normal, photo, line);
        var words = item.Slides[0].Objects[0];
        var usual = item.Slides[1].Objects[0];
        double was = usual.FontSize;
        foreach (var size in new[] { Standard, Portrait, new SlideSize(3000, 240), SlideSize.Normal }) SlideSize.Change(item, size);
        Assert.AreEqual(("1500 0 400 400", "192 100 960 200", 80.0), (Box(photo), Box(line), line.FontSize), "the first size brings all back");
        Assert.AreEqual(("160 300 1600 480", was), (Box(words), usual.FontSize));

        SlideSize.Change(item, new(3000, 240));
        Assert.IsNull(item.Slides[1].StoredObjects, "words that nobody changed stay the usual ones");
        SlideSize.Change(item, Standard);
        Assert.AreEqual(("144 100 720 200", 60.0), (Box(line), line.FontSize), "a size does not depend on the ones before it");
        line.FontSize = 90;
        SlideSize.Change(item, SlideSize.Normal);
        Assert.AreEqual(90.0, line.FontSize, "an edit counts");
        UndoStack.Edit.Undo();
        UndoStack.Edit.Undo();
        UndoStack.Edit.Undo();
        Assert.AreEqual((SlideSize.Normal, 80.0), (item.Size, line.FontSize));
    }

    /// <summary>A shape can stick out of its slide. Beside a slide that is narrower than the screen it must not show.</summary>
    [TestMethod]
    public void WhatSticksOutOfASlideDoesNotShowBesideIt()
    {
        CanvasObject inside = new() { Kind = CanvasKind.Shape, X = 100, W = 300, H = 300 }, outside = new() { Kind = CanvasKind.Shape, X = -200, W = 300, H = 300 }, cover = new() { Kind = CanvasKind.Shape, W = 1440, H = 1080 };
        var talk = Talk(Standard, cover, inside, outside);
        var plan = new PlanBuilder(_ => new(1.21, 0.95), _ => 0).Card(talk.Slides[0])!;
        var cut = plan.Layers.Single(l => l.Key == "slide").Items.OfType<EffectItem>().Single();
        Assert.AreEqual((240.0, 1440.0), (cut.Area.X, cut.Area.Width), "only the one that sticks out is cut, at the sides of the slide");
    }

    [TestMethod]
    public void OnlyAnotherSizeAndOwnWordsAreStored()
    {
        var item = Talk(Standard);
        _ = item.Slides[0].Objects;
        var json = ContentJson.Write(item);
        Assert.Contains("1440", json);
        Assert.DoesNotContain("Objects", json, "the usual words are not stored, on any size");
        Assert.AreEqual(Standard, ContentJson.Read<ServiceItem>(json).Size);
        Assert.DoesNotContain("Width", ContentJson.Write(Talk(SlideSize.Normal)));
        Assert.AreEqual(Standard, SongEdit.CopyOf(item).Size);
        item.Width = double.NaN;
        item.Height = 1e9;
        Assert.AreEqual((1920.0, 7680.0), (item.Width, item.Height), "a size that cannot be drawn is not taken");
    }

    [TestMethod]
    public void AThemeAndAPasteTakeTheSizeOfThePresentation()
    {
        var theme = new Theme { Name = "Wide words", Slides = { new() { Objects = { new() { Kind = CanvasKind.Shape, W = 1920, H = 1080 }, new() { Kind = CanvasKind.Text, X = 192, Y = 108, W = 1536, H = 864, FontSize = 100 } } } } };
        var talk = ThemeCatalog.Dress(Talk(Portrait), theme, theme.Slides[0]);
        var made = talk.Slides[0].Objects;
        Assert.AreEqual("0 0 1080 1920", Box(made[0]));
        Assert.AreEqual(("108 192 864 1536", 56.2), (Box(made[1]), made[1].FontSize));

        var from = Talk(SlideSize.Normal, new CanvasObject { Kind = CanvasKind.Shape, W = 1920, H = 1080 });
        var pasted = SlideEdits.Paste(SlideEdits.Copy([from.Slides[0]]), talk.Slides[0])[0];
        Assert.AreEqual("0 0 1080 1920", Box(pasted.Objects.Single(o => o.Kind == CanvasKind.Shape && !o.FromTheme)));
    }

    /// <summary>A red object that covers a square slide covers the wide screen too, and a red photo stays inside the square.</summary>
    [TestMethod]
    public void AScreenShowsTheSlideInItsOwnShape()
    {
        using var device = new CanvasDevice();
        Color At(int x, params CanvasObject[] objects)
        {
            var slide = Talk(new(1000, 1000), objects).Slides[0];
            using var painter = new PlanPainter(device);
            using var target = new CanvasRenderTarget(device, 192, 108, 96);
            painter.Set(new(new PlanBuilder(_ => new(1.33, 1.08), _ => 0).Card(slide)!, new(PictureSlice.Normal), false, 1, null, null), 192, 108);
            using (var ds = target.CreateDrawingSession()) painter.Paint(ds, 10);
            return target.GetPixelColors()[5 * 192 + x];
        }
        CanvasObject Shape(double w) => new() { Kind = CanvasKind.Shape, W = w, H = 1000, Fill = Red };
        Assert.IsGreaterThan(200, At(3, Shape(1000)).R, "it covers the screen");
        Assert.IsLessThan(80, At(3, Shape(500)).R, "beside the slide");
        Assert.IsGreaterThan(200, At(50, Shape(500)).R, "the left half of the slide");
        Assert.IsLessThan(80, At(110, Shape(500)).R, "the right half of the slide");
    }

    [TestMethod]
    public void EachSizeHasItsOwnGuides()
    {
        var before = CanvasGuides.Now;
        try
        {
            CanvasGuides.Now = new(true, [new(1500, true), new(1500, true, "", Standard.Key), new(1500, false, "", Portrait.Key), new(5, true, "", "bad"), new(5, true, "", "1x2")]);
            Assert.AreEqual((1, 0, 1), (CanvasGuides.For("").Count(), CanvasGuides.For("", Standard.Key).Count(), CanvasGuides.For("", Portrait.Key).Count()));
            Assert.HasCount(2, CanvasGuides.All);
            CanvasGuides.Clear("", Portrait.Key);
            Assert.AreEqual(new(1500, true), CanvasGuides.All.Single());
            var box = new Snapping([], 8, null, Portrait).Move(new(488, 905, 100, 100)).Box;
            Assert.AreEqual((490.0, 910.0), (box.X, box.Y), "the middle of the slide pulls");
        }
        finally { CanvasGuides.Now = before; UndoStack.Edit.Clear(); }
    }

    [TestMethod]
    public void ANewPresentationHasItsNameItsSizeAndItsTheme()
    {
        var theme = new Theme { Name = "Two", Slides = { new() { Name = "A", Objects = { new() { Kind = CanvasKind.Text } } }, new() { Name = "B", Objects = { new() { Kind = CanvasKind.Text } } } } };
        var item = DocumentChooser.NewItem(" Easter ", Standard, theme, theme.Slides[1]);
        Assert.AreEqual(("Easter", Standard, ThemeCatalog.PathOf(theme, theme.Slides[1])), (item.Title, item.Size, item.Theme));
        Assert.AreEqual(("New presentation", ""), (DocumentChooser.NewItem("  ", SlideSize.Normal, null).Title, DocumentChooser.NewItem("", SlideSize.Normal, null).Theme ?? ""));
    }
}
