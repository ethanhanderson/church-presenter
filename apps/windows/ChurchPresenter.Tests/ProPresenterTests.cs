using System.Text;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>Songs of ProPresenter that come into the library. Each test writes small files with only the fields that it needs.</summary>
[TestClass, DoNotParallelize]
public sealed partial class ProPresenterTests
{
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(Path.Combine(_root, "library")));
        foreach (var sample in Library.All.ToList()) Library.Delete(sample); // A new library has some presentations to try.
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---- A small file ----

    /// <summary>A message with these fields: a whole number, a fraction, a text, or the bytes of another message.</summary>
    static byte[] Of(params (int Field, object Value)[] fields)
    {
        var made = new List<byte>();
        void Number(ulong v) { for (; v >= 0x80; v >>= 7) made.Add((byte)(v | 0x80)); made.Add((byte)v); }
        foreach (var (field, value) in fields)
        {
            void Key(int type) => Number((ulong)(field << 3 | type));
            switch (value)
            {
                case bool on: Key(0); Number(on ? 1u : 0u); break;
                case int n: Key(0); Number((ulong)n); break;
                case double d: Key(1); made.AddRange(BitConverter.GetBytes(d)); break;
                case float f: Key(5); made.AddRange(BitConverter.GetBytes(f)); break;
                default:
                    var bytes = value as byte[] ?? Encoding.UTF8.GetBytes((string)value);
                    Key(2); Number((ulong)bytes.Length); made.AddRange(bytes);
                    break;
            }
        }
        return [.. made];
    }

    static byte[] Id(string id) => Of((1, id));
    static byte[] Paint(Color c) => Of((1, c.R / 255f), (2, c.G / 255f), (3, c.B / 255f), (4, 1f));
    static readonly Color Gold = Color.FromArgb(255, 255, 204, 0), Blue = Color.FromArgb(255, 0, 102, 204);

    static byte[] Rtf(string words, string look = "") => Encoding.ASCII.GetBytes(
        $@"{{\rtf1\ansi\ansicpg1252{{\fonttbl{{\f0\fnil Georgia;}}{{\f1\fnil Arial;}}}}{{\colortbl;\red255\green204\blue0;\red0\green102\blue204;}}\f0\fs168\cf1 {look}{string.Concat(words.Select(c => c == '\n' ? "\\par " : c > 127 ? $"\\u{(int)c}?" : c.ToString()))}}}");

    /// <summary>A box with words: 1 is the place, 2 the size. Case 3 is title case. Fit 0 keeps the size of the words, and 1 makes the box higher.</summary>
    static byte[] Box(byte[] rtf, double x = 160, double y = 300, double w = 1600, double h = 480, int align = 2, int fit = 0, int textCase = 0, double spacing = 0)
    {
        var place = Of((1, Of((1, x), (2, y))), (2, Of((1, w), (2, h))));
        var look = Of((1, Of((1, "Georgia"), (2, 84.0), (9, "Georgia"))), (2, textCase), (3, Paint(Gold)), (6, Of((1, align), (5, spacing))));
        return Of((1, Of((1, Id(Guid.NewGuid().ToString())), (3, place), (5, 1.0), (13, Of((3, look), (5, rtf), (6, 1), (7, fit))))));
    }

    static (int, object)[] Sheet(params byte[][] boxes) => [.. boxes.Select(b => (1, (object)b)), (6, Of((1, 1920.0), (2, 1080.0)))];

    static byte[] Cue(string id, params byte[][] boxes) => CueWith(id, [], boxes);
    static byte[] CueWith(string id, (int, object)[] more, params byte[][] boxes)
    {
        var page = Of((1, Of(Sheet(boxes))));
        var action = Of((1, Id($"{id}-a")), (9, 11), (23, Of((2, page))));
        return Of([(1, Id(id)), (12, true), (10, action), .. more]);
    }

    static byte[] Group(string id, string name, Color? color, params string[] cues) =>
        Of([(1, Of([(1, Id(id)), (2, name), .. color is { } c ? new (int, object)[] { (3, Paint(c)) } : []])), .. cues.Select(c => (2, (object)Id(c)))]);

    string File(string folder, string title, params (int, object)[] fields)
    {
        var path = Path.Combine(_root, "files", folder, $"{title}.pro");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, Of([(1, Of((1, 1))), .. fields]));
        return path;
    }

    static (int, object)[] Hymn(string first = "Praise God from whom\nall blessings flow") =>
    [
        (12, Group("g1", "Title", null, "c1")), (12, Group("g2", "Verse 1", Blue, "c2", "c3")), (12, Group("g3", "Refrain", Gold, "c4")),
        (11, Of((1, Id("a1")), (2, "Short"), (3, Id("g2")))), (11, Of((1, Id("a2")), (2, "Long"), (3, Id("g1")), (3, Id("g2")), (3, Id("g3")), (3, Id("g2")))), (10, Id("a2")),
        (13, Cue("c1", Box(Rtf("the doxology of praise"), textCase: 3))), (13, Cue("c2", Box(Rtf(first)))), (13, Cue("c3", Box(Rtf("Praise Him all creatures\nhere below")))), (13, Cue("c4", Box(Rtf("Amen")))),
        (14, Of((1, "Thomas Ken"), (5, 1674), (6, 12345))),
    ];

    // ---- The song ----

    [TestMethod]
    public void ASongKeepsItsWordsGroupsAndArrangements()
    {
        var (item, notes, fonts, groups) = ProPresenterFile.Read(File("Choir", "Doxology", Hymn()));
        Assert.AreEqual(("Doxology", ItemKind.Song), (item.Title, item.Kind));
        CollectionAssert.AreEqual(new[] { "Title: the doxology of praise", "Verse 1: Praise God from whom/all blessings flow", "Verse 1: Praise Him all creatures/here below", "Refrain: Amen" },
            item.Slides.Select(s => $"{s.Group}: {s.Text.Replace('\n', '/')}").ToArray());
        Assert.AreEqual((Blue, Gold), (item.Slides[1].GroupColor, item.Slides[3].GroupColor));
        Assert.AreEqual("Short = Verse 1; Long = Title, Verse 1, Refrain, Verse 1; Master = Title, Verse 1, Refrain", string.Join("; ", item.Arrangements.Select(a => $"{a.Name} = {string.Join(", ", a.Order)}")));
        Assert.AreEqual("Long", SongEdit.PlayingArrangement(item).Name, "the one that was chosen there");
        Assert.AreEqual(("Thomas Ken", "1674", "12345"), (item.Info!.Author, item.Info.Year, item.Info.Number));
        Assert.IsTrue(item.Slides.All(s => s.IsEnabled && s.IsTransparent));
        Assert.AreEqual((0, "Georgia", "Refrain,Title,Verse 1"), (notes.Count, string.Join(",", fonts), string.Join(",", groups.Select(g => g.Name).Order())));
    }

    [TestMethod]
    public void WordsKeepTheirLookAndPlace()
    {
        var text = ProPresenterFile.Read(File("", "Look", (13, Cue("c1", Box(Rtf("Holy {\\cf2\\b holy} holy"), x: 150, w: 1620, align: 1))))).Item.Slides[0].Objects.Single();
        Assert.AreEqual(("Holy holy holy", 84.0, "Georgia", Gold, TextAlign.Right, TextVAlign.Middle, false), (text.Text, text.FontSize, text.FontFamily, text.TextColor, text.Align, text.VAlign, text.Shadow));
        Assert.AreEqual((150.0, 1620.0), (text.X, text.W));
        var mark = text.Marks.Single();
        Assert.AreEqual((5, 4, 700, Blue), (mark.Start, mark.Length, mark.Weight, mark.Color!.Value));
    }

    [TestMethod]
    public void OnlyFontsThatTheSlidesUseCount()
    {
        var empty = Of((1, Of((1, Id("e")), (3, Of((1, Of((1, 0.0), (2, 0.0))), (2, Of((1, 400.0), (2, 200.0))))), (5, 1.0), (13, Of((3, Of((1, Of((1, "Arial"), (2, 84.0), (9, "Arial"))))))))));
        var (item, notes, fonts, _) = ProPresenterFile.Read(File("", "Fonts", (13, Cue("c1", Box(Rtf("Words")), empty))));
        Assert.AreEqual((1, 1, "Georgia"), (item.Slides[0].Objects.Count, notes.Count, string.Join(",", fonts)), "the empty box is left out, and its font with it");
    }

    [TestMethod]
    public void AGroupNameTwiceAndSlidesWithNoGroupStayApart()
    {
        var (item, notes, _, _) = ProPresenterFile.Read(File("", "Groups", (12, Group("g1", "Blank", null, "c1")), (12, Group("g2", " Verse  1 ", null, "c2")), (12, Group("g3", "Blank", null, "c3")),
            (13, Cue("c1")), (13, Cue("c2", Box(Rtf("Words")))), (13, Cue("c3")), (13, Cue("c4", Box(Rtf("Alone"))))));
        CollectionAssert.AreEqual(new[] { "Blank", "Verse 1", "Blank 2", "Slide" }, item.Slides.Select(s => s.Group).ToArray());
        Assert.AreEqual(2, notes.Count, string.Join(" ", notes.Select(n => n.Text)));
        Assert.AreEqual(item.Slides[1].Objects[0].FontSize, item.Slides[2].Objects[0].FontSize, "an empty slide has the look of the one before it");
    }

    [TestMethod]
    public void WhatIsLeftOutIsInTheNotes()
    {
        var file = Of((1, "file:///C:/Loops/Blue%20Sky.mp4"));
        var video = Of((5, Of((1, file))));
        var media = Of((1, Id("m")), (9, 2), (20, Of((5, Of((6, video))))));
        var notes = ProPresenterFile.Read(File("", "Video", (7, "Sing slowly"), (13, Cue("c1", Box(Rtf("One")))), (13, CueWith("c2", [(10, media)], Box(Rtf("Two")))))).Notes;
        CollectionAssert.AreEquivalent(new[] { "The notes of the presentation are left out: Sing slowly", "The media Blue Sky.mp4 is left out." }, notes.Select(n => n.Text).ToArray());
        CollectionAssert.AreEqual(new[] { 2 }, notes.Single(n => n.Text.Contains("media")).Slides.ToArray());
    }

    [TestMethod]
    [DataRow("plain words")]
    [DataRow("")]
    public void AnotherFileSaysWhatIsWrong(string content)
    {
        var path = File("", "Other");
        System.IO.File.WriteAllText(path, content);
        Assert.ThrowsExactly<ProPresenterError>(() => ProPresenterFile.Read(path));
        var whole = System.IO.File.ReadAllBytes(File("", "Cut", Hymn()));
        for (int n = 1; n < whole.Length; n += 7)
        {
            System.IO.File.WriteAllBytes(path, whole[..n]);
            try { ProPresenterFile.Read(path); } catch (IOException) { } // Each cut gives a song or this message, and no crash.
        }
    }

    // ---- Rich text ----

    [TestMethod]
    [DataRow(@"{\rtf1\ansi Gr\'e2ce\par and peace}", "Grâce\nand peace")]
    [DataRow(@"{\rtf1\ansi {\*\listtable{\list nothing}}Seen\line too}", "Seen\ntoo")]
    [DataRow(@"{\rtf1\ansi\uc1 God\u8217\'92s love \{1\}}", "God’s love {1}")]
    [DataRow(@"{\rtf1\ansi {\*\expandedcolortbl;;}\pard\plain\strokec2 Still here}", "Still here")]
    public void RichTextGivesEachLetter(string file, string words)
    {
        var text = RichText.Read(Encoding.ASCII.GetBytes(file));
        Assert.AreEqual(words, text.Text);
        Assert.AreEqual(words.Length, text.Runs.Sum(r => r.Length));
    }

    // ---- Words that fit ----

    [TestMethod]
    public void WordsInALowBoxKeepTheirSize()
    {
        var slide = ProPresenterFile.Read(File("", "Two voices", (13, Cue("c1", Box(Rtf("Second voice"), 150, 384, 1620, 60, align: 1, spacing: 1.4), Box(Rtf("Women"), 150, 460, 1620, 60, align: 1, fit: 1))))).Item.Slides[0];
        foreach (var o in slide.Objects)
        {
            using var words = Layout(o);
            Assert.AreEqual((false, 1f), (words.IsOver, words.Place.M11), o.Text);
        }
        Assert.AreEqual(414, slide.Objects[0].Y + slide.Objects[0].H / 2, 0.1, "the middle of the words stays");
    }

    static WordsLayout Layout(CanvasObject o) => new(CanvasDevice.GetSharedDevice(), new PlanBuilder(_ => new(1.33, 1.08), _ => 0).Letters(o, o.ShownText, new(o.X, o.Y, o.W, o.H)));

    [TestMethod]
    [DataRow(TextAlign.Left, 100)]
    [DataRow(TextAlign.Center, 500)]
    [DataRow(TextAlign.Right, 900)]
    public void SmallerWordsStayAtTheirSide(TextAlign align, double at)
    {
        using var words = Layout(new() { Kind = CanvasKind.Text, Text = "Glory\nto God\nalone", X = 100, Y = 100, W = 800, H = 120, FontSize = 90, Inset = 0, Align = align, ScaleToFit = true });
        Assert.IsTrue(words.Place.M11 < 0.6);
        var (b, left, scale) = (words.Bounds, words.Place.M31, words.Place.M11);
        double side = align switch { TextAlign.Left => left + b.Left * scale, TextAlign.Right => left + b.Right * scale, _ => left + (b.Left + b.Right) / 2 * scale };
        Assert.AreEqual(at, side, 8);
    }

    // ---- The library ----

    string Folder => Path.Combine(_root, "files");

    [TestMethod]
    public async Task AnImportOnlyAdds()
    {
        File("Choir", "Doxology", Hymn());
        File("Band", "Doxology", Hymn("Praise God praise God"));
        System.IO.File.WriteAllText(File("Band", "Broken"), "no song");
        var first = (await ProPresenterImport.OpenAsync(new[] { Folder })).Run();
        Assert.AreEqual((2, 0, 1), ((int)first["created"]!, (int)first["alreadyHere"]!, (int)first["notRead"]!));
        CollectionAssert.AreEqual(new[] { "Band/Doxology", "Choir/Doxology" }, Library.All.Select(e => $"{e.Folder}/{e.Title}").Order().ToArray());
        Assert.AreEqual(Gold, GroupCatalog.Find("Refrain")!.Color, "a group that was not here");

        var mine = Library.All.First(e => e.Folder == "Choir");
        Library.Open(mine).Slides[1].Text = "My own words";
        AppLibrary.SaveNow();
        File("Choir", "New song", Hymn());
        var again = (await ProPresenterImport.OpenAsync(new[] { Folder })).Run();
        Assert.AreEqual((1, 2), ((int)again["created"]!, (int)again["alreadyHere"]!));
        Assert.AreEqual("My own words", Library.Open(mine).Slides[1].Text, "a song that is here stays");

        UndoStack.Edit.Undo();
        Assert.AreEqual(2, Library.All.Count, "one undo step");
        Assert.AreEqual(3, ((JsonArray)(await ProPresenterImport.OpenAsync(new[] { Folder })).Run(dryRun: true)["songs"]!).Count(s => (string?)s!["result"] != "not read"));
        Assert.AreEqual(2, Library.All.Count, "a dry run adds nothing");
    }

    [TestMethod]
    public async Task ASongOfAnotherGroupBecomesAVersion()
    {
        const string words = "Praise God from whom all blessings flow praise him all creatures here below";
        File("Choir", "Doxology", Hymn(words));
        File("Band", "Doxology!", Hymn(words));
        File("Youth", "Doxology", Hymn("Other words that have nothing to do with the song of this name"));
        (await ProPresenterImport.OpenAsync(new[] { Folder })).Run();
        var band = Library.All.Single(e => e.Folder == "Band");
        CollectionAssert.AreEquivalent(new[] { "Band", "Choir" }, SongVersions.Of(band).Select(SongVersions.Label).ToArray());
        Assert.AreEqual(1, Library.All.Where(e => e.Song is not null).Select(e => e.Title).Distinct().Count());
        UndoStack.Edit.Undo();
        Assert.AreEqual(0, Library.All.Count, "one undo step");

        // Later, to a song that has one version, and with each song on its own.
        await Only("Choir");
        var choir = Library.All.Single();
        Assert.IsNull(choir.Song);
        var later = await ProPresenterImport.OpenAsync(new[] { Folder });
        Assert.AreEqual("Doxology", (string?)later.Run(dryRun: true)["songs"]!.AsArray().First(s => (string?)s!["folder"] == "Band")!["versionOf"]);
        Assert.IsNull(choir.Song);
        later.Run();
        Assert.AreEqual(2, SongVersions.Of(choir).Count);
        Assert.AreEqual(3, (int)(await ProPresenterImport.OpenAsync(new[] { Folder })).Run()["alreadyHere"]!, "the one with the other title is here too");
        UndoStack.Edit.Undo();
        Assert.AreEqual((1, null), (Library.All.Count, choir.Song));
        later.Run(apart: true);
        Assert.AreEqual((3, 1), (Library.All.Count, SongVersions.Of(choir).Count));

        async Task Only(string folder) => (await ProPresenterImport.OpenAsync(new[] { Path.Combine(Folder, folder) })).Run();
    }

    [TestMethod]
    public async Task ASongWithTheLookOfAThemeUsesIt()
    {
        var theme = Path.Combine(_root, "files", "Gold words", "Theme");
        Directory.CreateDirectory(Path.GetDirectoryName(theme)!);
        System.IO.File.WriteAllBytes(theme, Of((3, Of((1, Of(Sheet(Box(Rtf("Title"), textCase: 3)))), (2, "Title"))), (3, Of((1, Of(Sheet(Box(Rtf("Words"))))), (2, "Text")))));
        File("Choir", "Same look", Hymn());
        File("Choir", "Other look", (13, Cue("c1", Box(Rtf("Words"), x: 10))));
        (await ProPresenterImport.OpenAsync(new[] { Folder })).Run();
        var made = ThemeCatalog.All.Single(t => t.Name == "Gold words");
        Assert.AreEqual(("Title,Text", "Text"), (string.Join(",", made.Slides.Select(s => s.Name)), ThemeCatalog.Default(made).Name));
        Assert.AreEqual("Other look: , Same look: Gold words", string.Join(", ", Library.All.OrderBy(e => e.Title).Select(e => $"{e.Title}: {e.Summary.Theme}")));
    }
}
