using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace ChurchPresenter.Tests;

/// <summary>A library in its own temp folder, with real SQLite and real files. It can be stopped at any step and opened again.</summary>
sealed class TestLibrary : IDisposable
{
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
    public LibraryPaths Paths { get; }
    public LibraryStore Store { get; private set; }
    public MediaStore Media { get; private set; }
    /// <summary>The steps left before a stop; -1 for never.</summary>
    public int StopAfter { get; set; } = -1;
    bool _dead;
    public int Steps { get; private set; }
    public List<string> Log { get; } = [];
    /// <summary>What each cue must play, by cue id. The checks compare it with the bytes on the disk.</summary>
    public Dictionary<Guid, string> Content { get; } = [];

    public TestLibrary() { Paths = new(Path.Combine(Folder, "library")); Open(); }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Store), nameof(Media))]
    public void Open()
    {
        Store = new LibraryStore(Paths) { Step = Count };
        Media = new MediaStore(Store, new Files(this));
    }

    /// <summary>What the app does at each start.</summary>
    public void Restart()
    {
        StopAfter = -1;
        _dead = false;
        Store.Dispose();
        Open();
        Media.CleanIncoming();
        Media.Find();
        Media.Organize();
    }

    void Count(string step)
    {
        Steps++;
        Log.Add(step);
        if (StopAfter == 0) _dead = true;
        if (_dead) throw new SimulatedCrash(); // Until Restart: a killed app runs no cleanup code either.
        if (StopAfter > 0) StopAfter--;
    }

    /// <summary>A file outside the library, as on a USB stick.</summary>
    public string Source(string name, string content)
    {
        var file = Path.Combine(Folder, "usb", name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        return file;
    }

    public Guid AddFolder(string name, FolderKind kind = FolderKind.Media)
    {
        var f = new StoredFolder { Id = Guid.CreateVersion7(), Name = name, Kind = kind };
        Store.Write(db => { db.Folders.Add(f); });
        return f.Id;
    }

    public List<StoredCue> Cues() => Store.Read(db => db.Cues.Include(c => c.File).OrderBy(c => c.Order).ThenBy(c => c.CreatedAt).ToList());
    public StoredCue Cue(string name) => Cues().Single(c => c.Name == name && c.DeletedAt == null);

    /// <summary>Paths of every file under Media, Trash and Incoming, relative to the library.</summary>
    public List<string> Disk() => new[] { "Media", "Trash", "Incoming" }.Select(d => Path.Combine(Paths.Root, d)).Where(Directory.Exists)
        .SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories)).Select(f => Path.GetRelativePath(Paths.Root, f)).Order().ToList();

    /// <summary>The media invariants of the design, checked from the disk and not through the media store.</summary>
    public void CheckMedia(params string[] strangers)
    {
        var cues = Cues();
        var rows = Store.Read(db => db.Files.Include(f => f.Cues).ToList());
        foreach (var c in cues.Where(c => c.FileId is not null))
        {
            var full = Path.Combine(Paths.Root, c.File!.Path);
            Assert.IsTrue(File.Exists(full), $"{c.Name}: no file at {c.File.Path}");
            Assert.AreEqual(Content[c.Id], File.ReadAllText(full), $"{c.Name} plays another file");
        }
        foreach (var r in rows)
        {
            Assert.IsNotEmpty(r.Cues, $"{r.Path} has no cue and is still here");
            var live = r.Cues.Any(c => c.DeletedAt is null);
            Assert.StartsWith(live ? @"Media\" : @"Trash\", r.Path);
        }
        var names = cues.Where(c => c.DeletedAt is null).Select(c => c.Name.ToUpperInvariant()).ToList();
        Assert.HasCount(names.Count, names.Distinct(), "two cues have one name");
        CollectionAssert.AreEqual(rows.Select(r => r.Path).Concat(strangers).Order(StringComparer.OrdinalIgnoreCase).ToList(), Disk().Order(StringComparer.OrdinalIgnoreCase).ToList(),
            "the files on the disk are not the files of the library");
        Assert.IsTrue(LibraryStore.IsHealthy(Paths.Database));
    }

    public void Dispose()
    {
        Store.Dispose();
        foreach (var f in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(Folder, true);
    }

    sealed class Files(TestLibrary library) : MediaFiles
    {
        public override void Move(string from, string to) { library.Count("before move"); base.Move(from, to); library.Count("after move"); }
        public override void Delete(string file) { library.Count("before delete"); base.Delete(file); library.Count("after delete"); }
        public override (string, long) Copy(string from, string to, IProgress<double>? p, CancellationToken c)
        {
            library.Count("before copy");
            var done = base.Copy(from, to, p, c);
            library.Count("after copy");
            return done;
        }
    }
}

/// <summary>The app stops here, as if someone ended it in Task Manager.</summary>
sealed class SimulatedCrash : Exception;
