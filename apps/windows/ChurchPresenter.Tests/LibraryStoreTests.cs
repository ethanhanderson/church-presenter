using ChurchPresenter.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Tests;

[TestClass]
public class LibraryStoreTests
{
    static StoredDocument Doc(string name) => new() { Id = Guid.CreateVersion7(), Kind = ContentKind.Prop, Name = name, Json = "{}", CreatedAt = DateTime.UtcNow, ModifiedAt = DateTime.UtcNow };
    static List<string> Names(LibraryStore s) => s.Read(db => db.Documents.OrderBy(d => d.Name).Select(d => d.Name).ToList());

    static void Damage(string file)
    {
        using var f = new FileStream(file, FileMode.Open, FileAccess.Write);
        for (long at = 0; at < f.Length; at += 512) { f.Position = at; f.Write(new byte[300]); }
    }

    /// <summary>A job that still runs after the end must not open the database again: a restore could then not replace the file.</summary>
    [TestMethod]
    public void AClosedStoreStaysClosed()
    {
        using var l = new TestLibrary();
        l.Store.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => l.Store.Read(db => db.Files.Count()));
        Assert.ThrowsExactly<ObjectDisposedException>(() => l.Store.Write(db => db.Files.Count()));
        File.Delete(l.Store.Paths.Database);
    }

    [TestMethod]
    public void ANewLibraryIsReadyAndKeepsItsContent()
    {
        using var l = new TestLibrary();
        Assert.IsTrue(l.Store.Report.Created);
        Assert.IsGreaterThanOrEqualTo(new Version(3, 50), Version.Parse(l.Store.EngineVersion));
        l.Store.Write(db => { db.Documents.Add(Doc("a")); });
        l.Restart();
        Assert.IsFalse(l.Store.Report.Created);
        CollectionAssert.AreEqual(new[] { "a" }, Names(l.Store));
    }

    [TestMethod]
    public void AFailedWriteChangesNothing()
    {
        using var l = new TestLibrary();
        var d = Doc("a");
        l.Store.Write(db => { db.Documents.Add(d); });
        Assert.ThrowsExactly<InvalidOperationException>(() => l.Store.Write(db =>
        {
            db.Documents.Add(Doc("b"));
            db.SaveChanges();
            throw new InvalidOperationException();
        }));
        CollectionAssert.AreEqual(new[] { "a" }, Names(l.Store));
        l.StopAfter = 0;
        Assert.ThrowsExactly<SimulatedCrash>(() => l.Store.Write(db => { db.Documents.Add(Doc("c")); }));
        l.Restart();
        CollectionAssert.AreEqual(new[] { "a" }, Names(l.Store));
    }

    [TestMethod]
    public void OneLibraryOpensOnce()
    {
        using var l = new TestLibrary();
        Assert.ThrowsExactly<LibraryInUseException>(() => new LibraryStore(l.Paths));
        l.Store.Dispose();
        l.Open();
    }

    [TestMethod]
    public void ADamagedLibraryComesBackFromItsBackup()
    {
        using var l = new TestLibrary();
        l.Store.Write(db => { db.Documents.Add(Doc("saved")); });
        l.Store.Backup();
        l.Store.Write(db => { db.Documents.Add(Doc("after")); });
        l.Store.Dispose();
        Damage(l.Paths.Database);
        l.Open();
        CollectionAssert.AreEqual(new[] { "saved" }, Names(l.Store));
        Assert.IsNotNull(l.Store.Report.RestoredFrom);
        Assert.IsTrue(File.Exists(Path.Combine(l.Store.Report.DamagedCopy!, "library.db")), "the damaged file must stay for a repair");
    }

    [TestMethod]
    public void ADamagedBackupIsPassedOver()
    {
        using var l = new TestLibrary();
        l.Store.Write(db => { db.Documents.Add(Doc("old")); });
        l.Store.Backup();
        l.Store.Write(db => { db.Documents.Add(Doc("new")); });
        Damage(l.Store.Backup());
        l.Store.Dispose();
        File.WriteAllText(l.Paths.Database, "this is not a database");
        l.Open();
        CollectionAssert.AreEqual(new[] { "old" }, Names(l.Store));
    }

    [TestMethod]
    public void ALostDatabaseComesBack()
    {
        using var l = new TestLibrary();
        l.Store.Write(db => { db.Documents.Add(Doc("saved")); });
        l.Store.Backup();
        l.Store.Dispose();
        File.Delete(l.Paths.Database);
        l.Open();
        CollectionAssert.AreEqual(new[] { "saved" }, Names(l.Store));
        Assert.IsNotNull(l.Store.Report.RestoredFrom);
    }

    [TestMethod]
    public void DamageWithNoBackupStartsANewLibraryAndSaysSo()
    {
        using var l = new TestLibrary();
        l.Store.Dispose();
        File.WriteAllText(l.Paths.Database, "this is not a database");
        l.Open();
        Assert.IsTrue(l.Store.Report.Created);
        Assert.IsNotNull(l.Store.Report.DamagedCopy);
    }

    [TestMethod]
    public void ANewerLibraryIsNotTouched()
    {
        using var l = new TestLibrary();
        l.Store.Dispose();
        using (var c = new SqliteConnection($"Data Source={l.Paths.Database};Pooling=False"))
        {
            c.Open();
            using var q = c.CreateCommand();
            q.CommandText = "insert into __EFMigrationsHistory values ('29990101000000_Future', '99.0.0')";
            q.ExecuteNonQuery();
        }
        var before = File.ReadAllBytes(l.Paths.Database);
        Assert.ThrowsExactly<LibraryTooNewException>(() => new LibraryStore(l.Paths));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(l.Paths.Database));
        Assert.IsFalse(Directory.Exists(l.Paths.Damaged));
        // The lock must be free again, or the next try reports the wrong problem.
        Assert.ThrowsExactly<LibraryTooNewException>(() => new LibraryStore(l.Paths));
    }

    [TestMethod]
    public void AKilledUpgradeRunsAgain()
    {
        using var l = new TestLibrary();
        l.Store.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(l.Paths.Database);
        using (var c = new SqliteConnection($"Data Source={l.Paths.Database};Pooling=False"))
        {
            c.Open();
            using var q = c.CreateCommand();
            // What EF Core leaves behind when the app is killed in the middle of Migrate.
            q.CommandText = "create table __EFMigrationsLock (Id integer primary key, Timestamp text not null); insert into __EFMigrationsLock values (1, '2026-01-01')";
            q.ExecuteNonQuery();
        }
        var open = Task.Run(l.Open);
        Assert.IsTrue(open.Wait(TimeSpan.FromSeconds(20)), "the old migration lock stopped the start");
        Assert.IsEmpty(Names(l.Store));
    }

    [TestMethod]
    public void RestoreCanBeUndone()
    {
        using var l = new TestLibrary();
        l.Store.Write(db => { db.Documents.Add(Doc("a")); });
        var backup = l.Store.Backup();
        l.Store.Write(db => { db.Documents.Add(Doc("b")); });
        l.Store.Restore(backup);
        CollectionAssert.AreEqual(new[] { "a" }, Names(l.Store));
        l.Store.Restore(l.Store.Backups()[0].File);
        CollectionAssert.AreEqual(new[] { "a", "b" }, Names(l.Store));
        for (int i = 0; i < 12; i++) l.Store.Backup();
        Assert.HasCount(10, l.Store.Backups());
        Assert.IsFalse(l.Store.BackupIfDue());
        var oldest = l.Store.Backups()[^1].File;
        l.Store.Restore(oldest); // The backup before the restore pushes this one out; the restore must still work.
        CollectionAssert.AreEqual(new[] { "a", "b" }, Names(l.Store));
    }

    /// <summary>A database file with nothing in it is no library, when there is a backup that has one.</summary>
    [TestMethod]
    public void AnEmptiedDatabaseComesBackFromItsBackup()
    {
        using var l = new TestLibrary();
        l.Store.Write(db => { db.Settings.Add(new() { Key = "show", Json = "1" }); });
        l.Store.Backup();
        l.Store.Dispose();
        File.WriteAllBytes(l.Paths.Database, []);
        l.Open();
        Assert.IsNotNull(l.Store.Report.RestoredFrom);
        Assert.AreEqual("1", l.Store.Read(db => db.Settings.Single().Json));
    }

    /// <summary>A backup of a newer version cannot be used. The library of now must be there again, and must still save.</summary>
    [TestMethod]
    public void AFailedRestoreLeavesTheLibrary()
    {
        using var l = new TestLibrary();
        l.Store.Write(db => { db.Database.ExecuteSqlRaw("INSERT INTO __EFMigrationsHistory VALUES ('99990101000000_Later', '99')"); });
        var backup = l.Store.Backup();
        l.Store.Write(db => { db.Database.ExecuteSqlRaw("DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '9999%'"); db.Settings.Add(new() { Key = "k", Json = "now" }); });
        Assert.ThrowsExactly<LibraryTooNewException>(() => l.Store.Restore(backup));
        Assert.AreEqual("now", l.Store.Read(db => db.Settings.Single().Json));
        l.Store.Write(db => { db.Settings.Single().Json = "after"; });
        l.Restart();
        Assert.AreEqual("after", l.Store.Read(db => db.Settings.Single().Json));
        Assert.IsEmpty(Directory.GetFiles(l.Paths.Root, "*.tmp*"));
    }

    [TestMethod]
    public void AWrongClockDoesNotStopTheBackups()
    {
        using var l = new TestLibrary();
        File.Move(l.Store.Backup(), Path.Combine(l.Paths.Backups, $"library {DateTime.Now.AddYears(3):yyyy-MM-dd HH-mm-ss-fff}.db"));
        Assert.IsTrue(l.Store.BackupIfDue());
        Assert.IsFalse(l.Store.BackupIfDue());
    }

    /// <summary>A day with many backups does not push out the days before it.</summary>
    [TestMethod]
    public void BackupsOfEarlierDaysStay()
    {
        using var l = new TestLibrary();
        for (int day = 14; day >= 1; day--)
            for (int n = 0; n < 2; n++)
                File.Move(l.Store.Backup(), Path.Combine(l.Store.Paths.Backups, $"library {DateTime.Today.AddDays(-day).AddHours(8 + n):yyyy-MM-dd HH-mm-ss-fff}.db"));
        for (int i = 0; i < 15; i++) l.Store.Backup();
        var kept = l.Store.Backups();
        Assert.AreEqual(10, kept.Count(b => b.Time.Date == DateTime.Today));
        // Today and the nine days before it, each with its newest backup.
        CollectionAssert.AreEqual(Enumerable.Range(1, 9).Select(d => DateTime.Today.AddDays(-d).AddHours(9)).ToList(), kept.Skip(10).Select(b => b.Time).ToList());
    }

    /// <summary>A copy of the library folder gives each file a new time. The backups must keep their own.</summary>
    [TestMethod]
    public void ACopiedBackupKeepsItsTime()
    {
        using var l = new TestLibrary();
        var older = l.Store.Backup();
        Thread.Sleep(20);
        var newer = l.Store.Backup("before restore");
        File.SetLastWriteTime(older, DateTime.Now.AddDays(1));
        CollectionAssert.AreEqual(new[] { newer, older }, l.Store.Backups().Select(b => b.File).ToList());
        Assert.IsTrue(l.Store.Backups()[1].Time < DateTime.Now);
    }

    [TestMethod]
    public void AFolderThatGoesLeavesItsItems()
    {
        using var l = new TestLibrary();
        var f = l.AddFolder("Hymns", FolderKind.Presentations);
        var d = Doc("a");
        d.FolderId = f;
        l.Store.Write(db => { db.Documents.Add(d); });
        l.Store.Write(db => { db.Folders.Where(x => x.Id == f).ExecuteDelete(); });
        Assert.IsNull(l.Store.Read(db => db.Documents.Single()).FolderId);
    }
}
