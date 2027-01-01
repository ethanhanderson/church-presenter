using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Commands;

/// <summary>How an item of a package stands to this library.</summary>
enum PackageState { New, Same, Different }

/// <summary>What the import does with an item. Leave keeps the library as it is; the content of the package then uses the item that is here.</summary>
enum PackageChoice { Add, Replace, Both, Leave }

/// <summary>
/// A package, compared with the open library. Nothing changes before <see cref="RunAsync"/>. That uses the same checks as an agent's apply, and is
/// one undo step. Use it on the UI thread.
/// </summary>
sealed partial class PackageImport
{
    public sealed class Item
    {
        internal required Package.Packed Packed { get; init; }
        public string Folder => Packed.Folder;
        /// <summary>The day of a service, as the package has it.</summary>
        public string? Date => Kind.Key == "playlist" ? Packed.Content["Date"]?.ToString() : null;
        public Kind Kind => Packed.Kind;
        public string Name => Packed.Name;
        public Package.Entry Entry => Packed.Entry;
        public PackageState State { get; internal set; }
        /// <summary>The item of this library that it is or that has its name.</summary>
        public Listed? Here { get; internal set; }
        /// <summary>It is the same item, and not only one with the same name.</summary>
        public bool IsById { get; internal set; }
        public DateTime? HereModified { get; internal set; }
        /// <summary>Why a change of the item here changes the screens now; null when it does not.</summary>
        public string? OnAir { get; internal set; }
        /// <summary>What can be done with it; the first one is what the app proposes.</summary>
        public IReadOnlyList<PackageChoice> Choices { get; internal set; } = [];
        public PackageChoice Choice { get; set; }
        /// <summary>Why it cannot come in; empty when it can. It is left out then.</summary>
        public string Problem { get; internal set; } = "";
        /// <summary>The package has the item, but not its media file, and this library has no such file.</summary>
        public bool IsWithoutFile { get; internal set; }
        public bool Comes => Choice != PackageChoice.Leave && Problem.Length == 0;
        internal Guid NewId { get; } = Guid.CreateVersion7();
    }

    Dictionary<string, Item> _byId = [];
    readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);

    public string File { get; }
    public long Bytes { get; }
    /// <summary>The macros that come in with a trigger, so they can run without a click.</summary>
    public IReadOnlyList<string> Starts { get; private set; } = [];
    /// <summary>The items are in the app. When <see cref="RunAsync"/> threw all the same, only the save of them failed, and the app tries that again.</summary>
    public bool IsIn { get; private set; }
    /// <summary>The service that somebody chose for the package, after it came in.</summary>
    public ServicePlan? Service { get; private set; }
    public Package.Head Head { get; }
    public IReadOnlyList<Item> Items { get; }
    /// <summary>The names that the content uses and that this library will not have, with the word for the kind.</summary>
    public IReadOnlyList<(string Kind, string Name)> Unknown { get; private set; } = [];
    /// <summary>The fonts that the coming content needs and that this PC does not have.</summary>
    public IReadOnlyList<string> Fonts { get; private set; } = [];
    /// <summary>Those of <see cref="Fonts"/> that the package or this library has as files, so the user can install them after the import.</summary>
    public IReadOnlyList<string> Installable => Fonts.Where(f => _fonts.Any(e => e.Families.Contains(f, StringComparer.OrdinalIgnoreCase)) || LibraryFonts.Find(f) is { Files.Count: > 0 }).ToList();
    /// <summary>A line for each font file that did not come in. The content came all the same.</summary>
    public List<string> FontProblems { get; } = [];
    readonly List<Package.FontEntry> _fonts;

    PackageImport(string file, Package.Head head, List<Package.Packed> items)
    {
        (File, Bytes, Head, Items) = (file, new FileInfo(file).Length, head, items.Select(p => new Item { Packed = p }).ToList());
        _fonts = (head.Fonts ?? []).Where(f => f is { IsGood: true }).DistinctBy(f => f.Sha256).ToList();
        if (head.Fonts?.Count(f => f is not { IsGood: true }) is > 0 and var bad) _badFonts = bad == 1 ? "1 font is not described well." : $"{bad} fonts are not described well.";
    }
    readonly string _badFonts = "";

    /// <summary>Reads a package and compares it. Throws a CommandException when it cannot.</summary>
    public static async Task<PackageImport> OpenAsync(string file)
    {
        var (head, items) = await Task.Run(() => Package.Read(file));
        var import = new PackageImport(file, head, items);
        import.Compare();
        return import;
    }

    // ---- Compare ----

    /// <summary>Looks at the library again, and proposes a choice for each item.</summary>
    public void Compare()
    {
        Editor.SaveFirst();
        var store = AppLibrary.Store!;
        var times = store.Read(db => db.Documents.Select(d => new { d.Id, d.ModifiedAt }).ToList()).ToDictionary(d => d.Id.ToString(), d => d.ModifiedAt);
        var cues = store.Read(db => db.Cues.AsNoTracking().Include(c => c.File).ToList()).ToDictionary(c => c.Id.ToString());
        var files = store.Read(db => db.Files.Select(f => new { f.Sha256, f.Path }).ToList()).Where(f => System.IO.File.Exists(store.Paths.Full(f.Path))).Select(f => f.Sha256).ToHashSet();
        _used.Clear();
        _used.UnionWith(times.Keys.Concat(cues.Keys).Concat(Library.Folders.Select(f => f.Id.ToString())));

        var lists = Items.Select(i => i.Kind).Distinct().ToDictionary(k => k, k => k.List().ToLookup(l => l.Name, StringComparer.OrdinalIgnoreCase));
        var ids = lists.ToDictionary(l => l.Key, l => l.Value.SelectMany(g => g).ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase));
        _byId = Items.ToDictionary(i => i.Entry.Id, StringComparer.OrdinalIgnoreCase);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var i in Items)
        {
            (i.Here, i.IsById, i.HereModified, i.OnAir, i.Problem) = (ids[i.Kind].GetValueOrDefault(i.Entry.Id), false, null, null, "");
            if (i.Here is not null) { i.IsById = true; claimed.Add(i.Here.Id); }
        }
        // The presentations go before the services, because a service is the same only with the same presentations.
        foreach (var i in Items.OrderBy(i => i.Kind.Order))
        {
            if (!i.IsById)
            {
                // Two songs can have one title. The one that is the same goes before the one that is not.
                var named = lists[i.Kind][i.Name].Where(l => !claimed.Contains(l.Id) && IsSamePlace(i, l)).ToList();
                i.Here = named.Find(l => IsSame(i, l, cues)) ?? named.FirstOrDefault();
                if (i.Here is not null) claimed.Add(i.Here.Id);
                // Only a service that is not open has it, so no list shows it.
                else if (i.Entry.OnlyInService && Library.Find(Guid.Parse(i.Entry.Id)) is null && Plans.Using(Guid.Parse(i.Entry.Id)).Any())
                {
                    Library.Open(Guid.Parse(i.Entry.Id), i.Name);
                    var hidden = new Listed(i.Entry.Id, i.Name);
                    if (IsSame(i, hidden, cues)) (i.Here, i.IsById) = (hidden, true);
                }
            }
            if (i.Here is { } here)
            {
                i.HereModified = i.Kind.Key == "media" ? cues.GetValueOrDefault(here.Id)?.ModifiedAt : times.TryGetValue(here.Id, out var at) ? at : null;
                i.OnAir = i.Kind.OnAir(here.Id);
            }
            // A group or a label is a name and a color. Those here win, or an import would paint the slides of the whole library.
            i.State = i.Here is null ? PackageState.New : i.Kind.Key is "group" or "label" || IsSame(i, i.Here, cues) ? PackageState.Same : PackageState.Different;
            i.IsWithoutFile = i.Entry.Type is not null && i.State == PackageState.New && (i.Entry.File is not { } f || f.Path is null && !files.Contains(f.Sha256));
            i.Choices = i.State switch
            {
                PackageState.New => new[] { PackageChoice.Add, PackageChoice.Leave },
                PackageState.Same => new[] { PackageChoice.Leave },
                _ => Differing(i, cues),
            };
            i.Choice = i.Choices[0];
        }
        Check();
    }

    static PackageChoice[] Differing(Item i, Dictionary<string, StoredCue> cues)
    {
        // Another picture with the same name. Content that shows the one here must not get the other one without a word.
        if (i.Kind.Key == "media" && i.Entry.File?.Sha256 != cues.GetValueOrDefault(i.Here!.Id)?.File?.Sha256) return [PackageChoice.Both, PackageChoice.Leave];
        // The newer one is what the user worked on last. What is on the screens does not change by itself.
        if (i.IsById) return i.OnAir is null && i.Entry.Modified > i.HereModified ? [PackageChoice.Replace, PackageChoice.Leave, PackageChoice.Both] : [PackageChoice.Leave, PackageChoice.Replace, PackageChoice.Both];
        // Two songs with one title are most often two songs. Two themes with one name are most often the same idea on two PCs.
        return i.Kind.Key is "presentation" or "playlist" ? [PackageChoice.Both, PackageChoice.Leave, PackageChoice.Replace] : [PackageChoice.Leave, PackageChoice.Replace, PackageChoice.Both];
    }

    /// <summary>Most services have one name, so only the date tells them apart.</summary>
    static bool IsSamePlace(Item i, Listed here) => i.Kind.Key != "playlist" || i.Kind.Content(here.Id) is var now && DateOf(now) == DateOf(i.Packed.Content);
    static (string?, string?) DateOf(JsonObject plan) => (plan["Date"]?.ToString(), plan["IsTemplate"]?.ToString());

    bool IsSame(Item i, Listed here, Dictionary<string, StoredCue> cues) => here.Name == i.Name
        && (i.Kind.Key != "playlist" || Shows(i.Packed.Content).Select(id => _byId.GetValueOrDefault(id) is { Here: { } one } p && (p.IsById || p.State == PackageState.Same) ? one.Id : id)
            .SequenceEqual(Shows(i.Kind.Content(here.Id)), StringComparer.OrdinalIgnoreCase))
        && (i.Kind.Key != "media" || i.Entry.File?.Sha256 == cues.GetValueOrDefault(here.Id)?.File?.Sha256)
        && Plain(Alone(i, i.Packed.Content)) == Plain(Alone(i, Package.Strip(i.Kind, i.Kind.Content(here.Id))));

    /// <summary>A song that only has the same title and the same content is the same here, also when one of the two libraries joined it with other versions.</summary>
    static JsonObject Alone(Item i, JsonObject content)
    {
        if (i.IsById || i.Kind != Kinds.Presentation || !content.ContainsKey(nameof(ServiceItem.Song))) return content;
        content = (JsonObject)Json.Copy(content);
        content.Remove(nameof(ServiceItem.Song));
        return content;
    }

    /// <summary>The ids of the presentations of a service, in order.</summary>
    static List<string> Shows(JsonObject plan) => (plan["Sections"] as JsonArray)?.OfType<JsonObject>().SelectMany(s => (s["Items"] as JsonArray)?.OfType<JsonObject>() ?? []).Select(e => e["Presentation"]?.ToString() ?? "").ToList() ?? [];

    /// <summary>Content as text, with a number for each id. Two libraries that made the same thing gave it other ids.</summary>
    static string Plain(JsonObject content)
    {
        var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        return Id().Replace(content.ToJsonString(Json.Text), m => $"id{(ids.TryGetValue(m.Value, out var n) ? n : ids[m.Value] = ids.Count)}");
    }
    [GeneratedRegex("[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")] private static partial Regex Id();

    // ---- Check ----

    /// <summary>
    /// Finds out what would happen with the choices of now. Call it after a change of a choice. Ensures: an item that cannot come in says why, and
    /// so does an item that needs it.
    /// </summary>
    public void Check()
    {
        foreach (var i in Items) i.Problem = "";
        while (true)
        {
            var batch = new Batch { Force = true, KeepsIds = true, Map = MapOf(out var names) };
            int bad = Items.Count(i => i.Problem.Length > 0);
            Prepare(batch, names, (item, e) => item.Problem = Reason(item, e.Message));
            if (Items.Count(i => i.Problem.Length > 0) > bad) continue;
            foreach (var later in batch.Later) later();
            Unknown = batch.Unknown.Select(u => (Kinds.WordFor(u.Kind).Replace('-', ' '), u.Name)).Order().ToList();
            Fonts = Package.FontsIn(Items.Where(i => i.Comes).Select(i => i.Packed.Content)).Where(f => !Controls.Editor.FontFacts.Has(f)).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
            Starts = Items.Where(i => i.Comes && i.Kind.Key == "macro" && i.Packed.Content["Triggers"] is JsonArray { Count: > 0 }).Select(i => i.Name).ToList();
            return;
        }
    }

    /// <summary>Most often an item needs another one that stays out, and then this names it. The other messages are for a file that this app cannot read.</summary>
    string Reason(Item item, string message)
    {
        if (message.StartsWith($"{item.Name}: ", StringComparison.Ordinal)) message = message[(item.Name.Length + 2)..];
        return Items.FirstOrDefault(i => i != item && !i.Comes && i.Here is null && message.Contains(i.Name, StringComparison.Ordinal)) is { } need
            ? $"It uses {need.Name} ({PackageText.One(need.Kind).ToLowerInvariant()}), which stays out." : $"This app cannot read it: {message}";
    }

    static bool IsMedia(Item i) => i.Kind.Key == "media";
    /// <summary>What the content of other items calls it. A background and a media item have one kind of name.</summary>
    static ContentKind NameKind(Item i) => i.Kind.Key switch
    {
        "media" => ContentKind.MediaCue,
        "shader" when i.Packed.Content[nameof(Shader.Use)]?.ToString() is null or nameof(ShaderUse.Background) => ContentKind.MediaCue,
        _ => Enum.GetValues<ContentKind>().First(k => Kinds.WordFor(k) == i.Kind.Key),
    };

    /// <summary>The name that each item gets, and how the names in the content of the package follow.</summary>
    Func<ContentKind, string, string> MapOf(out Dictionary<Item, string> names)
    {
        names = [];
        var taken = new Dictionary<ContentKind, HashSet<string>>();
        var map = new Dictionary<(ContentKind, string), string>();
        foreach (var i in Items)
        {
            var kind = NameKind(i);
            if (!taken.TryGetValue(kind, out var used))
                taken[kind] = used = new((kind switch
                {
                    ContentKind.MediaCue => ShaderCatalog.Taken(ShaderUse.Background),
                    ContentKind.Shader => ShaderCatalog.Taken(ShaderUse.Filter),
                    _ => i.Kind.List().Select(l => l.Name),
                }).ToList(), StringComparer.OrdinalIgnoreCase);
            string name;
            if (!i.Comes) { if (i.Here is null) continue; name = i.Here.Name; }
            else if (i.Choice == PackageChoice.Replace && !i.IsById) name = i.Here!.Name;
            // A service has a date beside its name, and two new songs of one package can have one title.
            else if (i.Choice != PackageChoice.Both && (i.Kind.Key == "playlist" || i.Kind == Kinds.Presentation && i.Choice == PackageChoice.Add)) name = i.Name;
            else name = Library.FreeName(i.Name, i.Choice == PackageChoice.Replace ? used.Where(n => n != i.Here!.Name) : used);
            if (i.Comes) { names[i] = name; used.Add(name); }
            if (name != i.Name) map.TryAdd((kind, i.Name), name);
        }
        return (kind, name) => map.TryGetValue((kind, name), out var now) ? now
            : kind == ContentKind.Theme && name.IndexOf('/') is > 0 and var at && map.TryGetValue((kind, name[..at]), out var theme) ? theme + name[at..] : name;
    }

    Guid IdOf(Item i) => i.Choice == PackageChoice.Both || _used.Contains(i.Entry.Id) ? i.NewId : Guid.Parse(i.Entry.Id);

    /// <summary>Checks all items that come and says what they change. Changes nothing.</summary>
    /// <param name="wrong">Gets each item that cannot come in, with the reason.</param>
    List<Change> Prepare(Batch batch, Dictionary<Item, string> names, Action<Item, CommandException> wrong)
    {
        var changes = new List<Change>();
        var folders = new HashSet<(FolderKind, string)>();
        var keys = new HashSet<string>();
        var coming = Items.Where(names.ContainsKey).ToList();
        var presentations = Items.Where(i => i.Kind == Kinds.Presentation && (i.Comes || i.Here is not null))
            .ToDictionary(i => i.Entry.Id, i => (Id: i.Comes && i.Choice != PackageChoice.Replace ? IdOf(i).ToString() : i.Here!.Id, Item: i), StringComparer.OrdinalIgnoreCase);

        // The folders that the new items are in.
        foreach (var i in coming.Where(i => i.Choice != PackageChoice.Replace && i.Packed.Folder.Length > 0 && !i.Entry.OnlyInService))
        {
            var holds = i.Entry.Type switch { null => FolderKind.Presentations, MediaType.Audio => FolderKind.Audio, _ => FolderKind.Media };
            var name = i.Packed.Folder;
            if (Library.FoldersOf(holds).Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) || !folders.Add((holds, name.ToUpperInvariant()))) continue;
            changes.Add(Kinds.Of("folder").Prepare(new(Kinds.Of("folder"), null, null, name, null, new JsonObject { ["Holds"] = holds.ToString() }, name), batch));
        }

        SavedStyles.Coming = batch.Styles;
        try
        {
            var media = new List<(Document, MediaKind)>();
            // A shader can use another one, in any order. When one is wrong, the next look at the choices leaves it out here.
            foreach (var i in coming.Where(i => IsMedia(i) || i.Kind.Key == "shader")) batch.Names.Add((NameKind(i), names[i]));
            foreach (var i in coming.OrderBy(i => i.Kind.Order))
            {
                try
                {
                    var doc = DocumentOf(i, names[i], presentations, keys, batch);
                    if (i.Entry.OnlyInService && i.Choice != PackageChoice.Replace) batch.OnlyInServices.Add(Guid.Parse(doc.Id!));
                    if (!IsMedia(i) || i.Choice == PackageChoice.Replace) { changes.Add(i.Kind.Prepare(doc, batch)); continue; }
                    var one = (doc, i.Entry.Type switch { MediaType.Audio => MediaKind.Audio, MediaType.Image => MediaKind.Image, _ => MediaKind.Video });
                    // Alone first, so that one that is wrong does not stop the others.
                    var alone = new Batch { Force = true, KeepsIds = true, Map = batch.Map };
                    alone.Names.UnionWith(batch.Names);
                    foreach (var f in batch.Folders) alone.Folders.Add(f.Key, f.Value);
                    Kinds.Media.Arrive(new[] { one }, alone);
                    media.Add(one);
                }
                catch (CommandException e) { wrong(i, e); }
            }
            // After the folders, and before what shows them.
            if (media.Count > 0) changes.InsertRange(folders.Count, Kinds.Media.Arrive(media, batch));
        }
        finally { SavedStyles.Coming = []; }
        return changes;
    }

    Document DocumentOf(Item i, string name, Dictionary<string, (string Id, Item Item)> presentations, HashSet<string> keys, Batch batch)
    {
        bool replaces = i.Choice == PackageChoice.Replace;
        var id = replaces ? i.Here!.Id : IdOf(i).ToString();
        var content = (JsonObject)Json.Copy(i.Packed.Content);
        // An item that got another id is a second one, and two items never share the id of a part.
        if (!replaces && id == i.NewId.ToString() && !IsMedia(i) && i.Kind.Key != "playlist") content = Kinds.NewIds(content);
        switch (i.Kind.Key)
        {
            case "playlist":
                foreach (var section in (content["Sections"] as JsonArray)?.OfType<JsonObject>() ?? [])
                {
                    if (section["Items"] is not JsonArray list) continue;
                    foreach (var entry in list.OfType<JsonObject>().ToList())
                    {
                        // One that the user leaves out, or that the package does not have.
                        if (entry["Presentation"]?.ToString() is not { } old || !presentations.TryGetValue(old, out var to)) { list.Remove(entry); continue; }
                        (entry["Presentation"], entry["Title"]) = (to.Id, null);
                        if (entry["Arrangement"]?.ToString() is { } plays && !Arrangements(to.Item, to.Id).Contains(plays, StringComparer.OrdinalIgnoreCase)) entry.Remove("Arrangement");
                    }
                }
                // The folder of the music group comes with the songs in it, and not without them.
                if (content[nameof(ServicePlan.SongFolder)]?.ToString() is { } group && !batch.Folders.ContainsKey((FolderKind.Presentations, group.ToUpperInvariant())) && !Library.FoldersOf(FolderKind.Presentations).Any(f => f.Name.Equals(group, StringComparison.OrdinalIgnoreCase)))
                    content.Remove(nameof(ServicePlan.SongFolder));
                break;
            case "presentation":
                // One that takes the place of another song stays a version of what that one is. One that gets another title here is a song of its own.
                if (replaces && !i.IsById) content.Remove(nameof(ServiceItem.Song));
                else if (Guid.TryParse(content[nameof(ServiceItem.Song)]?.ToString(), out var song) && (name != i.Name || !replaces && Library.All.Any(e => e.Song == song && e.Title != name))) content.Remove(nameof(ServiceItem.Song));
                // The user makes such a layer in the settings. Without it the words go to the layer of all slides.
                if (content[nameof(ServiceItem.OwnLayer)]?.ToString() is { Length: > 0 } layer && LiveState.Current.Places.All(l => l.Kind != LayerKind.Slides || l.Key != layer))
                {
                    content.Remove(nameof(ServiceItem.OwnLayer));
                    if (content[nameof(ServiceItem.Destination)]?.ToString() == nameof(Destination.Own)) content.Remove(nameof(ServiceItem.Destination));
                }
                break;
            case "macro" or "group":
                object source = i.Kind.Key == "macro" ? new Macro { Id = Guid.Parse(id) } : new SlideGroup { Id = Guid.Parse(id) };
                if (content["Shortcut"]?.ToString() is { Length: > 0 } key && (!keys.Add($"{i.Kind.Key} {key}") || Shortcuts.Problem(key, source) is not null)) content["Shortcut"] = "";
                break;
        }
        return new(i.Kind, id, null, name, replaces ? null : i.Kind.Folders is null || i.Entry.OnlyInService ? null : i.Packed.Folder, content, i.Name);
    }

    static IEnumerable<string> Arrangements(Item i, string id) => i.Comes ? (i.Packed.Content["Arrangements"] as JsonArray)?.Select(a => a?["Name"]?.ToString() ?? "").ToList() ?? []
        : PresentationKind.Open(id).Arrangements.Select(a => a.Name).ToList();

    // ---- Run ----

    /// <summary>
    /// Brings in the items, as one undo step. Ensures: on an error or a cancel the library is as before, and a CommandException or an
    /// OperationCanceledException says so. Only a caller that may change the live output can change what is on the screens.
    /// </summary>
    /// <param name="by">Who imports; null is the caller of the command that runs.</param>
    public async Task<JsonObject> RunAsync(IProgress<(string File, double Part)>? progress = null, CancellationToken cancel = default, Caller? by = null)
    {
        using var job = LongJobs.Begin("An import of a package", cancel);
        cancel = job.Token;
        Check();
        Editor.SaveFirst();
        var caller = by ?? Caller.Now;
        if (!caller.CanGoLive && Items.FirstOrDefault(i => i.Comes && i.Choice == PackageChoice.Replace && i.OnAir is not null) is { } live) throw CommandException.Live($"{live.Name}: {live.OnAir}");
        var (store, paths) = (AppLibrary.Media!, AppLibrary.Store!.Paths);
        var files = Items.Where(i => i.Comes && IsMedia(i) && i.Choice != PackageChoice.Replace).ToList();
        var added = new List<Guid>();
        var fonts = new List<StoredFont>();
        var shelf = LibraryFonts.Store;
        try
        {
            if (files.Count > 0) await Task.Run(() => Copy(files, store, paths, added, progress, cancel), CancellationToken.None);
            if (shelf is not null) await StageFonts(shelf, fonts, cancel);
            // The library can have changed during a long copy.
            Editor.SaveFirst();
            if (!ReferenceEquals(store, AppLibrary.Media)) throw new CommandException("not-open", "Another library is open now, so nothing was imported.");
            var batch = new Batch { Force = true, KeepsIds = true, Map = MapOf(out var names) };
            var changes = Prepare(batch, names, (_, e) => throw e);
            var before = UndoStack.Edit.UndoTime;
            JsonObject result;
            try { result = Caller.As(caller, () => Editor.Commit(changes, batch, false, $"Import {Head.Title}")); }
            finally
            {
                IsIn = UndoStack.Edit.UndoTime != before;
                if (IsIn && fonts.Count > 0) { var kept = fonts.ToList(); fonts.Clear(); await KeepFonts(shelf!, kept); }
            }
            if (Fonts.Count > 0) await LibraryFonts.LookAsync();
            Service = Items.FirstOrDefault(i => i.Comes && i.Entry.IsRoot && i.Kind.Key == "playlist") is { } plan
                ? Plans.All.FirstOrDefault(p => p.Id.ToString() == (plan.Choice == PackageChoice.Replace ? plan.Here!.Id : IdOf(plan).ToString())) : null;
            return result;
        }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { throw new CommandException("not-saved", $"Nothing was imported. {(e.InnerException ?? e).Message}"); }
        finally
        {
            foreach (var f in fonts) shelf!.Drop(f);
            // Those that did not get into the bins. After a step that worked there are none.
            var lost = added.Where(id => MediaBin.Items.All(b => b.Id != id)).ToList();
            if (lost.Count > 0) await Task.Run(() => { try { store.Delete(lost); store.Purge(lost); } catch (Exception e) when (AppLibrary.IsDiskError(e)) { } }, CancellationToken.None);
            AppLibrary.RefreshStillsAsync().Watch();
        }
    }

    void Copy(List<Item> files, MediaStore store, LibraryPaths paths, List<Guid> added, IProgress<(string, double)>? progress, CancellationToken cancel)
    {
        long all = Math.Max(1, files.Sum(i => i.Entry.File?.Path is null ? 0 : i.Entry.File.Bytes)), done = 0;
        long free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(paths.Root))!).AvailableFreeSpace;
        if (all > free) throw new IOException($"The media needs {all >> 20:N0} MB, and the disk has {free >> 20:N0} MB.");
        using var zip = Package.Open(File);
        foreach (var i in files)
        {
            cancel.ThrowIfCancellationRequested();
            var f = i.Entry.File;
            var entry = f?.Path is { } path ? zip.GetEntry(path) ?? throw new InvalidDataException($"The package has no file {f.Name}.") : null;
            long before = done;
            var report = f is null || progress is null ? null : new Report(p => progress.Report((f.Name, (before + p * f.Bytes) / all)));
            var id = IdOf(i);
            store.Stage(id, i.Entry.Type == MediaType.Audio, f?.Name ?? i.Name, f?.Sha256 ?? "", f?.Bytes ?? 0, entry is null ? null : entry.Open, file => MediaProbe.Read(file, paths, out _), report, cancel);
            added.Add(id);
            if (entry is not null) done += f!.Bytes;
        }
    }

    /// <summary>
    /// Takes out the fonts that the coming content names, and puts them beside the fonts of the library. Ensures: each one is a font that may be copied
    /// and that has the family that the content wants. One that is not stays out, and <see cref="FontProblems"/> says so. The content does not wait for it.
    /// </summary>
    Task StageFonts(FontStore shelf, List<StoredFont> staged, CancellationToken cancel)
    {
        FontProblems.Clear();
        if (_badFonts.Length > 0) FontProblems.Add(_badFonts);
        var needs = Package.FontsIn(Items.Where(i => i.Comes).Select(i => i.Packed.Content));
        var files = _fonts.Where(f => f.Families.Any(needs.Contains)).ToList();
        return files.Count == 0 ? Task.CompletedTask : Task.Run(() =>
        {
            var here = shelf.All().Select(f => f.Sha256).ToHashSet();
            long room = Package.MostFontBytes;
            using var zip = Package.Open(File);
            foreach (var f in files.Where(f => !here.Contains(f.Sha256)))
            {
                cancel.ThrowIfCancellationRequested();
                var why = (room -= f.Bytes) < 0 ? "the package has too many fonts" : zip.GetEntry(f.Place) is { } entry ? Take(f, entry) : "its file is not in the package";
                if (why is not null) FontProblems.Add($"{f.Name}: {why}.");
            }
        }, CancellationToken.None);

        string? Take(Package.FontEntry f, ZipArchiveEntry entry)
        {
            try
            {
                using var from = entry.Open();
                if (shelf.Stage(from, f.Bytes, f.Sha256, cancel) is not { } font) return "its file is damaged, or its maker does not allow copies";
                if (f.Families.Where(needs.Contains).All(n => LibraryFonts.FamiliesOf(font).Contains(n, StringComparer.OrdinalIgnoreCase))) { staged.Add(font); return null; }
                shelf.Drop(font);
                return "its file has another font";
            }
            catch (InvalidDataException) { return "its file is damaged"; }
        }
    }

    /// <summary>The content is in, so a disk that refuses a font now is only a line in <see cref="FontProblems"/>.</summary>
    Task KeepFonts(FontStore shelf, List<StoredFont> staged) => Task.Run(() =>
    {
        foreach (var f in staged)
            try { shelf.Keep(f); }
            catch (Exception e) when (AppLibrary.IsDiskError(e)) { shelf.Drop(f); FontProblems.Add($"{f.Facts.Name}: {e.Message}"); }
    });

    /// <summary>Progress{T} sends each step through the UI thread. The receiver decides that here.</summary>
    sealed class Report(Action<double> to) : IProgress<double> { void IProgress<double>.Report(double value) => to(value); }
}
