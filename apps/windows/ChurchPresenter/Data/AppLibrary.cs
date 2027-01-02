using System.Text.Json;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Data;

/// <summary>A document that could not be read. It stays in the database as it is, and the app does not show it.</summary>
public sealed record UnreadableItem(Guid Id, ContentKind Kind, string Name, string Problem);

/// <summary>
/// Connects the objects that the pages show to the library on the disk. Opening reads them; from then on this class compares
/// them with what was saved last, once each second, and writes only what is different. The pages need no save call, and an edit
/// made in any way is saved: by hand, by undo or by a rename somewhere else.
///
/// Ensures: one save is one transaction, so a stop in the middle leaves the library as it was; what is marked as saved is in
/// the database; a save that fails is shown and tried again; a design scenario never writes here.
/// Runs on the UI thread, except for the write itself.
/// </summary>
public static class AppLibrary
{
    public static LibraryStore? Store { get; private set; }
    /// <summary>The workspace of the library, also when that did not open. Null for a folder that the start named with --data.</summary>
    public static Workspace? Workspace { get; private set; }
    public static MediaStore? Media { get; private set; }
    /// <summary>Why there is no library, for the user; empty when it is open.</summary>
    public static string Problem { get; private set; } = "";
    public static IReadOnlyList<UnreadableItem> Unreadable => _unreadable;

    static bool _suspended;
    /// <summary>
    /// True while content comes in from the disk. A save compares what the pages show with what was saved, and what is not
    /// there counts as deleted, so a save must never see a library that is half there.
    /// </summary>
    public static bool IsReading { get; private set; }
    /// <summary>True when edits are saved: a library is open, all of it is loaded, and no design scenario covers it.</summary>
    public static bool IsOpen => Store is not null && !_suspended && !IsReading;

    /// <summary>Runs a step that empties and fills what the pages show. Nothing is saved until all of it is done.</summary>
    internal static void Read(Action fill)
    {
        bool outer = IsReading;
        IsReading = true;
        try { fill(); }
        finally { IsReading = outer; }
    }

    /// <summary>The last save error; empty when everything is saved.</summary>
    public static string SaveError { get; private set; } = "";
    /// <summary>Why the last automatic backup was not made; empty when it was.</summary>
    public static string BackupError { get; private set; } = "";
    /// <summary>What failed, for the title above <see cref="BackupError"/>.</summary>
    public static string BackupErrorTitle { get; private set; } = "";
    /// <summary>A folder outside the library, on another disk for example, that gets a copy of each backup; empty for none.</summary>
    public static string BackupFolder { get; private set; } = "";
    /// <summary>Raised on any thread when an error changes, and when the library was read again.</summary>
    public static event Action? StatusChanged;

    // ---- Open ----

    /// <summary>
    /// Opens the library, or makes a new one, and opens the nearest service. When the folder cannot be used, the app starts with
    /// the samples and saves nothing; Problem says why.
    /// </summary>
    /// <param name="samples">Whether a new library gets the samples at once, as the workspace of a demo always does. Else it is empty, and <see cref="Setup"/>
    /// waits for the user's choices, if this computer was not set up before.</param>
    public static void Open(LibraryPaths paths, bool samples = true)
    {
        (_paths, _samples, Problem, _suspended) = (paths, samples, "", false);
        Forget(); // What another library had says nothing about this one.
        ComputerSettings.Close();
        ReadWorkspace();
        Rows? rows;
        try
        {
            var (early, from) = (_early, _earlyPaths);
            _early = null;
            (Store, Media, bool isNew, rows) = early is not null && from?.Root == paths.Root ? early.GetAwaiter().GetResult() : FromDisk(paths);
            if (isNew)
            {
                // The choices of a library that was open before this one are not for the new one.
                Read(() => { LiveState.Current.Reset(); LibrarySettings.Apply(new Dictionary<string, string>()); });
                samples |= Workspace is { IsDemo: true };
                Setup.IsWaiting = !samples && !(paths.IsListed && ComputerSettings.AreSet);
                if (samples) Samples.Seed(Store, Media); else Samples.SeedEmpty();
                Settle(Store, Media);
            }
        }
        catch (Exception e) when (e is LibraryInUseException or LibraryTooNewException || IsDiskError(e))
        {
            Problem = e.Message;
            Store?.Dispose();
            (Store, Media) = (null, null);
            Samples.ShowEmpty(); // Samples in its place would look like the content of the user.
            return;
        }
        LoadAll(null, rows);
    }

    // ---- The start ----

    static Task<(LibraryStore, MediaStore, bool IsNew, Rows?)>? _early;
    static LibraryPaths? _earlyPaths;

    /// <summary>
    /// Starts to read the library on another thread, so the app can make its window meanwhile. The next <see cref="Open"/> of these
    /// paths waits for it and shows any problem.
    /// </summary>
    public static void OpenEarly(LibraryPaths paths)
    {
        (_earlyPaths, _early) = (paths, Task.Run(() => FromDisk(paths)));
        Task.Run(ContentLinks.WarmUp);
    }

    /// <summary>
    /// Reads another library while this one stays open and as it is. The next <see cref="Open"/> of these paths then shows it at once.
    /// Throws when the library cannot be opened. Call <see cref="DropAhead"/> when it is not wanted after all.
    /// </summary>
    public static async Task ReadAheadAsync(LibraryPaths paths)
    {
        OpenEarly(paths);
        try { await _early!; } catch { _early = null; throw; }
    }

    /// <summary>Closes a library that was read ahead.</summary>
    public static void DropAhead()
    {
        if (_early is { IsCompletedSuccessfully: true } read) read.Result.Item1.Dispose();
        _early = null;
    }

    /// <summary>All that a load reads from the database, but for the media bin. Presentations have only what a list shows.</summary>
    sealed record Rows(List<StoredFolder> Folders, List<StoredDocument> Documents, List<StoredDocument> Heads, Dictionary<string, string> Settings)
    {
        /// <summary>What a library from before groups and labels were content gets; null for every other library.</summary>
        public (List<SlideGroup> Groups, List<SlideTag> Labels)? Made { get; init; }
        /// <summary>True for a library from before shaders were content. It gets the ones that every app had.</summary>
        public bool NeedsShaders { get; init; }
        /// <summary>The summaries of presentations from before the search looked in the words. Their heads have a new one, and the first save writes it.</summary>
        public Dictionary<Guid, string> Old { get; } = [];
    }

    /// <summary>
    /// Opens the library, tidies it and reads its rows. It changes nothing that the pages show, so it can run on any thread. The rows
    /// are null for a new library, and when they cannot be read: the load then tries it again and says why.
    /// </summary>
    static (LibraryStore, MediaStore, bool IsNew, Rows?) FromDisk(LibraryPaths paths)
    {
        var store = new LibraryStore(paths);
        try
        {
            var media = new MediaStore(store, new MediaFiles());
            Housekeep(() => { media.CleanIncoming(); media.Find(); });
            if (IsNew(store)) return (store, media, true, null);
            Settle(store, media);
            try { return (store, media, false, ReadRows(store)); }
            catch (Exception e) when (e is not OutOfMemoryException) { return (store, media, false, null); }
        }
        catch { store.Dispose(); throw; }
    }

    static void Settle(LibraryStore store, MediaStore media)
    {
        Backup(store);
        Housekeep(() => { CleanUp(store); media.Organize(); });
    }

    static Rows ReadRows(LibraryStore store)
    {
        var rows = ReadAll(store);
        var old = rows.Heads.Where(h => h.DeletedAt is null && !h.Summary.Contains("\"Words\":", StringComparison.Ordinal)).ToDictionary(h => h.Id);
        if (old.Count == 0) return rows;
        store.Read(db =>
        {
            foreach (var part in old.Keys.Chunk(200))
                foreach (var d in db.Documents.Where(d => part.Contains(d.Id)).Select(d => new { d.Id, d.Json }))
                {
                    var head = old[d.Id];
                    rows.Old[d.Id] = head.Summary;
                    head.Summary = PresentationSummary.WithWords(head.Summary, d.Json);
                }
            return 0;
        });
        return rows;
    }

    static Rows ReadAll(LibraryStore store) => store.Read(db => new Rows(
        db.Folders.OrderBy(f => f.Order).ToList(),
        db.Documents.Where(d => d.DeletedAt == null && d.Kind != ContentKind.Presentation).OrderBy(d => d.Order).ToList(),
        db.Documents.Where(d => d.Kind == ContentKind.Presentation && (d.InLibrary || d.DeletedAt != null))
            .Select(d => new StoredDocument { Id = d.Id, Name = d.Name, FolderId = d.FolderId, Summary = d.Summary, ModifiedAt = d.ModifiedAt, DeletedAt = d.DeletedAt }).ToList(),
        db.Settings.ToDictionary(s => s.Key, s => s.Json))
    {
        Made = db.Settings.Any(s => s.Key == "groups" && s.Json == "\"make\"") ? GroupCatalog.FromContent(db.Documents.Where(d => d.Kind == ContentKind.Presentation).Select(d => d.Json)) : null,
        NeedsShaders = db.Settings.Any(s => s.Key == "shaders" && s.Json == "\"make\""),
    });

    /// <summary>
    /// Runs work on the media folder that a later start can do as well. A folder or file that Windows refuses now must not keep
    /// the library from opening.
    /// </summary>
    static void Housekeep(Action work)
    {
        try { work(); }
        catch (Exception e) when (IsDiskError(e)) { App.LogCrash("Media folder", e); }
    }

    /// <summary>True for what a disk or the database can refuse: a full disk, a locked file, a folder that is gone.</summary>
    public static bool IsDiskError(Exception e) =>
        e is IOException or InvalidDataException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or DbUpdateException;

    static void Forget()
    {
        _saved.Clear(); _savedFolders.Clear(); _savedSettings.Clear(); _unreadable.Clear();
        ContentNames.Clear();
    }

    static LibraryPaths? _paths;
    /// <summary>The folder of the library, also when it did not open; empty before the first try.</summary>
    public static string Folder => _paths?.Root ?? "";
    static bool _samples = true;

    /// <summary>Reads the name of the workspace again, after a change of it.</summary>
    internal static void ReadWorkspace()
    {
        Workspace = _paths is { IsListed: true } p ? Workspaces.At(p.Root) : null;
        StatusChanged?.Invoke();
    }

    /// <summary>Tries to open the library again, for example after the other window that had it is closed.</summary>
    public static void Retry()
    {
        if (Store is not null || _paths is null) return;
        Open(_paths, _samples);
    }

    /// <summary>
    /// Adds the samples to the open library and opens their service. Ensures: nothing of the user's is changed or deleted. Throws an error
    /// of the disk; what is in the library by then stays, and a second try goes on from there.
    /// Requires: nothing is live, because the library is read again.
    /// </summary>
    public static async Task AddSamplesAsync()
    {
        if (!IsOpen || Store is not { } store || Media is not { } media) throw new IOException("The library is not open.");
        var plan = await Samples.AddAsync(store, media);
        if (Workspace is { IsDemo: false } own) { Workspaces.MakeDemo(own.Folder); ReadWorkspace(); }
        if (!SaveNow()) throw new IOException(SaveError);
        LoadAll(plan.Id);
    }

    /// <summary>True until the first content is in: a stop during the first start makes the next start do it again.</summary>
    static bool IsNew(LibraryStore store) => !store.Read(db => db.Settings.Any(s => s.Key == "show"));

    /// <summary>
    /// Shows design samples in place of the library. Ensures: the library is saved first, and nothing the scenario does
    /// reaches it. Returns false, and changes nothing, when the save fails.
    /// </summary>
    public static bool Suspend()
    {
        MediaImport.Cancel();
        if (IsOpen && !SaveNow()) return false;
        _suspended = true;
        return true;
    }

    /// <summary>Shows the library again, read fresh.</summary>
    public static void Resume() { _suspended = false; LoadAll(null); }

    /// <summary>Puts a backup in place of the library and shows it. The library of now becomes a backup first.</summary>
    public static void Restore(string backup)
    {
        if (!SaveNow()) throw new IOException(SaveError);
        var places = Store!.Read(db => db.Files.ToDictionary(f => f.Id, f => f.Path));
        Store.Restore(backup);
        // The files kept their new places while the rows went back, so join them again by content. The library has changed by
        // now, so whatever happens to a file, the pages must show it.
        Housekeep(() => { Media!.Find(places); Media.Organize(); });
        LoadAll(null);
        if (!IsOpen) throw new IOException(Problem);
    }

    static readonly List<UnreadableItem> _unreadable = [];

    static T? Try<T>(Guid id, ContentKind kind, string name, string json) where T : class
    {
        try { return ContentLinks.Unpack<T>(json); }
        // Any failure here is a document this version cannot read. One bad document must not keep the others from opening.
        catch (Exception e) when (e is not OutOfMemoryException) { _unreadable.Add(new(id, kind, name, e.Message)); return null; }
    }

    /// <summary>
    /// Reads all of the library. When that fails, the library is closed as it is on the disk, the app is empty, and
    /// Problem says why: a half-loaded library that stays open would be saved as if the rest was deleted.
    /// </summary>
    static void LoadAll(Guid? plan, Rows? rows = null)
    {
        try { Read(() => LoadContent(plan, rows ?? ReadRows(Store!))); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            App.LogCrash("Library", e);
            Problem = $"The library cannot be read: {e.Message}";
            Store!.Dispose();
            (Store, Media) = (null, null);
            Samples.ShowEmpty(); // Samples in its place would look like the content of the user.
        }
        StatusChanged?.Invoke();
        if (Store is not { } store) return;
        FillStillsAsync(store).Watch();
        LibraryFonts.Open(store);
    }

    static void LoadContent(Guid? plan, Rows read)
    {
        Forget();
        var live = LiveState.Current;
        live.Reset();

        Library.Folders.AddRange(read.Folders);
        var rows = read.Documents;
        foreach (var h in read.Heads) if (h.DeletedAt is { } gone) Library.Deleted[h.Id] = gone;
        Library.InsertAll(read.Heads.Where(h => h.DeletedAt is null).Select(h => HeadOf(h.Id, h.Name, h.FolderId, h.Summary, h.ModifiedAt)));

        // A stop while someone retyped a name can leave it empty, and content that uses the item then has no name to find it by.
        foreach (var r in rows.Where(r => r.Name.Length == 0)) r.Name = "No name";
        // Names come first: reading content looks up the present name of everything it links to. Themes come before the
        // rest, because their slides have names of their own.
        MediaBin.Reload();
        _updating = false;
        if (read.Made is { } made)
        {
            // The first save writes them, links every presentation to them, and says that this is done.
            GroupCatalog.All.AddRange(made.Groups);
            LabelCatalog.All.AddRange(made.Labels);
            _updating = true;
        }
        if (read.NeedsShaders)
        {
            foreach (var s in ShaderCatalog.Samples()) { s.Name = Library.FreeName(s.Name, ShaderCatalog.Taken(s.Use)); ShaderCatalog.All.Add(s); }
            _updating = true;
        }
        // Content names a background as it names a media item.
        ContentNames.Index(rows.Where(r => r.Kind != ContentKind.Theme).Select(r => (r.Kind == ContentKind.Shader && r.Json.Contains("\"Use\":\"Background\"", StringComparison.Ordinal) || r.Kind == ContentKind.Input ? ContentKind.MediaCue : r.Kind, r.Id, (Guid?)null, r.Name)));
        SavedStyles.Waits = true;
        try
        {
            foreach (var r in rows.Where(r => r.Kind == ContentKind.Theme)) Place(r);
            ContentNames.Index(ThemeCatalog.All.SelectMany(t => t.Slides.Select(s => (ContentKind.Theme, t.Id, (Guid?)s.Id, ThemeCatalog.PathOf(t, s))).Prepend((ContentKind.Theme, t.Id, null, t.Name))));
            foreach (var r in rows.Where(r => r.Kind != ContentKind.Theme)) Place(r);
        }
        finally { SavedStyles.Waits = false; }
        if (SavedStyles.All.Count > 0) foreach (var content in Catalog().Select(c => (object)c.Item).Concat(Library.All.Select(e => e.Summary))) SavedStyles.Settle(content);
        MediaBin.ShowContent();
        ContentNames.Sync();

        var current = LibrarySettings.Apply(ComputerSettings.Over(read.Settings, _paths!));
        Remember(rows);
        foreach (var (id, summary) in read.Old) if (_saved.TryGetValue(id, out var was)) _saved[id] = was with { Summary = summary };
        if (Plans.All.Count(p => !p.IsTemplate) == 0) Plans.Create("New service", NextSunday(), null);
        live.StartLibrary(Plans.All.FirstOrDefault(p => p.Id == (plan ?? current) && !p.IsTemplate) ?? Plans.Nearest!);
    }

    /// <summary>Reads one stored item and adds it to its list. Returns null when it cannot be read.</summary>
    static IContent? Place(StoredDocument row)
    {
        var live = LiveState.Current;
        return row.Kind switch
        {
            ContentKind.Theme => Into<Theme>(ThemeCatalog.All),
            ContentKind.Prop => Into<PropItem>(PropCatalog.All),
            ContentKind.StageLayout => Into<StageLayout>(StageLayout.All),
            ContentKind.LayerSet => Into<Look>(LookCatalog.All),
            ContentKind.Look => Into<LookPreset>(LookPresets.All),
            ContentKind.ClearGroup => Into<ClearGroup>(live.ClearGroups),
            ContentKind.Timer => Into<ShowTimer>(live.Timers),
            ContentKind.Message => Into<ShowMessage>(live.Messages),
            ContentKind.AudioPlaylist => Into<AudioPlaylist>(live.Playlists),
            ContentKind.Macro => Into<Macro>(live.Macros),
            ContentKind.Playlist => Into<ServicePlan>(Plans.All),
            ContentKind.Group => Into<SlideGroup>(GroupCatalog.All),
            ContentKind.Label => Into<SlideTag>(LabelCatalog.All),
            ContentKind.Shader => Into<Shader>(ShaderCatalog.All),
            ContentKind.Mask => Into<Mask>(MaskCatalog.All),
            ContentKind.Input => Into<VideoInput>(VideoInputs.All),
            ContentKind.AudioInput => Into<AudioInput>(AudioInputs.All),
            ContentKind.Capture => Into<CapturePreset>(Captures.All),
            ContentKind.Style => Into<SavedStyle>(SavedStyles.All),
            _ => NotKnown(),
        };
        // A newer version of the app made it. It stays as it is, or this version would delete it with the next save.
        IContent? NotKnown() { _unreadable.Add(new(row.Id, row.Kind, row.Name, "This version of the app does not know this kind of item.")); return null; }
        IContent? Into<T>(ICollection<T> list) where T : class, IContent
        {
            if (Try<T>(row.Id, row.Kind, row.Name, row.Json) is not { } item) return null;
            if (item.Name.Length == 0) item.Name = "No name";
            list.Add(item);
            return item;
        }
    }

    public static DateTime NextSunday() => DateTime.Today.AddDays((7 - (int)DateTime.Today.DayOfWeek) % 7).AddHours(9);

    static async Task FillStillsAsync(LibraryStore store)
    {
        try
        {
            if (!await Task.Run(() => MediaProbe.FillCacheAsync(store))) return;
            // Nobody waits for this, so only the UI thread may do it: on another one, the bin changes while somebody reads it. A test has no UI thread, and no cards.
            App.Queue?.Post(() => { if (Store == store && IsOpen) MediaBin.Reload(); });
        }
        // Stills are extra. A full disk must not stop the app over one.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        catch (Exception e) when (e is ObjectDisposedException || Store != store) { } // The library closed meanwhile.
    }

    /// <summary>Makes stills for new files, then shows them.</summary>
    public static Task RefreshStillsAsync() => Store is { } s ? FillStillsAsync(s) : Task.CompletedTask;

    /// <summary>Reads one presentation, also a deleted one that a service still uses.</summary>
    internal static ServiceItem LoadPresentation(Guid id, string title)
    {
        var row = Store is null || _suspended ? null : Store.Read(db => db.Documents.FirstOrDefault(d => d.Id == id));
        var item = row is null ? null : Try<ServiceItem>(id, ContentKind.Presentation, row.Name, row.Json);
        if (item is null)
        {
            if (row is null) _unreadable.Add(new(id, ContentKind.Presentation, title, "It is not in the library."));
            item = new ServiceItem { Id = id, Title = title, Kind = ItemKind.Presentation, IsUnreadable = true, Detail = "Cannot be read" };
            item.Slides.Add(new Slide { Group = "Problem", Text = "" });
        }
        else
        {
            // The list has the present name: a rename of the last second is not on the disk yet.
            item.Title = Library.Find(id)?.Title ?? row!.Name;
            _saved[id] = SavedRow.Of(row!);
        }
        Prepare(item);
        return item;
    }

    /// <summary>Sets what is not stored on an item that was just read: its section, and each slide's item and number.</summary>
    internal static void Prepare(ServiceItem item)
    {
        item.Section = Library.SectionName;
        for (int i = 0; i < item.Slides.Count; i++) { item.Slides[i].Item = item; item.Slides[i].Number = i + 1; }
        if (item.IsSong) SongEdit.EnsureArrangements(item);
        item.UseDefaultArrangement();
    }

    // ---- Clean up ----

    /// <summary>How long a deleted item stays in Recently deleted.</summary>
    public static readonly TimeSpan KeepDeleted = TimeSpan.FromDays(30);

    /// <summary>
    /// Runs at each start: removes what nobody can miss. That is an item deleted more than 30 days ago, and a presentation that
    /// was only ever in services and is in none now. Ensures: what a service, a slide or a playlist still uses stays, however
    /// old its delete is. Items that only use each other all go.
    /// </summary>
    static void CleanUp(LibraryStore store)
    {
        var before = DateTime.UtcNow - KeepDeleted;
        store.Write(db =>
        {
            var old = db.Documents.Where(d => d.DeletedAt != null && d.DeletedAt < before || d.Kind == ContentKind.Presentation && !d.InLibrary && d.DeletedAt == null).Select(d => d.Id).ToHashSet();
            var uses = db.References.Select(r => new { r.DocumentId, r.TargetId }).ToLookup(r => r.DocumentId, r => r.TargetId);
            // What stays, and then all that it uses, and what that uses.
            var used = new HashSet<Guid>();
            var next = new Stack<Guid>(db.Documents.Select(d => d.Id).AsEnumerable().Where(id => !old.Contains(id)));
            while (next.TryPop(out var id)) foreach (var target in uses[id]) if (used.Add(target)) next.Push(target);
            foreach (var id in old.Where(id => !used.Contains(id))) db.Documents.Where(d => d.Id == id).ExecuteDelete();
            db.Cues.RemoveRange(db.Cues.Where(c => c.DeletedAt != null && c.DeletedAt < before).AsEnumerable().Where(c => !used.Contains(c.Id)));
        });
    }

    static DateTime _backupCheck;

    /// <summary>Makes the daily backup when it is due. An app that stays open for days looks once an hour.</summary>
    static void Backup(LibraryStore store)
    {
        // A library that is read ahead. What goes wrong comes up again soon after it is open, and is then about the library that the user sees.
        if (Store is not null && Store != store) { Housekeep(() => store.BackupIfDue()); return; }
        _backupCheck = DateTime.Now.AddHours(1);
        var error = "";
        BackupErrorTitle = "No backup was made today";
        try
        {
            store.BackupIfDue();
            if (BackupFolder.Length > 0) { BackupErrorTitle = "The second backup was not made"; store.CopyBackup(BackupFolder); }
        }
        catch (Exception e) when (IsDiskError(e)) { error = e.Message; }
        if (BackupError == error) return;
        BackupError = error;
        StatusChanged?.Invoke();
    }

    /// <summary>Gives the backups a second folder, or none for "". The next tick puts the newest backup there.</summary>
    internal static void SetBackupFolder(string folder)
    {
        BackupFolder = folder;
        _backupCheck = default;
    }

    /// <summary>Makes a backup of now, also in the second folder. Throws when one of the two fails.</summary>
    public static void BackUpNow()
    {
        if (!SaveNow()) throw new IOException(SaveError);
        Store!.Backup();
        if (BackupFolder.Length > 0) Store.CopyBackup(BackupFolder);
        if (BackupError.Length == 0) return;
        BackupError = "";
        StatusChanged?.Invoke();
    }

    /// <summary>The names of what uses an item: presentations, themes, services, playlists and macros. Empty in a design scenario.</summary>
    public static IReadOnlyList<string> UsedBy(Guid id)
    {
        if (!IsOpen) return [];
        SaveNow();
        return Store!.Read(db => db.References.Where(r => r.TargetId == id && r.DocumentId != id)
            .Join(db.Documents.Where(d => d.DeletedAt == null), r => r.DocumentId, d => d.Id, (r, d) => d.Name).OrderBy(n => n).ToList());
    }

    /// <summary>
    /// For each group, the names of the presentations where its key goes to a slide and not to the group, because that slide has the same
    /// hot key. Keys has the key that each group has, or can get.
    /// </summary>
    public static ILookup<Guid, string> SlidesWithKey(List<(SlideGroup Group, char Key)> keys)
    {
        var found = new List<(Guid Group, string Name)>();
        if (IsOpen && keys.Count > 0)
        {
            SaveNow();
            foreach (var d in Store!.Read(db => db.Documents.Where(d => d.Kind == ContentKind.Presentation && d.DeletedAt == null && EF.Functions.Like(d.Json, "%\"HotKey\":\"_\"%")).OrderBy(d => d.Name).ToList()))
            {
                List<Slide> slides;
                try { slides = ContentLinks.ReadContent<ServiceItem>(d.Json).Slides; } catch (Exception e) when (e is not OutOfMemoryException) { continue; }
                foreach (var (group, key) in keys)
                {
                    var name = ContentLinks.NameIn(d.Json, group.Id) ?? group.Name;
                    if (slides.Find(s => s.Group == name) is { } first && slides.Any(s => s != first && s.KeyText == key.ToString())) found.Add((group.Id, d.Name));
                }
            }
        }
        return found.ToLookup(f => f.Group, f => f.Name);
    }

    /// <summary>One deleted item, for the Recently deleted list.</summary>
    public sealed record DeletedItem(Guid Id, ContentKind Kind, string Name, DateTime At, int UsedBy);

    public static List<DeletedItem> RecentlyDeleted()
    {
        SaveNow();
        return Store!.Read(db =>
        {
            var used = db.References.Where(r => db.Documents.Any(d => d.Id == r.DocumentId && d.DeletedAt == null)).GroupBy(r => r.TargetId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(g => g.Key, g => g.Count);
            return db.Documents.Where(d => d.DeletedAt != null).Select(d => new { d.Id, d.Kind, d.Name, d.DeletedAt }).ToList().Select(d => new DeletedItem(d.Id, d.Kind, d.Name, d.DeletedAt!.Value, used.GetValueOrDefault(d.Id)))
                .Concat(db.Cues.Where(c => c.DeletedAt != null).ToList().Select(c => new DeletedItem(c.Id, ContentKind.MediaCue, c.Name, c.DeletedAt!.Value, used.GetValueOrDefault(c.Id))))
                .OrderByDescending(d => d.At).ToList();
        });
    }

    /// <summary>
    /// Brings a deleted item back. A name that is in use now gets a number, because content names each item. Throws when the
    /// item cannot be read; it then stays deleted.
    /// </summary>
    public static void RestoreDeleted(DeletedItem item)
    {
        SaveNow();
        if (item.Kind == ContentKind.MediaCue) { Media!.Restore(new[] { item.Id }); MediaBin.Reload(); return; }
        var row = Store!.Read(db => db.Documents.FirstOrDefault(d => d.Id == item.Id));
        if (row is null) throw new InvalidDataException("It is not in the library any more.");
        if (row.Kind == ContentKind.Presentation)
        {
            Library.Deleted.Remove(row.Id);
            Library.Insert(HeadOf(row.Id, row.Name, row.FolderId, row.Summary, row.ModifiedAt));
            Library.RaiseChanged();
        }
        else if (Place(row) is { } back)
        {
            // Services may have the same name; the other kinds are found by it.
            if (row.Kind != ContentKind.Playlist) back.Name = Library.FreeName(back.Name, Catalog().Where(c => c.Kind == row.Kind && c.Item != back).Select(c => c.Item.Name));
            if (back is Shader shader) { shader.Name = Library.FreeName(shader.Name, ShaderCatalog.Taken(shader.Use, shader)); MediaBin.ShowContent(); }
            if (back is VideoInput input) { input.Name = VideoInputs.FreeName(input.Name, input); MediaBin.ShowContent(); }
            Shortcuts.GiveWay(back);
            ContentNames.Sync();
            if (row.Kind == ContentKind.ClearGroup) LiveState.Current.NotifyClearGroups();
        }
        else
        {
            _unreadable.RemoveAll(u => u.Id == row.Id); // That list is for items that are not deleted.
            throw new InvalidDataException("This version of the app cannot read it.");
        }
        Trash.Forget(row.Id); // Ctrl+Z would put a second one beside it.
        SaveNow();
    }

    static LibraryEntry HeadOf(Guid id, string name, Guid? folder, string summary, DateTime modified)
    {
        var e = new LibraryEntry { Id = id, Title = name, FolderId = Library.Folders.Any(f => f.Id == folder) ? folder : null, ModifiedAt = DateTime.SpecifyKind(modified, DateTimeKind.Utc) };
        // The summary is only a copy of the content, so a bad one is no loss: it comes back when the item opens.
        try { e.Summary = ContentJson.Read<PresentationSummary>(summary); e.SummaryJson = summary; } catch (JsonException) { }
        return e;
    }

    /// <summary>
    /// Removes deleted items for good, with the media files that nothing else plays. A presentation that a service still uses
    /// leaves the list and stays in that service.
    /// </summary>
    public static void Purge(IEnumerable<DeletedItem> items)
    {
        SaveNow();
        var list = items.ToList();
        Store!.Write(db =>
        {
            var used = db.References.Select(r => r.TargetId).ToHashSet();
            foreach (var d in list.Where(d => d.Kind != ContentKind.MediaCue))
                if (d.Kind == ContentKind.Presentation && used.Contains(d.Id))
                    db.Documents.Where(x => x.Id == d.Id && x.DeletedAt != null).ExecuteUpdate(s => s.SetProperty(x => x.DeletedAt, (DateTime?)null).SetProperty(x => x.InLibrary, false));
                else db.Documents.Where(x => x.Id == d.Id && x.DeletedAt != null).ExecuteDelete();
        });
        foreach (var d in list.Where(d => d.Kind == ContentKind.Presentation)) Library.Deleted.Remove(d.Id);
        foreach (var d in list) _saved.TryRemove(d.Id, out _);
        Media!.Purge(list.Where(d => d.Kind == ContentKind.MediaCue).Select(d => d.Id).ToList());
        // An undo of one of these deletes would bring back something that no longer has its file.
        Trash.Clear();
        MediaBin.Reload();
    }

    // ---- Save ----

    /// <summary>A document as it was last saved. Json is null for a presentation that is not loaded: its content cannot have changed.</summary>
    sealed record SavedRow(ContentKind Kind, string Name, string? Json, string Summary, Guid? FolderId, bool InLibrary, int Order, DateTime? DeletedAt)
    {
        public static SavedRow Of(StoredDocument d) => new(d.Kind, d.Name, d.Json, d.Summary, d.FolderId, d.InLibrary, d.Order, d.DeletedAt);
    }

    sealed record Change(Guid Id, SavedRow Row, IReadOnlyList<ContentLink>? Links, bool Edited);

    sealed record Batch(List<Change> Changes, List<StoredFolder> Folders, List<Guid> GoneFolders, List<StoredSetting> Settings)
    {
        public bool IsEmpty => Changes.Count + Folders.Count + GoneFolders.Count + Settings.Count == 0;
    }

    // What the database has. The writer changes these after its commit, and a new comparison waits for the writer.
    // _saved also takes a presentation that opens while a save runs.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SavedRow> _saved = [];
    static readonly Dictionary<Guid, (FolderKind Kind, string Name, int Order)> _savedFolders = [];
    static readonly Dictionary<string, string> _savedSettings = [];
    static Task? _writing;
    static DateTime _retryAt;

    static void Remember(List<StoredDocument> rows)
    {
        var bad = _unreadable.Select(u => u.Id).ToHashSet();
        foreach (var r in rows.Where(r => !bad.Contains(r.Id))) _saved[r.Id] = SavedRow.Of(r);
        foreach (var e in Library.All)
            _saved[e.Id] = new(ContentKind.Presentation, e.Title, null, e.SummaryJson, e.FolderId, true, 0, null);
        foreach (var f in Library.Folders) _savedFolders[f.Id] = (f.Kind, f.Name, f.Order);
        foreach (var (key, json) in Store!.Read(db => db.Settings.ToDictionary(s => s.Key, s => s.Json))) _savedSettings[key] = json;
    }

    /// <summary>All content in memory, for a rename that must reach every name.</summary>
    public static IEnumerable<object> Loaded()
    {
        var live = LiveState.Current;
        foreach (var i in live.Items.Concat(Library.Loaded).Distinct()) yield return i;
        // An item that is loaded gives its entry a new summary at each save.
        foreach (var e in Library.All) if (!Library.IsLoaded(e.Id)) { yield return e.Summary; e.SummaryEdited(); }
        foreach (var (_, item) in Catalog()) yield return item;
    }

    /// <summary>The items that are always loaded, in list order.</summary>
    static IEnumerable<(ContentKind Kind, IContent Item)> Catalog()
    {
        var live = LiveState.Current;
        foreach (var x in ThemeCatalog.All) yield return (ContentKind.Theme, x);
        foreach (var x in PropCatalog.All) yield return (ContentKind.Prop, x);
        foreach (var x in StageLayout.All) yield return (ContentKind.StageLayout, x);
        foreach (var x in LookCatalog.All) yield return (ContentKind.LayerSet, x);
        foreach (var x in LookPresets.All) yield return (ContentKind.Look, x);
        foreach (var x in live.ClearGroups) yield return (ContentKind.ClearGroup, x);
        foreach (var x in live.Timers) yield return (ContentKind.Timer, x);
        foreach (var x in live.Messages) yield return (ContentKind.Message, x);
        foreach (var x in live.Playlists) yield return (ContentKind.AudioPlaylist, x);
        foreach (var x in live.Macros) yield return (ContentKind.Macro, x);
        foreach (var x in Plans.All) yield return (ContentKind.Playlist, x);
        foreach (var x in GroupCatalog.All) yield return (ContentKind.Group, x);
        foreach (var x in LabelCatalog.All) yield return (ContentKind.Label, x);
        foreach (var x in ShaderCatalog.All) yield return (ContentKind.Shader, x);
        foreach (var x in MaskCatalog.All) yield return (ContentKind.Mask, x);
        foreach (var x in VideoInputs.All) yield return (ContentKind.Input, x);
        foreach (var x in AudioInputs.All) yield return (ContentKind.AudioInput, x);
        foreach (var x in Captures.All) yield return (ContentKind.Capture, x);
        foreach (var x in SavedStyles.All) yield return (ContentKind.Style, x);
    }

    /// <summary>Writes the running order on screen into the open plan.</summary>
    public static void ReadCurrentPlan()
    {
        if (Plans.All.FirstOrDefault(p => p.IsCurrent) is not { } plan) return;
        plan.Sections = [.. LiveState.Current.Service.Select(s => new PlanSection(s.Name,
            [.. s.Select(i => new PlanEntry(i.Id, i.Title, i.Arrangements.FirstOrDefault(a => a.Name == i.Arrangement)?.Id))], s.Color))];
    }

    // To look at each presentation that was ever open takes longer with each one. So the save of each second takes some of them in turn, and all of
    // them after a step of the undo list.
    const int Turn = 40;
    static bool _edited = true;
    static int _turn;
    static AppLibrary() => UndoStack.Edit.Changed += () => _edited = true;

    /// <summary>Everything that differs from what the database has.</summary>
    /// <param name="quick">Of the presentations that are open and in no service, only those whose turn it is, unless there was an edit.</param>
    static Batch Compare(bool quick = false)
    {
        quick &= !_edited;
        _edited = false;
        ContentNames.Sync();
        ReadCurrentPlan();
        var live = LiveState.Current;
        var bad = _unreadable.Select(u => u.Id).ToHashSet();
        var changes = new List<Change>();
        var seen = new HashSet<Guid>();
        var folders = Library.Folders.Select(f => f.Id).ToHashSet();

        void Add(Guid id, SavedRow row, IReadOnlyList<ContentLink>? links, bool quiet = false)
        {
            if (!seen.Add(id)) return;
            // The database empties this column itself when the folder goes, so what is remembered must do the same.
            if (row.FolderId is { } folder && !folders.Contains(folder)) row = row with { FolderId = null };
            var was = _saved.GetValueOrDefault(id);
            if (row.Json is null && was is not null) row = row with { Json = was.Json };
            if (was != row) changes.Add(new(id, row, links, !quiet && !_updating && (was is null || was.Name != row.Name || was.Json is not null && was.Json != row.Json)));
        }

        var order = new Dictionary<ContentKind, int>();
        foreach (var (kind, item) in Catalog())
        {
            int at = order[kind] = order.GetValueOrDefault(kind) + 1;
            var (json, links) = ContentLinks.Pack(item);
            Add(item.Id, new(kind, item.Name, json, "", null, true, at, null), links);
        }

        MatchTwins(live);
        HashSet<Guid> rest = [];
        if (quick && Library.Loaded.Count > Turn)
        {
            var shown = live.Items.Select(i => i.Id).ToHashSet();
            var idle = Library.Loaded.Select(i => i.Id).Where(id => !shown.Contains(id)).ToList();
            if (_turn >= idle.Count) _turn = 0;
            rest = [.. idle.Take(_turn), .. idle.Skip(_turn + Turn)];
            _turn += Turn;
        }
        foreach (var item in live.Items.Concat(Library.Loaded))
        {
            if (rest.Contains(item.Id) || seen.Contains(item.Id) || bad.Contains(item.Id)) continue;
            var entry = Library.Find(item.Id);
            var (json, links) = PackPresentation(item);
            var summary = PresentationSummary.Of(item);
            var text = ContentJson.Write(summary);
            bool deleted = Library.Deleted.TryGetValue(item.Id, out var at);
            if (entry is not null)
            {
                if (!_updating && _saved.GetValueOrDefault(item.Id) is { Json: { } was } && was != json) entry.ModifiedAt = DateTime.UtcNow;
                if (entry.SummaryJson != text) { entry.Summary = summary; entry.SummaryJson = text; }
                if (entry.Title != item.Title) Library.Rename(entry, item.Title);
            }
            Add(item.Id, new(ContentKind.Presentation, item.Title, json, text, entry is not null ? entry.FolderId : _saved.GetValueOrDefault(item.Id)?.FolderId, entry is not null || deleted, 0, deleted ? at : null), links);
        }
        foreach (var (row, item) in Users([.. seen, .. rest]))
        {
            var (json, links) = ContentLinks.Repack(row.Json, item);
            var summary = PresentationSummary.Of(item);
            var text = ContentJson.Write(summary);
            if (Library.Find(row.Id) is { } entry) (entry.Summary, entry.SummaryJson, row.Name, row.FolderId) = (summary, text, entry.Title, entry.FolderId);
            Add(row.Id, SavedRow.Of(row) with { Json = json, Summary = text }, links, quiet: true);
        }
        // A presentation that is not loaded can still move to another folder, get a new name, or go.
        foreach (var e in Library.All) Add(e.Id, new(ContentKind.Presentation, e.Title, null, e.SummaryJson, e.FolderId, true, 0, null), null);
        foreach (var (id, was) in _saved.Where(p => !seen.Contains(p.Key)).ToList())
        {
            if (was.Kind == ContentKind.Presentation)
            {
                if (Library.Deleted.TryGetValue(id, out var at)) Add(id, was with { DeletedAt = at }, null);
            }
            else if (was.DeletedAt is null) Add(id, was with { DeletedAt = DateTime.UtcNow }, null);
        }

        var changedFolders = Library.Folders.Where(f => _savedFolders.GetValueOrDefault(f.Id) != (f.Kind, f.Name, f.Order))
            .Select(f => new StoredFolder { Id = f.Id, Kind = f.Kind, Name = f.Name, Order = f.Order }).ToList();
        var goneFolders = _savedFolders.Keys.Except(Library.Folders.Select(f => f.Id)).ToList();
        var all = LibrarySettings.Read().ToList();
        ComputerSettings.Keep(all);
        var settings = all.Where(s => _savedSettings.GetValueOrDefault(s.Key) != s.Json).ToList();
        return new(changes, changedFolders, goneFolders, settings);
    }

    /// <summary>
    /// True until the groups that this app made for an old library are saved. That save only adds links: slides keep their colors,
    /// and no item counts as edited.
    /// </summary>
    static bool _updating;

    /// <summary>
    /// The presentations that are not loaded and use a name that a group, a label or a shader got just now. They have no link to it yet, so a
    /// later change of the item would not reach them. The caller stores them again, with the link.
    /// </summary>
    static List<(StoredDocument Row, ServiceItem Item)> Users(HashSet<Guid> loaded)
    {
        bool Fresh(IContent x) => _saved.GetValueOrDefault(x.Id) is not { DeletedAt: null } was || was.Name != x.Name;
        var (groups, labels) = (GroupCatalog.All.Where(Fresh).ToList(), LabelCatalog.All.Where(Fresh).ToList());
        var texts = groups.Select(g => g.Name).Concat(labels.Select(l => l.Name)).Concat(ShaderCatalog.All.Where(Fresh).Select(s => s.Name)).Distinct().Select(ContentJson.Write).ToList();
        var found = new List<(StoredDocument, ServiceItem)>();
        if (texts.Count == 0) return found;
        foreach (var row in Store!.Read(db => db.Documents.Where(d => d.Kind == ContentKind.Presentation).AsEnumerable().Where(d => !loaded.Contains(d.Id) && texts.Any(t => d.Json.Contains(t, StringComparison.Ordinal))).ToList()))
        {
            ServiceItem item;
            try { item = ContentLinks.Unpack<ServiceItem>(row.Json); } catch (Exception e) when (e is not OutOfMemoryException) { continue; }
            Prepare(item);
            foreach (var g in groups.Where(_ => !_updating))
                if (ContentLinks.NameIn(row.Json, g.Id) is null) foreach (var s in item.Slides.Where(s => s.Group == g.Name)) s.GroupColor = g.Color;
            found.Add((row, item));
        }
        return found;
    }

    /// <summary>
    /// A presentation that uses this group and has another group with the name already; null when there is none. With one name, the
    /// two would become one group.
    /// </summary>
    public static string? HasBoth(SlideGroup group, string name)
    {
        if (!IsOpen) return null;
        SaveNow();
        var text = ContentJson.Write(name);
        return Store!.Read(db => db.References.Where(r => r.TargetId == group.Id).Join(db.Documents.Where(d => d.Kind == ContentKind.Presentation && d.Json.Contains(text)), r => r.DocumentId, d => d.Id, (r, d) => new { d.Name, d.Json }).ToList())
            .FirstOrDefault(d => ContentLinks.NameIn(d.Json, group.Id) != name && ContentLinks.ReadContent<ServiceItem>(d.Json).Slides.Any(s => s.Group == name))?.Name;
    }

    /// <summary>
    /// The stored form of a presentation. Which arrangement plays belongs to the service, so for an item of a service only the
    /// arrangement marked in the library is stored here.
    /// </summary>
    static (string Json, IReadOnlyList<ContentLink> Links) PackPresentation(ServiceItem item)
    {
        // Written only when it says something new, so that a look at a song does not count as an edit.
        if (item.IsSong && !LiveState.Current.Items.Contains(item) && item.MarkedArrangement?.Name != item.Arrangement)
            item.DefaultArrangement = item.Arrangements.FirstOrDefault(a => a.Name == item.Arrangement)?.Id;
        return ContentLinks.Pack(item);
    }

    /// <summary>
    /// A service can play one presentation in two places. Each place has its own object, because its arrangement and its
    /// position are its own, but the slides are the same content. So a change in one place goes to the others here.
    /// </summary>
    static void MatchTwins(LiveState live)
    {
        bool copied = false;
        foreach (var twins in live.Items.GroupBy(i => i.Id).Where(g => g.Count() > 1))
        {
            var saved = _saved.GetValueOrDefault(twins.Key)?.Json;
            var packed = twins.Select(i => (Item: i, Json: PackPresentation(i).Json)).ToList();
            var edited = packed.FirstOrDefault(p => p.Json != saved);
            if (edited.Item is null) continue;
            foreach (var other in packed.Where(p => p.Json != edited.Json)) { other.Item.CopyFrom(ContentLinks.Unpack<ServiceItem>(edited.Json)); copied = true; }
        }
        if (copied) live.RebuildSlides();
    }

    static void Write(Batch batch)
    {
        var now = DateTime.UtcNow;
        Store!.Write(db =>
        {
            foreach (var f in batch.Folders)
                if (db.Folders.Find(f.Id) is { } known) (known.Name, known.Order) = (f.Name, f.Order); else db.Folders.Add(f);
            foreach (var id in batch.GoneFolders) if (db.Folders.Find(id) is { } gone) db.Folders.Remove(gone);
            db.SaveChanges(); // The documents below can be in a folder that is new here.
            foreach (var c in batch.Changes)
            {
                var row = db.Documents.Find(c.Id);
                if (row is null)
                {
                    if (c.Row.Json is null || c.Links is null) continue; // It was removed for good meanwhile, and there is no content to write.
                    db.Documents.Add(row = new StoredDocument { Id = c.Id, Kind = c.Row.Kind, CreatedAt = now, ModifiedAt = now });
                }
                (row.Name, row.Summary, row.FolderId, row.InLibrary, row.Order, row.DeletedAt) = (c.Row.Name, c.Row.Summary, c.Row.FolderId, c.Row.InLibrary, c.Row.Order, c.Row.DeletedAt);
                if (c.Edited) row.ModifiedAt = now;
                if (c.Row.Json is null || c.Links is null) continue;
                row.Json = c.Row.Json;
                db.References.Where(r => r.DocumentId == c.Id).ExecuteDelete();
                db.SaveChanges();
                foreach (var target in ReferencesOf(c)) db.References.Add(new() { DocumentId = c.Id, TargetId = target.Id, TargetKind = target.Kind });
            }
            foreach (var s in batch.Settings) if (db.Settings.Find(s.Key) is { } known) known.Json = s.Json; else db.Settings.Add(s);
        });
        foreach (var c in batch.Changes) _saved[c.Id] = c.Row;
        LibraryFonts.Saw(batch.Changes.Select(c => (c.Id, c.Row.Json, c.Row.DeletedAt is not null)));
        _updating = false;
        foreach (var f in batch.Folders) _savedFolders[f.Id] = (f.Kind, f.Name, f.Order);
        foreach (var id in batch.GoneFolders) _savedFolders.Remove(id);
        foreach (var s in batch.Settings) _savedSettings[s.Key] = s.Json;
    }

    static IEnumerable<(ContentKind Kind, Guid Id)> ReferencesOf(Change c)
    {
        var links = c.Links!.Select(l => (l.Kind, l.Id));
        if (c.Row.Kind == ContentKind.Playlist)
            links = links.Concat(ContentLinks.Unpack<ServicePlan>(c.Row.Json!).Sections.SelectMany(s => s.Items).Select(i => (ContentKind.Presentation, i.Presentation)));
        return links.DistinctBy(l => l.Id);
    }

    static void SetError(string text)
    {
        if (SaveError == text) return;
        SaveError = text;
        StatusChanged?.Invoke();
    }

    /// <summary>Once each second, from the window's timer: saves what changed, on another thread.</summary>
    public static void Tick()
    {
        if (!IsOpen || _writing is { IsCompleted: false } || DateTime.Now < _retryAt) return;
        var batch = Compare(quick: true);
        if (!batch.IsEmpty) { _writing = Task.Run(() => TryWrite(batch)); return; }
        SetError("");
        if (DateTime.Now >= _backupCheck && Store is { } store) _writing = Task.Run(() => Backup(store));
    }

    static bool TryWrite(Batch batch)
    {
        try { Write(batch); SetError(""); return true; }
        // The database refused: a full disk, a folder that is gone. What the pages show stays, and the next try is soon.
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            (_retryAt, _edited) = (DateTime.Now.AddSeconds(5), true);
            SetError((e as DbUpdateException)?.InnerException?.Message ?? e.Message);
            return false;
        }
    }

    /// <summary>Saves everything now and waits for it. Returns false when it could not; SaveError then says why.</summary>
    public static bool SaveNow()
    {
        if (!IsOpen) return true;
        _writing?.Wait();
        var batch = Compare();
        return batch.IsEmpty || TryWrite(batch);
    }

    /// <summary>Saves and closes, for the end of the app.</summary>
    public static void Close()
    {
        MediaImport.Cancel();
        SaveNow();
        _writing?.Wait(); // A backup can run also when nothing is saved, as under a design sample.
        LibraryFonts.Close();
        Store?.Dispose();
        Store = null;
        Media = null;
        // The next library has its own.
        (BackupFolder, BackupError, SaveError, _writing, _retryAt, _updating) = ("", "", "", null, default, false);
        ComputerSettings.Close();
    }
}
