using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Tests;

[TestClass]
public class MediaStoreTests
{
    static Guid Add(TestLibrary l, string file, string content, Guid? folder = null, string? name = null)
    {
        var cue = l.Media.Import(l.Source(file, content), folder, name);
        l.Content[cue.Id] = content;
        return cue.Id;
    }

    static string At(TestLibrary l, string name) => l.Cue(name).File!.Path;

    [TestMethod]
    public void FilesFollowTheLibrary()
    {
        using var l = new TestLibrary();
        var loops = l.AddFolder("Backgrounds");
        var id = Add(l, "clip.mp4", "one", loops, "Blue loop");
        Assert.AreEqual(@"Media\Media\Backgrounds\Blue loop.mp4", At(l, "Blue loop"));
        l.Media.Update(id, c => c.Name = "Red: loop?");
        Assert.AreEqual(@"Media\Media\Backgrounds\Red- loop-.mp4", At(l, "Red: loop?"));
        l.Media.Update(id, c => { c.Name = "Red"; c.FolderId = null; });
        Assert.AreEqual(@"Media\Media\Unfiled\Red.mp4", At(l, "Red"));
        Assert.IsFalse(Directory.Exists(Path.Combine(l.Paths.Root, @"Media\Media\Backgrounds")), "the empty folder stayed");
        l.Store.Write(db => db.Folders.Single().Name = "Loops");
        l.Media.Update(id, c => c.FolderId = loops);
        Assert.AreEqual(@"Media\Media\Loops\Red.mp4", At(l, "Red"));
        // Only the letter case changes: Windows sees the same name, the library must still follow.
        l.Media.Update(id, c => c.Name = "RED");
        Assert.Contains(@"Media\Media\Loops\RED.mp4", l.Disk());
        l.CheckMedia();
    }

    [TestMethod]
    public void MissingFilesComeFromAnotherFolder()
    {
        using var l = new TestLibrary();
        var a = Add(l, "a.mp4", "first");
        Add(l, "b.jpg", "second");
        Add(l, "c.mp4", "third");
        foreach (var name in new[] { "a", "b", "c" }) File.Delete(l.Paths.Full(At(l, name)));
        foreach (var f in Directory.GetFiles(Path.Combine(l.Folder, "usb"))) File.Delete(f);
        // Another name, another folder, no extension; and a file with the right name and the right length but other content.
        l.Source(@"old disk\x\renamed", "first");
        l.Source(@"old disk\b.jpg", "sEcond");
        var from = Path.Combine(l.Folder, "usb");
        Assert.AreEqual(1, l.Media.FindIn(from));
        Assert.AreEqual(@"Media\Media\Unfiled\a.mp4", At(l, "a"));
        Assert.AreEqual("first", File.ReadAllText(l.Paths.Full(At(l, "a"))));
        Assert.HasCount(2, l.Media.Missing());
        Assert.IsTrue(File.Exists(Path.Combine(from, @"old disk\x\renamed")), "the folder stays as it is");
        Assert.HasCount(1, l.Disk());
        Assert.AreEqual(0, l.Media.FindIn(from));
        l.Source("b.jpg", "second");
        l.Source("c.mp4", "third");
        Assert.AreEqual(2, l.Media.FindIn(from));
        l.CheckMedia();
    }

    [TestMethod]
    public void AFileWithTheNameOfAMissingOneIsOnlyOffered()
    {
        using var l = new TestLibrary();
        var a = Add(l, "a.mp4", "first");
        Add(l, "b.jpg", "second");
        foreach (var name in new[] { "a", "b" }) File.Delete(l.Paths.Full(At(l, name)));
        var from = Path.Combine(l.Folder, "usb");
        foreach (var f in Directory.GetFiles(from)) File.Delete(f);
        File.SetLastWriteTimeUtc(l.Source(@"old\A.mov", "an older cut"), DateTime.UtcNow.AddDays(-9));
        var newest = l.Source(@"new\a.mp4", "a newer cut");
        l.Source("a.txt", "no video");
        l.Source("a.jpg", "another type");
        l.Source("b.jpg", "second");
        var named = new List<NameMatch>();
        Assert.AreEqual(1, l.Media.FindIn(from, others: named), "b has the same content");
        var match = named.Single();
        Assert.AreEqual((a, newest), (match.Cue, match.File));
        Assert.HasCount(1, l.Media.Missing(), "nothing is taken without a yes");
        l.Media.Relink(match.Cue, match.File);
        Assert.IsEmpty(l.Media.Missing());
        Assert.AreEqual("a newer cut", File.ReadAllText(l.Paths.Full(At(l, "a"))));
    }

    [TestMethod]
    public void DeleteRestoreAndPurge()
    {
        using var l = new TestLibrary();
        var a = Add(l, "a.mp4", "a");
        var b = Add(l, "b.wav", "b");
        l.Media.Delete(a);
        Assert.AreEqual(@"Trash\a.mp4", l.Cues().Single(c => c.Id == a).File!.Path);
        l.CheckMedia();
        l.Media.Purge([b]); // b is not deleted, so a purge must leave it.
        Assert.HasCount(2, l.Cues());
        l.Media.Restore(a);
        Assert.AreEqual(@"Media\Media\Unfiled\a.mp4", At(l, "a"));
        l.Media.Delete(a);
        Assert.AreEqual(1, l.Media.Purge([a]).Deleted);
        CollectionAssert.AreEqual(new[] { @"Media\Audio\Unfiled\b.wav" }, l.Disk());
        Assert.IsEmpty(l.Media.Restore(a), "a purged cue came back");
        l.CheckMedia();
    }

    [TestMethod]
    public void OneFileForTwoCues()
    {
        using var l = new TestLibrary();
        var a = Add(l, "a.mp4", "same");
        var b = Add(l, "other name.mp4", "same");
        var c = l.Media.Duplicate(a).Id;
        l.Content[c] = "same";
        Assert.HasCount(1, l.Disk());
        l.Media.Delete(a, b);
        l.Media.Purge([a, b]);
        Assert.AreEqual(@"Media\Media\Unfiled\a copy.mp4", At(l, "a copy"), "the last cue lost its file");
        l.CheckMedia();
        // The same content again while its only cue is in the trash: the file comes back out for the new cue.
        l.Media.Delete(c);
        Add(l, "again.mp4", "same");
        Assert.AreEqual(@"Media\Media\Unfiled\again.mp4", At(l, "again"));
        l.CheckMedia();
    }

    [TestMethod]
    public void NamesNeverClash()
    {
        using var l = new TestLibrary();
        Add(l, "x.mp4", "1", name: "Loop");
        Add(l, "x.mp4", "2", name: "loop");
        Add(l, "x.mp4", "3", name: "a:b");
        Add(l, "x.mp4", "4", name: "a?b");
        Assert.AreEqual(@"Media\Media\Unfiled\a-b (2).mp4", At(l, "a?b"));
        Assert.AreEqual(@"Media\Media\Unfiled\loop 2.mp4", At(l, "loop 2"));
        Assert.AreEqual(new OrganizeResult(0, 0, 0), l.Media.Organize(), "a second pass changed something");
        foreach (var bad in new[] { "CON", "nul.x", "..", "  ", "a/b\\c", new string('x', 400), "dots...", "é\u0301", "50%" }) Add(l, "y.jpg", bad, name: bad);
        l.CheckMedia();
    }

    [TestMethod]
    public void AFileInTheWayStays()
    {
        using var l = new TestLibrary();
        var mine = Path.Combine(l.Paths.Root, @"Media\Media\Unfiled\clip.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
        File.WriteAllText(mine, "the user put this here");
        Add(l, "clip.mp4", "imported");
        Assert.AreEqual(@"Media\Media\Unfiled\clip (2).mp4", At(l, "clip"));
        Assert.AreEqual("the user put this here", File.ReadAllText(mine));
        CollectionAssert.AreEqual(new[] { @"Media\Media\Unfiled\clip.mp4" }, l.Media.Unknown().ToList());
        l.Restart();
        l.CheckMedia(@"Media\Media\Unfiled\clip.mp4");
    }

    [TestMethod]
    public void AnOpenFileWaits()
    {
        using var l = new TestLibrary();
        var id = Add(l, "clip.mp4", "playing");
        using (new FileStream(Path.Combine(l.Paths.Root, At(l, "clip")), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            l.Media.Update(id, c => c.Name = "renamed");
            Assert.AreEqual(1, l.Media.Organize().Waiting);
            Assert.IsEmpty(l.Media.Missing(), "a file that waits is not missing");
        }
        Assert.AreEqual(1, l.Media.Organize().Moved);
        Assert.AreEqual(@"Media\Media\Unfiled\renamed.mp4", At(l, "renamed"));
        using (new FileStream(Path.Combine(l.Paths.Root, At(l, "renamed")), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            l.Media.Delete(id);
            l.Media.Purge([id]);
        }
        l.Restart();
        Assert.IsEmpty(l.Disk());
    }

    [TestMethod]
    public void MissingFilesAreFoundOrRelinked()
    {
        using var l = new TestLibrary();
        var a = Add(l, "a.mp4", "aaa");
        var twin = l.Media.Duplicate(a).Id;
        l.Content[twin] = "aaa";
        var b = Add(l, "b.mp4", "bbb");
        // Someone renames one file and deletes the other in File Explorer.
        File.Move(Path.Combine(l.Paths.Root, At(l, "a")), Path.Combine(l.Paths.Root, @"Media\moved by hand.mp4"));
        File.Delete(Path.Combine(l.Paths.Root, At(l, "b")));
        Assert.HasCount(2, l.Media.Missing());
        l.Restart();
        Assert.HasCount(1, l.Media.Missing());
        Assert.AreEqual(@"Media\Media\Unfiled\a.mp4", At(l, "a"));
        l.Media.Relink(b, l.Source("new b.mp4", "ccc"));
        l.Content[b] = "ccc";
        l.CheckMedia();
        // A missing file that two cues share is mended for both at once, also with the very same content.
        File.Delete(Path.Combine(l.Paths.Root, At(l, "a")));
        l.Media.Relink(twin, l.Source("a.mp4", "aaa"));
        l.CheckMedia();
        Assert.ThrowsExactly<InvalidDataException>(() => l.Media.Relink(b, l.Source("song.wav", "audio")));
        l.CheckMedia();
    }

    /// <summary>Replacing a file that is there changes one cue only, and the old file can come back.</summary>
    [TestMethod]
    public void AReplacedFileCanComeBack()
    {
        using var l = new TestLibrary();
        var a = Add(l, "a.mp4", "aaa");
        var twin = l.Media.Duplicate(a).Id;
        l.Content[twin] = "aaa";
        l.Media.Update(a, c => (c.StartSeconds, c.EndSeconds) = (2, 9));

        l.Media.Relink(a, l.Source("new.mp4", "bbb"), _ => new(5));
        l.Content[a] = "bbb";
        l.CheckMedia();
        var now = l.Cues().Single(c => c.Id == a);
        Assert.AreEqual((0d, 0d), (now.StartSeconds, now.EndSeconds), "the part is longer than the new file");
        Assert.HasCount(2, l.Cues(), "the twin still plays the old file, so it needs no copy");

        l.Media.Relink(a, l.Source("same.mp4", "bbb"));
        Assert.HasCount(2, l.Cues(), "the same content changes nothing");

        l.Media.Relink(twin, l.Source("other.mp4", "ccc"));
        l.Content[twin] = "ccc";
        var before = l.Cues().Single(c => c.DeletedAt is not null);
        l.Content[before.Id] = "aaa";
        l.CheckMedia();
        Assert.AreEqual("a copy 2", l.Media.Restore(before.Id).Single().Name);
        l.CheckMedia();
    }

    static string Plays(TestLibrary l, Guid cue)
    {
        var file = Path.Combine(l.Paths.Root, l.Cues().Single(c => c.Id == cue).File!.Path);
        return File.Exists(file) ? File.ReadAllText(file) : "(missing)";
    }

    /// <summary>
    /// A backup names the places of its time. When another file has such a place now, a cue must not play that file, and a purge
    /// must not delete it.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARestoreGivesEachCueItsOwnFile(bool stopped)
    {
        using var l = new TestLibrary();
        var a = l.Media.Import(l.Source("a.mp4", "AAA"), null, "Loop").Id;
        var b = l.Media.Import(l.Source("b.mp4", "BBB"), null, "Other").Id;
        var gone = l.Media.Import(l.Source("d.mp4", "DDD"), null, "Gone").Id;
        (l.Content[a], l.Content[b]) = ("AAA", "BBB");
        var backup = l.Store.Backup();
        l.Media.Update(a, c => c.Name = "Old loop");
        l.Media.Update(b, c => c.Name = "Loop");
        l.Media.Update(a, c => c.Name = "Other"); // Now the two have swapped places.
        l.Media.Delete(gone);
        l.Media.Purge([gone]);
        var late = l.Media.Import(l.Source("c.mp4", "CCC"), null, "Gone").Id; // A file that the backup does not know, in a place that it knows.
        var before = l.Store.Read(db => db.Files.ToDictionary(f => f.Id, f => f.Path));

        l.Store.Restore(backup);
        if (stopped) l.Restart(); // The app stops before it checks the files. The next start does it.
        else { l.Media.Find(before); l.Media.Organize(); }

        Assert.AreEqual("AAA", Plays(l, a));
        Assert.AreEqual("BBB", Plays(l, b));
        Assert.AreEqual("(missing)", Plays(l, gone));
        Assert.HasCount(1, l.Media.Missing());
        var stranger = l.Media.Unknown().Single();
        Assert.AreEqual("CCC", File.ReadAllText(Path.Combine(l.Paths.Root, stranger)));
        l.Media.Delete(gone);
        l.Media.Purge([gone]);
        Assert.IsTrue(File.Exists(Path.Combine(l.Paths.Root, stranger)), "the purge deleted a file that is not the cue's");
        l.CheckMedia(stranger);
        Assert.AreNotEqual(late, gone);
    }

    /// <summary>Someone changed the library's file in place, and has a copy of the first version. The copy may not go as "stored twice".</summary>
    [TestMethod]
    public void AChangedFileDoesNotCountAsStored()
    {
        using var l = new TestLibrary();
        var id = l.Media.Import(l.Source("clip.mp4", "FIRST VERSION"), null, "clip").Id;
        var at = Path.Combine(l.Paths.Root, l.Cue("clip").File!.Path);
        File.Copy(at, Path.Combine(Path.GetDirectoryName(at)!, "clip original.mp4"));
        File.WriteAllText(at, "changed in place");
        l.Media.Adopt(l.Media.Unknown().Single(), null);
        Assert.AreEqual("FIRST VERSION", Plays(l, id));
        Assert.AreEqual("changed in place", File.ReadAllText(at), "a file that the library does not know stays");
    }

    /// <summary>The user empties Recently deleted while an import of the same content runs.</summary>
    [TestMethod]
    public void ACleanupWaitsForAnImport()
    {
        using var l = new TestLibrary();
        var files = new AtDelete();
        var media = new MediaStore(l.Store, files);
        var a = media.Import(l.Source("a.mp4", "AAA"), null, "A").Id;
        media.Delete(a);
        Task<StoredCue>? import = null;
        files.Then = () =>
        {
            import = Task.Run(() => media.Import(l.Source("again.mp4", "AAA"), null, "Again"));
            Thread.Sleep(300); // Time for the import to add its cue, if nothing holds it back.
        };
        media.Purge([a]);
        Assert.AreEqual("AAA", Plays(l, import!.Result.Id));
    }

    sealed class AtDelete : MediaFiles
    {
        public Action? Then { get; set; }
        public override void Delete(string file) { var then = Then; Then = null; then?.Invoke(); base.Delete(file); }
    }

    [TestMethod]
    public void AnImportIntoADeletedFolderKeepsTheFile()
    {
        using var l = new TestLibrary();
        var folder = l.AddFolder("Loops");
        l.Store.Write(db => { db.Folders.Remove(db.Folders.Single(f => f.Id == folder)); });
        var cue = l.Media.Import(l.Source("a.mp4", "AAA"), folder);
        Assert.IsNull(cue.FolderId);
        Assert.AreEqual("AAA", Plays(l, cue.Id));
    }

    [TestMethod]
    public void ALibraryCanBeAtTheRootOfADrive() => Assert.AreEqual(@"D:\Media\x.mp4", new LibraryPaths(@"D:\").Full(@"Media\x.mp4"));

    [TestMethod]
    public void ABadImportAddsNothing()
    {
        using var l = new TestLibrary();
        Assert.ThrowsExactly<InvalidDataException>(() => l.Media.Import(l.Source("notes.txt", "x"), null));
        Assert.ThrowsExactly<InvalidDataException>(() => l.Media.Import(l.Source("empty.mp4", ""), null));
        Assert.ThrowsExactly<FileNotFoundException>(() => l.Media.Import(Path.Combine(l.Folder, "gone.mp4"), null));
        Assert.ThrowsExactly<InvalidOperationException>(() => l.Media.Import(l.Source("a.mp4", "x"), null, probe: _ => throw new InvalidOperationException()));
        Assert.ThrowsExactly<DbUpdateException>(() => l.Media.Import(l.Source("a.mp4", "x"), null, setUp: c => c.FileId = Guid.NewGuid()), "a row that the database refuses");
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => l.Media.Import(l.Source("a.mp4", "x"), null, cancel: stop.Token));
        Assert.IsEmpty(l.Disk());
        Assert.IsEmpty(l.Cues());
    }

    /// <summary>
    /// A file that someone put in the library folder: a new one, and one that the library has already. A stop at any step
    /// loses neither, and doing it again finishes the work.
    /// </summary>
    [TestMethod]
    public void ADroppedInFileIsAdopted()
    {
        for (int at = 0; ; at++)
        {
            using var l = new TestLibrary();
            var first = l.Media.Import(l.Source("a.png", "one"), null);
            l.Content[first.Id] = "one";
            var folder = Path.Combine(l.Paths.Root, "Media", "Mine");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "new.png"), "two");
            File.WriteAllText(Path.Combine(folder, "copy of a.png"), "one");
            l.StopAfter = at;
            bool stopped = false;
            try { foreach (var u in l.Media.Unknown()) l.Media.Adopt(u, null); } catch (SimulatedCrash) { stopped = true; }
            if (stopped)
            {
                l.Restart();
                var all = l.Disk().Select(f => File.ReadAllText(Path.Combine(l.Paths.Root, f))).ToHashSet();
                Assert.IsTrue(all.SetEquals(["one", "two"]), $"stop {at}: the disk has {string.Join(", ", all)}");
                foreach (var u in l.Media.Unknown()) l.Media.Adopt(u, null);
            }
            Assert.IsEmpty(l.Media.Unknown(), $"stop {at}");
            foreach (var c in l.Cues()) l.Content[c.Id] = c.Name.StartsWith("new", StringComparison.Ordinal) ? "two" : "one";
            l.CheckMedia();
            Assert.HasCount(2, l.Disk());
            if (!stopped) { Assert.IsGreaterThan(5, at); break; }
        }
    }

    [TestMethod]
    public void AReadOnlyFileCanBeDeleted()
    {
        using var l = new TestLibrary();
        var id = Add(l, "a.jpg", "a");
        File.SetAttributes(Path.Combine(l.Paths.Root, At(l, "a")), FileAttributes.ReadOnly);
        l.Media.Delete(id);
        l.Media.Purge([id]);
        Assert.IsEmpty(l.Disk());
    }

    [TestMethod]
    public void PathsStayInTheLibrary()
    {
        using var l = new TestLibrary();
        foreach (var bad in new[] { @"..\x", @"C:\Windows\x", @"Media\..\..\x", "" }) Assert.ThrowsExactly<InvalidDataException>(() => l.Paths.Full(bad));
    }

    // ---- Every stop point ----

    /// <summary>The operations the property tests combine. Each picks its cue by position, so it works in any state.</summary>
    static readonly (string Name, Action<TestLibrary, List<Guid>> Run)[] Operations =
    [
        ("import new", (l, _) => l.Media.Import(l.Source("clip.mp4", "new " + l.Cues().Count), null, "Clip")),
        ("import known", (l, _) => l.Media.Import(l.Source("twin.mp4", "A"), null, "Twin")),
        ("rename first to second", (l, c) => { if (c.Count > 1) l.Media.Update(c[0], x => x.Name = l.Cues().Single(y => y.Id == c[1]).Name.ToUpperInvariant() + "?"); }),
        ("swap folder", (l, c) => { if (c.Count > 0) l.Media.Update(c[0], x => x.FolderId = x.FolderId is null ? l.Store.Read(db => db.Folders.First().Id) : null); }),
        ("duplicate", (l, c) => { if (c.Count > 0) l.Media.Duplicate(c[0]); }),
        ("delete first", (l, c) => { if (c.Count > 0) l.Media.Delete(c[0]); }),
        ("delete all", (l, c) => l.Media.Delete(c)),
        ("restore all", (l, c) => l.Media.Restore(l.Cues().Select(x => x.Id).ToList())),
        ("purge", (l, c) => l.Media.Purge(l.Cues().Select(x => x.Id).ToList())),
        ("relink first", (l, c) => { if (c.Count > 0) l.Media.Relink(c[0], l.Source("fresh.mp4", "fresh")); }),
    ];

    const string Stranger = @"Media\Media\Unfiled\Clip.mp4";

    static TestLibrary Start()
    {
        var l = new TestLibrary();
        var folder = l.AddFolder("Loops");
        Directory.CreateDirectory(Path.Combine(l.Paths.Root, @"Media\Media\Unfiled"));
        File.WriteAllText(Path.Combine(l.Paths.Root, Stranger), "not from the library");
        Add(l, "a.mp4", "A", folder, "Loop");
        Add(l, "b.mp4", "B", null, "Loop?");
        l.Media.Delete(Add(l, "c.mp4", "C", null, "Old"));
        return l;
    }

    /// <summary>The state a user sees, without file paths: the cues and what each must play.</summary>
    static string See(TestLibrary l) => string.Join("\n", l.Cues().Select(c => $"{c.Name}|{c.FolderId}|{c.DeletedAt is null}|{c.File?.Sha256}").Order());

    static void Check(TestLibrary l)
    {
        l.Content.Clear();
        // Cues made here are not known by id beforehand, so the content comes from the source text that has the row's hash.
        var texts = new[] { "A", "B", "C", "fresh" }.Concat(Enumerable.Range(0, 40).Select(n => "new " + n)).ToDictionary(t => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t))));
        foreach (var c in l.Cues()) l.Content[c.Id] = texts[c.File!.Sha256];
        l.CheckMedia(Stranger);
        Assert.AreEqual("not from the library", File.ReadAllText(Path.Combine(l.Paths.Root, Stranger)));
        Assert.AreEqual(new OrganizeResult(0, 0, 0), l.Media.Organize(), "a second pass changed something");
    }

    static void Run(TestLibrary l, int op) => Operations[op].Run(l, l.Cues().Where(c => c.DeletedAt is null).Select(c => c.Id).ToList());

    public static IEnumerable<object[]> FirstOperations() => Operations.Select((o, i) => new object[] { i, o.Name });

    /// <summary>
    /// For each pair of operations, stops the app at each disk change and each commit of the second one, starts it again, and
    /// checks every media invariant. The user must see the state before the operation or after it, and nothing between.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(FirstOperations))]
    public void AStopAtAnyPointLosesNothing(int first, string name)
    {
        int stops = 0;
        for (int second = 0; second < Operations.Length; second++)
            for (int at = 0; ; at++)
            {
                using var l = Start();
                Run(l, first);
                var before = See(l);
                l.StopAfter = at;
                bool stopped = false;
                try { Run(l, second); } catch (SimulatedCrash) { stopped = true; }
                var trace = $"{name}, then {Operations[second].Name}, stop {at} of: {string.Join(", ", l.Log)}";
                if (!stopped) Check(l); // Before the restart, whose cleanup would hide a file that was left behind.
                l.Restart();
                var after = See(l);
                try { Check(l); } catch (Exception e) { throw new AssertFailedException(trace + "\n" + e.Message, e); }
                if (!stopped) break;
                stops++;
                if (after == before) continue;
                using var whole = Start();
                Run(whole, first);
                Run(whole, second);
                // The folder ids differ between two libraries; the rest must be the same.
                Assert.AreEqual(Blank(See(whole)), Blank(after), "half an operation: " + trace);
            }
        Assert.IsGreaterThan(40, stops);
        Console.WriteLine($"{stops} stops");
    }

    static string Blank(string s) => System.Text.RegularExpressions.Regex.Replace(s, "[0-9a-f]{8}-[0-9a-f-]{27}", "folder");

    /// <summary>Long random runs with random stops. The seed is in the message, so a failure can run again.</summary>
    [TestMethod]
    [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)] [DataRow(6)] [DataRow(7)] [DataRow(8)]
    public void LongRandomRuns(int seed)
    {
        var random = new Random(seed);
        using var l = Start();
        var trace = new List<string>();
        for (int i = 0; i < 30; i++)
        {
            int op = random.Next(Operations.Length);
            l.StopAfter = random.Next(3) == 0 ? random.Next(12) : -1;
            trace.Add($"{Operations[op].Name} (stop {l.StopAfter})");
            try { Run(l, op); l.StopAfter = -1; } catch (SimulatedCrash) { l.Restart(); }
            try { Check(l); } catch (Exception e) { throw new AssertFailedException($"seed {seed}: {string.Join(", ", trace)}\n{e.Message}", e); }
        }
    }
}
