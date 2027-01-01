using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Edit;
using ChurchPresenter.Storage;
using Microsoft.Data.Sqlite;

namespace ChurchPresenter.Tests;

/// <summary>Finding a song by what a person remembers of it, and making one from its words.</summary>
[TestClass, DoNotParallelize]
public sealed class SearchTests
{
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(_root));
        foreach (var sample in Library.All.ToList()) Library.Delete(sample); // A new library has some presentations to try.
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static LibraryEntry Add(string title, string words, string? folder = null, SongInfo? info = null)
    {
        var song = SongEdit.FromText(title, ItemKind.Song, words, headings: true, start: new(IsPlain: true))!;
        song.Info = info;
        var into = folder is null ? null : Library.FoldersOf(FolderKind.Presentations).FirstOrDefault(f => f.Name == folder) ?? Library.AddFolder(FolderKind.Presentations, folder);
        return Library.Add(song, into?.Id);
    }

    static void Hymns()
    {
        Add("Amazing Grace", "Amazing grace how sweet the sound\nThat saved a wretch like me\n\nI once was lost but now am found", "Choir", new() { Author = "John Newton", Number = "22025" });
        Add("Amazing Grace", "Amazing grace how sweet the sound", "Band");
        Add("Grace Greater", "Marvelous grace of our loving Lord", "Band");
        Add("Blest Be the Tie", "Before our Father’s throne\nWe pour our ardent prayers", "Choir");
        Add("Noël", "The first Noel the angel did say\nWas to certain poor shepherds", "Band");
    }

    [TestMethod]
    [DataRow("amazing", "Amazing Grace/Choir, Amazing Grace/Band")]
    [DataRow("gr am", "Amazing Grace/Choir, Amazing Grace/Band")]
    [DataRow("grace", "Grace Greater/Band, Amazing Grace/Choir, Amazing Grace/Band")]
    [DataRow("amazing band", "Amazing Grace/Band")]
    [DataRow("newton", "Amazing Grace/Choir")]
    [DataRow("22025", "Amazing Grace/Choir")]
    [DataRow("saved a wretch", "Amazing Grace/Choir")]
    [DataRow("FATHERS THRONE", "Blest Be the Tie/Choir")]
    [DataRow("noel", "Noël/Band")]
    [DataRow("shepherds angel", "Noël/Band")]
    [DataRow("wretch band", "")]
    [DataRow("zebra", "")]
    public void ASearchFindsWhatAPersonRemembers(string query, string found)
    {
        Hymns();
        Assert.AreEqual(found, string.Join(", ", LibrarySearch.Find(query).Select(h => $"{h.Entry.Title}/{h.Entry.Folder}")));
    }

    [TestMethod]
    public void AHitShowsTheLineAndFollowsAnEdit()
    {
        Hymns();
        Assert.AreEqual("That saved a wretch like me", LibrarySearch.Find("wretch").Single().Line);
        Assert.AreEqual("", LibrarySearch.Find("amazing").First().Line, "the title says enough");
        var song = Library.Open(LibrarySearch.Find("wretch").Single().Entry);
        song.Slides[0].Text = "Another line";
        AppLibrary.SaveNow();
        Assert.AreEqual(0, LibrarySearch.Find("wretch").Count);
        Assert.AreEqual("Another line", LibrarySearch.Find("another line").Single().Line);
    }

    [TestMethod]
    public void ALibraryFromBeforeTheSearchGetsTheWords()
    {
        Hymns();
        AppLibrary.Close();
        SqliteConnection.ClearAllPools();
        var file = Directory.EnumerateFiles(_root, "library.db").Single();
        using (var db = new SqliteConnection($"Data Source={file}"))
        {
            db.Open();
            var rows = new List<(string Id, string Summary)>();
            using (var read = new SqliteCommand("select Id, Summary from Documents where DeletedAt is null and InLibrary and Summary like '%\"Words\"%'", db).ExecuteReader()) while (read.Read()) rows.Add((read.GetString(0), read.GetString(1)));
            Assert.AreEqual(5, rows.Count);
            foreach (var (id, summary) in rows)
            {
                var old = JsonNode.Parse(summary)!.AsObject();
                old.Remove("Words");
                using var write = new SqliteCommand("update Documents set Summary = $s where Id = $i", db);
                write.Parameters.AddWithValue("$s", old.ToJsonString());
                write.Parameters.AddWithValue("$i", id);
                write.ExecuteNonQuery();
            }
        }
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("That saved a wretch like me", LibrarySearch.Find("wretch").Single().Line);
        Assert.IsTrue(AppLibrary.SaveNow());
        AppLibrary.Close();
        SqliteConnection.ClearAllPools();
        using var after = new SqliteConnection($"Data Source={file}");
        after.Open();
        Assert.AreEqual(5L, new SqliteCommand("select count(*) from Documents where DeletedAt is null and InLibrary and Summary like '%\"Words\"%'", after).ExecuteScalar(), "the first save keeps them");
    }

    // ---- A new song ----

    [TestMethod]
    public void ASongFromTextCanStartWithItsTitleAndHaveShortSlides()
    {
        var song = SongEdit.FromText("The Tie", ItemKind.Song, "Verse 1\nOne\nTwo\nThree\n\nFour\n\nChorus\nFive", headings: true, start: new(Lines: 2, TitleSlide: true, IsPlain: true))!;
        CollectionAssert.AreEqual(new[] { "Title: The Tie", "Verse 1: One/Two", "Verse 1: Three", "Verse 1: Four", "Chorus: Five" }, song.Slides.Select(s => $"{s.Group}: {s.Text.Replace('\n', '/')}").ToArray());
        Assert.AreEqual("Title, Verse 1, Chorus", string.Join(", ", SongEdit.PlayingArrangement(song).Order));
        Assert.AreEqual(1, SongEdit.FromText("A", ItemKind.Song, "Title\nA", headings: false, start: new(TitleSlide: true))!.Slides.Count(s => s.Group == "Title"));
    }

    [TestMethod]
    public void TwoGroupsCanHaveTheSameSong()
    {
        var (choir, band) = (Library.AddFolder(FolderKind.Presentations, "Choir"), Library.AddFolder(FolderKind.Presentations, "Band"));
        string Put(Guid? folder) => DocumentChooser.AddToService(SongEdit.FromText("Doxology", ItemKind.Song, "Praise God", headings: false)!, "New from text", folder: folder).Title;
        Assert.AreEqual(("Doxology", "Doxology", "Doxology 2", "Doxology 3"), (Put(choir.Id), Put(band.Id), Put(choir.Id), Put(null)));
        CollectionAssert.AreEqual(new[] { "", "Band", "Choir", "Choir" }, Library.All.Select(e => e.Folder).Order().ToArray());
    }

    [TestMethod]
    public void TheChoicesForNewSongsStayWithTheLibrary()
    {
        var folder = Library.AddFolder(FolderKind.Presentations, "Choir").Id;
        SongStart.Last = new(Lines: 2, TitleSlide: true, Folder: folder);
        Assert.IsTrue(AppLibrary.SaveNow());
        AppLibrary.Close();
        SongStart.Last = new();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual(new SongStart(Lines: 2, TitleSlide: true, Folder: folder), SongStart.Last);
    }

    [TestMethod]
    [DataRow("how deep\nthe river of GOD", "How Deep\nThe River of God")]
    [DataRow("the shepherd’s voice and the fold", "The Shepherd’s Voice and the Fold")]
    [DataRow("'tis so sweet to", "'Tis So Sweet To")]
    [DataRow("vast as the ocean", "Vast As the Ocean")]
    [DataRow("re-sing (and praise)", "Re-Sing (And Praise)")]
    public void TitleCaseLeavesSmallWords(string typed, string shown)
    {
        Assert.AreEqual(shown, new CanvasObject { Kind = CanvasKind.Text, Text = typed, Case = TextCase.Title }.ShownText);
    }
}
