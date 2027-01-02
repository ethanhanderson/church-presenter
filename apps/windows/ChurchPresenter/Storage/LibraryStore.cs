using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ChurchPresenter.Storage;

/// <summary>Another copy of the app has this library open.</summary>
public sealed class LibraryInUseException(Exception inner) : Exception("This library is open in another ChurchPresenter window.", inner);

/// <summary>A newer version of the app wrote this library. Opening it here could lose content.</summary>
public sealed class LibraryTooNewException() : Exception("A newer version of ChurchPresenter made this library. Update this app to open it.");

/// <summary>What happened when the library opened. The app tells the user about everything but a normal open.</summary>
public sealed record OpenReport(bool Created, bool Upgraded, string? DamagedCopy, DateTime? RestoredFrom);

/// <summary>
/// The one way to the library database. One connection stays open and one lock guards it, because SQLite has no async I/O
/// and one writer is all this app needs. Each call gets a new <see cref="LibraryContext"/>, so no object is shared between
/// calls or threads.
/// </summary>
public sealed class LibraryStore : IDisposable
{
    const int KeepBackups = 10;
    static readonly TimeSpan BackupAge = TimeSpan.FromHours(20);

    readonly Lock _gate = new();
    readonly FileStream _lock;
    SqliteConnection _connection;
    bool _closed;

    public LibraryPaths Paths { get; }
    public OpenReport Report { get; }

    /// <summary>For tests: runs just before and just after each commit, so a test can stop the app there.</summary>
    internal Action<string>? Step { get; set; }

    /// <summary>
    /// Opens the library, or makes it. Ensures: the database passes its integrity check and has this version's schema. A
    /// damaged database moves to Damaged and the newest good backup takes its place. A backup is made before an upgrade.
    /// Throws <see cref="LibraryInUseException"/> or <see cref="LibraryTooNewException"/> and changes nothing. The same for a workspace that
    /// is not in its place: an empty library there would look as if all content was lost.
    /// </summary>
    public LibraryStore(LibraryPaths paths)
    {
        Paths = paths;
        if (paths.MustExist && !Workspaces.IsLibrary(paths.Root)) throw new DirectoryNotFoundException($"There is no workspace in {paths.Root}. Its folder was moved or deleted, or its disk is not connected.");
        Directory.CreateDirectory(paths.Root);
        try { _lock = new FileStream(paths.Lock, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (IOException e) when ((e.HResult & 0xFFFF) is 32 or 33) { throw new LibraryInUseException(e); }
        try
        {
            // A restore that was stopped leaves its copies. The backups have the same.
            foreach (var left in new[] { "restore.tmp", "marked.tmp" }.SelectMany(n => Directory.GetFiles(paths.Root, n + "*"))) File.Delete(left);
            string? damaged = null;
            DateTime? restored = null;
            bool existed = File.Exists(paths.Database);
            // An empty database is a first start that was stopped, or, when there are backups, a library that lost its content.
            bool mayBeEmpty = Backups().Count == 0;
            // A database that is gone while its backups are here was lost, so the newest backup comes back too.
            if (existed ? !IsHealthy(paths.Database, mayBeEmpty) : Backups().Count > 0)
            {
                if (existed) damaged = SetAside();
                foreach (var b in Backups())
                {
                    if (!IsHealthy(b.File)) continue;
                    PutBack(b.File);
                    restored = b.Time;
                    break;
                }
            }
            bool created = !File.Exists(paths.Database);
            _connection = Connect(paths.Database);
            bool upgraded = Upgrade(created);
            Report = new(created, upgraded, damaged, restored);
        }
        catch
        {
            _connection?.Dispose();
            _lock.Dispose();
            throw;
        }
    }

    public string EngineVersion { get { lock (_gate) return (string)Scalar(_connection, "select sqlite_version()")!; } }

    static SqliteConnection Connect(string file, bool readOnly = false)
    {
        // No pooling: the pool keeps the file open after Dispose, and then a restore cannot replace it.
        var c = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file, Pooling = false, ForeignKeys = true, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            // Another program that holds the file, such as a backup tool, must not stop the window for the usual 30 seconds.
            DefaultTimeout = 5,
        }.ToString());
        try
        {
            c.Open();
            // WAL keeps a reader from blocking the writer. FULL writes each commit through to the disk, so a power cut after
            // "saved" does not lose the save.
            if (!readOnly) { Scalar(c, "PRAGMA journal_mode=WAL"); Scalar(c, "PRAGMA synchronous=FULL"); }
            return c;
        }
        catch { c.Dispose(); throw; }
    }

    static object? Scalar(SqliteConnection c, string sql) { using var q = c.CreateCommand(); q.CommandText = sql; return q.ExecuteScalar(); }

    /// <summary>Throws after Dispose: a context opens a closed connection again, and a job that still runs would then hold the file, or make a new one.</summary>
    LibraryContext Context()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        return new(new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options);
    }

    /// <summary>Runs SQLite's integrity check on a database file. False for a file that is damaged, is no database, or has no tables.</summary>
    internal static bool IsHealthy(string file, bool mayBeEmpty = false)
    {
        try
        {
            using var c = Connect(file, readOnly: true);
            return Scalar(c, "PRAGMA quick_check") is "ok" && (mayBeEmpty || Scalar(c, "PRAGMA schema_version") is > 0L);
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 11 or 26) { return false; } // SQLITE_CORRUPT, SQLITE_NOTADB
    }

    /// <summary>Any program can write an SQLite file. This looks for the tables of a library.</summary>
    static bool IsLibrary(string file)
    {
        using var c = Connect(file, readOnly: true);
        return Scalar(c, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Documents', 'Settings', 'Cues')") is 3L;
    }

    bool Upgrade(bool created)
    {
        using var db = Context();
        var known = db.Database.GetMigrations().ToHashSet();
        var applied = created ? [] : db.Database.GetAppliedMigrations().ToList();
        if (applied.Any(a => !known.Contains(a))) throw new LibraryTooNewException();
        if (applied.Count == known.Count) return false;
        if (applied.Count > 0) Backup("before update");
        // EF Core locks migrations with a row in this table and leaves it there if the app is killed. The lock file already
        // proves that no other process is here, so an old row is only an obstacle.
        db.Database.ExecuteSqlRaw("DROP TABLE IF EXISTS \"__EFMigrationsLock\"");
        _connection.CreateFunction(PropUpgrade.Function, (string json) => PropUpgrade.Convert(json), isDeterministic: true);
        _connection.CreateFunction(StageUpgrade.Function, (string json) => StageUpgrade.Convert(json), isDeterministic: true);
        db.Database.Migrate();
        return applied.Count > 0;
    }

    /// <summary>Reads with a new context. The result must not hold tracked objects that the caller changes.</summary>
    public T Read<T>(Func<LibraryContext, T> work)
    {
        lock (_gate)
        {
            using var db = Context();
            db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            return work(db);
        }
    }

    /// <summary>One transaction. Ensures: all of the work is saved, or none of it and the exception goes to the caller.</summary>
    public T Write<T>(Func<LibraryContext, T> work)
    {
        lock (_gate)
        {
            using var db = Context();
            using var t = db.Database.BeginTransaction();
            var result = work(db);
            db.SaveChanges();
            Step?.Invoke("before commit");
            t.Commit();
            Step?.Invoke("after commit");
            return result;
        }
    }

    public void Write(Action<LibraryContext> work) => Write(db => { work(db); return true; });

    // ---- Backups ----

    /// <summary>The backups, newest first.</summary>
    public IReadOnlyList<(string File, DateTime Time)> Backups() => !Directory.Exists(Paths.Backups) ? [] :
        new DirectoryInfo(Paths.Backups).GetFiles("library *.db").Select(f => (f.FullName, TimeOf(f))).OrderByDescending(b => b.Item2).ToList();

    /// <summary>When a backup was made. The name says it, because a copy of the library to another disk changes the file's own time.</summary>
    static DateTime TimeOf(FileInfo f) =>
        f.Name.Length >= 31 && DateTime.TryParseExact(f.Name.AsSpan(8, 23), "yyyy-MM-dd HH-mm-ss-fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : f.LastWriteTime;

    /// <summary>
    /// Writes a checked copy of the database. Ensures: a file named as a backup is complete; an interrupted one keeps the
    /// ".part" name. The oldest backups over the limit go.
    /// </summary>
    public string Backup(string why = "")
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Paths.Backups);
            foreach (var part in Directory.GetFiles(Paths.Backups, "*.part")) File.Delete(part);
            var name = $"library {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}{(why.Length > 0 ? " " + why : "")}.db";
            var file = Path.Combine(Paths.Backups, name);
            using (var q = _connection.CreateCommand())
            {
                q.CommandText = "VACUUM INTO $file";
                q.Parameters.AddWithValue("$file", file + ".part");
                q.ExecuteNonQuery();
            }
            // SQLite does not flush the file that VACUUM INTO writes.
            using (var f = new FileStream(file + ".part", FileMode.Open, FileAccess.ReadWrite)) f.Flush(true);
            if (!IsHealthy(file + ".part")) throw new IOException("The backup did not pass its check.");
            foreach (var extra in new[] { "-wal", "-shm" }) File.Delete(file + ".part" + extra);
            File.Move(file + ".part", file);
            // Many backups on one day must not push out the days before it.
            var all = Backups();
            var keep = all.Take(KeepBackups).Concat(all.GroupBy(b => b.Time.Date).Take(KeepBackups).Select(day => day.First())).Select(b => b.File).ToHashSet();
            foreach (var old in all.Where(b => !keep.Contains(b.File))) File.Delete(old.File);
            return file;
        }
    }

    /// <summary>Makes a backup when the newest one is about a day old. Returns true when it made one.</summary>
    public bool BackupIfDue()
    {
        // A backup with a time in the future is from a day when the clock of the PC was wrong. It must not stop the new ones.
        if (Backups().Any(b => b.Time <= DateTime.Now && DateTime.Now - b.Time < BackupAge)) return false;
        Backup();
        return true;
    }

    /// <summary>
    /// Puts a copy of the newest backup in a folder outside the library, in a folder of its own with the name of this PC and the workspace.
    /// Ensures: a copy with the name of a backup is complete; the oldest copies over the limit go, and no copy of another workspace does.
    /// Throws when the folder is not there.
    /// </summary>
    public void CopyBackup(string folder)
    {
        if (Backups() is not [var last, ..]) return;
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"The folder {folder} is not there now.");
        var own = Path.Combine(folder, $"ChurchPresenter backups {Environment.MachineName}{Workspaces.Mark(Paths.Root)}");
        var copy = Path.Combine(own, Path.GetFileName(last.File));
        if (File.Exists(copy)) return;
        Directory.CreateDirectory(own);
        CopyDurably(last.File, copy + ".part");
        File.Move(copy + ".part", copy);
        // The name begins with the time.
        foreach (var old in Directory.GetFiles(own, "library *.db").Order(StringComparer.Ordinal).SkipLast(KeepBackups)) File.Delete(old);
    }

    /// <summary>
    /// Puts a backup in place of the database. Ensures: the content of now is first saved as its own backup, so the restore
    /// can be undone. When any step fails, the library of now is back before the exception goes to the caller.
    /// </summary>
    public void Restore(string backup)
    {
        lock (_gate)
        {
            if (!IsHealthy(backup)) throw new InvalidDataException("That backup is damaged.");
            if (!IsLibrary(backup)) throw new InvalidDataException("That file is not a backup of a ChurchPresenter library.");
            var safe = Path.Combine(Paths.Root, "restore.tmp");
            CopyDurably(backup, safe); // The next line can remove the oldest backup, which may be this one.
            var now = Backup("before restore");
            _connection.Dispose();
            bool gone = false;
            try
            {
                DeleteDatabase();
                gone = true;
                PutBack(safe);
                _connection = Connect(Paths.Database);
                Upgrade(created: false);
            }
            catch
            {
                _connection.Dispose();
                // When the delete failed, the library is still there.
                if (gone || !File.Exists(Paths.Database)) { DeleteDatabase(); CopyDurably(now, Paths.Database); }
                _connection = Connect(Paths.Database);
                throw;
            }
            finally { File.Delete(safe); }
        }
    }

    /// <summary>
    /// True after a backup came back, until the media store has checked each file: the rows name the places that the files had
    /// when the backup was made. The mark is in the database file itself, so a stop in between does not lose it.
    /// </summary>
    public bool PlacesAreOld
    {
        get { lock (_gate) return Scalar(_connection, "PRAGMA user_version") is > 0L; }
        set { lock (_gate) Scalar(_connection, $"PRAGMA user_version={(value ? 1 : 0)}"); }
    }

    /// <summary>Makes a backup the database, with the mark of <see cref="PlacesAreOld"/>. Ensures: it has its name only when it has the mark.</summary>
    void PutBack(string backup)
    {
        var marked = Path.Combine(Paths.Root, "marked.tmp");
        CopyDurably(backup, marked);
        using (var c = Connect(marked)) Scalar(c, "PRAGMA user_version=1");
        File.Move(marked, Paths.Database);
    }

    string SetAside()
    {
        var folder = Path.Combine(Paths.Damaged, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff"));
        Directory.CreateDirectory(folder);
        // The -wal file can hold commits that the database file does not have yet, so it goes along.
        foreach (var extra in new[] { "", "-wal", "-shm" })
            if (File.Exists(Paths.Database + extra)) File.Move(Paths.Database + extra, Path.Combine(folder, "library.db" + extra));
        return folder;
    }

    void DeleteDatabase() { foreach (var extra in new[] { "", "-wal", "-shm" }) File.Delete(Paths.Database + extra); }

    static void CopyDurably(string from, string to)
    {
        var part = to + ".part";
        using (var source = File.OpenRead(from))
        using (var target = new FileStream(part, FileMode.Create, FileAccess.Write)) { source.CopyTo(target); target.Flush(true); }
        File.Move(part, to, overwrite: true);
    }

    public void Dispose()
    {
        lock (_gate) { _closed = true; _connection.Dispose(); _lock.Dispose(); }
    }
}
