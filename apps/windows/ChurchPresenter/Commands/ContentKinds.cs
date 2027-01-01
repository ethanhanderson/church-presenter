using System.Collections;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>A kind whose items are all in memory in one list: themes, timers, macros and so on. A new one is an entry in <see cref="Kinds"/>.</summary>
sealed class ListKind<T> : Kind where T : class, IContent
{
    public required Func<IList> Items { get; init; }
    public required ContentKind Stored { get; init; }
    /// <summary>The kind of name that content uses for an item, when that is not Stored.</summary>
    public Func<T, ContentKind>? NamedAs { get; init; }
    public Func<T, string> Detail { get; init; } = _ => "";
    /// <summary>Throws a problem that the format allows and the app does not.</summary>
    public Action<T, Action<string>> Check { get; init; } = (_, _) => { };
    public Func<T, string?> Live { get; init; } = _ => null;
    /// <summary>Runs after a change to an item. The value tells whether the item was the live look.</summary>
    public Action<T, bool> Changed { get; init; } = (_, _) => { };
    /// <summary>Runs after undo took a new item away.</summary>
    public Action<T> Withdrawn { get; init; } = _ => { };
    public Func<T, string> Keep { get; init; } = _ => "";
    public required Action<T> Remove { get; init; }
    /// <summary>Why a new item changes the live output by itself, or null.</summary>
    public Func<T, string?> Arrives { get; init; } = _ => null;
    /// <summary>Facts about an item that nobody can write.</summary>
    public Func<T, JsonObject?> Facts { get; init; } = _ => null;

    public override Type ContentType => typeof(T);
    IEnumerable<T> All => Items().Cast<T>();
    T Of(string id) => All.First(i => i.Id == Guid.Parse(id));
    public override Listed? Item(string id) => Guid.TryParse(id, out var guid) && All.FirstOrDefault(i => i.Id == guid) is { } i ? new(i.Id.ToString(), i.Name, "", Detail(i)) : null;

    public override IEnumerable<Listed> List() => All.Select(i => new Listed(i.Id.ToString(), i.Name, "", Detail(i)));
    public override JsonObject Content(string id) => View(Of(id));
    public override JsonObject? Info(string id) => Facts(Of(id));
    public override string? OnAir(string id) => Live(Of(id));
    public override string Kept(string id) => Keep(Of(id));
    public override void Delete(string id) => Remove(Of(id));
    public override IEnumerable<ContentLink> Uses(string id) => ContentLinks.Pack(Of(id)).Links;

    JsonObject View(T item)
    {
        var json = Json.Of(item);
        foreach (var p in Hidden.Append("Id").Append("Name")) json.Remove(p);
        return json;
    }

    public override Change Prepare(Document doc, Batch batch)
    {
        var now = Target(doc, batch);
        var name = NameFor(doc, now, batch);
        if (doc.Folder is { Length: > 0 }) throw CommandException.Invalid($"{doc.Where}: a {Key} is in no folder.");
        var json = Whole(doc, now is null ? null : Content(now.Id));
        var id = now is null ? NewId(doc, batch, ref json) : Guid.Parse(now.Id);
        (json["Id"], json["Name"]) = (id.ToString(), name);
        var next = (T)Parse(json, typeof(T), doc.Where);
        if (batch.Map is { } map) ContentLinks.Visit(next, map);
        Check(next, problem => throw CommandException.Invalid($"{doc.Where}: {problem}"));
        ShaderRules.Check(next, batch, problem => throw CommandException.Invalid($"{doc.Where}: {problem}"));
        // A setter can correct a value that the document left out only when it runs, so a new item goes through its stored form.
        if (now is null) next = ContentLinks.Unpack<T>(ContentLinks.Pack(next).Json);
        batch.Names.Add((NamedAs?.Invoke(next) ?? Stored, name));
        if (now is null && next is SavedStyle style) batch.Styles.Add(style);
        if (next is Theme theme) foreach (var s in theme.Slides) batch.Names.Add((Stored, ThemeCatalog.PathOf(theme, s)));

        var after = ContentLinks.Pack(next).Json;
        var known = new Dictionary<Guid, object>();
        Change change;
        if (now is null)
            change = Change(doc, null, id.ToString(), name, "", View(next), () => { Items().Add(next); Changed(next, false); }, () => { Items().Remove(next); Withdrawn(next); }, Arrives(next));
        else
        {
            var item = Of(now.Id);
            var before = ContentLinks.Pack(item).Json;
            void Put(string content)
            {
                bool wasLook = LiveState.Current.LiveLook is { } look && ReferenceEquals(look, item);
                ContentCopy.Into(item, ContentLinks.Unpack<T>(content), known);
                Changed(item, wasLook);
            }
            change = Change(doc, now, now.Id, name, "", View(next), () => Put(after), () => Put(before), Live(item));
        }
        change.Notes.AddRange(ShaderRules.Notes(next));
        batch.Later.Add(() => NoteNames(next, batch, change.Notes));
        return change;
    }
}

/// <summary>Presentations. The library's list has only a summary of each one, so this reads the slides when it needs them.</summary>
sealed class PresentationKind : Kind
{
    public override Type ContentType => typeof(ServiceItem);
    static LiveState Live => LiveState.Current;
    /// <summary>The items with a live slide, one for each layer that takes slides at most. They can be from the service that was open before.</summary>
    internal static IEnumerable<ServiceItem> OnAirNow => Live.SlidesTaken.Select(s => s.Item).Distinct().Where(Live.IsOnAir);

    /// <summary>Those in the library, and those that only the open service has.</summary>
    public override IEnumerable<Listed> List() =>
        Library.All.Select(Line).Concat(Live.Items.Where(i => Library.Find(i.Id) is null).DistinctBy(i => i.Id).Select(Line));

    /// <summary>With one that only a service has which is not open. No list shows it.</summary>
    public override Listed? Item(string id) => !Guid.TryParse(id, out var guid) ? null : Library.Find(guid) is { } e ? Line(e)
        : Live.Items.FirstOrDefault(i => i.Id == guid) is { } only ? Line(only) : Library.IsLoaded(guid) && !Library.Deleted.ContainsKey(guid) ? new(guid.ToString(), Open(id).Title) : null;
    static Listed Line(LibraryEntry e) => new(e.Id.ToString(), e.Title, e.Folder, e.Song is not null && SongVersions.Of(e).Count > 1 ? $"{e.KindName}, {e.SlidesText}, version {SongVersions.Label(e)}" : $"{e.KindName}, {e.SlidesText}");
    static Listed Line(ServiceItem i) => new(i.Id.ToString(), i.Title, "", "Only in the open service");

    public static ServiceItem Open(string id)
    {
        var guid = Guid.Parse(id);
        var item = Live.Items.FirstOrDefault(i => i.Id == guid) ?? Library.Open(guid, Library.Find(guid)?.Title ?? "");
        if (AppLibrary.Unreadable.FirstOrDefault(u => u.Id == guid) is { } bad) throw CommandException.Invalid($"The library cannot read {bad.Name}: {bad.Problem}");
        return item;
    }

    public override JsonObject Content(string id) => View(Open(id));
    public override string? OnAir(string id) => Guid.Parse(id) is var guid && OnAirNow.Any(i => i.Id == guid) ? "A slide of it is on the screens." : null;
    public override void Delete(string id)
    {
        if (Library.Find(Guid.Parse(id)) is not { } e) throw CommandException.Invalid("It is only in the open service. Take it out of the playlist.");
        Library.Delete(e);
    }

    public override IEnumerable<ContentLink> Uses(string id) => ContentLinks.Pack(Open(id)).Links;

    static JsonObject View(ServiceItem item)
    {
        var json = Json.Of(item);
        foreach (var p in new[] { "Id", "Title", "KnownGroups", "Glyph", "Detail" }) json.Remove(p);
        // The words are in the slide. A second copy in the words object would make an agent change one of the two.
        foreach (var words in Words(json)) words.Object.Remove("Text");
        return json;
    }

    static IEnumerable<(JsonObject Slide, JsonObject Object, int At)> Words(JsonObject json)
    {
        int at = 0;
        foreach (var s in (json["Slides"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            foreach (var o in (s["Objects"] as JsonArray)?.OfType<JsonObject>().Where(o => o["IsSlideText"] is JsonValue v && v.TryGetValue<bool>(out var yes) && yes) ?? []) yield return (s, o, at);
            at++;
        }
    }

    public override Change Prepare(Document doc, Batch batch)
    {
        var now = Target(doc, batch);
        // The versions of a song have one title, so another presentation with the title is no mistake there.
        var song = doc.Content.ContainsKey(nameof(ServiceItem.Song)) ? Guid.TryParse(doc.Content[nameof(ServiceItem.Song)]?.ToString(), out var given) ? given : null : now is null ? (Guid?)null : Open(now.Id).Song;
        var name = NameFor(doc, now, batch, unique: song is null);
        var entry = now is null ? null : Library.Find(Guid.Parse(now.Id));
        if (now is not null && entry is null && doc.Folder is { Length: > 0 }) throw CommandException.Invalid($"{doc.Where}: it is only in the open service, so it is in no folder.");
        var folder = FolderFor(doc, entry?.FolderId, batch);
        var json = Whole(doc, now is null ? null : Content(now.Id));
        var id = now is null ? NewId(doc, batch, ref json) : Guid.Parse(now.Id);
        Fill(json, now is null ? null : Open(now.Id));
        foreach (var (slide, words, at) in Words(json))
        {
            if (words["Text"] is { } text && !JsonNode.DeepEquals(text, slide["Text"])) throw CommandException.Invalid($"{doc.Where}: content.Slides[{at}]: the words are in Slides[{at}].Text. Leave out Text in the words object.");
            words["Text"] = slide["Text"]?.DeepClone();
        }
        (json["Id"], json["Title"]) = (id.ToString(), name);
        var next = (ServiceItem)Parse(json, typeof(ServiceItem), doc.Where);
        if (batch.Map is { } map) ContentLinks.Visit(next, map);
        CheckItem(next, json, now is null ? null : Open(now.Id), doc.Where);
        // A new title for a version that is one already goes to all of them.
        if (next.Song is { } joins && (now is null || Open(now.Id).Song != joins) && Library.All.FirstOrDefault(e => e.Song == joins && e.Id != id) is { } mate && mate.Title != name)
            throw CommandException.Invalid($"{doc.Where}: the versions of a song have one title, and the song of content.Song is \"{mate.Title}\". Use that name, and content.VersionName for what is different.");
        if (next.Song is { } one && !batch.Songs.TryAdd(one, name) && batch.Songs[one] != name) throw CommandException.Invalid($"{doc.Where}: the versions of a song have one title, and another document gives the same content.Song the name \"{batch.Songs[one]}\".");
        ShaderRules.Check(next, batch, problem => throw CommandException.Invalid($"{doc.Where}: {problem}"));
        return ChangeTo(doc, now, next, name, folder, batch);
    }

    /// <summary>Gives a new slide what the app gives one: the color of its group, and a background of its kind.</summary>
    static void Fill(JsonObject json, ServiceItem? now)
    {
        var kind = Enum.TryParse<ItemKind>(json["Kind"]?.ToString(), true, out var k) ? k : ItemKind.Song;
        var known = now?.Slides.Select(s => s.Id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var slides = (json["Slides"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
        var look = slides.Find(s => s["BgA"] is not null);
        foreach (var s in slides.Where(s => s["Id"] is not { } id || !known.Contains(id.ToString())))
        {
            var group = s["Group"]?.ToString() ?? "";
            if (kind == ItemKind.Cue) (s["Group"], s["IsMedia"]) = (s["Group"]?.DeepClone() ?? LiveState.CueGroup, true);
            s["GroupColor"] ??= slides.Find(x => x != s && x["Group"]?.ToString() == group && x["GroupColor"] is not null)?["GroupColor"]?.DeepClone()
                ?? ContentJson.ColorOf(kind == ItemKind.Scripture ? GroupPalette.Plum : GroupCatalog.ColorOf(group));
            s["BgA"] ??= look?["BgA"]?.DeepClone() ?? "#1F2937";
            s["BgB"] ??= look?["BgB"]?.DeepClone() ?? "#0B1220";
            s["IsTransparent"] ??= look?["IsTransparent"]?.DeepClone() ?? kind is ItemKind.Song or ItemKind.Scripture;
        }
    }

    static void CheckItem(ServiceItem item, JsonObject json, ServiceItem? now, string where)
    {
        void Wrong(string problem) => throw CommandException.Invalid($"{where}: {problem}");
        if (now is not null && now.Kind != item.Kind) Wrong($"it is a {now.Kind}, and that cannot change. Make a new item.");
        if (item.Slides.Count == 0) Wrong("it needs at least one slide.");
        foreach (var (name, side) in new[] { ("Width", item.Width), ("Height", item.Height) })
            if (json[name] is JsonValue asked && !(asked.TryGetValue(out double v) && v == side)) Wrong($"content.{name} is a whole number from {SlideSize.Least} to {SlideSize.Most}.");
        if (item.Kind == ItemKind.Cue && (item.Slides.Count > 1 || item.Slides[0] is { Media: not null } or { Text.Length: > 0 })) Wrong("a cue has one slide with Actions, and no Text and no Media. An action {\"$type\": \"cue\", \"Source\": …} plays a file.");
        if (item.IsToDo && (item.Kind != ItemKind.Cue || item.Slides[0].Actions.Count > 0)) Wrong("content.IsToDo is for a cue without Actions, which only keeps a place in the service.");
        if (item.IsToDo) item.Slides[0].IsEnabled = false; // The arrow keys pass it.
        CheckLength(item, now, where);
        if (!item.IsSong && (item.Song is not null || item.VersionName.Length > 0)) Wrong("content.Song and content.VersionName are for the Kind Song.");
        if (item.Slides.Select(s => s.Id).Distinct().Count() < item.Slides.Count) Wrong("two slides have the same Id. Leave out the Id of a new slide.");
        if (item.Destination == Destination.Own && (now is null || (now.Destination, now.OwnLayer) != (item.Destination, item.OwnLayer)) && Live.Places.All(l => l.Kind != LayerKind.Slides || l.Key != item.OwnLayer))
            Wrong($"content.OwnLayer: no layer of the Kind Slides has the key \"{item.OwnLayer}\". The setting layers has them, and a new one starts there.");
        if (item.Seconds is < 0 or > ServiceItem.LongestSeconds) Wrong($"content.Seconds goes from 0 to {ServiceItem.LongestSeconds}.");
        if (item.Slides.FindIndex(s => s.Seconds is < 0 or > ServiceItem.LongestSeconds) is >= 0 and var slow) Wrong($"content.Slides[{slow}].Seconds goes from 0 to {ServiceItem.LongestSeconds}.");
        for (int i = 0; i < item.Slides.Count; i++)
        {
            var s = item.Slides[i];
            if (s.Group.Trim().Length == 0) Wrong($"content.Slides[{i}] needs a Group, such as \"Verse 1\".");
            // A key that is no letter or digit can be in an old library. It does nothing there, so only a new one is refused.
            if (s.HotKey.Length > 0 && now?.Slides.Find(x => x.Id == s.Id)?.HotKey != s.HotKey)
                s.HotKey = Shortcuts.SlideKey(s.HotKey)?.ToString() ?? throw CommandException.Invalid($"{where}: content.Slides[{i}].HotKey: \"{s.HotKey}\" is not one letter A to Z or one digit.");
            if (s.StoredObjects is { } objects)
            {
                // get leaves out the default words object, so an agent that adds a picture to such a slide sends a list without it.
                if (objects.All(o => !o.IsSlideText)) objects.Insert(0, CanvasObject.SlideText(s));
                if (objects.Count(o => o.IsSlideText) > 1) Wrong($"content.Slides[{i}].Objects has more than one text object with IsSlideText true. A slide has one, for its words.");
            }
            if (json["Slides"]?[i]?["Actions"] is JsonArray actions && actions.Count > s.Actions.Count) Wrong($"content.Slides[{i}].Actions has a step that only a macro can have. Put it in a macro and run that.");
        }
        if (item.Arrangements.Select(a => a.Id).Distinct().Count() < item.Arrangements.Count) Wrong("two arrangements have the same Id.");
        if (item.Arrangements.Any(a => a.Name.Trim().Length == 0) || item.Arrangements.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() < item.Arrangements.Count) Wrong("each arrangement needs a name of its own.");
        if (item.DefaultArrangement is { } marked && item.Arrangements.All(a => a.Id != marked)) Wrong("content.DefaultArrangement is not the Id of an arrangement here.");
    }

    /// <summary>The limit of the New from text dialog. An item that has more already can stay as long as it is.</summary>
    public static void CheckLength(ServiceItem item, ServiceItem? now, string where)
    {
        if (item.Slides.Count > Math.Max(SongEdit.MostSlides, now?.Slides.Count ?? 0)) throw CommandException.Invalid($"{where}: it has {item.Slides.Count} slides. One item can have at most {SongEdit.MostSlides}. Make more than one item.");
    }

    /// <summary>The change that gives a presentation the content of another copy. Requires: next is a copy that nothing else uses.</summary>
    /// <param name="now">The presentation, or null to make it.</param>
    /// <summary>A new presentation. A null folder is no folder.</summary>
    public Change ChangeTo(Document doc, ServiceItem next, string? folder, Batch batch) => ChangeTo(doc, null, next, next.Title, folder is null ? null : FolderOf(doc, null, batch), batch);

    public Change ChangeTo(Document doc, Listed? now, ServiceItem next, string name, Guid? folder, Batch batch)
    {
        AppLibrary.Prepare(next);
        next.KnownGroups = SongEdit.Groups(next);
        next.Detail = next.Kind switch
        {
            ItemKind.Presentation => next.Slides.Count == 1 ? "1 slide" : $"{next.Slides.Count} slides",
            ItemKind.Cue => next.Slides[0].Actions.Count == 1 ? "1 action" : $"{next.Slides[0].Actions.Count} actions",
            ItemKind.Scripture when next.Scripture is { } s => s.LastVerse == s.FirstVerse ? "1 verse" : $"{s.LastVerse - s.FirstVerse + 1} verses",
            _ => "",
        };
        batch.Names.Add((ContentKind.Presentation, name));
        batch.Presentations[name] = next.Id;
        batch.Titles[next.Id] = name;
        batch.Arrangements[next.Id] = next.Arrangements.ToList();
        var folderName = batch.Folders.FirstOrDefault(f => f.Value == folder && f.Key.Item1 == FolderKind.Presentations).Key.Item2 is { } made ? doc.Folder! : Library.FolderName(folder);
        Change change;
        // It has no entry in the list. The save drops it when no service uses it any more.
        if (now is null && batch.OnlyInServices.Contains(next.Id)) change = Change(doc, null, next.Id.ToString(), name, "", View(next), () => Library.Keep(next), () => { }, null);
        else if (now is null)
        {
            LibraryEntry? entry = null;
            change = Change(doc, null, next.Id.ToString(), name, folderName, View(next),
                () => { if (entry is null) entry = Library.Add(next, folder); else Library.PutBack(entry); }, () => Library.Withdraw(entry!), null);
        }
        else
        {
            var id = next.Id;
            var entry = Library.Find(id);
            var item = Open(now.Id);
            var (before, after) = (ContentLinks.Pack(item).Json, ContentLinks.Pack(next).Json);
            var (wasName, wasFolder) = (now.Name, entry?.FolderId);
            // A slide that goes and comes back is the same object again, so older undo steps that hold it still work.
            var known = new Dictionary<ServiceItem, HashSet<Slide>>();
            void Put(string content, string title, Guid? to)
            {
                foreach (var copy in Library.Copies(id))
                {
                    if (!known.TryGetValue(copy, out var slides)) known[copy] = slides = [];
                    slides.UnionWith(copy.Slides);
                    copy.Slides.AddRange(slides.Where(s => copy.Slides.All(x => x.Id != s.Id)).DistinctBy(s => s.Id).ToList());
                    copy.CopyFrom(ContentLinks.Unpack<ServiceItem>(content));
                    if (copy.IsSong) SongEdit.EnsureArrangements(copy);
                    slides.UnionWith(copy.Slides);
                    copy.Title = title;
                }
                Library.Rename(item, title);
                if (Library.Find(id) is { } e) Library.MoveTo(e, to);
                Live.RebuildSlides();
            }
            change = Change(doc, now, now.Id, name, folderName, View(next), () => Put(after, name, folder), () => Put(before, wasName, wasFolder), OnAir(now.Id));
        }
        foreach (var keyed in next.Slides.Where(s => s.KeyText.Length > 0).DistinctBy(s => s.KeyText))
            if (Shortcuts.SlideNote(keyed) is { } note) change.Notes.Add($"Slide {keyed.Number}: {note}");
        change.Notes.AddRange(ShaderRules.Notes(next));
        var groups = SongEdit.Groups(next);
        if (next.IsSong)
        {
            foreach (var g in groups.Where(g => next.Arrangements.All(a => !a.Order.Contains(g)))) change.Notes.Add($"The group \"{g}\" is in no arrangement, so the show does not play it.");
            foreach (var a in next.Arrangements) foreach (var g in a.Order.Except(groups)) change.Notes.Add($"The arrangement \"{a.Name}\" has the group \"{g}\", which has no slide.");
        }
        batch.Later.Add(() => NoteNames(next, batch, change.Notes));
        return change;
    }

    /// <summary>The folder that a document gives, or the one that the presentation is in.</summary>
    public Guid? FolderOf(Document doc, Listed? now, Batch batch) => FolderFor(doc, now is null ? null : Library.Find(Guid.Parse(now.Id))?.FolderId, batch);

    /// <summary>A copy to try a change on. Nothing else uses it.</summary>
    public static ServiceItem Copy(string id)
    {
        var copy = ContentLinks.Unpack<ServiceItem>(ContentLinks.Pack(Open(id)).Json);
        AppLibrary.Prepare(copy);
        return copy;
    }
}

/// <summary>Services and templates: which presentations, in which order.</summary>
sealed class PlaylistKind : Kind
{
    // The stored form has only ids. This form has the names that a person reads, and takes either.
    sealed record Entry(string? Title = null, Guid? Presentation = null, string? Arrangement = null);
    sealed record Section(string? Name = null, Entry[]? Items = null, Windows.UI.Color? Color = null);
    sealed record Playlist(DateTime? Date = null, bool IsTemplate = false, Section[]? Sections = null, string? SongFolder = null);

    public override Type ContentType => typeof(Playlist);
    static ServicePlan Plan(string id) => Plans.All.First(p => p.Id.ToString() == id);

    public override IEnumerable<Listed> List() => Plans.All.OrderBy(p => p.IsTemplate).ThenBy(p => p.Date).Select(p => new Listed(p.Id.ToString(), p.Name, "", $"{(p.IsTemplate ? "Template" : p.Date.ToString("yyyy-MM-dd HH:mm"))}, {p.ItemsText}{(p.IsCurrent ? ", open" : "")}"));
    public override Listed Find(string idOrName)
    {
        // Most services have one name every week, so the name with a date is a name too: "Sunday worship 2026-12-27".
        var dated = Plans.All.Where(p => !p.IsTemplate && $"{p.Name} {p.Date:yyyy-MM-dd}".Equals(idOrName, StringComparison.OrdinalIgnoreCase)).ToList();
        return dated.Count == 1 ? List().First(i => i.Id == dated[0].Id.ToString()) : base.Find(idOrName);
    }

    public override JsonObject Content(string id) => View(Plan(id));
    static JsonObject View(ServicePlan plan) => Json.Of(new Playlist(plan.IsTemplate ? null : plan.Date, plan.IsTemplate, [.. plan.Sections.Select(s => new Section(s.Name,
        [.. s.Items.Select(i => new Entry(TitleOf(i), i.Presentation, i.Arrangement is { } a ? Arrangement(i, a) : null))], s.Color))], plan.SongFolderName is { Length: > 0 } folder ? folder : null));
    static string TitleOf(PlanEntry e) => Library.Find(e.Presentation)?.Title ?? LiveState.Current.Items.FirstOrDefault(i => i.Id == e.Presentation)?.Title ?? e.Title;
    static string? Arrangement(PlanEntry e, Guid id) => Arrangements(e.Presentation, e.Title).FirstOrDefault(a => a.Id == id)?.Name;
    /// <summary>None for a presentation that this command still has to make: it is not in the library yet, so nothing can open it.</summary>
    static IEnumerable<SongArrangement> Arrangements(Guid id, string title) =>
        LiveState.Current.Items.FirstOrDefault(i => i.Id == id) is { } item ? item.Arrangements
        : Library.Find(id) is not null || Library.Deleted.ContainsKey(id) || Plans.Using(id).Any() ? Library.Open(id, title).Arrangements : [];

    public override IEnumerable<ContentLink> Uses(string id) => Plan(id).Sections.SelectMany(s => s.Items).Select(i => new ContentLink(ContentKind.Presentation, i.Presentation, TitleOf(i)));
    public override string? OnAir(string id) => Plan(id).IsCurrent && PresentationKind.OnAirNow.Any() ? "This service is open, and a slide of it is on the screens." : null;
    public override string Kept(string id) => Plan(id).IsCurrent ? "it is the open service" : "";
    public override void Delete(string id) => Plans.Delete(Plan(id));

    public override Change Prepare(Document doc, Batch batch)
    {
        var now = Target(doc, batch);
        var name = NameFor(doc, now, batch, unique: false);
        if (doc.Folder is { Length: > 0 }) throw CommandException.Invalid($"{doc.Where}: a playlist is in no folder.");
        var given = (Playlist)Parse(Whole(doc, now is null ? null : Content(now.Id)), ContentType, doc.Where);
        var plan = now is null ? null : Plan(now.Id);
        if (plan is not null && plan.IsTemplate != given.IsTemplate) throw CommandException.Invalid($"{doc.Where}: a service cannot become a template, or a template a service. Make a new playlist.");
        // A template keeps the date that it has, because nothing shows it.
        var date = given.Date ?? plan?.Date ?? default;
        if (!given.IsTemplate && date.Year < 1900) throw CommandException.Invalid($"{doc.Where}: content.Date is missing. Write the local time, such as 2026-12-27T09:00:00.");
        if (!batch.Force && Plans.All.Any(p => p != plan && p.IsTemplate == given.IsTemplate && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && p.Date == date))
            throw new CommandException("conflict", $"{doc.Where}: there is a playlist with this name and date. Use --force to have two.");
        if (!batch.Taken.Add($"playlist {name} {date:s} {given.IsTemplate}")) throw CommandException.Invalid($"{doc.Where}: two documents are the same service.");

        var notes = new List<string>();
        var sections = (given.Sections ?? []).Select((s, i) => new PlanSection(s.Name ?? "Service", [.. (s.Items ?? []).Select((e, j) => Resolve(e, $"{doc.Where}: content.Sections[{i}].Items[{j}]", batch, notes))], s.Color)).ToArray();
        if (sections.Length == 0) sections = [new("Service", [])];
        var group = FolderNamed(FolderKind.Presentations, given.SongFolder ?? "", batch, $"{doc.Where}: content.SongFolder");
        var next = new ServicePlan { Id = plan?.Id ?? (batch.KeepsIds && Guid.TryParse(doc.Id, out var own) ? own : Guid.CreateVersion7()), Name = name, Date = date, IsTemplate = given.IsTemplate, Sections = sections, SongFolder = group };
        if (plan is { IsCurrent: true } && PresentationKind.OnAirNow.FirstOrDefault(live => sections.All(s => s.Items.All(i => i.Presentation != live.Id))) is { } live)
            throw new CommandException("in-use", $"{doc.Where}: {live.Title} is on the screens, so it cannot leave the open service.");
        Change change;
        if (plan is null) change = Change(doc, null, next.Id.ToString(), name, "", View(next), () => Plans.All.Add(next), () => Plans.All.Remove(next), null);
        else
        {
            var before = (plan.Name, plan.Date, plan.Sections, plan.SongFolder);
            void Put((string Name, DateTime Date, PlanSection[] Sections, Guid? SongFolder) to)
            {
                (plan.Name, plan.Date, plan.Sections, plan.SongFolder) = to;
                if (plan.IsCurrent) LiveState.Current.RefillService(plan);
            }
            change = Change(doc, now, now!.Id, name, "", Named(View(next), given), () => Put((name, date, sections, group)), () => Put(before), OnAir(now.Id));
        }
        change.Notes.AddRange(notes);
        return change;
    }

    /// <summary>The arrangement of a presentation that this command changes can be one that only the documents know.</summary>
    static JsonObject Named(JsonObject view, Playlist given)
    {
        for (int i = 0; i < (given.Sections?.Length ?? 0); i++)
            for (int j = 0; j < (given.Sections![i].Items?.Length ?? 0); j++)
                if (given.Sections[i].Items![j].Arrangement is { Length: > 0 } name && view["Sections"]![i]!["Items"]![j] is JsonObject e && e["Arrangement"] is null) e["Arrangement"] = name;
        return view;
    }

    static PlanEntry Resolve(Entry e, string where, Batch batch, List<string> notes)
    {
        Guid id;
        string title;
        if (e.Presentation is { } given)
        {
            id = given;
            title = Library.Find(id)?.Title ?? LiveState.Current.Items.FirstOrDefault(i => i.Id == id)?.Title ?? Plans.All.SelectMany(p => p.Sections).SelectMany(s => s.Items).FirstOrDefault(i => i.Presentation == id)?.Title
                ?? batch.Titles.GetValueOrDefault(id) ?? throw CommandException.NotFound($"{where}: no presentation has the id {id}.");
            // Two that disagree are most often a copied line with only one of them changed.
            if (e.Title is { Length: > 0 } said && !said.Equals(title, StringComparison.OrdinalIgnoreCase) && !said.Equals(batch.Titles.GetValueOrDefault(id), StringComparison.OrdinalIgnoreCase))
                throw CommandException.Invalid($"{where}: the Title is \"{said}\", but the Presentation id is \"{title}\". Leave out one of the two.");
            if (batch.Titles.GetValueOrDefault(id) is { } now) title = now;
        }
        else if (e.Title?.Trim() is { Length: > 0 } said)
        {
            if (batch.Presentations.TryGetValue(said, out id)) title = said;
            else
            {
                try { var found = Kinds.Presentation.Find(said); (id, title) = (Guid.Parse(found.Id), found.Name); }
                catch (CommandException x) { throw new CommandException(x.Code, $"{where}: {x.Message}"); }
            }
        }
        else throw CommandException.Invalid($"{where}: it needs a Title or a Presentation id.");

        if (e.Arrangement is not { Length: > 0 } wanted) return new(id, title);
        var there = batch.Arrangements.TryGetValue(id, out var planned) ? planned : Arrangements(id, title).ToList();
        return there.FirstOrDefault(a => a.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase) || a.Id.ToString() == wanted) is { } plays ? new(id, title, plays.Id)
            : throw CommandException.NotFound($"{where}: {title} has no arrangement \"{wanted}\". It has: {string.Join(", ", there.Select(a => a.Name))}.");
    }
}

/// <summary>The folders of the library and of the two bins.</summary>
sealed class FolderKindOfAgents : Kind
{
    sealed record Folder(FolderKind Holds = FolderKind.Presentations);

    public override Type ContentType => typeof(Folder);
    static StoredFolder Of(string id) => Library.Folders.First(f => f.Id.ToString() == id);
    public override IEnumerable<Listed> List() => Library.Folders.OrderBy(f => f.Kind).ThenBy(f => f.Order).Select(f => new Listed(f.Id.ToString(), f.Name, "", f.Kind.ToString()));
    public override JsonObject Content(string id) => Json.Of(new Folder(Of(id).Kind));
    public override void Delete(string id) => Library.DeleteFolder(Of(id));

    public override Change Prepare(Document doc, Batch batch)
    {
        // The same name can be there once for presentations, once for media and once for audio.
        if (doc.Id is null && doc.Revision is null)
        {
            var given = (Folder)Parse(Whole(doc, null), ContentType, doc.Where);
            var name = NameFor(doc, null, batch, unique: false);
            if (Library.FoldersOf(given.Holds).Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) || !batch.Folders.TryAdd((given.Holds, name.ToUpperInvariant()), Guid.CreateVersion7()))
                throw new CommandException("conflict", $"{doc.Where}: there is a folder \"{name}\" for {given.Holds.ToString().ToLowerInvariant()}.");
            var folder = new StoredFolder { Id = batch.Folders[(given.Holds, name.ToUpperInvariant())], Kind = given.Holds, Name = name, Order = Library.Folders.Where(f => f.Kind == given.Holds).Select(f => f.Order + 1).DefaultIfEmpty(0).Max() + batch.Folders.Count - 1 };
            return Change(doc, null, folder.Id.ToString(), name, "", Json.Of(given), () => { Library.Folders.Add(folder); Library.FoldersChanged(folder); }, () => { Library.Folders.Remove(folder); Library.FoldersChanged(folder); }, null);
        }
        var now = Target(doc, batch)!;
        var item = Of(now.Id);
        var next = (Folder)Parse(Whole(doc, Content(now.Id)), ContentType, doc.Where);
        if (next.Holds != item.Kind) throw CommandException.Invalid($"{doc.Where}: what a folder holds cannot change.");
        var (was, to) = (item.Name, NameFor(doc, now, batch, unique: false));
        if (Library.FoldersOf(item.Kind).Any(f => f != item && f.Name.Equals(to, StringComparison.OrdinalIgnoreCase))) throw new CommandException("conflict", $"{doc.Where}: there is a folder \"{to}\" already.");
        batch.Folders[(item.Kind, to.ToUpperInvariant())] = item.Id;
        return Change(doc, now, now.Id, to, "", Json.Of(next), () => Library.RenameFolder(item, to), () => Library.RenameFolder(item, was), null);
    }
}

/// <summary>The media and audio bins. A new item comes from a file, with the command import.</summary>
sealed class MediaKindOfAgents : Kind
{
    /// <summary>Loop is how a document from before AtEnd says it. Now never writes it.</summary>
    sealed record Media(string Detail = "", EndAction AtEnd = EndAction.Hold, bool Foreground = false, double Start = 0, double End = 0, double Volume = 1, string Scale = "Fill", double Speed = 1, Flip Flip = Flip.None, Transition? Transition = null, IReadOnlyList<FilterUse>? Filters = null, bool? Loop = null);
    static Media Now(BinItem i) => new(i.Detail, i.AtEnd, i.Foreground, i.Start, i.End, i.Volume, i.Scale, i.Speed, i.Flip, i.Transition, i.Filters.Count > 0 ? i.Filters : null);

    public override Type ContentType => typeof(Media);
    static BinItem Of(string id) => MediaBin.Items.First(i => i.Id == Guid.Parse(id));
    static Listed Line(BinItem i) => new(i.Id.ToString(), i.Name, i.Folder, i.IsAudio ? $"Audio · {i.Length}" : i.Meta);
    public override IEnumerable<Listed> List() => MediaBin.Items.Where(i => i.Content is null).Select(Line);
    public override Listed? Item(string id) => Guid.TryParse(id, out var guid) && MediaBin.Items.FirstOrDefault(i => i.Id == guid && i.Content is null) is { } i ? Line(i) : null;
    public override JsonObject Content(string id) => Json.Of(Now(Of(id)));
    public override JsonObject? Info(string id)
    {
        var i = Of(id);
        var info = Json.Object();
        info["type"] = i.IsAudio ? "Audio" : i.Input.Length > 0 ? "Live input" : i.Kind.ToString();
        if (i.FileSeconds > 0) info["seconds"] = Math.Round(i.FileSeconds, 2);
        if (i.Width > 0) (info["width"], info["height"]) = (i.Width, i.Height);
        if (i.Input.Length > 0) info["input"] = i.Input;
        if (i.IsMissing) info["missing"] = true;
        return info;
    }
    public override string? OnAir(string id) => Of(id).Name is var name && LiveState.Current.Snapshot().Layers.Any(l => l.Value.On && l.Value.Cue?.Source == name) ? "It plays now." : null;
    public override void Delete(string id) => MediaBin.Delete(new[] { Of(id) });
    public override IEnumerable<ContentLink> Uses(string id) => Of(id).Filters.Select(f => f.Name).Append(Of(id).Transition?.Name ?? "").Distinct()
        .Select(name => (name, To: ContentNames.Find(ContentKind.Shader, name))).Where(x => x.To is not null).Select(x => new ContentLink(ContentKind.Shader, x.To!.Value.Id, x.name));
    protected override FolderKind FolderKindOf(Document doc, Guid? now) => Of(Target(doc)).IsAudio ? FolderKind.Audio : FolderKind.Media;
    string Target(Document doc) => doc.Id ?? Find(doc.Name!).Id;

    public override Change Prepare(Document doc, Batch batch)
    {
        var now = Target(doc, batch)!;
        var item = Of(now.Id);
        var name = NameFor(doc, now, batch);
        var folder = FolderFor(doc with { Id = now.Id }, item.FolderId, batch);
        var next = Check((Media)Parse(Whole(doc, Content(now.Id)), ContentType, doc.Where), item.AtEnd, item.Kind, batch, doc.Where);
        if (MediaBin.Items.Any(i => i.Content is not null && i.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new CommandException("conflict", $"{doc.Where}: a shader or a video input has the name \"{name}\".");
        batch.Names.Add((ContentKind.MediaCue, name));
        var before = (item.Name, Folder: item.FolderId, Media: Now(item));
        // The store writes at once, and a new folder must have its row before an item can be in it.
        void Put((string Name, Guid? Folder, Media Media) to)
        {
            if (!AppLibrary.SaveNow()) throw new IOException(AppLibrary.SaveError);
            MediaBin.Change(item, c => Write(c, to.Name, to.Folder, to.Media));
            LiveState.Current.NotifyOutput();
        }
        var folderName = doc.Folder ?? item.Folder;
        var change = Change(doc, now, now.Id, name, folderName, Json.Of(next), () => Put((name, folder, next)), () => Put(before), OnAir(now.Id));
        change.Notes.AddRange(ShaderRules.Notes(next.Filters ?? []));
        return change;
    }

    static void Write(StoredCue c, string name, Guid? folder, Media media)
    {
        (c.Name, c.FolderId, c.Detail) = (name, folder, media.Detail);
        (c.AtEnd, c.Foreground, c.StartSeconds, c.EndSeconds, c.Volume, c.Scale) = (media.AtEnd, media.Foreground, media.Start, media.End, media.Volume, media.Scale);
        (c.Speed, c.Flip) = (media.Speed, media.Flip);
        c.Transition = media.Transition is { } t ? ContentJson.Write(t) : "";
        c.Filters = MediaBin.Write(media.Filters ?? []);
    }

    /// <summary>
    /// The changes that bring in the new items of a package. Requires: before the first Redo, the store has a deleted cue with each id. Ensures: the
    /// first change brings in all of them in one pass, because each pass reads the bins again.
    /// </summary>
    public List<Change> Arrive(IReadOnlyList<(Document Doc, MediaKind Is)> docs, Batch batch)
    {
        var cues = new List<(Guid Id, Action<StoredCue> SetUp)>();
        var changes = new List<Change>();
        foreach (var (doc, kind) in docs)
        {
            var name = NameFor(doc, null, batch);
            var folder = FolderNamed(kind == MediaKind.Audio ? FolderKind.Audio : FolderKind.Media, doc.Folder ?? "", batch, doc.Where);
            var next = Check((Media)Parse(Whole(doc, null), ContentType, doc.Where), EndAction.Hold, kind, batch, doc.Where);
            batch.Names.Add((ContentKind.MediaCue, name));
            cues.Add((Guid.Parse(doc.Id!), c => Write(c, name, folder, next)));
            bool first = changes.Count == 0;
            changes.Add(Change(doc, null, doc.Id!, name, doc.Folder ?? "", Json.Of(next), first ? () => MediaBin.Arrive(cues) : () => { }, first ? () => MediaBin.Leave(cues.Select(c => c.Id).ToList()) : () => { }, null));
        }
        return changes;
    }

    static Media Check(Media next, EndAction atEndNow, MediaKind kind, Batch batch, string where)
    {
        bool isAudio = kind == MediaKind.Audio;
        if (batch.Map is { } map)
            next = next with { Transition = next.Transition is { } t ? t with { Name = map(ContentKind.Shader, t.Name) } : null, Filters = next.Filters?.Select(f => f with { Name = map(ContentKind.Shader, f.Name) }).ToArray() };
        if (next.Loop is { } loops)
        {
            // The command set sends the whole content, so an AtEnd that is the one of now says nothing new.
            if (next.AtEnd != atEndNow && loops != (next.AtEnd == EndAction.Loop)) throw CommandException.Invalid($"{where}: content.Loop and content.AtEnd say different things. Give only content.AtEnd.");
            next = next with { AtEnd = loops ? EndAction.Loop : next.AtEnd == EndAction.Loop ? EndAction.Hold : next.AtEnd, Loop = null };
        }
        if (kind == MediaKind.Image && next.AtEnd != EndAction.Hold) throw CommandException.Invalid($"{where}: an image has no end, so content.AtEnd stays Hold.");
        if (isAudio && next.Foreground) throw CommandException.Invalid($"{where}: an audio item has no picture, so it has no content.Foreground.");
        if (next.Scale is not ("Fill" or "Fit" or "Stretch")) throw CommandException.Invalid($"{where}: content.Scale is Fill, Fit or Stretch.");
        if (next.Speed is not (>= BinItem.Slowest and <= BinItem.Fastest)) throw CommandException.Invalid($"{where}: content.Speed goes from {BinItem.Slowest} to {BinItem.Fastest}. 1 is the speed of the file.");
        if (next.Speed != 1 && kind != MediaKind.Video) throw CommandException.Invalid($"{where}: only a video has another content.Speed.");
        if (isAudio && next.Flip != Flip.None) throw CommandException.Invalid($"{where}: an audio item has no picture, so it has no content.Flip.");
        if (next.Volume is < 0 or > 1) throw CommandException.Invalid($"{where}: content.Volume goes from 0 to 1.");
        if (next.Start < 0 || next.End < 0 || next.End > 0 && next.End <= next.Start) throw CommandException.Invalid($"{where}: content.End is after content.Start, or 0 for the end of the file. Both are seconds.");
        if (next.Transition?.Problem is { } bad) throw CommandException.Invalid($"{where}: content.Transition: {bad}. See list effect.");
        if (isAudio && next.Filters is { Count: > 0 }) throw CommandException.Invalid($"{where}: an audio item has no picture, so it has no content.Filters.");
        ShaderRules.Check(next.Filters ?? [], batch, "content", problem => throw CommandException.Invalid($"{where}: {problem}"));
        return next;
    }
}
