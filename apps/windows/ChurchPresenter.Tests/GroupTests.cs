using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;
using Windows.UI;

namespace ChurchPresenter.Tests;

/// <summary>Groups and labels are content of the library, and slides that name one follow it.</summary>
[TestClass, DoNotParallelize]
public sealed class GroupTests
{
    static readonly Color Red = Color.FromArgb(255, 180, 70, 60), Blue = Color.FromArgb(255, 60, 120, 180);
    string _root = "";
    static LiveState Live => LiveState.Current;

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Open();
    }

    void Open()
    {
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
        Assert.IsEmpty(AppLibrary.Unreadable);
    }

    void Restart() { AppLibrary.Close(); Open(); }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    /// <summary>A new song that is in no service, with each slide as "group|label|color".</summary>
    static LibraryEntry Song(string title, params (string Group, Color Color, string Label)[] slides)
    {
        var item = LiveState.Make(title, ItemKind.Song, Library.SectionName, "", [.. slides.Select((s, n) => (s.Group, $"Words {n} of {title}"))], groupColors: [.. slides.Select(s => s.Color)]);
        for (int i = 0; i < slides.Length; i++) item.Slides[i].SlideLabel = slides[i].Label;
        SongEdit.EnsureArrangements(item);
        return Library.Add(item);
    }

    static string Looks(ServiceItem item) => string.Join(", ", item.Slides.Select(s => $"{s.Group}|{s.SlideLabel}|{ContentJson.ColorOf(s.GroupColor)}")) + " plays " + string.Join(" ", item.Arrangements.SelectMany(a => a.Order));
    static ServiceItem Read(LibraryEntry e) => Library.Open(e.Id, e.Title);
    static SlideGroup Group(string name) => GroupCatalog.Find(name) ?? throw new AssertFailedException($"The library has no group {name}.");

    static Dictionary<Guid, (string Json, DateTime Modified)> Rows() => AppLibrary.Store!.Read(db => db.Documents.ToDictionary(d => d.Id, d => (d.Json, d.ModifiedAt)));

    /// <summary>Takes from the closed library what an app from before groups were content did not write.</summary>
    void MakeOld()
    {
        AppLibrary.Close();
        using (var store = new LibraryStore(new LibraryPaths(_root)))
            store.Write(db =>
            {
                db.Documents.Where(d => d.Kind == ContentKind.Group || d.Kind == ContentKind.Label).ExecuteDelete();
                db.References.Where(r => r.TargetKind == ContentKind.Group || r.TargetKind == ContentKind.Label).ExecuteDelete();
                db.Settings.Where(s => s.Key == "groups").ExecuteDelete();
                foreach (var d in db.Documents)
                {
                    var json = JsonNode.Parse(d.Json)!.AsObject();
                    if (json["Links"] is not JsonArray links) continue;
                    foreach (var l in links.Where(l => l!["Kind"]!.ToString() is "Group" or "Label").ToList()) links.Remove(l);
                    if (links.Count == 0) json.Remove("Links");
                    d.Json = ContentJson.Write(json);
                }
                db.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_Groups'");
            });
    }

    /// <summary>
    /// A library from before groups were content opens as it was: each slide has its group, its color and its label, also where one
    /// name has two colors, and nothing counts as edited. All of it then follows the library, a deleted song and a macro too.
    /// </summary>
    [TestMethod]
    public void AnOldLibraryKeepsItsGroupsAndLabels()
    {
        var songs = new[]
        {
            Song("Old one", ("Verse 1", Group("Verse 1").Color, "Key change"), ("Refrain", Red, ""), ("Say \"Amen\"", Blue, "")),
            Song("Old two", ("Verse 1", Group("Verse 1").Color, ""), ("Refrain", Blue, "Kids stand"), ("Refrain", Blue, ""), ("Refrain", Blue, "")),
            Song("Old deleted", ("Refrain", Red, "Kids stand")),
        };
        var macro = new Macro { Name = "On refrain" };
        macro.Triggers.Add(new MacroTrigger { Kind = TriggerKind.GroupLive, Value = "Refrain" });
        Live.Macros.Add(macro);
        Library.Delete(songs[2]);
        var looks = Library.All.Append(songs[2]).ToDictionary(e => e.Id, e => Looks(Read(e)));
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        MakeOld();
        var backups = Directory.GetFiles(Path.Combine(_root, "Backups")).Length;

        Open();
        Assert.IsTrue(AppLibrary.Store!.Report.Upgraded);
        Assert.HasCount(backups + 1, Directory.GetFiles(Path.Combine(_root, "Backups")), "the backup before the update");
        Assert.AreEqual(Blue, Group("Refrain").Color, "the color that most slides have");
        Assert.AreEqual(Blue, Group("Say \"Amen\"").Color);
        CollectionAssert.AreEquivalent(new[] { "Key change", "Kids stand" }, LabelCatalog.All.Select(l => l.Name).ToList());
        Assert.IsFalse(GroupCatalog.All.Any(g => g.Name.Contains("16")), "a passage is no group");
        var before = AppLibrary.Store.Read(db => db.Documents.ToDictionary(d => d.Id, d => d.ModifiedAt));
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        var rows = Rows();
        foreach (var (id, modified) in before) Assert.AreEqual(modified, rows[id].Modified, "an update is no edit");
        Restart();
        foreach (var (id, look) in looks) Assert.AreEqual(look, Looks(Library.Open(id, "")));
        Assert.IsTrue(AppLibrary.SaveNow());
        foreach (var (id, row) in Rows().Where(r => rows.ContainsKey(r.Key))) Assert.AreEqual(rows[id], row, "the second start writes nothing");

        Restart();
        ContentLists.Rename(Group("Refrain"), "Answer");
        ContentLists.Rename(LabelCatalog.Find("Kids stand")!, "Children stand");
        Restart();
        AppLibrary.RestoreDeleted(AppLibrary.RecentlyDeleted().Single(d => d.Id == songs[2].Id));
        foreach (var s in songs) Assert.AreEqual(looks[s.Id].Replace("Refrain", "Answer").Replace("Kids stand", "Children stand"), Looks(Read(s)));
        Assert.AreEqual("Answer", Live.Macros.Single(m => m.Name == "On refrain").Triggers[0].Value);
    }

    /// <summary>A new color reaches the slides in memory and on the disk. An undo gives a slide the color that it had, not the group's.</summary>
    [TestMethod]
    public void ANewColorReachesEverySlide()
    {
        var (own, plain, later) = (Song("Own color", ("Chorus", Red, "")), Song("Plain", ("Chorus", Group("Chorus").Color, "")), Song("Opened later", ("Chorus", Red, "")));
        Restart();
        var (was, first) = (Group("Chorus").Color, Read(own).Slides[0]);
        Assert.AreEqual(Red, first.GroupColor);
        Read(plain);
        Group("Chorus").Color = Blue;
        Assert.IsTrue(AppLibrary.SaveNow());
        Assert.AreEqual(Blue, first.GroupColor);
        Assert.AreEqual(Blue, Library.Find(later.Id)!.Summary.First!.GroupColor, "the list");
        Group("Chorus").Color = was;
        Assert.IsTrue(AppLibrary.SaveNow());
        Assert.AreEqual(Red, first.GroupColor);
        Assert.AreEqual(was, Read(plain).Slides[0].GroupColor);
        Group("Chorus").Color = Blue;
        Restart();
        foreach (var e in new[] { own, plain, later }) Assert.AreEqual(Blue, Read(e).Slides[0].GroupColor, e.Title);
    }

    /// <summary>A song that is first opened after the change gives its slides their own colors back too, and so does a copy made after it.</summary>
    [TestMethod]
    public void AnUndoOfAColorReachesASongOpenedAfterIt()
    {
        var was = Group("Chorus").Color;
        var (song, twice) = (Song("Opened later", ("Verse 1", Red, ""), ("Chorus", was, ""), ("Chorus", Red, "")), Song("Plays twice", ("Verse 1", Red, ""), ("Chorus", Red, "")));
        Restart();
        var (looks, place) = (Looks(Read(twice)), Library.ForService(twice.Id, twice.Title));
        Live.Service[0].Add(place);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        Color[] steps = [Blue, Color.FromArgb(255, 90, 140, 70)];
        foreach (var color in steps) { Group("Chorus").Color = color; Assert.IsTrue(AppLibrary.SaveNow()); }

        Assert.IsFalse(Library.IsLoaded(song.Id));
        var later = Read(song);
        CollectionAssert.AreEqual(new[] { Red, steps[1], steps[1] }, later.Slides.Select(s => s.GroupColor).ToList());
        var second = Library.ForService(twice.Id, twice.Title);
        Assert.AreNotSame(place, second);
        Live.Service[0].Add(second);

        Group("Chorus").Color = steps[0];
        Assert.IsTrue(AppLibrary.SaveNow());
        CollectionAssert.AreEqual(new[] { Red, steps[0], steps[0] }, later.Slides.Select(s => s.GroupColor).ToList(), "one of two steps back");
        Group("Chorus").Color = was;
        ContentNames.Sync();
        CollectionAssert.AreEqual(new[] { Red, was, Red }, later.Slides.Select(s => s.GroupColor).ToList());
        Assert.AreEqual(looks, Looks(place));
        Assert.AreEqual(looks, Looks(second), "the second place of the song");
        Assert.IsTrue(AppLibrary.SaveNow());
        Restart();
        CollectionAssert.AreEqual(new[] { Red, was, Red }, Read(song).Slides.Select(s => s.GroupColor).ToList(), "on the disk");
    }

    /// <summary>
    /// A song that is not open is stored again when something new takes a name that it uses. That must not make the color of its group
    /// the own color of its slides, or an undo of that color does not give the slides their own back.
    /// </summary>
    [TestMethod]
    [DataRow("a label")]
    [DataRow("a group")]
    [DataRow("a shader")]
    public void ANewNameLeavesTheOwnColorsOfAClosedSong(string what)
    {
        var was = Group("Chorus").Color;
        var song = Song("Closed", ("Chorus", Red, "Kids stand"), ("Chorus", was, ""), ("Kids stand", Red, ""));
        Restart();
        Group("Chorus").Color = Blue;
        Assert.IsTrue(AppLibrary.SaveNow());
        var stored = Rows()[song.Id].Json;
        switch (what)
        {
            case "a label": LabelCatalog.All.Add(new SlideTag { Name = "Kids stand", Color = Blue }); break;
            case "a group": GroupCatalog.All.Add(new SlideGroup { Name = "Kids stand", Color = Blue }); break;
            default: ShaderCatalog.All.Add(new Shader { Name = "Kids stand" }); break;
        }
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        Assert.IsFalse(Library.IsLoaded(song.Id));
        if (what != "a shader") Assert.AreNotEqual(stored, Rows()[song.Id].Json, "the song has a link to it now");
        Assert.AreEqual(Blue, Library.Find(song.Id)!.Summary.First!.GroupColor, "the list shows the color of the group");

        Group("Chorus").Color = was;
        Assert.IsTrue(AppLibrary.SaveNow());
        var last = what == "a group" ? Blue : Red;
        CollectionAssert.AreEqual(new[] { Red, was, last }, Read(song).Slides.Select(s => s.GroupColor).ToList());
        Restart();
        CollectionAssert.AreEqual(new[] { Red, was, last }, Read(song).Slides.Select(s => s.GroupColor).ToList(), "on the disk");
    }

    /// <summary>A group that a presentation had for itself joins the library with the first group of that name.</summary>
    [TestMethod]
    public void ANewGroupTakesTheSlidesThatHaveItsName()
    {
        var (open, closed) = (Song("Open", ("Vamp", Red, "")), Song("Closed", ("Vamp", Red, ""), ("Chorus", Red, "")));
        Restart();
        var slide = Read(open).Slides[0];
        var vamp = new SlideGroup { Name = "Vamp", Color = Blue };
        GroupCatalog.All.Add(vamp);
        Assert.IsTrue(AppLibrary.SaveNow(), AppLibrary.SaveError);
        Assert.IsFalse(Library.IsLoaded(closed.Id));
        Assert.AreEqual(Blue, slide.GroupColor);
        CollectionAssert.IsSubsetOf(new[] { "Open", "Closed" }, AppLibrary.UsedBy(vamp.Id).ToList());

        // Two groups of one song never become one.
        ContentLists.Rename(Group("Chorus"), "Vamp");
        Assert.AreEqual("Vamp 2", GroupCatalog.All[8].Name);
        GroupCatalog.All.Remove(vamp);
        ContentLists.Rename(Group("Vamp 2"), "Vamp");
        Assert.AreEqual("Vamp 2", GroupCatalog.All[8].Name, "the name is now only in the song");
        ContentLists.Rename(vamp = Group("Vamp 2"), "Chorus");
        Restart();
        Assert.AreEqual($"Vamp||{ContentJson.ColorOf(Blue)}, Chorus||{ContentJson.ColorOf(Red)} plays Vamp Chorus Vamp Chorus", Looks(Read(closed)));
    }

    /// <summary>A delete leaves the slides as they are, and an item that comes back has them again.</summary>
    [TestMethod]
    public void ADeletedGroupComesBackToItsSlides()
    {
        var song = Song("Uses both", ("Bridge", Red, "Hold"));
        var look = Looks(Read(song));
        ContentLists.Delete(Group("Bridge"));
        ContentLists.Delete(LabelCatalog.Find("Hold")!);
        Restart();
        Assert.AreEqual(look, Looks(Read(song)));
        Assert.IsNull(GroupCatalog.Find("Bridge"));
        foreach (var gone in AppLibrary.RecentlyDeleted()) AppLibrary.RestoreDeleted(gone);
        Assert.AreEqual(look, Looks(Read(song)), "a restore is no new color");
        ContentLists.Rename(Group("Bridge"), "Middle");
        ContentLists.Rename(LabelCatalog.Find("Hold")!, "Wait");
        Restart();
        Assert.AreEqual(look.Replace("Bridge", "Middle").Replace("Hold", "Wait"), Looks(Read(song)));
    }

    /// <summary>Undo and Redo of the settings page reach the slides and the saved library.</summary>
    [TestMethod]
    public void TheStepsOfTheGroupsPageCanBeUndone()
    {
        var song = Song("Follows", ("Chorus", Group("Chorus").Color, ""));
        var (chorus, old, names) = (Group("Chorus"), Group("Chorus").Color, GroupCatalog.All.Select(g => g.Name).ToList());
        ContentLists.Edit("New color", chorus, () => chorus.Color = Red, () => chorus.Color = old);
        ContentLists.Move("Move", chorus, 0);
        ContentLists.Add("New group", new SlideGroup { Name = "Added", Color = Blue });
        for (int i = 0; i < 3; i++) UndoStack.Edit.Undo();
        Restart();
        CollectionAssert.AreEqual(names, GroupCatalog.All.Select(g => g.Name).ToList());
        Assert.AreEqual(old, Read(song).Slides[0].GroupColor);
    }

    [TestMethod]
    public void AStepThatIsDoneAgainIsSaved()
    {
        var song = Song("Follows", ("Chorus", Group("Chorus").Color, ""));
        var (chorus, old) = (Group("Chorus"), Group("Chorus").Color);
        ContentLists.Edit("New color", chorus, () => chorus.Color = Red, () => chorus.Color = old);
        ContentLists.Move("Move", chorus, 0);
        ContentLists.Add("New group", new SlideGroup { Name = "Added", Color = Blue });
        for (int i = 0; i < 3; i++) UndoStack.Edit.Undo();
        for (int i = 0; i < 3; i++) UndoStack.Edit.Redo();
        Restart();
        Assert.AreEqual("Chorus", GroupCatalog.All[0].Name);
        Assert.AreEqual("Added", GroupCatalog.All[^1].Name);
        Assert.AreEqual(Red, Read(song).Slides[0].GroupColor);
    }
}
