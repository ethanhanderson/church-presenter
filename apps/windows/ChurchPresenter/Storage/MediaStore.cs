using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Storage;

/// <summary>What a probe reads from a media file.</summary>
public sealed record MediaFacts(double Seconds = 0, int Width = 0, int Height = 0);

/// <summary>A file that has the name of a missing one, but other content, such as a video that somebody exported again.</summary>
/// <param name="Cue">One cue that plays the missing file.</param>
/// <param name="File">The full path of what was found.</param>
public sealed record NameMatch(Guid Cue, string Name, string File, long Bytes, DateTime Changed);

/// <summary>
/// The result of one <see cref="MediaStore.Organize"/> pass. Waiting counts files that another program holds open; the next
/// pass tries them again.
/// </summary>
public sealed record OrganizeResult(int Moved, int Deleted, int Waiting);

/// <summary>
/// The media files of the library. A file's place follows from the library: Media\[bin folder]\[cue name].[ext] while a cue
/// plays it, Trash while only deleted cues do, and nowhere once no cue is left. <see cref="Organize"/> moves each file to
/// its place, so a rename, a move, a delete, a restore and a cleanup are one operation.
///
/// Crash safety: the file moves first, then the row. A stop between the two leaves a file that no row knows and a row with no file,
/// and <see cref="Find"/> joins them again by content at the next start. The app needs no journal, and the same code mends a file
/// that someone renamed in File Explorer. A database that came back from a backup names the places of that time, where other files
/// can be now, so <see cref="Organize"/> first checks each file by content. A file that no row owns is never moved or deleted,
/// except in Incoming, which only the import writes.
/// </summary>
public sealed class MediaStore(LibraryStore store, MediaFiles files)
{
    public static readonly IReadOnlyDictionary<string, MediaType> Types = new Dictionary<string, MediaType>(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = MediaType.Video, [".mov"] = MediaType.Video, [".m4v"] = MediaType.Video, [".wmv"] = MediaType.Video, [".avi"] = MediaType.Video, [".mkv"] = MediaType.Video, [".webm"] = MediaType.Video,
        [".jpg"] = MediaType.Image, [".jpeg"] = MediaType.Image, [".png"] = MediaType.Image, [".gif"] = MediaType.Image, [".bmp"] = MediaType.Image, [".tif"] = MediaType.Image, [".tiff"] = MediaType.Image, [".webp"] = MediaType.Image,
        [".mp3"] = MediaType.Audio, [".wav"] = MediaType.Audio, [".m4a"] = MediaType.Audio, [".aac"] = MediaType.Audio, [".flac"] = MediaType.Audio, [".wma"] = MediaType.Audio, [".ogg"] = MediaType.Audio,
    };

    /// <summary>Up to here it takes no time to read a file whole.</summary>
    const long SmallFile = 4 << 20;

    // One pass at a time: two passes would choose the same free name. A new cue for a known file also waits, or a cleanup that
    // runs at that moment could delete the file.
    readonly Lock _gate = new();
    LibraryPaths Paths => store.Paths;

    // ---- Import ----

    /// <summary>
    /// Copies a file into the library and makes a cue for it. Ensures: the original stays as it is; a file the library
    /// already has is not stored twice; on an error or a cancel, nothing is added.
    /// </summary>
    /// <param name="probe">Reads the length and size from the copy.</param>
    public StoredCue Import(string source, Guid? folder, string? name = null, Func<string, MediaFacts>? probe = null, Action<StoredCue>? setUp = null, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var file = Take(source, probe, progress, cancel);
        try
        {
            lock (_gate)
            {
                bool stored = IsStored(file);
                var cue = store.Write(db =>
                {
                    var now = DateTime.UtcNow;
                    var cue = new StoredCue
                    {
                        Id = Guid.CreateVersion7(), IsAudio = file.Type == MediaType.Audio, FileId = Own(db, file, stored).Id,
                        // Someone can delete the folder during a long import. The file then comes in with no folder.
                        FolderId = db.Folders.Any(f => f.Id == folder) ? folder : null,
                        Name = UniqueName(db, name ?? Path.GetFileNameWithoutExtension(source)), CreatedAt = now, ModifiedAt = now,
                        Order = (db.Cues.Max(c => (int?)c.Order) ?? 0) + 1,
                    };
                    setUp?.Invoke(cue);
                    db.Cues.Add(cue);
                    return cue;
                });
                Organize(new[] { cue.FileId });
                return cue;
            }
        }
        finally { Discard(file); }
    }

    /// <summary>
    /// Puts a cue of a package in the library. It starts as a deleted one, so nobody sees it before <see cref="Arrive"/>. Ensures: the file that is
    /// stored has the hash that the package says; on an error or a cancel, nothing is added.
    /// </summary>
    /// <param name="open">Opens the file in the package; null when the package does not have it. The cue then plays the same file of this library, or none.</param>
    public void Stage(Guid id, bool isAudio, string name, string sha256, long bytes, Func<Stream>? open, Func<string, MediaFacts>? probe = null, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var known = sha256.Length == 0 ? null : store.Read(db => db.Files.FirstOrDefault(f => f.Sha256 == sha256));
        bool here = known is not null && (known.Type == MediaType.Audio) == isAudio && Holds(known);
        var file = here || open is null ? null : Take(name, to =>
        {
            using var source = open();
            var copy = files.Copy(source, bytes, to, progress, cancel);
            return copy.Sha256 == sha256 ? copy : throw new InvalidDataException($"The file {name} in the package is damaged.");
        }, probe);
        try
        {
            if (file is not null && (file.Type == MediaType.Audio) != isAudio) throw new InvalidDataException($"The file {name} in the package is of the wrong type.");
            lock (_gate)
            {
                bool stored = file is not null && IsStored(file);
                var added = store.Write(db =>
                {
                    var now = DateTime.UtcNow;
                    var cue = new StoredCue
                    {
                        Id = id, IsAudio = isAudio, FileId = file is not null ? Own(db, file, stored).Id : here ? known!.Id : null,
                        Name = Path.GetFileNameWithoutExtension(name), CreatedAt = now, ModifiedAt = now, DeletedAt = now, Order = (db.Cues.Max(c => (int?)c.Order) ?? 0) + 1,
                    };
                    db.Cues.Add(cue);
                    return cue;
                });
                Organize(new[] { added.FileId });
            }
        }
        finally { if (file is not null) Discard(file); }
    }

    /// <summary>Brings back deleted cues with other settings, all in one pass. Requires: each of them is in the store.</summary>
    public void Arrive(IReadOnlyList<(Guid Id, Action<StoredCue> SetUp)> cues)
    {
        var changed = new List<Guid?>();
        store.Write(db =>
        {
            foreach (var (id, setUp) in cues)
            {
                var c = db.Cues.Find(id) ?? throw new InvalidDataException("A media item of the package was removed for good.");
                setUp(c);
                if (c.FolderId is { } folder && db.Folders.Find(folder) is null) c.FolderId = null;
                c.Name = UniqueName(db, c.Name, id);
                (c.DeletedAt, c.ModifiedAt) = (null, DateTime.UtcNow);
                changed.Add(c.FileId);
                db.SaveChanges();
            }
        });
        Organize(changed);
    }

    /// <summary>
    /// Gives a cue another file. When its file is missing, every cue that used it gets the new one, so finding one file mends
    /// them all. When its file is there, only this cue changes, and the old file stays as a deleted cue that can come back.
    /// </summary>
    public void Relink(Guid cueId, string source, Func<string, MediaFacts>? probe = null)
    {
        var file = Take(source, probe, null, default);
        _gate.Enter();
        try
        {
            bool stored = IsStored(file);
            store.Write(db =>
            {
                var cue = db.Cues.Single(c => c.Id == cueId);
                if (cue.IsAudio != (file.Type == MediaType.Audio)) throw new InvalidDataException(cue.IsAudio ? "That is not an audio file." : "That is not a video or an image.");
                var old = db.Files.FirstOrDefault(f => f.Id == cue.FileId);
                bool replace = old is not null && IsHere(old);
                var row = Own(db, file, stored);
                if (row.Id == old?.Id) return;
                if (replace && !db.Cues.Any(c => c.FileId == old!.Id && c.Id != cue.Id))
                {
                    var before = db.Cues.AsNoTracking().Single(c => c.Id == cueId);
                    (before.Id, before.DeletedAt) = (Guid.CreateVersion7(), DateTime.UtcNow);
                    db.Cues.Add(before);
                }
                foreach (var c in replace || old is null ? [cue] : db.Cues.Where(c => c.FileId == old.Id).ToList())
                {
                    c.FileId = row.Id;
                    c.ModifiedAt = DateTime.UtcNow;
                    // A part of the old file that the new one does not have: play all of the new one.
                    if (row.Seconds > 0 && (c.StartSeconds >= row.Seconds || c.EndSeconds > row.Seconds)) (c.StartSeconds, c.EndSeconds) = (0, 0);
                }
            });
            Organize();
        }
        finally { _gate.Exit(); Discard(file); }
    }

    /// <summary>
    /// Makes a cue for a file that someone put in the library folder by hand. Ensures: the file in the library is a full copy
    /// before the one that was found goes.
    /// </summary>
    /// <param name="unknown">A path from <see cref="Unknown"/>.</param>
    public StoredCue Adopt(string unknown, Guid? folder, Func<string, MediaFacts>? probe = null)
    {
        var full = Paths.Full(unknown);
        var cue = Import(full, folder, probe: probe);
        if (store.Read(db => db.Files.Any(f => f.Path == unknown))) return cue; // It was the missing file of a row, and now that row has it.
        try { files.Delete(full); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return cue; }
        Organize(); // The copy can now have the name without a number.
        return cue;
    }

    StoredFile Take(string source, Func<string, MediaFacts>? probe, IProgress<double>? progress, CancellationToken cancel) => Take(source, to => files.Copy(source, to, progress, cancel), probe);

    /// <param name="name">The name of the original, for its type.</param>
    /// <param name="copy">Writes the file to a path, and gives its hash and its length.</param>
    StoredFile Take(string name, Func<string, (string Sha256, long Bytes)> copy, Func<string, MediaFacts>? probe)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        if (!Types.TryGetValue(ext, out var type)) throw new InvalidDataException($"ChurchPresenter cannot use {(ext.Length > 0 ? ext + " files" : "a file with no extension")}.");
        var id = Guid.CreateVersion7();
        var relative = Path.Combine(LibraryPaths.Incoming, id + ext);
        var full = Paths.Full(relative);
        try
        {
            var (sha, bytes) = copy(full);
            if (bytes == 0) throw new InvalidDataException("The file is empty.");
            var facts = probe?.Invoke(full) ?? new();
            return new StoredFile
            {
                Id = id, Sha256 = sha, Bytes = bytes, Type = type, OriginalName = Path.GetFileName(name), Extension = ext, Path = relative,
                Seconds = facts.Seconds, Width = facts.Width, Height = facts.Height, AddedAt = DateTime.UtcNow,
            };
        }
        catch { files.Delete(full); throw; }
    }

    /// <summary>
    /// The row for this content: the one the library has, or the new one. A known file that is gone, or that another program
    /// changed, gets the new copy. The changed file stays on the disk, as a file that the library does not know.
    /// </summary>
    static StoredFile Own(LibraryContext db, StoredFile fresh, bool stored)
    {
        if (db.Files.FirstOrDefault(f => f.Sha256 == fresh.Sha256) is not { } known) { db.Files.Add(fresh); return fresh; }
        if (!stored) known.Path = fresh.Path;
        return known;
    }

    /// <summary>True when the library has this content, and its file still holds it. The new copy may go only then.</summary>
    bool IsStored(StoredFile fresh) => store.Read(db => db.Files.FirstOrDefault(f => f.Sha256 == fresh.Sha256)) is { } known && Holds(known);

    /// <summary>Reads the file and compares it with its row. False too for a file that cannot be read now, because then nothing proves it.</summary>
    bool Holds(StoredFile r)
    {
        var full = Paths.Full(r.Path);
        try { return files.Exists(full) && new FileInfo(full).Length == r.Bytes && MediaFiles.Hash(full) == r.Sha256; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Deletes an incoming copy that no row took: the library had that content, or the import failed.</summary>
    void Discard(StoredFile fresh)
    {
        if (store.Read(db => db.Files.Any(f => f.Path == fresh.Path))) return;
        // CleanIncoming tries again at the next start.
        try { files.Delete(Paths.Full(fresh.Path)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static string UniqueName(LibraryContext db, string name, Guid? except = null)
    {
        name = name.Trim().Length > 0 ? name.Trim() : "Media";
        // Slides, macros and playlists show a cue by its name, so two cues never have the same one.
        var taken = db.Cues.Where(c => c.DeletedAt == null && c.Id != except).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var free = name;
        for (int n = 2; taken.Contains(free); n++) free = $"{name} {n}";
        return free;
    }

    // ---- Changes to cues ----

    /// <summary>Changes one cue and moves its file to match. Ensures: the name is not empty and no other cue has it. Returns the stored cue.</summary>
    public StoredCue Update(Guid id, Action<StoredCue> change) => Update(new[] { id }, change)[0];

    /// <summary>The same change to several cues, in one pass over the files.</summary>
    public IReadOnlyList<StoredCue> Update(IReadOnlyCollection<Guid> ids, Action<StoredCue> change)
    {
        var cues = store.Write(db => ids.Select(id =>
        {
            var c = db.Cues.Single(c => c.Id == id);
            var name = c.Name;
            change(c);
            if (c.Name != name) c.Name = UniqueName(db, c.Name, id);
            c.ModifiedAt = DateTime.UtcNow;
            return c;
        }).ToList());
        Organize(cues.Select(c => c.FileId).ToList());
        return cues;
    }

    /// <summary>A second cue for the same file, with the same settings.</summary>
    public StoredCue Duplicate(Guid id)
    {
        var copy = store.Write(db =>
        {
            var c = db.Cues.AsNoTracking().Single(c => c.Id == id);
            c.Id = Guid.CreateVersion7();
            c.Name = UniqueName(db, $"{c.Name} copy");
            c.CreatedAt = c.ModifiedAt = DateTime.UtcNow;
            db.Cues.Add(c);
            return c;
        });
        Organize(new[] { copy.FileId });
        return copy;
    }

    /// <summary>Deletes cues, so their files go to Trash; Restore brings them back.</summary>
    public void Delete(params IReadOnlyCollection<Guid> ids)
    {
        var gone = store.Write(db =>
        {
            var cues = db.Cues.Where(c => ids.Contains(c.Id) && c.DeletedAt == null).ToList();
            foreach (var c in cues) c.DeletedAt = DateTime.UtcNow;
            return cues;
        });
        Organize(gone.Select(c => c.FileId).ToList());
    }

    /// <summary>Returns the cues that came back. One that was removed for good meanwhile is not in it.</summary>
    public IReadOnlyList<StoredCue> Restore(params IReadOnlyCollection<Guid> ids)
    {
        var back = store.Write(db =>
        {
            var cues = db.Cues.Where(c => ids.Contains(c.Id) && c.DeletedAt != null).ToList();
            foreach (var c in cues) { c.Name = UniqueName(db, c.Name, c.Id); c.DeletedAt = null; db.SaveChanges(); }
            return cues;
        });
        Organize(back.Select(c => c.FileId).ToList());
        return back;
    }

    /// <summary>
    /// Removes deleted cues for good, and each file that no other cue plays. Only cues that are already deleted go, whatever
    /// the caller passes.
    /// </summary>
    public OrganizeResult Purge(IReadOnlyCollection<Guid> ids)
    {
        store.Write(db => db.Cues.RemoveRange(db.Cues.Where(c => ids.Contains(c.Id) && c.DeletedAt != null)));
        return Organize();
    }

    /// <summary>
    /// Looks for the missing files in a folder outside the library, by content, and copies each one in. Returns how many it found. The folder
    /// stays as it is, and a name counts for nothing: another video with the same name is not the one that a slide plays.
    /// </summary>
    /// <param name="others">Gets the newest file with the name of each one that is still missing. The user decides about these.</param>
    public int FindIn(string folder, Func<string, MediaFacts>? probe = null, CancellationToken cancel = default, List<NameMatch>? others = null)
    {
        var gone = store.Read(db => db.Files.Include(f => f.Cues).ToList()).Where(r => !IsHere(r)).ToList();
        var named = new Dictionary<Guid, NameMatch>();
        int found = 0;
        foreach (var at in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 24 }))
        {
            cancel.ThrowIfCancellationRequested();
            if (gone.Count == 0) break;
            StoredFile? row;
            if (others is not null && Types.TryGetValue(System.IO.Path.GetExtension(at), out var type)) Look(at, type);
            try
            {
                // To read each file of a large disk takes hours, so only one with the length of a missing file is read.
                long length = new FileInfo(at).Length;
                if (!gone.Any(r => r.Bytes == length)) continue;
                var hash = MediaFiles.Hash(at);
                row = gone.Find(r => r.Sha256 == hash);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; } // Another program has it open.
            if (row is null) continue;
            // The type is the one of the row, because the file can have lost its extension.
            var file = Take("found" + row.Extension, to => files.Copy(at, to, null, cancel), probe);
            try
            {
                lock (_gate)
                {
                    bool stored = IsStored(file);
                    store.Write(db => { Own(db, file, stored); });
                }
            }
            finally { Discard(file); }
            gone.Remove(row);
            found++;
        }
        if (found > 0) Organize();
        others?.AddRange(gone.Where(r => named.ContainsKey(r.Id)).Select(r => named[r.Id]));
        return found;

        void Look(string at, MediaType type)
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(at);
            foreach (var r in gone.Where(r => r.Type == type))
            {
                if (r.Cues.Find(c => c.DeletedAt is null) is not { } cue) continue;
                if (!new[] { System.IO.Path.GetFileNameWithoutExtension(r.OriginalName), System.IO.Path.GetFileNameWithoutExtension(r.Path), cue.Name }.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                try
                {
                    var info = new FileInfo(at);
                    if (info.Length > 0 && (!named.TryGetValue(r.Id, out var known) || info.LastWriteTime > known.Changed)) named[r.Id] = new(cue.Id, cue.Name, at, info.Length, info.LastWriteTime);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    // ---- Organize ----

    /// <summary>
    /// Moves every file to its place, and deletes each file that no cue is left for. Ensures: safe to repeat, and to run after a
    /// stop at any point; a second pass with no change between does nothing.
    /// </summary>
    /// <param name="only">The files to look at; none for all of them.</param>
    public OrganizeResult Organize(params IReadOnlyCollection<Guid?> only)
    {
        lock (_gate)
        {
            if (store.PlacesAreOld) Find(); // Until each file is checked, a row can name a file that is not its own.
            int moved = 0, deleted = 0, waiting = 0;
            var rows = store.Read(db => db.Files.Include(f => f.Cues).OrderBy(f => f.AddedAt).ThenBy(f => f.Id).ToList());
            var folders = store.Read(db => db.Folders.ToDictionary(f => f.Id, f => f.Name));
            // The names in use. A row's own path is not in the way of that row.
            var taken = rows.ToDictionary(r => r.Path, r => r.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var r in only.Count == 0 ? rows : rows.Where(r => only.Contains(r.Id)).ToList())
            {
                try
                {
                    var at = r.Path;
                    bool here = IsHere(r);
                    if (r.Cues.Count == 0)
                    {
                        if (here) files.Delete(Paths.Full(at));
                        store.Write(db => db.Files.Where(f => f.Id == r.Id && f.Cues.Count == 0).ExecuteDelete());
                        taken.Remove(r.Path);
                        deleted++;
                        continue;
                    }
                    if (!here) continue; // Missing. The app shows it, and Relink or Find mends it.
                    var place = Free(PlaceOf(r, folders), r, taken);
                    if (place == at) continue;
                    files.Move(Paths.Full(at), Paths.Full(place));
                    try { SetPath(r, place); }
                    catch { files.Move(Paths.Full(place), Paths.Full(at)); throw; } // Not saved, so the file goes back to where the row says.
                    taken.Remove(at);
                    taken[place] = r.Id;
                    moved++;
                    RemoveIfEmpty(Path.GetDirectoryName(Paths.Full(at))!);
                }
                // Another program has the file open. It stays where it is, and plays from there, until a later pass.
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { waiting++; }
            }
            return new(moved, deleted, waiting);
        }
    }

    bool IsHere(StoredFile r) => files.Exists(Paths.Full(r.Path));

    void SetPath(StoredFile r, string path)
    {
        store.Write(db => db.Files.Where(f => f.Id == r.Id).ExecuteUpdate(s => s.SetProperty(f => f.Path, path)));
        r.Path = path;
    }

    /// <summary>The place the library gives a file, from its oldest live cue, or in Trash from its oldest deleted one.</summary>
    static string PlaceOf(StoredFile r, Dictionary<Guid, string> folders)
    {
        var cue = r.Cues.OrderBy(c => c.DeletedAt is not null).ThenBy(c => c.CreatedAt).ThenBy(c => c.Id).First();
        var name = LibraryPaths.FileName(cue.Name) + r.Extension;
        if (cue.DeletedAt is not null) return Path.Combine(LibraryPaths.Trash, name);
        var bin = cue.IsAudio ? "Audio" : "Media";
        var folder = cue.FolderId is { } id && folders.TryGetValue(id, out var f) ? LibraryPaths.FileName(f) : "Unfiled";
        return Path.Combine(LibraryPaths.Media, bin, folder, name);
    }

    /// <summary>The place, or the place with a number when another file has it. Letter case counts as a new name for the file's own path.</summary>
    string Free(string place, StoredFile r, Dictionary<string, Guid> taken)
    {
        var (stem, ext) = (Path.Combine(Path.GetDirectoryName(place)!, Path.GetFileNameWithoutExtension(place)), Path.GetExtension(place));
        for (int n = 1; ; n++)
        {
            var name = n == 1 ? place : $"{stem} ({n}){ext}";
            if (string.Equals(name, r.Path, StringComparison.OrdinalIgnoreCase)) return name;
            if (!taken.ContainsKey(name) && !files.Exists(Paths.Full(name))) return name;
        }
    }

    void RemoveIfEmpty(string folder)
    {
        // A bin folder that lost its last file. Delete fails on a folder with anything in it, so nothing else can go.
        if (Directory.EnumerateFileSystemEntries(folder).Any()) return;
        try { Directory.Delete(folder); } catch (IOException) { }
    }

    // ---- Check ----

    /// <summary>Deletes copies that an import left when the app stopped before it added them.</summary>
    public int CleanIncoming()
    {
        var folder = Path.Combine(Paths.Root, LibraryPaths.Incoming);
        if (!Directory.Exists(folder)) return 0;
        var owned = store.Read(db => db.Files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase));
        int n = 0;
        foreach (var file in Directory.GetFiles(folder))
            if (!owned.Contains(Path.GetRelativePath(Paths.Root, file))) { try { files.Delete(file); n++; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        return n;
    }

    /// <summary>
    /// Looks for missing files among the files in the library folder that no row owns, by content. Someone who renames or
    /// moves a file in File Explorer thus loses nothing. Returns how many it found.
    /// After a backup came back, it also reads each file to see that it is the one of its row. Ensures: a row then has its own
    /// file or none, never the file of another.
    /// </summary>
    /// <param name="before">The places just before a restore. A file that was at the same place then needs no check.</param>
    public int Find(IReadOnlyDictionary<Guid, string>? before = null)
    {
        lock (_gate)
        {
            bool old = store.PlacesAreOld;
            var rows = store.Read(db => db.Files.ToList());
            // To read each video takes minutes, and the window waits for this. A large file with the length of its row is another file only when
            // two files have that length.
            Dictionary<long, int>? lengths = null;
            bool IsItsOwn(StoredFile r)
            {
                try { if (new FileInfo(Paths.Full(r.Path)).Length != r.Bytes) return false; } catch (IOException) { return false; }
                lengths ??= rows.Select(x => Paths.Full(x.Path)).Concat(Strangers(rows).Select(Paths.Full)).Where(files.Exists).Select(f => new FileInfo(f).Length).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
                return r.Bytes > SmallFile && lengths.GetValueOrDefault(r.Bytes) == 1 && rows.Count(x => x.Bytes == r.Bytes) == 1 || Holds(r);
            }
            var gone = rows.Where(r => !IsHere(r) || old && before?.GetValueOrDefault(r.Id) != r.Path && !IsItsOwn(r)).ToList();
            var places = new Dictionary<Guid, string>();
            if (gone.Count > 0)
                foreach (var stranger in Strangers(rows.Except(gone)).ToList())
                {
                    var full = Paths.Full(stranger);
                    string hash;
                    try
                    {
                        long length = new FileInfo(full).Length;
                        if (!gone.Any(r => r.Bytes == length)) continue;
                        hash = MediaFiles.Hash(full);
                    }
                    // Another program has it open, for example a copy that still runs. The next check looks again.
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                    if (gone.FirstOrDefault(r => r.Sha256 == hash) is not { } r) continue;
                    places[r.Id] = stranger;
                    gone.Remove(r);
                }
            int found = places.Count;
            // The place has the file of another row, or one that nobody knows. A place with no file says that this one is missing.
            foreach (var r in gone.Where(IsHere)) places[r.Id] = Path.Combine(LibraryPaths.Incoming, r.Id + r.Extension);
            store.Write(db =>
            {
                // Two rows can swap places, and no two rows may have one place at any moment.
                foreach (var id in places.Keys) db.Files.Where(f => f.Id == id).ExecuteUpdate(s => s.SetProperty(f => f.Path, id.ToString()));
                foreach (var (id, place) in places) db.Files.Where(f => f.Id == id).ExecuteUpdate(s => s.SetProperty(f => f.Path, place));
            });
            if (old) store.PlacesAreOld = false;
            return found;
        }
    }

    /// <summary>Media files in the library folder that the library does not know, as relative paths. Someone put them there by hand.</summary>
    public IReadOnlyList<string> Unknown() => Strangers(store.Read(db => db.Files.ToList())).Where(f => Types.ContainsKey(Path.GetExtension(f))).ToList();

    IEnumerable<string> Strangers(IEnumerable<StoredFile> rows)
    {
        var owned = rows.Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var top in new[] { LibraryPaths.Media, LibraryPaths.Trash })
        {
            var folder = Path.Combine(Paths.Root, top);
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                if (Path.GetRelativePath(Paths.Root, file) is var relative && !owned.Contains(relative)) yield return relative;
        }
    }

    /// <summary>The rows whose file is not on the disk.</summary>
    public IReadOnlySet<Guid> Missing() => store.Read(db => db.Files.ToList()).Where(r => !IsHere(r)).Select(r => r.Id).ToHashSet();
}
