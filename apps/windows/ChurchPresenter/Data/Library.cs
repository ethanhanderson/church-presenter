using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Data;

/// <summary>What a list shows of a presentation without its slides. Stored beside the content, so a list reads no content.</summary>
public sealed record PresentationSummary(ItemKind Kind, int Slides, string[]? GroupNames, int Arrangements, string Theme, Slide? First, Destination Destination = Destination.Slide)
{
    /// <summary>Settable, because a renamed group changes them.</summary>
    public string[]? GroupNames { get; set; } = GroupNames;
    /// <summary>The groups in short, such as "V1 C V2".</summary>
    public string Groups => string.Join(" ", (GroupNames ?? []).Select(Short));
    /// <summary>Settable, because a renamed theme changes it.</summary>
    public string Theme { get; set; } = Theme;
    /// <summary>The words of each slide that has other words than the ones before it, for the search. Null only for content from before there was one.</summary>
    public string[]? Words { get; init; }
    public SongInfo? Info { get; init; }
    public Guid? Song { get; init; }
    [SkipEmpty] public string VersionName { get; init; } = "";

    public static PresentationSummary Of(ServiceItem i) => new(i.Kind, i.Slides.Count, [.. SongEdit.Groups(i)],
        Math.Max(1, i.Arrangements.Count), i.Theme, SongEdit.Playing(i).FirstOrDefault(), i.Destination)
    {
        Words = WordsOf(i.Slides.Select(s => (s.Text, (s.StoredObjects ?? []).Where(o => o.Kind == CanvasKind.Text && !o.IsSlideText).Select(o => o.Text)))), Info = i.Info, Song = i.Song, VersionName = i.VersionName,
    };

    static string[] WordsOf(IEnumerable<(string Text, IEnumerable<string> More)> slides) =>
        [.. slides.Select(s => string.Join("\n", s.More.Prepend(s.Text).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct())).Where(t => t.Length > 0).Distinct()];

    /// <summary>A stored summary with the words of the stored content. The same text comes back when it has them, or when the content cannot be read.</summary>
    public static string WithWords(string summary, string content)
    {
        try
        {
            if (JsonNode.Parse(summary) is not JsonObject made || made.ContainsKey(nameof(Words)) || JsonNode.Parse(content)?["Content"] is not JsonObject item) return summary;
            static IEnumerable<JsonObject> Of(JsonNode? list) => (list as JsonArray ?? []).OfType<JsonObject>();
            made[nameof(Words)] = new JsonArray(WordsOf(Of(item["Slides"]).Select(s => ((string?)s["Text"] ?? "",
                Of(s["Objects"]).Where(o => (string?)o["Kind"] == nameof(CanvasKind.Text) && (bool?)o["IsSlideText"] != true).Select(o => (string?)o["Text"] ?? "")))).Select(w => (JsonNode?)w).ToArray());
            return ContentJson.Write(ContentJson.Read<PresentationSummary>(made.ToJsonString()));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { return summary; }
    }

    /// <summary>"Verse 2" as "V2", "Chorus" as "C".</summary>
    static string Short(string group) => string.Concat(group.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.IsDigit(w[0]) ? w : w[..1].ToUpperInvariant()));
}

/// <summary>One presentation in the library. The shared library browser lists these; the Show page adds them to a service.</summary>
public sealed class LibraryEntry : IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string Title { get; set; } = "";
    string IContent.Name { get => Title; set => Title = value; }
    public Guid? FolderId { get; set; }
    PresentationSummary _summary = new(ItemKind.Presentation, 0, null, 1, "", null);
    string? _summaryJson;
    public PresentationSummary Summary { get => _summary; set { _summary = value; _summaryJson = null; } }
    /// <summary>The summary as it is stored. Kept, because the app compares each entry with what is saved once each second.</summary>
    public string SummaryJson { get => _summaryJson ??= ContentJson.Write(_summary); set => _summaryJson = value; }
    /// <summary>Call after a name inside the summary changed.</summary>
    public void SummaryEdited() => _summaryJson = null;
    (string Title, PresentationSummary Summary, LibrarySearch.Text Text)? _searched;
    /// <summary>The words that a search compares, made again only after an edit.</summary>
    public LibrarySearch.Text Searched
    {
        get
        {
            if (_searched is not { } s || s.Title != Title || !ReferenceEquals(s.Summary, _summary)) _searched = s = (Title, _summary, LibrarySearch.Text.Of(this));
            return s.Text;
        }
    }
    public DateTime ModifiedAt { get; set; } = DateTime.UtcNow;

    public ItemKind Kind => Summary.Kind;
    /// <summary>Folder inside its kind, for example "Hymns" or "Christmas"; empty when it is in none.</summary>
    public string Folder => Library.FolderName(FolderId);
    /// <summary>The id that the versions of one song share. An item that is open knows it before the next save.</summary>
    public Guid? Song => Library.LoadedOf(Id) is { } item ? item.Song : Summary.Song;
    public string VersionName => Library.LoadedOf(Id) is { } item ? item.VersionName : Summary.VersionName;
    public int Slides => Summary.Slides;
    public string Groups => Summary.Groups;
    public int Arrangements => Summary.Arrangements;
    /// <summary>The theme slide the entry uses, as a path that <see cref="ThemeCatalog.For"/> resolves.</summary>
    public string Theme => Summary.Theme;
    public string ThemeText => Theme.Length > 0 ? ThemeCatalog.TextOf(Theme) : "";

    /// <summary>"Today", "Yesterday", or the date.</summary>
    public string Modified
    {
        get
        {
            var d = ModifiedAt.ToLocalTime().Date;
            return d == DateTime.Today ? "today" : d == DateTime.Today.AddDays(-1) ? "yesterday"
                : d.ToString(d.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.CurrentCulture);
        }
    }

    /// <summary>The services that use it, from today on, soonest first.</summary>
    public IReadOnlyList<string> UsedIn => Plans.Using(Id).Where(p => !p.IsTemplate && p.Date >= DateTime.Today).OrderBy(p => p.Date).Select(p => p.ShortName).ToList();

    public string KindName => Kind switch { ItemKind.Song => "Song", ItemKind.Scripture => "Scripture", ItemKind.Media => "Media", ItemKind.Cue => "Cue", _ => "Presentation" };
    public string Glyph => Summary.Destination switch { Destination.Announcements => "\uE789", Destination.Stage => "\uE7F8", _ => ServiceItem.IconOf(Kind) };
    public string SlidesText => Slides == 1 ? "1 slide" : $"{Slides} slides";
    public string Detail => Kind == ItemKind.Cue ? "Cue" : Kind == ItemKind.Song ? $"{Groups} · {Arrangements} arrangement{(Arrangements == 1 ? "" : "s")}" : SlidesText;
    public string UsedInText => UsedIn switch
    {
        [] => "Not in a service",
        { Count: > 3 } many => $"{string.Join(", ", many.Take(3))} and {many.Count - 3} more",
        var few => string.Join(", ", few),
    };
}

/// <summary>
/// The presentations of the open library and its folders. The list holds a summary of each one; the slides load when
/// something opens it. Ensures: one ServiceItem object per presentation, so a tab, the service and the library edit the
/// same thing. Only a second place in one service has its own object (see <see cref="AppLibrary"/>).
/// </summary>
public static class Library
{
    public const string SectionName = "Library";

    /// <summary>The order of names in a list: letter case does not count, and "Psalm 2" goes before "Psalm 10".</summary>
    public static StringComparer ByName { get; } = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    /// <summary>In title order.</summary>
    public static List<LibraryEntry> All { get; } = [];
    /// <summary>The folders for presentations, media and audio.</summary>
    public static List<StoredFolder> Folders { get; } = [];
    /// <summary>The presentations that were deleted, with the time. A service that uses one keeps it.</summary>
    public static Dictionary<Guid, DateTime> Deleted { get; } = [];
    static readonly Dictionary<Guid, ServiceItem> _loaded = [];

    /// <summary>Raised after an item or a folder is added, renamed, moved or deleted.</summary>
    public static event Action? Changed;
    public static void RaiseChanged() => Changed?.Invoke();

    public static LibraryEntry? Find(Guid id) => _index.GetValueOrDefault(id);
    static readonly Dictionary<Guid, LibraryEntry> _index = [];

    public static string FolderName(Guid? id) => id is { } i ? Folders.FirstOrDefault(f => f.Id == i)?.Name ?? "" : "";
    public static IEnumerable<StoredFolder> FoldersOf(FolderKind kind) => Folders.Where(f => f.Kind == kind).OrderBy(f => f.Order);

    public static void Clear() { All.Clear(); _index.Clear(); Folders.Clear(); Deleted.Clear(); _loaded.Clear(); }

    public static void Insert(LibraryEntry e)
    {
        if (!_index.TryAdd(e.Id, e)) return;
        // After the last title that is not greater.
        int low = 0, high = All.Count;
        while (low < high) { int mid = (low + high) / 2; if (ByName.Compare(All[mid].Title, e.Title) > 0) high = mid; else low = mid + 1; }
        All.Insert(low, e);
    }

    /// <summary>The same for all entries of a library that opens.</summary>
    internal static void InsertAll(IEnumerable<LibraryEntry> entries)
    {
        foreach (var e in entries) if (_index.TryAdd(e.Id, e)) All.Add(e);
        var sorted = All.OrderBy(e => e.Title, ByName).ToList();
        All.Clear();
        All.AddRange(sorted);
    }

    static void Take(LibraryEntry e) { All.Remove(e); _index.Remove(e.Id); }

    // ---- Items ----

    /// <summary>All presentations that are in memory.</summary>
    public static IReadOnlyCollection<ServiceItem> Loaded => _loaded.Values;

    internal static ServiceItem? LoadedOf(Guid id) => _loaded.GetValueOrDefault(id);

    /// <summary>Every object for this presentation. A service that plays it twice has one for each place.</summary>
    public static List<ServiceItem> Copies(Guid id) => LiveState.Current.Items.Concat(_loaded.Values).Where(i => i.Id == id).Distinct().ToList();

    public static ServiceItem Open(LibraryEntry e) => Open(e.Id, e.Title);

    /// <summary>
    /// The editable item. Ensures: the same id gives the same object. Content that cannot be read gives an item that says so,
    /// and that is never saved over the original.
    /// </summary>
    public static ServiceItem Open(Guid id, string title)
    {
        if (_loaded.TryGetValue(id, out var item)) return item;
        return _loaded[id] = AppLibrary.LoadPresentation(id, title);
    }

    /// <summary>An item to draw a library entry with: its first slide, without a load of the content.</summary>
    public static ServiceItem Look(LibraryEntry e)
    {
        if (_loaded.TryGetValue(e.Id, out var item)) return item;
        var look = new ServiceItem { Id = e.Id, Title = e.Title, Kind = e.Kind, Theme = e.Theme, Section = SectionName };
        if (e.Summary.First is { } first) { first.Item = look; first.Number = 1; look.Slides.Add(first); }
        return look;
    }

    public static bool IsLoaded(Guid id) => _loaded.ContainsKey(id);
    /// <summary>True for an item opened from the library that is not in the service.</summary>
    public static bool IsOpened(ServiceItem item) => _loaded.TryGetValue(item.Id, out var known) && ReferenceEquals(known, item) && !LiveState.Current.Items.Contains(item);

    /// <summary>
    /// The object for a new place in the open service: the library's own item, or a second object when the service has that
    /// one already. Ensures: it has the library's arrangement.
    /// </summary>
    public static ServiceItem ForService(Guid id, string title)
    {
        var item = Open(id, title);
        if (LiveState.Current.Items.Contains(item))
        {
            item = ContentLinks.Unpack<ServiceItem>(ContentLinks.Pack(item).Json);
            AppLibrary.Prepare(item);
        }
        else item.UseDefaultArrangement();
        return item;
    }

    /// <summary>Call after an item left the service. The library then shows it with its own arrangement again.</summary>
    public static void LeaveService(ServiceItem item)
    {
        item.Section = SectionName;
        // When the same presentation is still in the service in another place, that object is the one to edit from now on.
        if (LiveState.Current.Items.FirstOrDefault(i => i.Id == item.Id) is { } twin) { if (_loaded.TryGetValue(item.Id, out var known) && !LiveState.Current.Items.Contains(known)) _loaded[item.Id] = twin; }
        else { _loaded[item.Id] = item; item.UseDefaultArrangement(); }
    }

    /// <summary>Call before an item goes back in the service. Ensures: it has the edits made while it was out.</summary>
    public static void Join(ServiceItem item, string arrangement)
    {
        if (_loaded.TryGetValue(item.Id, out var known) && !ReferenceEquals(known, item)) item.CopyFrom(ContentLinks.Unpack<ServiceItem>(ContentLinks.Pack(known).Json));
        else _loaded[item.Id] = item;
        if (item.Arrangements.Any(a => a.Name == arrangement)) item.Arrangement = arrangement;
    }

    /// <summary>Makes a new item known, so it is saved. Without an entry in the list, only services show it.</summary>
    public static void Keep(ServiceItem item) => _loaded.TryAdd(item.Id, item);

    /// <summary>Puts a new presentation in the library list.</summary>
    public static LibraryEntry Add(ServiceItem item, Guid? folder = null)
    {
        Keep(item);
        if (Find(item.Id) is { } known) return known;
        var e = new LibraryEntry { Id = item.Id, Title = item.Title, FolderId = folder, Summary = PresentationSummary.Of(item) };
        Insert(e);
        RaiseChanged();
        return e;
    }

    /// <summary>Takes an entry that was never meant to stay out again, for the undo of "New presentation".</summary>
    public static void Withdraw(LibraryEntry e) { Take(e); Deleted[e.Id] = DateTime.UtcNow; RaiseChanged(); }
    public static void PutBack(LibraryEntry e)
    {
        Deleted.Remove(e.Id);
        Insert(e);
        // The song can have another title since it went.
        if (e.Song is { } song && All.Find(x => x.Song == song && x != e) is { } mate && mate.Title != e.Title) Title(e.Id, mate.Title);
        RaiseChanged();
    }

    /// <summary>
    /// Deletes a presentation from the library. It stays in Recently deleted, and each service that uses it keeps it. Ctrl+Z
    /// brings it back.
    /// </summary>
    public static void Delete(LibraryEntry e)
    {
        if (Find(e.Id) is null) return;
        AppLibrary.SaveNow(); // A rename of the last second goes to the disk with the entry still there.
        var name = SongVersions.NameOf(e);
        Withdraw(e);
        Trash.Push("library", name, () => PutBack(e), e.Id);
    }

    /// <summary>Deletes a song with all its versions, as one delete.</summary>
    public static void Delete(IReadOnlyList<LibraryEntry> versions)
    {
        if (versions is [var only]) { Delete(only); return; }
        AppLibrary.SaveNow();
        foreach (var e in versions) Withdraw(e);
        Trash.Push("library", $"{versions[0].Title} ({versions.Count} versions)", () => { foreach (var e in versions) PutBack(e); });
    }

    public static void Rename(LibraryEntry e, string title) => Rename(e.Id, title);
    public static void Rename(ServiceItem item, string title) { Keep(item); Rename(item.Id, title); }

    /// <summary>
    /// Renames a presentation everywhere it is: in the library, in the open service and in what goes to it by name. The versions of a song have one
    /// title, so all of them get it.
    /// </summary>
    static void Rename(Guid id, string title)
    {
        title = title.Trim();
        if (title.Length == 0) return;
        Title(id, title);
        if ((LoadedOf(id)?.Song ?? Find(id)?.Song) is { } song) foreach (var e in All.Where(e => e.Song == song).ToList()) Title(e.Id, title);
        ContentNames.Sync();
        LiveState.Current.RebuildSlides();
        RaiseChanged();
    }

    /// <summary>Gives one presentation its title. Requires: the caller tells the names, the service and the lists after that.</summary>
    internal static void Title(Guid id, string title)
    {
        if (Find(id) is { } e && e.Title != title)
        {
            Take(e);
            e.Title = title;
            e.ModifiedAt = DateTime.UtcNow;
            Insert(e);
        }
        foreach (var i in Copies(id)) i.Title = title;
    }

    /// <summary>A copy in the same folder, named "… copy". It is a song of its own; <see cref="SongVersions.Make"/> makes another version.</summary>
    public static LibraryEntry Duplicate(LibraryEntry e)
    {
        var item = Open(e);
        var copy = SongEdit.CopyOf(item);
        // The arrangement on the item can be the choice of the open service. A copy starts with the one marked in the library.
        if (item.MarkedArrangement is { } marked) copy.Arrangement = marked.Name;
        copy.Section = SectionName;
        copy.Title = FreeName($"{e.Title} copy", All.Select(x => x.Title));
        return Add(copy, e.FolderId);
    }

    public static string FreeName(string name, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(name)) return name;
        for (int n = 2; ; n++) if (!used.Contains($"{name} {n}")) return $"{name} {n}";
    }

    // ---- Folders ----

    public static StoredFolder AddFolder(FolderKind kind, string name)
    {
        var f = new StoredFolder
        {
            Id = Guid.CreateVersion7(), Kind = kind, Name = FreeName(name.Trim().Length > 0 ? name.Trim() : "New folder", FoldersOf(kind).Select(f => f.Name)),
            Order = Folders.Where(f => f.Kind == kind).Select(f => f.Order + 1).DefaultIfEmpty(0).Max(),
        };
        Folders.Add(f);
        FoldersChanged(f);
        return f;
    }

    public static void RenameFolder(StoredFolder f, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == f.Name) return;
        f.Name = FreeName(name, FoldersOf(f.Kind).Where(x => x != f).Select(x => x.Name));
        FoldersChanged(f);
    }

    /// <summary>Deletes a folder, not what is in it: its items are then in no folder. Ctrl+Z puts the folder and its items back.</summary>
    public static void DeleteFolder(StoredFolder f)
    {
        if (!Folders.Contains(f)) return;
        var entries = All.Where(e => e.FolderId == f.Id).ToList();
        var cues = MediaBin.Items.Where(c => c.FolderId == f.Id).ToList();
        Folders.Remove(f);
        foreach (var e in entries) e.FolderId = null;
        foreach (var c in cues) c.FolderId = null;
        FoldersChanged(f);
        Trash.Push("folders", $"folder {f.Name}", () =>
        {
            if (Folders.Any(x => x.Id == f.Id)) return;
            f.Name = FreeName(f.Name, FoldersOf(f.Kind).Select(x => x.Name));
            Folders.Add(f);
            foreach (var e in entries.Where(e => e.FolderId is null)) e.FolderId = f.Id;
            FoldersChanged(f);
            MediaBin.Move(cues.Where(c => c.FolderId is null && MediaBin.Items.Contains(c)).ToList(), f.Id);
        }, f.Id);
    }

    internal static void FoldersChanged(StoredFolder f)
    {
        // The files of a bin folder are in a folder of the same name on the disk, so the rows go first, then the files.
        if (f.Kind != FolderKind.Presentations) MediaBin.FoldersChanged();
        RaiseChanged();
    }

    public static void MoveTo(LibraryEntry e, Guid? folder)
    {
        if (e.FolderId == folder) return;
        e.FolderId = folder;
        RaiseChanged();
    }
}
