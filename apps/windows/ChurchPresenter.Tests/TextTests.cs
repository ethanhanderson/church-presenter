using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>Pasted words become the slides and groups that a person reads in them.</summary>
[TestClass, DoNotParallelize]
public sealed class TextTests
{
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(_root));
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static ServiceItem Song(string text, string title = "Song") => SongEdit.FromText(title, ItemKind.Song, text, headings: true)!;
    static string[] Slides(ServiceItem item) => item.Slides.Select(s => $"{s.Group}: {s.Text.Replace("\n", " / ")}").ToArray();
    static string Order(ServiceItem item) => string.Join(", ", SongEdit.PlayingArrangement(item).Order);

    [TestMethod]
    [DataRow("Verse 1", "Verse 1")]
    [DataRow("VERSE 2:", "Verse 2")]
    [DataRow("[Bridge]", "Bridge")]
    [DataRow("(Chorus)", "Chorus")]
    [DataRow("Chorus x2", "Chorus")]
    [DataRow("Chorus (2x)", "Chorus")]
    [DataRow("[Chorus: Choir]", "Chorus")]
    [DataRow("pre chorus", "Pre-Chorus")]
    [DataRow("Pre-Chorus 2", "Pre-Chorus 2")]
    [DataRow("V3", "Verse 3")]
    [DataRow("2.", "Verse 2")]
    [DataRow("Candles:", "Candles")]
    [DataRow("[My own part]", "My own part")]
    public void AHeadingStartsAGroup(string line, string group)
    {
        GroupCatalog.All.Add(new SlideGroup { Name = "Candles" });
        CollectionAssert.AreEqual(new[] { "Verse 1: first words", $"{group}: next words" }, Slides(Song($"first words\n\n{line}\nnext words")));
    }

    [TestMethod]
    [DataRow("Chorus of angels")]
    [DataRow("(Hallelujah)")]
    [DataRow("Candles")]
    [DataRow("Tag along with me")]
    [DataRow("O come, let us adore Him:")]
    [DataRow("V")]
    [DataRow("144,000")]
    [DataRow("[ ]")]
    public void ALineOfWordsStaysWords(string line)
    {
        GroupCatalog.All.Add(new SlideGroup { Name = "Candles" });
        CollectionAssert.AreEqual(new[] { $"Verse 1: first words / {line} / next words" }, Slides(Song($"first words\n{line}\nnext words")));
    }

    [TestMethod]
    public void APastedHymnPlaysInTheOrderItIsWritten()
    {
        var song = Song("""
            Blessed Assurance

            Verse
            Blessed assurance, Jesus is mine!
            O what a foretaste of glory divine!

            Chorus:
            This is my story, this is my song,

            praising my Savior all the day long.

            Verse
            Perfect submission, perfect delight,

            Chorus
            """, title: "");
        Assert.AreEqual("Blessed Assurance", song.Title);
        CollectionAssert.AreEqual(new[]
        {
            "Verse 1: Blessed assurance, Jesus is mine! / O what a foretaste of glory divine!", "Chorus: This is my story, this is my song,",
            "Chorus: praising my Savior all the day long.", "Verse 2: Perfect submission, perfect delight,",
        }, Slides(song));
        Assert.AreEqual("Verse 1, Chorus, Verse 2, Chorus", Order(song));
        Assert.AreEqual(GroupCatalog.Find("Chorus")!.Color, song.Slides[1].GroupColor);
    }

    [TestMethod]
    public void AChorusWithOtherWordsIsASecondChorus()
    {
        var song = Song("Chorus\nHoly, holy, holy\n\nChorus\nLord God Almighty\n\nChorus\nHoly, holy, holy");
        CollectionAssert.AreEqual(new[] { "Chorus: Holy, holy, holy", "Chorus 2: Lord God Almighty" }, Slides(song));
        Assert.AreEqual("Chorus, Chorus 2, Chorus", Order(song));
        Assert.AreEqual(GroupCatalog.Find("Chorus")!.Color, song.Slides[1].GroupColor);
    }

    [TestMethod]
    public void APresentationReadsOnlyGroupLines()
    {
        var item = SongEdit.FromText("", ItemKind.Presentation, "Verse 1\r\nWelcome\r\n\r\n[News]\r\nLunch follows.", headings: false)!;
        CollectionAssert.AreEqual(new[] { "Slide: Verse 1 / Welcome", "News: Lunch follows." }, Slides(item));
        Assert.AreEqual("Verse 1", item.Title);
        Assert.IsNull(SongEdit.FromText("Empty", ItemKind.Song, "\n[Chorus]\n\n", headings: true));
    }

    [TestMethod]
    public async Task SetTextReadsHeadingsOnlyWhenAsked()
    {
        const string text = "Chorus\nPraise God, from whom all blessings flow";
        static Request Ask(string title, string text, params string[] flags) => new("set-text", [title], flags.ToDictionary(f => f, _ => "true"), [("input", text)]);
        await AgentCommands.Run(Ask("Plain", text));
        await AgentCommands.Run(Ask("Read", text, "headings"));
        string Group(string title) => PresentationKind.Open(Kinds.Presentation.Find(title).Id).Slides[0].Group;
        Assert.AreEqual("Verse 1", Group("Plain"));
        Assert.AreEqual("Chorus", Group("Read"));
        await Assert.ThrowsExactlyAsync<CommandException>(() => AgentCommands.Run(Ask("Read", text, "headings")));
    }

    // ---- A file ----

    const string Hymn = "Château d’eau\nseñor\n\nGröße";

    public static IEnumerable<(byte[] Bytes, string Text, bool IsOld)> TextFiles()
    {
        foreach (var e in new System.Text.Encoding[] { new System.Text.UTF8Encoding(true), System.Text.Encoding.Unicode, System.Text.Encoding.BigEndianUnicode, System.Text.Encoding.UTF32 }) yield return ([.. e.GetPreamble(), .. e.GetBytes(Hymn)], Hymn, false);
        yield return (System.Text.Encoding.UTF8.GetBytes(Hymn), Hymn, false);
        yield return (System.Text.Encoding.Unicode.GetBytes(Hymn), Hymn, false);
        yield return (System.Text.Encoding.BigEndianUnicode.GetBytes(Hymn), Hymn, false);
        // An older program: a vertical tab for a line, a page break for a slide, and Ctrl+Z at the end.
        yield return ([(byte)'a', 0x0B, (byte)'b', 0x0C, (byte)'c', 0x1A], "a\nb\n\nc", false);
    }

    [TestMethod]
    [DynamicData(nameof(TextFiles))]
    public void AFileOfTextHasItsLetters(byte[] bytes, string text, bool isOld)
    {
        var file = TextFile.Decode(bytes);
        Assert.AreEqual((text, isOld), (file.Text, file.OldEncoding.Length > 0));
    }

    [TestMethod]
    public void AFileThatIsNotUnicodeHasTheCodePageOfWindows()
    {
        var own = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(0) is { CodePage: not 65001 } e ? e : System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        byte[] bytes = [(byte)'s', (byte)'e', 0xF1, (byte)'o', (byte)'r'];
        var file = TextFile.Decode(bytes);
        Assert.AreEqual((own.GetString(bytes), own.EncodingName), (file.Text, file.OldEncoding));
    }

    [TestMethod]
    public void AFileThatIsNoTextIsRefused()
    {
        byte[] picture = [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, 0xFF, 0x81];
        foreach (var (bytes, why) in new (byte[], string)[]
        {
            (picture, "not a plain text file"), ([0x50, 0x4B, 3, 4, 20, 0, 6, 0], "not a plain text file"), ([0xFF, 0xFE, 0x00, 0xD8], "not a plain text file"),
            ("{\\rtf1\\ansi Words}"u8.ToArray(), "Rich Text"), ("%PDF-1.7\nwords"u8.ToArray(), "PDF"), ([], "no words"), (" \r\n\t"u8.ToArray(), "no words"),
        }) Assert.Contains(why, Assert.ThrowsExactly<InvalidDataException>(() => TextFile.Decode(bytes)).Message);

        var path = Path.Combine(_root, "Large.txt");
        File.WriteAllText(path, new string('a', TextFile.MostBytes));
        Assert.AreEqual(TextFile.MostBytes, TextFile.Read(path).Text.Length);
        using (var large = File.OpenWrite(path)) large.SetLength(5 * 1024 * 1024);
        Assert.Contains("5 MB", Assert.ThrowsExactly<InvalidDataException>(() => TextFile.Read(path)).Message);
    }

    [TestMethod]
    public void AFileGivesItsNameToWordsWithNoTitle()
    {
        static string Title(string title, string text) => SongEdit.FromText(title, ItemKind.Song, text, headings: true, file: "Amazing Grace 2")!.Title;
        Assert.AreEqual("Amazing Grace 2", Title("", "Amazing grace! How sweet the sound"));
        Assert.AreEqual("Amazing Grace", Title("", "Amazing Grace\n\nVerse 1\nAmazing grace! How sweet the sound"));
        Assert.AreEqual("My title", Title("My title", "Amazing grace! How sweet the sound"));
    }
}
