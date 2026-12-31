using System.IO.Compression;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>PowerPoint files that become presentations. Each test writes a small file with only the parts that it needs. The unit of Office is a 914400th of an inch.</summary>
[TestClass, DoNotParallelize]
public sealed class PowerPointTests
{
    string _root = "";
    string File(string name) => Path.Combine(_root, name);
    static readonly Color Red = Color.FromArgb(255, 192, 0, 0), Navy = Color.FromArgb(255, 31, 56, 100);

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Stop()
    {
        SourceCatalog.Lend([]);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { } // A still can be in use for a moment; the temp folder is cleaned anyway.
    }

    // ---- A small PowerPoint file ----

    const string Names = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";
    const string LinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    static string Links(params (string Id, string Type, string Target)[] links) =>
        $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{string.Concat(links.Select(l => $"<Relationship Id=\"{l.Id}\" Type=\"{LinkType}/{l.Type}\" Target=\"{l.Target}\"{(l.Target.Contains("://") ? " TargetMode=\"External\"" : "")}/>"))}</Relationships>";

    /// <summary>One slide: what is in its tree, what comes after its common part, and its own links.</summary>
    sealed record Sheet(string Shapes, string After = "", string Facts = "", string Background = "")
    {
        public (string Id, string Type, string Target)[] Links { get; init; } = [];
        public string Notes { get; init; } = "";
    }

    string Deck(string name, Sheet[] slides, string inShow = "", (string Name, byte[] Bytes)[]? media = null, int wide = 12192000, int high = 6858000, bool loops = false)
    {
        var path = File(name);
        using var zip = new ZipArchive(System.IO.File.Create(path), ZipArchiveMode.Create);
        void Put(string part, string text) { using var to = new StreamWriter(zip.CreateEntry(part).Open()); to.Write(text); }
        Put("_rels/.rels", Links(("r1", "officeDocument", "ppt/presentation.xml")));
        Put("ppt/presentation.xml", $"<p:presentation {Names}><p:sldIdLst>{string.Concat(slides.Select((_, i) => $"<p:sldId id=\"{256 + i}\" r:id=\"s{i}\"/>"))}</p:sldIdLst><p:sldSz cx=\"{wide}\" cy=\"{high}\"/>{inShow}</p:presentation>");
        Put("ppt/_rels/presentation.xml.rels", Links([.. slides.Select((_, i) => ($"s{i}", "slide", $"slides/slide{i + 1}.xml")), ("pp", "presProps", "presProps.xml")]));
        Put("ppt/presProps.xml", $"<p:presentationPr {Names}><p:showPr loop=\"{(loops ? 1 : 0)}\"/></p:presentationPr>");
        Put("ppt/slideLayouts/slideLayout1.xml", $"""
            <p:sldLayout {Names}><p:cSld><p:spTree>
            <p:sp><p:nvSpPr><p:cNvPr id="2" name="Title"/><p:cNvSpPr/><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x="914400" y="457200"/><a:ext cx="10363200" cy="1143000"/></a:xfrm></p:spPr><p:txBody><a:bodyPr/><a:p><a:r><a:t>Click to add a title</a:t></a:r></a:p></p:txBody></p:sp>
            </p:spTree></p:cSld></p:sldLayout>
            """);
        Put("ppt/slideLayouts/_rels/slideLayout1.xml.rels", Links(("m", "slideMaster", "../slideMasters/slideMaster1.xml")));
        Put("ppt/slideMasters/slideMaster1.xml", $"""
            <p:sldMaster {Names}><p:cSld><p:bg><p:bgPr><a:solidFill><a:schemeClr val="bg1"/></a:solidFill></p:bgPr></p:bg><p:spTree>
            <p:sp><p:nvSpPr><p:cNvPr id="9" name="Stripe"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="0" y="6400800"/><a:ext cx="{wide}" cy="457200"/></a:xfrm><a:prstGeom prst="rect"/><a:solidFill><a:schemeClr val="accent1"/></a:solidFill></p:spPr></p:sp>
            <p:sp><p:nvSpPr><p:cNvPr id="3" name="Body"/><p:cNvSpPr/><p:nvPr><p:ph type="body" idx="1"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x="914400" y="1828800"/><a:ext cx="10363200" cy="3657600"/></a:xfrm></p:spPr><p:txBody><a:bodyPr/></p:txBody></p:sp>
            </p:spTree></p:cSld><p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1"/>
            <p:txStyles><p:titleStyle><a:lvl1pPr algn="ctr"><a:defRPr sz="4400" b="1"><a:solidFill><a:schemeClr val="tx2"/></a:solidFill><a:latin typeface="+mj-lt"/></a:defRPr></a:lvl1pPr></p:titleStyle>
            <p:bodyStyle><a:lvl1pPr marL="342900" indent="-342900"><a:buChar char="•"/><a:defRPr sz="2800"><a:solidFill><a:schemeClr val="tx1"/></a:solidFill><a:latin typeface="+mn-lt"/></a:defRPr></a:lvl1pPr></p:bodyStyle></p:txStyles></p:sldMaster>
            """);
        Put("ppt/slideMasters/_rels/slideMaster1.xml.rels", Links(("t", "theme", "../theme/theme1.xml")));
        Put("ppt/theme/theme1.xml", $"""
            <a:theme {Names}><a:themeElements><a:clrScheme name="x"><a:dk1><a:sysClr val="windowText" lastClr="000000"/></a:dk1><a:lt1><a:srgbClr val="FFFFFF"/></a:lt1><a:dk2><a:srgbClr val="1F3864"/></a:dk2><a:lt2><a:srgbClr val="EEEEEE"/></a:lt2><a:accent1><a:srgbClr val="C00000"/></a:accent1></a:clrScheme>
            <a:fontScheme name="x"><a:majorFont><a:latin typeface="Georgia"/></a:majorFont><a:minorFont><a:latin typeface="Arial"/></a:minorFont></a:fontScheme></a:themeElements></a:theme>
            """);
        for (int i = 0; i < slides.Length; i++)
        {
            var s = slides[i];
            Put($"ppt/slides/slide{i + 1}.xml", $"<p:sld {Names} {s.Facts}><p:cSld>{s.Background}<p:spTree>{s.Shapes}</p:spTree></p:cSld>{s.After}</p:sld>");
            Put($"ppt/slides/_rels/slide{i + 1}.xml.rels", Links([("l", "slideLayout", "../slideLayouts/slideLayout1.xml"), .. s.Links, .. s.Notes.Length > 0 ? new[] { ("n", "notesSlide", $"../notesSlides/notes{i + 1}.xml") } : []]));
            if (s.Notes.Length > 0) Put($"ppt/notesSlides/notes{i + 1}.xml", $"<p:notes {Names}><p:cSld><p:spTree>{Placeholder("body", s.Notes)}</p:spTree></p:cSld></p:notes>");
        }
        foreach (var (file, bytes) in media ?? []) { using var to = zip.CreateEntry($"ppt/media/{file}").Open(); to.Write(bytes); }
        return path;
    }

    static string Paragraph(string text, string runs = "") => $"<a:p><a:r><a:rPr {runs}/><a:t>{text}</a:t></a:r></a:p>";
    static string Placeholder(string type, string text) => Placeholder(type, new[] { Paragraph(text) });
    static string Placeholder(string type, string[] paragraphs, int id = 5) =>
        $"<p:sp><p:nvSpPr><p:cNvPr id=\"{(type == "title" ? 4 : id)}\" name=\"{type}\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"{type}\"{(type == "title" ? "" : " idx=\"1\"")}/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/>{string.Concat(paragraphs)}</p:txBody></p:sp>";
    static string Shape(int id, string form, string xfrm, string look = "<a:solidFill><a:srgbClr val=\"1F3864\"/></a:solidFill>", string words = "") =>
        $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"Shape {id}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>{xfrm}<a:prstGeom prst=\"{form}\"/>{look}</p:spPr>{(words.Length > 0 ? $"<p:txBody><a:bodyPr/>{words}</p:txBody>" : "")}</p:sp>";
    static string At(double x, double y, double w, double h, string more = "") => FormattableString.Invariant($"<a:xfrm {more}><a:off x=\"{x * 6350}\" y=\"{y * 6350}\"/><a:ext cx=\"{w * 6350}\" cy=\"{h * 6350}\"/></a:xfrm>");
    static string Picture(int id, string link, string xfrm, string crop = "") =>
        $"<p:pic><p:nvPicPr><p:cNvPr id=\"{id}\" name=\"Photo {id}\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"{link}\"/>{crop}<a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr>{xfrm}<a:prstGeom prst=\"rect\"/></p:spPr></p:pic>";

    /// <summary>A picture of 40 × 20 with this gray on its left half and white on the right.</summary>
    static byte[] Bmp(byte gray)
    {
        var made = new byte[54 + 120 * 20];
        new byte[] { 0x42, 0x4D }.CopyTo(made, 0);
        BitConverter.GetBytes(made.Length).CopyTo(made, 2);
        (made[10], made[14], made[18], made[22], made[26], made[28]) = (54, 40, 40, 20, 1, 24);
        for (int y = 0; y < 20; y++) for (int x = 0; x < 120; x++) made[54 + y * 120 + x] = x < 60 ? gray : (byte)255;
        return made;
    }

    PowerPointFile Read(string path) => PowerPointFile.Read(path, Directory.CreateDirectory(File($"media {Guid.NewGuid():N}")).FullName);
    static CanvasObject Find(Slide slide, string name) => slide.Objects.First(o => o.Name == name);
    static string Box(CanvasObject o) => FormattableString.Invariant($"{Math.Round(o.X)} {Math.Round(o.Y)} {Math.Round(o.W)} {Math.Round(o.H)}");

    // ---- What a slide becomes ----

    [TestMethod]
    public void WordsHaveTheLookOfTheMasterAndTheirOwn()
    {
        var file = Read(Deck("Morning talk.pptx", [new(Placeholder("title", "The Lord is my shepherd") + Placeholder("body", [
            Paragraph("I shall not want"), "<a:p><a:r><a:t>He leadeth me beside the </a:t></a:r><a:r><a:rPr b=\"1\" i=\"1\"><a:solidFill><a:schemeClr val=\"accent1\"/></a:solidFill></a:rPr><a:t>still waters</a:t></a:r></a:p>"]))]));
        Assert.AreEqual(("Morning talk", ItemKind.Presentation, SlideSize.Normal, 0), (file.Item.Title, file.Item.Kind, file.Item.Size, file.Notes.Count));
        var slide = file.Item.Slides.Single();
        Assert.AreEqual(("I shall not want\nHe leadeth me beside the still waters", "The Lord is my shepherd"), (slide.Text, slide.SlideLabel));

        var title = Find(slide, "title");
        Assert.AreEqual(("Georgia", 88.0, 700, Navy, TextAlign.Center), (title.FontFamily, title.FontSize, title.ShownWeight, title.TextColor, title.Align), "44 points are 88 pixels, and the rest is from the master");
        var body = Find(slide, "body");
        Assert.AreEqual(("Arial", 56.0, 400, TextList.Bullets, true, false), (body.FontFamily, body.FontSize, body.ShownWeight, body.List, body.IsSlideText, body.Shadow));
        var mark = body.Marks.Single();
        Assert.AreEqual(("still waters", 700, true, Red), (body.Text.Substring(mark.Start, mark.Length), mark.Weight, mark.Italic, mark.Color));

        Assert.AreEqual(("0 0 1920 1080", true, Color.FromArgb(255, 255, 255, 255)), (Box(Find(slide, "Background")), Find(slide, "Background").IsLocked, Find(slide, "Background").Fill));
        Assert.AreEqual(("0 1008 1920 72", Red), (Box(Find(slide, "Stripe")), Find(slide, "Stripe").Fill), "a shape of the master is on each slide");
        Assert.IsFalse(slide.Objects.Any(o => o.Text.Contains("Click to add")), "a placeholder that the slide does not fill does not come");
        Assert.AreEqual("The Lord is my shepherd\nI shall not want\nHe leadeth me beside the still waters\n", file.Words);
    }

    [TestMethod]
    public void ShapesKeepTheirPlaceTheirTurnAndTheirGroup()
    {
        var group = $"<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"20\" name=\"Pair\"/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"{200 * 6350}\" y=\"{100 * 6350}\"/><a:ext cx=\"{400 * 6350}\" cy=\"{200 * 6350}\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"{800 * 6350}\" cy=\"{400 * 6350}\"/></a:xfrm></p:grpSpPr>{Shape(21, "rect", At(0, 0, 400, 400))}{Shape(22, "ellipse", At(400, 0, 400, 400))}</p:grpSp>";
        var slide = Read(Deck("Shapes.pptx", [new(Shape(10, "roundRect", At(1000, 100, 300, 200, "rot=\"2700000\"")) + group + Shape(11, "rect", At(1000, 600, 600, 200), "<a:noFill/><a:ln w=\"25400\"><a:solidFill><a:srgbClr val=\"C00000\"/></a:solidFill></a:ln>", Paragraph("Peace be still")))])).Item.Slides[0];
        var turned = Find(slide, "Shape 10");
        Assert.AreEqual(("1000 100 300 200", 45.0, Navy, true), (Box(turned), turned.Rotation, turned.Fill, turned.CornerRadius > 20));
        Assert.AreEqual(("200 100 200 200", "400 100 200 200", ShapeForm.Ellipse), (Box(Find(slide, "Shape 21")), Box(Find(slide, "Shape 22")), Find(slide, "Shape 22").Form), "the group makes its shapes half as large");
        Assert.AreEqual(Find(slide, "Pair").GroupKey, Find(slide, "Shape 21").Within);
        var words = slide.Objects.Single(o => o.Text == "Peace be still");
        Assert.IsTrue(slide.Objects.Any(o => o.StrokeWidth == 4 && o.StrokeColor == Red), "a line of 2 points");
        Assert.IsTrue(words.IsSlideText, "a slide with no title and no body still has words");
    }

    [TestMethod]
    public void ATableIsShapesAndWords()
    {
        string Cell(string text, string fill = "") => $"<a:tc><a:txBody><a:bodyPr/>{Paragraph(text)}</a:txBody><a:tcPr>{fill}</a:tcPr></a:tc>";
        const string dark = "<a:solidFill><a:srgbClr val=\"1F3864\"/></a:solidFill>";
        var table = $"<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"30\" name=\"Times\"/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"{100 * 6350}\" y=\"{200 * 6350}\"/><a:ext cx=\"{1000 * 6350}\" cy=\"{100 * 6350}\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblGrid><a:gridCol w=\"{400 * 6350}\"/><a:gridCol w=\"{600 * 6350}\"/></a:tblGrid><a:tr h=\"{100 * 6350}\">{Cell("Sunday", dark)}{Cell("10:00", dark)}</a:tr><a:tr h=\"0\">{Cell("Wednesday")}{Cell("19:00")}</a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        var objects = Read(Deck("Table.pptx", [new(table)])).Item.Slides[0].Objects;
        CanvasObject Of(string text) => objects.Single(o => o.Text == text);
        Assert.IsTrue(Of("10:00").X > 480 && Of("Sunday").X < 200 && Of("Wednesday").Y > 290, $"{Box(Of("10:00"))}, {Box(Of("Sunday"))}, {Box(Of("Wednesday"))}");
        Assert.IsTrue(Of("Wednesday").H > 30, "a row with no height gets the height of its words");
        Assert.IsTrue(objects.Any(o => o.Fill == Navy || o.Fills.Any(f => f.Color == Navy)));
    }

    [TestMethod]
    public void TheShowKeepsItsNotesSectionsTimesAndOrder()
    {
        const string sections = "<p:extLst><p:ext><p14:sectionLst xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\"><p14:section name=\"Welcome\"><p14:sldIdLst><p14:sldId id=\"256\"/></p14:sldIdLst></p14:section><p14:section name=\"News\"><p14:sldIdLst><p14:sldId id=\"257\"/><p14:sldId id=\"258\"/></p14:sldIdLst></p14:section></p14:sectionLst></p:ext></p:extLst>";
        var file = Read(Deck("Show.pptx", [
            new(Placeholder("title", "Good morning")) { Notes = "Wait for the bell" },
            new(Placeholder("title", "Lunch"), "<p:transition spd=\"slow\" advTm=\"8000\"><p:push/></p:transition>"),
            new(Placeholder("title", "Not today"), Facts: "show=\"0\"")], sections, wide: 9144000, loops: true));
        var slides = file.Item.Slides;
        Assert.AreEqual("Welcome,News,News", string.Join(",", slides.Select(s => s.Group)));
        Assert.AreEqual((new SlideSize(1440, 1080), true, "3 slides"), (file.Item.Size, file.Item.Loops, file.Item.Detail));
        Assert.AreEqual(("Wait for the bell", true, false), (slides[0].Notes, slides[0].IsEnabled, slides[2].IsEnabled));
        Assert.AreEqual((8, "Push", 1.5), (slides[1].Seconds, slides[1].Transition!.Name, slides[1].Transition!.Seconds));
        Assert.AreEqual("[Welcome]\nGood morning\n\n[News]\nLunch\n\nNot today\n", file.Words);
        Assert.AreEqual("Welcome,News,News", string.Join(",", SongEdit.FromText("", ItemKind.Presentation, file.Words, headings: false)!.Slides.Select(s => s.Group)), "the words editor reads it");
    }

    [TestMethod]
    public void TheWordsHaveNoSignsOfAList()
    {
        var file = Read(Deck("Levels.pptx", [new(Placeholder("body", [Paragraph("First"), "<a:p><a:pPr lvl=\"1\"><a:buChar char=\"-\"/></a:pPr><a:r><a:t>Second</a:t></a:r></a:p>"]))]));
        Assert.AreEqual("•\u2002First\n\u2003-\u2002Second", Find(file.Item.Slides[0], "body").Text);
        Assert.AreEqual("First\nSecond\n", file.Words);
        Assert.IsTrue(SongEdit.HasSongGroups("[Verse 1]\nAmazing grace") && !SongEdit.HasSongGroups("[Introduction]\nGood morning"));
    }

    [TestMethod]
    public void AnimationsThatBringSomethingInAreBuilds()
    {
        string Effect(string kind, int preset, int target, string node) => $"<p:par><p:cTn presetClass=\"{kind}\" presetID=\"{preset}\" nodeType=\"{node}\"><p:stCondLst><p:cond delay=\"500\"/></p:stCondLst><p:childTnLst><p:animEffect><p:cBhvr><p:cTn dur=\"750\"/><p:tgtEl><p:spTgt spid=\"{target}\"/></p:tgtEl></p:cBhvr></p:animEffect></p:childTnLst></p:cTn></p:par>";
        var file = Read(Deck("Builds.pptx", [new(Shape(10, "rect", At(0, 0, 200, 200)) + Shape(11, "rect", At(300, 0, 200, 200)) + Shape(12, "rect", At(600, 0, 200, 200)),
            $"<p:timing><p:tnLst>{Effect("entr", 10, 11, "clickEffect")}{Effect("entr", 22, 10, "afterEffect")}{Effect("emph", 6, 12, "clickEffect")}</p:tnLst></p:timing>")]));
        var slide = file.Item.Slides[0];
        var (first, second) = (Find(slide, "Shape 11").ComesIn!, Find(slide, "Shape 10").ComesIn!);
        Assert.AreEqual((BuildStart.Click, 0.75, 0.5), (first.Start, first.Move!.Seconds, first.Delay));
        Assert.AreEqual((BuildStart.After, "Wipe", true), (second.Start, second.Move!.Name, second.Order > first.Order));
        Assert.IsNull(Find(slide, "Shape 12").ComesIn);
        var note = file.Notes.Single();
        Assert.AreEqual((true, "Slide 1"), (note.IsLost, note.Where), "it says what does not come");
    }

    [TestMethod]
    public void TheListOfDifferencesNamesTheSlides()
    {
        Assert.AreEqual("Slide 4", new PowerPointNote("x", [4]).Where);
        Assert.AreEqual("Slides 2 and 5", new PowerPointNote("x", [2, 5]).Where);
        Assert.AreEqual("Slides 2, 5, and 9", new PowerPointNote("x", [2, 5, 9]).Where);
        Assert.AreEqual("Slides 1, 2, 3, 4, 5, 6, 7, and 13 more", new PowerPointNote("x", Enumerable.Range(1, 20).ToArray()).Where);
        const string shadow = "<a:solidFill><a:srgbClr val=\"1F3864\"/></a:solidFill><a:effectLst><a:glow rad=\"100000\"><a:srgbClr val=\"C00000\"/></a:glow></a:effectLst>";
        var file = Read(Deck("Effects.pptx", [new(Shape(10, "rect", At(0, 0, 200, 200), shadow)), new(""), new(Shape(10, "rect", At(0, 0, 200, 200), shadow))]));
        Assert.AreEqual("1,3", string.Join(",", file.Notes.Single(n => n.IsLost).Slides));
        Assert.AreEqual("", file.Item.Slides[1].Text);
    }

    // ---- Files that are no good ----

    [TestMethod]
    public void AFileThatIsNoGoodSaysWhy()
    {
        string Why(string name) => Assert.Throws<IOException>(() => Read(File(name))).Message;
        System.IO.File.WriteAllBytes(File("old.ppt"), new byte[600]);
        Assert.Contains("old PowerPoint format", Why("old.ppt"));
        System.IO.File.WriteAllBytes(File("locked.pptx"), [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[600]]);
        Assert.Contains("password", Why("locked.pptx"));
        System.IO.File.WriteAllText(File("text.pptx"), "These are only words.");
        Assert.Contains("not a PowerPoint file", Why("text.pptx"));
        using (var zip = ZipFile.Open(File("empty.pptx"), ZipArchiveMode.Create)) zip.CreateEntry("readme.txt");
        Assert.Contains("not a PowerPoint file", Why("empty.pptx"));
        Deck("none.pptx", []);
        Assert.Contains("no slides", Why("none.pptx"));
        Deck("many.pptx", [.. Enumerable.Repeat(new Sheet(""), SongEdit.MostSlides + 1)]);
        Assert.Contains($"at most {SongEdit.MostSlides}", Why("many.pptx"));
    }

    /// <summary>A file can come from anyone. It gives content, and it never reads a file of this PC or of the network.</summary>
    [TestMethod]
    public void ADangerousFileGivesNothingFromOutside()
    {
        System.IO.File.WriteAllText(File("secret.txt"), "a secret of this PC");
        var path = Deck("Bad.pptx", [new(Placeholder("title", "One")), new(Placeholder("title", "Two") + Picture(8, "far", At(0, 0, 100, 100)) + Picture(9, "up", At(0, 0, 100, 100)))
            { Links = [("far", "image", "http://127.0.0.1:9/x.png"), ("up", "image", "../../../../../secret.txt")] }]);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            zip.GetEntry("ppt/slides/slide1.xml")!.Delete();
            using var to = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open());
            to.Write($"<!DOCTYPE p:sld [<!ENTITY x SYSTEM \"{new Uri(File("secret.txt"))}\">]><p:sld {Names}><p:cSld><p:spTree>{Placeholder("title", "&x;")}</p:spTree></p:cSld></p:sld>");
        }
        var file = Read(path);
        Assert.AreEqual(2, file.Item.Slides.Count);
        Assert.IsFalse(file.Item.Slides.Any(s => s.Objects.Any(o => o.Text.Contains("secret"))));
        Assert.IsTrue(file.Notes.Any(n => n.Text.Contains("damaged") && n.Slides.SequenceEqual([1])));
        Assert.IsTrue(file.Notes.Any(n => n.IsLost && n.Slides.SequenceEqual([2])), "it says that a picture is not there");
        Assert.IsEmpty(file.Media);
    }

    // ---- Into the library ----

    void Open()
    {
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(File("library")));
        Assert.AreEqual("", AppLibrary.Problem);
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
    }

    static async Task<JsonNode> Import(string file, params (string Name, string Value)[] flags) => await AgentCommands.Run(new("import", [file], flags.ToDictionary(f => f.Name, f => f.Value), []));

    string WithPictures(string name) => Deck(name, [
        new(Placeholder("title", "The hills") + Picture(8, "a", At(100, 200, 400, 200)) + Picture(9, "a", At(600, 200, 200, 200), "<a:srcRect r=\"50000\"/>")) { Links = [("a", "image", "../media/hill.bmp")] },
        new("", Background: "<p:bg><p:bgPr><a:blipFill><a:blip r:embed=\"b\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill></p:bgPr></p:bg>") { Links = [("b", "image", "../media/sky.bmp")] }],
        media: [("hill.bmp", Bmp(80)), ("sky.bmp", Bmp(160))]);

    [TestMethod]
    public async Task PicturesComeIntoTheLibraryWithTheSlides()
    {
        Open();
        var path = WithPictures("Hills.pptx");
        int before = MediaBin.Items.Count;
        using (var import = await PowerPointImport.OpenAsync(path))
        {
            Assert.HasCount(3, import.File.Media, "the whole picture, its cut part, and the background");
            Assert.AreEqual(before, MediaBin.Items.Count, "nothing changes before the user accepts");
            var item = await import.BringAsync((changes, _) => Pages.Edit.DocumentChooser.AddToService(import.File.Item, "Import Hills", null, null, changes));
            Assert.AreEqual("Hills", item.Title);
        }
        var made = LiveState.Current.Items.Single(i => i.Title == "Hills");
        var folder = Library.FoldersOf(FolderKind.Media).Single(f => f.Name == "Hills");
        var pictures = MediaBin.Items.Where(i => i.FolderId == folder.Id).ToList();
        Assert.AreEqual((3, "Hills 1,Hills 2,Hills 3", false), (pictures.Count, string.Join(",", pictures.Select(p => p.Name).Order()), pictures.Any(p => p.IsMissing)));
        var used = made.Slides.SelectMany(s => s.Objects).SelectMany(o => o.Fills.Select(f => f.Name).Append(o.MediaFile)).Where(n => n.Length > 0).ToHashSet();
        Assert.IsTrue(used.SetEquals(pictures.Select(p => p.Name)), string.Join(",", used));
        Assert.IsTrue(pictures.Any(p => p is { Width: 20, Height: 20 }), "the cut picture has only its own part");

        UndoStack.Edit.Undo();
        Assert.AreEqual((before, false, false), (MediaBin.Items.Count, LiveState.Current.Items.Contains(made), Library.FoldersOf(FolderKind.Media).Any(f => f.Name == "Hills")), "one step takes all of it back");
        UndoStack.Edit.Redo();
        Assert.AreEqual((before + 3, true), (MediaBin.Items.Count, LiveState.Current.Items.Contains(made)));
        Assert.IsFalse(MediaBin.Items.Any(i => i.IsMissing));
    }

    [TestMethod]
    public async Task ACancelledImportLeavesNothing()
    {
        Open();
        int before = MediaBin.Items.Count;
        using var import = await PowerPointImport.OpenAsync(WithPictures("Hills.pptx"));
        using var cancel = new CancellationTokenSource();
        var keys = import.File.Media.Select(m => m.Key).ToHashSet();
        await Assert.ThrowsAsync<OperationCanceledException>(() => import.BringAsync<int>((_, _) => throw new OperationCanceledException()));
        Assert.IsTrue(import.File.Item.Slides[0].Objects.Any(o => keys.Contains(o.MediaFile) || o.Fills.Any(f => keys.Contains(f.Name))), "the slides are as before, so the user can try again");
        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => import.BringAsync((_, _) => 1, cancel: cancel.Token));
        Assert.AreEqual((before, 0), (MediaBin.Items.Count, AppLibrary.Store!.Read(db => db.Cues.Count(c => c.Name.StartsWith("Hills")))));
        Assert.IsFalse(LiveState.Current.Items.Any(i => i.Title == "Hills"));
    }

    [TestMethod]
    public async Task AnAgentImportsAFileAndHearsWhatDiffers()
    {
        Open();
        var path = WithPictures("Hills.pptx");
        var dry = await Import(path, ("dry-run", "true"));
        Assert.AreEqual((true, 2, 5), ((bool)dry["dryRun"]!, (int)dry["slides"]!, dry["items"]!.AsArray().Count), "the presentation, a folder and three pictures");
        Assert.IsFalse(Library.All.Any(e => e.Title == "Hills"));
        await Import(path);
        Assert.IsTrue(Library.All.Any(e => e.Title == "Hills"));
        Assert.IsFalse(LiveState.Current.Items.Any(i => i.Title == "Hills"), "an agent brings it to the library, and not into the service");
        await Import(path);
        Assert.IsTrue(Library.All.Any(e => e.Title == "Hills 2"), "a second one gets a number");
        Assert.AreEqual(6, MediaBin.Items.Count(i => i.Name.StartsWith("Hills ")));
        System.IO.File.WriteAllText(File("text.pptx"), "These are only words.");
        var e = await Assert.ThrowsExactlyAsync<CommandException>(() => Import(File("text.pptx")));
        Assert.Contains("not a PowerPoint file", e.Message);
        Assert.AreEqual("usage", (await Assert.ThrowsExactlyAsync<CommandException>(() => Import(path, ("different", "both")))).Code);
    }
}
