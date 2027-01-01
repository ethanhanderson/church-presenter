using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.Win32;

namespace ChurchPresenter.Tests;

/// <summary>The fonts that a library keeps. The fonts here are made by the test, and none gets into Windows.</summary>
[TestClass, DoNotParallelize]
public sealed class FontTests
{
    string _root = "";
    string At(string name) => Path.Combine(_root, name);
    string Write(string name, byte[] data) { File.WriteAllBytes(At(name), data); return At(name); }

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    FontStore Shelf() => new(new LibraryPaths(At("library")));

    // ---- The file ----

    [TestMethod]
    public void AFontSaysItsNameAndWhatIsAllowed()
    {
        var bold = Write("any.bin", FontMaker.Make("Cptest Serif", "Bold", revision: 2.5, weight: 700));
        Assert.AreEqual(new FontFile(".ttf", "Cptest Serif Bold", 2.5, true), FontFile.Read(bold));
        // Windows agrees, so the other tests are about real fonts.
        CollectionAssert.AreEqual(new[] { "Cptest Serif" }, SystemFonts.FamiliesIn(bold).ToArray());
        CollectionAssert.Contains(SystemFonts.FamiliesIn(Write("light.ttf", FontMaker.Make("Cptest Serif", "Light", weight: 300))).ToArray(), "Cptest Serif");

        // Only a mark without any limit allows a copy.
        foreach (var (mark, may) in new (int?, bool)[] { (0, true), (0x100, true), (2, false), (4, false), (8, false), (0x200, false), (0xC, false), (null, false) })
            Assert.AreEqual(may, FontFile.Read(Write("marked.ttf", FontMaker.Make("Cptest", mark: mark)))!.MayCopy, $"{mark}");

        var both = FontFile.Read(Write("two.ttc", FontMaker.Collect(FontMaker.Make("Cptest One"), FontMaker.Make("Cptest Two", revision: 3))))!;
        Assert.AreEqual(new FontFile(".ttc", "Cptest One Regular & Cptest Two Regular", 3, true), both);
        Assert.HasCount(2, SystemFonts.FamiliesIn(At("two.ttc")));
        Assert.IsFalse(FontFile.Read(Write("mixed.ttc", FontMaker.Collect(FontMaker.Make("Cptest One"), FontMaker.Make("Cptest Two", mark: 8))))!.MayCopy, "one font in it may not be copied");
    }

    [TestMethod]
    public void AFileThatIsNoWholeFontIsNone()
    {
        var good = FontMaker.Make("Cptest");
        foreach (var bytes in new[] { [], "These are words, and not a font."u8.ToArray(), good[..11], good[..60], good[..^40], FontMaker.Collect(good)[..30] })
            Assert.IsNull(FontFile.Read(Write("bad.ttf", bytes)), $"{bytes.Length} bytes");
        // Any byte of the head can be wrong. The reader must neither throw nor wait.
        var random = new Random(7);
        for (int i = 0; i < 2000; i++)
        {
            var bad = good.ToArray();
            for (int n = 0; n < 4; n++) bad[random.Next(n < 2 ? 200 : bad.Length)] = (byte)random.Next(256);
            FontFile.Read(Write("bad.ttf", bad));
        }
    }

    // ---- The folder ----

    [TestMethod]
    public void AFontIsThereOnceAndGoesAWhileAfterItsLastUse()
    {
        var shelf = Shelf();
        Assert.IsEmpty(shelf.All());
        var one = shelf.Add(Write("a.ttf", FontMaker.Make("Cptest")))!;
        Assert.AreEqual(one.Sha256, shelf.Add(Write("b.otf", FontMaker.Make("Cptest")))!.Sha256);
        Assert.IsNotNull(shelf.Add(Write("c.ttf", FontMaker.Make("Cptest", "Bold"))));
        Assert.IsNull(shelf.Add(Write("d.ttf", FontMaker.Make("Cptest Paid", mark: 4))));
        Assert.IsNull(shelf.Add(Write("e.ttf", "words"u8.ToArray())));
        File.WriteAllText(Path.Combine(shelf.Folder, "readme.txt"), "");
        File.WriteAllBytes(Path.Combine(shelf.Folder, new string('a', 64) + ".ttf"), FontMaker.Make("Cptest Other")); // Its name is not its content.
        Assert.HasCount(2, Shelf().All());
        Assert.IsEmpty(Directory.GetFiles(Path.Combine(At("library"), "Incoming")), "nothing is left beside them");

        void Age(StoredFont f, int days) => File.SetLastWriteTimeUtc(f.File, DateTime.UtcNow.AddDays(-days));
        var (regular, bold) = (shelf.All().Single(f => f.Facts.Name.EndsWith("Regular")), shelf.All().Single(f => f.Facts.Name.EndsWith("Bold")));
        Age(regular, 40); Age(bold, 20);
        shelf.Tidy(shelf.All(), f => f.Sha256 == regular.Sha256, TimeSpan.FromDays(30));
        Assert.HasCount(2, shelf.All(), "one is in use, and the other one was until 20 days ago");
        Assert.IsTrue(shelf.All().Single(f => f.Sha256 == regular.Sha256).UsedAt > DateTime.UtcNow.AddHours(-1));
        Age(bold, 31);
        shelf.Tidy(shelf.All(), f => f.Sha256 == regular.Sha256, TimeSpan.FromDays(30));
        Assert.AreEqual(regular.Sha256, shelf.All().Single().Sha256);
    }

    // ---- The library ----

    async Task Open(string library, params string[] docs)
    {
        AppLibrary.Close();
        Editor.Forget();
        (AgentAccess.CanEdit, AgentAccess.CanGoLive) = (true, false);
        AppLibrary.Open(new LibraryPaths(At(library)), samples: false);
        Assert.AreEqual("", AppLibrary.Problem);
        if (docs.Length > 0) await AgentCommands.Run(new("apply", [], new() { ["force"] = "true" }, docs.Select((d, i) => ($"input[{i}]", d)).ToArray()));
        Assert.IsTrue(AppLibrary.SaveNow());
        await LibraryFonts.LookAsync();
    }

    static string Words(string name, string font) => $$$"""{"kind":"presentation","name":"{{{name}}}","content":{"Kind":"Presentation","Slides":[{"Group":"Slides","Text":"Amen","Objects":[{"Kind":"Text","IsSlideText":true,"X":100,"Y":100,"W":900,"H":300,"FontFamily":"{{{font}}}"}]}]}}""";

    [TestMethod]
    public async Task TheLibraryKnowsWhereItsFontsAre()
    {
        if (!SystemFonts.Find("Georgia").IsHere) Assert.Inconclusive("This PC does not have the font.");
        await Open("library", Words("One", "Cptest Serif"), Words("Two", "Georgia"), Words("Three", "Segoe UI Black"));
        CollectionAssert.AreEqual(new[] { "Cptest Serif", "Georgia" }, LibraryFonts.All.Select(f => f.Family).ToArray(), "each PC has the font of the Windows interface");
        Assert.AreEqual(FontPlace.Missing, LibraryFonts.Find("cptest serif")!.Place);
        var georgia = LibraryFonts.Find("Georgia")!;
        Assert.AreEqual((FontPlace.Here, FontLimit.OfWindows, 0), (georgia.Place, georgia.Limit, georgia.Files.Count), "a font of Windows is never copied");
        Assert.Contains("The font Cptest Serif is not on this PC", SetupChecks.Find().Select(p => p.Text));

        // A package or a copy of the folder brought the files.
        LibraryFonts.Store!.Add(Write("r.ttf", FontMaker.Make("Cptest Serif")));
        LibraryFonts.Store.Add(Write("b.ttf", FontMaker.Make("Cptest Serif", "Bold", weight: 700)));
        await LibraryFonts.LookAsync();
        Assert.AreEqual((FontPlace.Stored, 2), (LibraryFonts.Gone.Single().Place, LibraryFonts.Gone.Single().Files.Count));

        // A start reads the same from the disk.
        await Open("library");
        Assert.AreEqual((FontPlace.Stored, 2), (LibraryFonts.Gone.Single().Place, LibraryFonts.Gone.Single().Files.Count));

        // Nothing asks for the font of a deleted item, but its font stays as long as the item can come back.
        foreach (var f in LibraryFonts.Store!.All()) File.SetLastWriteTimeUtc(f.File, DateTime.UtcNow.AddDays(-60));
        await AgentCommands.Run(new("delete", ["presentation", "One"], new(), []));
        Assert.IsTrue(AppLibrary.SaveNow());
        await Open("library");
        Assert.IsEmpty(LibraryFonts.Gone);
        Assert.HasCount(2, LibraryFonts.Store!.All());
        foreach (var f in LibraryFonts.Store.All()) File.SetLastWriteTimeUtc(f.File, DateTime.UtcNow.AddDays(-60));
        AppLibrary.Purge(AppLibrary.RecentlyDeleted());
        await Open("library");
        Assert.IsEmpty(LibraryFonts.Store!.All());
    }

    [TestMethod]
    public void TheNamesOfFontsComeFromTheStoredText() =>
        CollectionAssert.AreEqual(new[] { "A \"b\" é", "Cptest" }, LibraryFonts.NamesIn("""{"FontFamily":"Cptest","Text":"FontFamily","x":[{"FontFamily":"A \"b\" \u00e9"},{"FontFamily":"cptest"},{"FontFamily":""},{"FontFamily":"Segoe UI"}]}"""));

    // ---- Install ----

    [TestMethod]
    public void AnInstallChangesNothingThatIsThere()
    {
        var shelf = Shelf();
        var fonts = new[] { shelf.Add(Write("r.ttf", FontMaker.Make("Cptest: Serif")))!, shelf.Add(Write("b.ttf", FontMaker.Make("Cptest: Serif", "Bold", weight: 700)))! };
        var name = $@"Software\ChurchPresenter tests {Guid.NewGuid():N}";
        using var key = Registry.CurrentUser.CreateSubKey(name, true);
        try
        {
            Directory.CreateDirectory(At("fonts"));
            File.WriteAllText(At(@"fonts\Cptest- Serif Bold.ttf"), "the font of somebody");
            key.SetValue("Cptest: Serif Regular (TrueType)", @"C:\other.ttf");
            for (int i = 0; i < 2; i++) // The second time everything is there already.
            {
                SystemFonts.Install(fonts, At("fonts"), name, load: false);
                Assert.AreEqual("the font of somebody", File.ReadAllText(At(@"fonts\Cptest- Serif Bold.ttf")));
                Assert.AreEqual(@"C:\other.ttf", key.GetValue("Cptest: Serif Regular (TrueType)"));
                Assert.AreEqual(At(@"fonts\Cptest- Serif Regular.ttf"), key.GetValue("Cptest: Serif Regular 2 (TrueType)"));
                Assert.AreEqual(At(@"fonts\Cptest- Serif Bold 2.ttf"), key.GetValue("Cptest: Serif Bold (TrueType)"));
                Assert.HasCount(3, Directory.GetFiles(At("fonts")));
                Assert.AreEqual(3, key.ValueCount);
            }
            // The second font cannot come, so the first one goes again.
            File.Delete(fonts[1].File);
            Assert.ThrowsExactly<FileNotFoundException>(() => SystemFonts.Install(fonts, At("none"), name + @"\none", load: false));
            Assert.IsEmpty(Directory.GetFiles(At("none")));
            using var none = Registry.CurrentUser.OpenSubKey(name + @"\none");
            Assert.AreEqual(0, none!.ValueCount);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(name); }
    }

    [TestMethod]
    public void OfTwoVersionsOfAFontTheNewerOneGetsInstalled()
    {
        var shelf = Shelf();
        foreach (var r in new[] { 1.5, 2.25, 2 }) shelf.Add(Write($"{r}.ttf", FontMaker.Make("Cptest", revision: r)));
        Assert.AreEqual(2.25, LibraryFonts.Newest(shelf.All()).Single().Facts.Revision);
    }
}
