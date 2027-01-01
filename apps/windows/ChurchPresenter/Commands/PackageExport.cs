using System.Reflection;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Commands;

/// <summary>
/// What a package will have: the chosen items, and all that they use. Ensures: the content is a copy of the moment it was made, so the library can
/// change while the files are written. Make it on the UI thread.
/// </summary>
sealed class PackageExport
{
    /// <param name="File">The full path of the media file; empty when there is none.</param>
    public sealed record Item(Kind Kind, string Id, string Name, string Folder, JsonObject Content, bool IsRoot, bool OnlyInService, DateTime? Modified, MediaType? Type, Package.MediaFile? Media, string File)
    {
        public bool IsMissing => Kind.Key == "media" && File.Length == 0;
    }

    readonly List<Item> _items = [];
    readonly HashSet<string> _seen = [];
    readonly SortedSet<(string Kind, string Name)> _stays = [];
    readonly Dictionary<Guid, (DateTime Modified, StoredFile? File, bool IsAudio)> _cues;
    readonly Dictionary<Guid, DateTime> _times;

    public IReadOnlyList<Item> Items => _items;
    /// <summary>What the content names and what stays on this PC, with the word for its kind.</summary>
    public IReadOnlyCollection<(string Kind, string Name)> Stays => _stays;
    /// <summary>A line for each item that the library cannot read, so it is not in the package.</summary>
    public List<string> Problems { get; } = [];
    public IEnumerable<Item> Missing => _items.Where(i => i.IsMissing);
    public long MediaBytes { get; }
    /// <summary>The fonts that the content names, but for those that each PC has.</summary>
    public IReadOnlyList<string> Fonts { get; }
    /// <summary>The same fonts with their copies in the library. Empty before <see cref="FindFontsAsync"/>.</summary>
    public IReadOnlyList<LibraryFont> FontFiles { get; private set; } = [];
    /// <summary>The name of the first chosen item, and how many more there are.</summary>
    public string Title { get; }

    /// <summary>Throws a CommandException when the library cannot save now, or when there is nothing to put in a package.</summary>
    public PackageExport(IEnumerable<(Kind Kind, string Id)> roots)
    {
        Editor.SaveFirst();
        var store = AppLibrary.Store!;
        _times = store.Read(db => db.Documents.Select(d => new { d.Id, d.ModifiedAt }).ToDictionary(d => d.Id, d => d.ModifiedAt));
        _cues = store.Read(db => db.Cues.AsNoTracking().Include(c => c.File).Where(c => c.DeletedAt == null).ToList()).ToDictionary(c => c.Id, c => (c.ModifiedAt, c.File, c.IsAudio));
        var paths = store.Paths;
        var next = new Queue<(Kind Kind, string Id, string Name, bool IsRoot)>(roots.Select(r => (r.Kind, r.Id, "", true)));
        while (next.TryDequeue(out var n))
        {
            if (!_seen.Add($"{n.Kind.Key} {n.Id}")) continue;
            try
            {
                if (Take(n.Kind, n.Id, n.Name, n.IsRoot, paths) is not { } item) continue;
                _items.Add(item);
                foreach (var link in n.Kind.Uses(n.Id))
                    if (Of(link) is { } kind) next.Enqueue((kind, link.Id.ToString(), link.Name, false));
                    else if (link.Kind is not (ContentKind.Presentation or ContentKind.MediaCue)) _stays.Add((Word(link.Kind), link.Name));
                    else if (VideoInputs.All.Find(v => v.Id == link.Id) is { } input) _stays.Add(("Video input", input.Name));
            }
            catch (CommandException e) { Problems.Add(e.Message); }
        }
        if (_items.Count == 0) throw CommandException.Invalid(Problems.Count > 0 ? string.Join(" ", Problems) : "There is nothing to put in a package.");
        MediaBytes = _items.Where(i => i.File.Length > 0).DistinctBy(i => i.Media!.Sha256).Sum(i => i.Media!.Bytes);
        Fonts = Package.FontsIn(_items.Select(i => i.Content)).Where(f => !LibraryFonts.IsOfInterface(f)).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var chosen = _items.Where(i => i.IsRoot).ToList();
        Title = chosen is [var one] ? one.Kind.Key == "playlist" ? Plans.All.First(p => p.Id.ToString() == one.Id).ShortName : one.Name : $"{chosen[0].Name} and {chosen.Count - 1} more";
    }

    static string Word(ContentKind kind) => Ui(kind switch { ContentKind.AudioInput => "microphone", ContentKind.LayerSet => "layer set", ContentKind.ClearGroup => "clear group", _ => kind.ToString().ToLowerInvariant() });
    static string Ui(string word) => Controls.Ui.Sentence(word);

    /// <summary>The kind that goes along for a link; null for a thing that stays, or that is deleted.</summary>
    static Kind? Of(ContentLink link)
    {
        var kind = link.Kind == ContentKind.MediaCue && ShaderCatalog.All.Any(s => s.Id == link.Id) ? Kinds.Of("shader") : Kinds.Of(link.Kind);
        if (!Package.Moves(kind)) return null;
        // A service can play a presentation that is not in the list, or one that was deleted from it.
        return kind == Kinds.Presentation || kind.Item(link.Id.ToString()) is not null ? kind : null;
    }

    Item? Take(Kind kind, string id, string name, bool isRoot, LibraryPaths paths)
    {
        var guid = Guid.Parse(id);
        var listed = kind.Item(id);
        bool only = kind == Kinds.Presentation && Library.Find(guid) is null;
        // The slides load here with the right title, before something else asks for them without one.
        if (only) name = listed?.Name ?? Library.Open(guid, name).Title;
        else if (listed is null) return null;
        else name = listed.Name;
        var content = Package.Strip(kind, kind.Content(id));
        if (kind.Key != "media") return new(kind, id, name, listed?.Folder ?? "", content, isRoot, only, _times.TryGetValue(guid, out var at) ? at : null, null, null, "");
        if (!_cues.TryGetValue(guid, out var cue)) return null;
        var file = cue.File is { } f && File.Exists(paths.Full(f.Path)) ? paths.Full(f.Path) : "";
        return new(kind, id, name, listed!.Folder, content, isRoot, false, cue.Modified, cue.File?.Type ?? (cue.IsAudio ? MediaType.Audio : MediaType.Video),
            cue.File is { } facts ? new(facts.OriginalName.Length > 0 && Path.GetExtension(facts.OriginalName).Equals(facts.Extension, StringComparison.OrdinalIgnoreCase) ? facts.OriginalName : name + facts.Extension, facts.Sha256, facts.Bytes) : null, file);
    }

    /// <summary>Looks for the fonts. The library gets a copy of those that came to the content just now.</summary>
    public async Task FindFontsAsync()
    {
        await LibraryFonts.LookAsync();
        FontFiles = Fonts.Select(LibraryFonts.Find).OfType<LibraryFont>().ToList();
    }

    /// <summary>Writes the package on another thread. Throws what a disk throws; the file is then not there.</summary>
    /// <param name="without">The fonts that do not go along; null for those that the user left out the last time.</param>
    public async Task WriteAsync(string file, bool withMedia = true, IProgress<double>? progress = null, CancellationToken cancel = default, IReadOnlySet<string>? without = null)
    {
        using var job = LongJobs.Begin("An export", cancel);
        cancel = job.Token;
        if (FontFiles.Count == 0 && Fonts.Count > 0) await FindFontsAsync();
        var fonts = FontFiles.Where(f => !(without ?? LibraryFonts.LeftOut).Contains(f.Family)).SelectMany(f => f.Files).DistinctBy(f => f.Sha256).ToList();
        var media = withMedia ? _items.Where(i => i.File.Length > 0).DistinctBy(i => i.Media!.Sha256).ToDictionary(i => i.Media!.Sha256, i => i.File) : [];
        var head = new Package.Head(Package.Format, Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "", Title, DateTime.UtcNow, _items.Select(i => new Package.Entry(i.Kind.Key, i.Id, i.IsRoot, i.Modified, i.OnlyInService, i.Type,
            i.Media is { } m ? media.ContainsKey(m.Sha256) ? m with { Path = $"media/{m.Sha256}{Path.GetExtension(m.Name).ToLowerInvariant()}" } : m : null)).ToArray(),
            fonts.Select(f => new Package.FontEntry([.. LibraryFonts.FamiliesOf(f)], f.Facts.Name, f.Facts.Extension, f.Sha256, f.Bytes)).ToArray());
        foreach (var f in fonts) media[f.Sha256] = f.File;
        var content = new JsonArray(_items.Select(i =>
        {
            var doc = new JsonObject { ["kind"] = i.Kind.Key, ["id"] = i.Id, ["name"] = i.Name };
            if (i.Folder.Length > 0) doc["folder"] = i.Folder;
            doc["content"] = Json.Copy(i.Content);
            return (JsonNode?)doc;
        }).ToArray());
        await Task.Run(() => Package.Write(file, head, content, media, progress, cancel), cancel);
    }
}
