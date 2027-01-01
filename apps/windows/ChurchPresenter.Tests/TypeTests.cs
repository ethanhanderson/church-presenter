using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>How words are set: the look of some of them, their lines, and where the cursor goes in them.</summary>
[TestClass]
public sealed class TypeTests
{
    static readonly Color White = Color.FromArgb(255, 255, 255, 255), Red = Color.FromArgb(255, 220, 0, 0), Blue = Color.FromArgb(255, 0, 0, 200);

    static CanvasObject Words(string text, params TextMark[] marks)
    {
        var o = new CanvasObject { Kind = CanvasKind.Text, X = 160, Y = 140, W = 1600, H = 800, FontFamily = "Segoe UI", FontSize = 120, TextColor = White, Align = TextAlign.Left, VAlign = TextVAlign.Top, Text = text };
        o.Marks = marks;
        return o;
    }

    static string Said(IEnumerable<TextMark> marks) => string.Join(" ", marks.Select(m => $"{m.Start}+{m.Length}"));

    // ---- Fonts ----

    [TestMethod]
    public void AFontIsFoundByTheNameOfTheWholeFont()
    {
        // Windows 11 has this font, and splits it into "Segoe UI Variable Display", "Text" and "Small".
        if (!FontFacts.All.Any(f => f.StartsWith("Segoe UI Variable ", StringComparison.Ordinal))) Assert.Inconclusive("This PC does not have the font.");
        Assert.IsTrue(FontFacts.Has("Segoe UI Variable"));
        Assert.StartsWith("Segoe UI Variable ", FontFacts.DrawnAs("segoe ui variable"));
        Assert.IsTrue(FontFacts.Of("Segoe UI Variable").Weights.Count > 1);
        Assert.AreEqual(("Georgia", true), (FontFacts.DrawnAs("Georgia"), FontFacts.Has("Georgia")));
        // The name of the stand-in, so that the screens do not change when somebody installs the font.
        Assert.AreEqual(("Segoe UI", false), (FontFacts.DrawnAs("No Such Font"), FontFacts.Has("No Such Font")));
    }

    // ---- Marks ----

    [TestMethod]
    [DataRow("Amazing grace", "Amazing new grace", "12+5", DisplayName = "words before")]
    [DataRow("Amazing grace", "Amazing graces", "8+6", DisplayName = "after the last letter")]
    [DataRow("Amazing grace", "Amazing", "", DisplayName = "the marked words go")]
    [DataRow("Amazing grace", "Amazing GRACE", "8+5", DisplayName = "other letters in the place")]
    [DataRow("Amazing grace", "", "", DisplayName = "all goes")]
    public void MarksStayOnTheirWords(string was, string now, string marks)
    {
        var o = Words(was, new TextMark(8, 5) { Italic = true });
        o.Text = now;
        Assert.AreEqual(marks, Said(o.Marks));
    }

    [TestMethod]
    public void AChangeCutsAndJoinsMarks()
    {
        IReadOnlyList<TextMark> marks = new[] { new TextMark(0, 10) { Italic = true } };
        marks = TextMarks.With(marks, 20, 4, 2, m => m with { Weight = 700 });
        Assert.AreEqual("0+4 4+2 6+4", Said(marks));
        Assert.HasCount(2, TextMarks.LooksIn(marks, 20, 3, 2));
        marks = TextMarks.With(marks, 20, 4, 2, m => m with { Weight = null });
        Assert.AreEqual("0+10", Said(marks), "words with one look are one mark");
        Assert.AreEqual("0+2", Said(TextMarks.With(marks, 20, 2, 18, _ => TextMark.Plain)));
    }

    /// <summary>A live part can be longer than its name. The marks after it move.</summary>
    [TestMethod]
    public void MarksMoveWithALivePart() =>
        Assert.AreEqual("0+3 14+3", Said(TextMarks.Filled(new[] { new TextMark(0, 3) { Italic = true }, new TextMark(9, 3) { Italic = true } }, 12, new[] { (4, 4, 9) })));

    [TestMethod]
    public void MarksGoWithTheWordsOfASplitSlide()
    {
        var song = SongEdit.FromText("Song", ItemKind.Song, "Amazing grace\nHow sweet the sound", headings: false)!;
        var first = song.Slides[0];
        var words = first.Objects.First(o => o.IsSlideText);
        words.Marks = new[] { new TextMark(8, 5) { Italic = true }, new TextMark(18, 5) { Italic = true } };
        string text = first.Text;
        var second = SongEdit.Split(song, first, 14);
        Assert.AreEqual("8+5", Said(first.Marks!));
        Assert.AreEqual("4+5", Said(second.Marks!));
        Assert.AreEqual("sweet", second.Text.Substring(4, 5));
        var joined = SongEdit.MergeWithPrevious(song, second);
        Assert.AreEqual(text, joined.Text);
        Assert.AreEqual("8+5 18+5", Said(joined.Marks!));
    }

    // ---- Lines ----

    static WordsLayout Set(CanvasObject o)
    {
        var plan = new PlanBuilder(_ => new(1.33, 1.08), _ => 0);
        return new(CanvasDevice.GetSharedDevice(), plan.Letters(o, o.Text, new Rect(o.X, o.Y, o.W, o.H)));
    }

    [TestMethod]
    public void EachLineKnowsItsLetters()
    {
        using var one = Set(Words("ab\n\ncd"));
        CollectionAssert.AreEqual(new[] { (0, 2), (3, 3), (4, 6) }, one.Lines.Select(l => (l.Start, l.End)).ToArray());
        var narrow = Words("Amazing grace how sweet the sound");
        narrow.W = 700;
        using var wrapped = Set(narrow);
        Assert.IsGreaterThan(1, wrapped.Lines.Count);
        for (int i = 0; i < wrapped.Lines.Count; i++)
        {
            var line = wrapped.Lines[i];
            var c = wrapped.Cursor(line.Start);
            Assert.AreEqual(line.Start, wrapped.IndexAt(c.X, c.Y + c.Height / 2), $"line {i}");
        }
        Assert.AreEqual(narrow.Text.Length, wrapped.Lines[^1].End);
    }

    [TestMethod]
    public void AListHasSignsAndRoomForThem()
    {
        var o = Words("one\n\ntwo");
        using var plain = Set(o);
        o.List = TextList.Numbers;
        using var list = Set(o);
        Assert.IsGreaterThan(plain.Cursor(0).X + 40, list.Cursor(0).X);
        Assert.IsLessThan(list.Cursor(0).X - 20, list.Bounds.X, "the sign is left of the words");
        o.ParagraphSpacing = 50;
        using var spaced = Set(o);
        Assert.AreEqual(list.Cursor(5).Y + 100, spaced.Cursor(5).Y, 0.5);
        Assert.AreEqual(list.High + 100, spaced.High, 0.5);
    }

    [TestMethod]
    public void LargerWordsGetAHigherLine()
    {
        using var plain = Set(Words("one two\nthree"));
        using var large = Set(Words("one two\nthree", new TextMark(0, 3) { Size = 2 }));
        Assert.AreEqual(plain.Lines[0].High * 2, large.Lines[0].High, 0.5);
        Assert.AreEqual(plain.Lines[1].High, large.Lines[1].High, 0.5);
    }

    // ---- The cursor ----

    [TestMethod]
    public void TheCursorGoesByWordsAndLines()
    {
        const string text = "Amazing grace, it's\nab\nthe sweet sound";
        using var at = Set(Words(text));
        double? goal = null;
        int Go(int from, CursorStep step) => WordsCursor.Go(text, at, from, step, ref goal);
        Assert.AreEqual(8, Go(0, CursorStep.WordRight));
        Assert.AreEqual(15, Go(19, CursorStep.WordLeft), "an apostrophe is in its word");
        Assert.AreEqual(19, Go(3, CursorStep.LineEnd));
        Assert.AreEqual(20, Go(21, CursorStep.LineStart));
        int down = Go(10, CursorStep.Down);
        Assert.AreEqual(22, down, "the end of the short line");
        Assert.IsGreaterThan(28, Go(down, CursorStep.Down), "the cursor comes back to its place");
        Assert.AreEqual(0, Go(3, CursorStep.Up));
        Assert.AreEqual((15, 4), WordsCursor.WordAt(text, 17));
        Assert.AreEqual((20, 2), WordsCursor.LineAt(text, 21));
    }

    [TestMethod]
    public void TheCursorDoesNotGoIntoALetter()
    {
        const string text = "e\u0301😀x";
        using var at = Set(Words(text));
        double? goal = null;
        Assert.AreEqual(2, WordsCursor.Go(text, at, 0, CursorStep.Right, ref goal));
        Assert.AreEqual(4, WordsCursor.Go(text, at, 2, CursorStep.Right, ref goal));
        Assert.AreEqual(2, WordsCursor.Go(text, at, 4, CursorStep.Left, ref goal));
    }

    // ---- The picture ----

    static int Count(CanvasObject o, Color color)
    {
        ShaderCode.Compile(ShaderCatalog.PlainShape.Code).Wait();
        foreach (var use in ShaderCatalog.CodesOf(new[] { o })) ShaderCode.Compile(use.Code).Wait();
        var device = CanvasDevice.GetSharedDevice();
        var slide = new ThemeSlide { Background = Blue };
        slide.Objects.Add(o);
        using var painter = new PlanPainter(device);
        using var target = new CanvasRenderTarget(device, 480, 270, 96);
        painter.Set(new(new PlanBuilder(_ => new(1.33, 1.08), _ => 0).OnScreen(slide), new(PictureSlice.Normal), false, 1, null, null), 480, 270);
        using (var ds = target.CreateDrawingSession()) painter.Paint(ds, 10);
        return target.GetPixelColors().Count(p => Math.Abs(p.R - color.R) + Math.Abs(p.G - color.G) + Math.Abs(p.B - color.B) < 40);
    }

    [TestMethod]
    public void MarkedWordsHaveTheirOwnColor()
    {
        var o = Words("MMMM MMMM", new TextMark(5, 4) { Color = Red });
        int white = Count(o, White), red = Count(o, Red);
        Assert.IsGreaterThan(100, white);
        Assert.AreEqual(white, red, white * 0.15);
        o.Marks = [];
        Assert.AreEqual(0, Count(o, Red));
    }

    [TestMethod]
    public void AMarkedWordIsOverTheGradientOfTheRest()
    {
        var o = Words("MMMM MMMM", new TextMark(5, 4) { Color = Red });
        Color green = Color.FromArgb(255, 0, 200, 0);
        o.Fills = new[] { new FillUse(FillKind.Linear) { Stops = new[] { new ColorStop(0, green), new ColorStop(1, green) } } };
        Assert.IsGreaterThan(100, Count(o, green));
        Assert.IsGreaterThan(100, Count(o, Red));
    }

    [TestMethod]
    public void AHeavierWeightAndALineHaveMoreInk()
    {
        var o = Words("MMMM MMMM");
        o.ShownWeight = 400;
        int regular = Count(o, White);
        o.ShownWeight = 900;
        Assert.IsGreaterThan(regular * 1.2, Count(o, White));
        Assert.IsTrue(o.Bold);
        o.ShownWeight = 400;
        o.Underline = true;
        Assert.IsGreaterThan(regular + 50, Count(o, White));
    }
}
