using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>One item in a list. Id is a guid, or the name of a setting.</summary>
public sealed record Listed(string Id, string Name, string Folder = "", string Detail = "");

/// <summary>
/// One item as an agent writes it. A new item has no Id and no Revision. Folder is null to leave the item where it is, and ""
/// for no folder. Where names the item in an error message.
/// </summary>
public sealed record Document(Kind Kind, string? Id, string? Revision, string? Name, string? Folder, JsonObject Content, string Where);

/// <summary>What will happen to one item. Nothing happens until Redo runs. Redo and Undo can each run again after the other.</summary>
public sealed class Change
{
    public required Kind Kind { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>created, updated or unchanged.</summary>
    public required string Verb { get; init; }
    public required Action Redo { get; init; }
    public required Action Undo { get; init; }
    /// <summary>What differs from now, one line for each value.</summary>
    public List<string> Differences { get; init; } = [];
    /// <summary>What the agent should know: a name that nothing has, or a value that the app changed.</summary>
    public List<string> Notes { get; init; } = [];
    /// <summary>Why this changes what the screens show now; null when it does not.</summary>
    public string? OnAir { get; init; }
    /// <summary>The change is a live action also when nothing is on the screens, and so is its undo.</summary>
    public bool IsLiveAction { get; init; }
}

/// <summary>What the documents of one command add, so that one can use another before it exists.</summary>
public sealed class Batch
{
    /// <summary>True when an item may be replaced without its revision, or get a title that another one has.</summary>
    public bool Force { get; init; }
    public HashSet<(ContentKind, string)> Names { get; } = [];
    public Dictionary<string, Guid> Presentations { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The title of each of them. Two can have one title, such as the versions of a song.</summary>
    public Dictionary<Guid, string> Titles { get; } = [];
    public Dictionary<(FolderKind, string), Guid> Folders { get; } = [];
    /// <summary>The names that this command gives, to find two documents with one name.</summary>
    public HashSet<string> Taken { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Seen { get; } = [];
    /// <summary>The arrangements that the presentations will have.</summary>
    public Dictionary<Guid, IReadOnlyList<SongArrangement>> Arrangements { get; } = [];
    /// <summary>The title that the documents give to each song with versions.</summary>
    public Dictionary<Guid, string> Songs { get; } = [];
    /// <summary>Checks that need every document, such as whether a name exists.</summary>
    public List<Action> Later { get; } = [];

    // ---- For a package from another library ----

    /// <summary>True when a new item keeps the id of its document, so that a later import finds it again. Requires: nothing else has that id.</summary>
    public bool KeepsIds { get; init; }
    /// <summary>The name here of an item that the documents call something else.</summary>
    public Func<ContentKind, string, string>? Map { get; init; }
    /// <summary>The new styles, which the documents after them can use.</summary>
    public List<SavedStyle> Styles { get; } = [];
    /// <summary>New presentations that only a service uses, so the list of the library does not show them.</summary>
    public HashSet<Guid> OnlyInServices { get; } = [];
    /// <summary>What the content names and this library does not have.</summary>
    public HashSet<(ContentKind Kind, string Name)> Unknown { get; } = [];
}

/// <summary>
/// One kind of thing that agents can read and edit: a theme, a timer, a setting. All commands work on every kind, so a new
/// kind of content needs a class or an entry in <see cref="Kinds"/> and no new command. The interface keeps its own ways to
/// edit; both use the same objects, the same save and the same undo.
/// </summary>
public abstract class Kind
{
    /// <summary>The word for it in a command, such as "stage-layout".</summary>
    public required string Key { get; init; }
    public required string Help { get; init; }
    /// <summary>What the schema cannot say, one line for each rule.</summary>
    public string[] Rules { get; init; } = [];
    /// <summary>Items change in this order in one command, so that what others use comes first.</summary>
    public int Order { get; init; } = 5;
    public FolderKind? Folders { get; init; }
    public abstract Type ContentType { get; }
    /// <summary>Properties that the app keeps for itself.</summary>
    public string[] Hidden { get; init; } = [];
    public bool CanCreate { get; init; } = true;
    public bool CanDelete { get; init; } = true;

    public abstract IEnumerable<Listed> List();
    /// <summary>The content of an item, without its id and its name. Requires: List has the id.</summary>
    public abstract JsonObject Content(string id);
    /// <summary>Facts about an item that nobody can write, such as the length of a video.</summary>
    public virtual JsonObject? Info(string id) => null;
    /// <summary>Why a change to the item now changes what the screens show or the speakers play; null when it does not.</summary>
    public virtual string? OnAir(string id) => null;
    /// <summary>Checks a document and says what it will change. Changes nothing. Throws a CommandException when it is wrong.</summary>
    public abstract Change Prepare(Document doc, Batch batch);
    /// <summary>What the content of an item uses by name, as far as the library has it.</summary>
    public virtual IEnumerable<ContentLink> Uses(string id) => [];
    /// <summary>Why the item cannot be deleted; empty when it can.</summary>
    public virtual string Kept(string id) => "";
    /// <summary>Deletes an item, so that <see cref="Trash"/> can bring it back.</summary>
    public virtual void Delete(string id) => throw new NotSupportedException();

    /// <summary>
    /// A short code for all that a document of the item has now. The same content has the same code, also after an undo, so a
    /// document with an old code was made from content that is not there any more.
    /// </summary>
    public string Revision(string id)
    {
        var item = Item(id)!;
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{item.Name}\n{item.Folder}\n{Content(id).ToJsonString()}")).AsSpan(0, 6));
    }

    /// <summary>The line of an item; null when it is not there. A kind with many items finds it without the whole list.</summary>
    public virtual Listed? Item(string id) => List().FirstOrDefault(i => i.Id == id);

    public JsonObject Read(string id)
    {
        var item = Item(id)!;
        var doc = new JsonObject { ["kind"] = Key, ["id"] = id, ["revision"] = Revision(id), ["name"] = item.Name };
        if (Folders is not null) doc["folder"] = item.Folder;
        if (Info(id) is { Count: > 0 } info) doc["info"] = info;
        doc["content"] = Content(id);
        return doc;
    }

    /// <summary>The item with this id or name. Throws when there is none, or more than one.</summary>
    public virtual Listed Find(string idOrName)
    {
        idOrName = idOrName.Trim();
        var all = List().ToList();
        if (all.Find(i => i.Id.Equals(idOrName, StringComparison.OrdinalIgnoreCase)) is { } exact) return exact;
        var named = all.Where(i => i.Name.Equals(idOrName, StringComparison.OrdinalIgnoreCase)).ToList();
        // Two items can differ only in case, or in the date that the detail shows.
        if (named.Count > 1 && named.Where(i => i.Name == idOrName).ToList() is [var one]) return one;
        if (named is [var found]) return found;
        if (named.Count > 1) throw CommandException.Invalid($"{named.Count} items of the kind {Key} have the name \"{idOrName}\". Use an id: {string.Join(", ", named.Select(i => $"{i.Id} ({(i.Detail.Length > 0 ? i.Detail : i.Folder)})"))}.");
        var near = all.Where(i => i.Name.Contains(idOrName, StringComparison.OrdinalIgnoreCase) || idOrName.Contains(i.Name, StringComparison.OrdinalIgnoreCase)).Take(5).Select(i => i.Name).ToList();
        throw CommandException.NotFound($"No {Key} has the name or id \"{idOrName}\"." + (near.Count > 0 ? $" Near it: {string.Join(", ", near)}." : ""));
    }

    // ---- What every Prepare does ----

    /// <summary>
    /// The item that a document changes, or null for a new one. Throws when the item changed after the agent read it, because
    /// the document would then take that change away.
    /// </summary>
    protected Listed? Target(Document doc, Batch batch)
    {
        Listed? now = null;
        if (doc.Id is { } id)
            now = Item(id) is { } its && (this is not PresentationKind || Library.Find(Guid.Parse(its.Id)) is not null || List().Any(i => i.Id == its.Id)) ? its : (batch.KeepsIds && CanCreate ? null : throw CommandException.NotFound($"{doc.Where}: no {Key} has the id {id}. Leave out the id to make a new item, or use restore if it was deleted."));
        else if (doc.Name is { } name && (doc.Revision is not null || !CanCreate || Key is not ("presentation" or "playlist")))
            now = List().Any(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? Find(name) : null;
        if (now is null)
        {
            if (!CanCreate) throw CommandException.NotFound($"{doc.Where}: {(doc.Name is null ? "it needs a name or an id" : $"no {Key} has the name \"{doc.Name}\"")}, and this command cannot make one.{(Key == "media" ? " Use import for a new file." : "")}");
            if (doc.Revision is not null) throw CommandException.NotFound($"{doc.Where}: it has a revision, but no {Key} has that name. Leave out the revision to make a new item.");
            return null;
        }
        if (!batch.Seen.Add($"{Key} {now.Id}")) throw CommandException.Invalid($"{doc.Where}: two documents change the same item, {now.Name}.");
        if (batch.Force) return now;
        if (doc.Revision is null) throw new CommandException("conflict", $"{doc.Where}: a {Key} with this name or id is there already. To change it, get it first and keep its revision.");
        var revision = Revision(now.Id);
        if (!doc.Revision.Equals(revision, StringComparison.OrdinalIgnoreCase))
            throw new CommandException("conflict", $"{doc.Where}: someone changed {now.Name} after you read it (revision {revision} now, {doc.Revision} in the document). Get it again and repeat your change.");
        return now;
    }

    /// <summary>The id of a new item. Ensures: json has new ids for its parts too, unless the item keeps its id.</summary>
    protected static Guid NewId(Document doc, Batch batch, ref JsonObject json)
    {
        if (batch.KeepsIds && Guid.TryParse(doc.Id, out var own)) return own;
        json = Kinds.NewIds(json);
        return Guid.CreateVersion7();
    }

    /// <summary>The name for the item: the document's, or the one it has. Throws when it is empty or another item has it.</summary>
    protected string NameFor(Document doc, Listed? now, Batch batch, bool unique = true, string scope = "")
    {
        var name = (doc.Name ?? now?.Name ?? "").Trim();
        if (name.Length == 0) throw CommandException.Invalid($"{doc.Where}: it needs a name.");
        if (name.AsSpan().ContainsAny('\n', '\r', '\t')) throw CommandException.Invalid($"{doc.Where}: a name is one line.");
        if (!unique || batch.Force && Key == "presentation") return name;
        // Content names what it uses, so two items of one kind with one name cannot be told apart.
        if (name != now?.Name && List().FirstOrDefault(i => i.Id != now?.Id && i.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } other)
            throw new CommandException("conflict", $"{doc.Where}: the {Key} {other.Id} has the name \"{other.Name}\".{(Key == "presentation" ? " Use --force to have two." : "")}");
        if (!batch.Taken.Add($"{Key} {scope} {name}")) throw CommandException.Invalid($"{doc.Where}: two documents have the name \"{name}\".");
        return name;
    }

    /// <summary>The folder for the item. Requires: this kind has folders.</summary>
    protected Guid? FolderFor(Document doc, Guid? now, Batch batch)
    {
        if (doc.Folder is not { } name) return now;
        return FolderNamed(name.Length == 0 ? default : FolderKindOf(doc, now), name, batch, doc.Where);
    }

    protected static Guid? FolderNamed(FolderKind kind, string name, Batch batch, string where)
    {
        if (name.Length == 0) return null;
        return Library.FoldersOf(kind).FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id
            ?? (batch.Folders.TryGetValue((kind, name.ToUpperInvariant()), out var made) ? made : (Guid?)null)
            ?? throw CommandException.NotFound($"{where}: no folder for {kind.ToString().ToLowerInvariant()} has the name \"{name}\". Make it with a document of the kind folder, in the same command if you want.");
    }

    protected virtual FolderKind FolderKindOf(Document doc, Guid? now) => Folders!.Value;

    /// <summary>The content of a document with the parts it leaves out, which stay as they are.</summary>
    protected JsonObject Whole(Document doc, JsonObject? now)
    {
        foreach (var p in Hidden.Append("Id").Append("Name").Append("Title"))
            if (doc.Content.ContainsKey(p))
                throw CommandException.Invalid($"{doc.Where}: content.{p} is not for you to set.{(p is "Name" or "Title" ? " Write the name beside kind, not in content." : "")}");
        return StyleRules.Fill(Json.Merge(now ?? Json.Object(), doc.Content));
    }

    /// <summary>Reads content as the app's own type. Throws with the path of what is wrong.</summary>
    protected static object Parse(JsonNode json, Type type, string where)
    {
        try { return ContentJson.ReadStrict(json, type); }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            var path = (e as JsonException)?.Path is { Length: > 1 } p ? $"content{p[1..]}" : "content";
            var text = e.Message.Split(" Path: ")[0];
            if (text.Contains("could not be mapped")) text = "there is no property with this name. See describe.";
            else if (text.Contains("null value")) text = "this cannot be null. Leave it out for the usual value.";
            else if (text.Contains("could not be converted to ")) text = $"this is not a {Plain(text[(text.IndexOf("converted to ") + 13)..].TrimEnd('.'))}.";
            else if (text.Contains("type discriminator") || e is NotSupportedException) text = "a step needs \"$type\". See describe for the types.";
            throw CommandException.Invalid($"{where}: {path}: {text}");
        }
        static string Plain(string type) => typeof(Kind).Assembly.GetType(type) is { IsEnum: true } choice ? $"value here. Use {string.Join(", ", Enum.GetNames(choice))}" : type.Contains("Dictionary") ? "object" : type.Split('.')[^1].TrimEnd(']') switch
        {
            "Double" or "Int32" => "number", "String" => "text", "Boolean" => "true or false", "Guid" => "id",
            var other when type.Contains("Collection") || type.Contains("List") || type.EndsWith("[]") => $"list ({other})", var other => other,
        };
    }

    /// <summary>A change for a parsed document. It compares what the item will be with what it is and with what the agent wrote.</summary>
    protected Change Change(Document doc, Listed? now, string id, string name, string folder, JsonObject next, Action redo, Action undo, string? onAir)
    {
        var differences = new List<string>();
        if (now is not null)
        {
            if (now.Name != name) differences.Add($"name: {now.Name} → {name}");
            if (now.Folder != folder) differences.Add($"folder: {(now.Folder.Length > 0 ? now.Folder : "none")} → {(folder.Length > 0 ? folder : "none")}");
            Json.Compare(Content(now.Id), next, "", differences);
        }
        var notes = new List<string>();
        Json.Adjusted(doc.Content, next, "", notes);
        bool same = now is not null && differences.Count == 0;
        return new()
        {
            Kind = this, Id = id, Name = name, Verb = now is null ? "created" : same ? "unchanged" : "updated",
            Redo = same ? () => { } : redo, Undo = same ? () => { } : undo, Differences = differences, Notes = notes, OnAir = same ? null : onAir,
        };
    }

    /// <summary>
    /// Notes each name in the content that no item has. That is no error, because the app allows it: the step or the action does
    /// nothing until an item has the name.
    /// </summary>
    protected static void NoteNames(object content, Batch batch, List<string> notes)
    {
        // What a macro puts on a layer can be a text, a color or a shader, so it is not always a name.
        var free = (content as Macro)?.Steps.OfType<LayerStep>().Select(s => s.Content).ToHashSet() ?? [];
        foreach (var script in (content as Macro)?.Steps.OfType<ScriptStep>() ?? [])
            free.UnionWith(System.Text.RegularExpressions.Regex.Matches(script.Code, "layer\\(\\s*\"[^\"]*\"\\s*,\\s*\"([^\"]*)\"").Select(m => m.Groups[1].Value));
        ContentLinks.Visit(content, (kind, name) =>
        {
            // A group or a label that is not in the library is one of the presentation's own.
            if (kind is ContentKind.Group or ContentKind.Label) return name;
            // ShaderRules checked these.
            if (kind == ContentKind.Shader) return name;
            if (batch.Names.Contains((kind, name)) || kind == ContentKind.Presentation && batch.Presentations.ContainsKey(name) || kind == ContentKind.MediaCue && free.Contains(name)) return name;
            var text = ContentNames.Find(kind, name) is not { } to ? $"No {Kinds.WordFor(kind)} has the name \"{name}\"."
                : ContentNames.NameOf(kind, to.Id, to.Part) is null ? $"The {Kinds.WordFor(kind)} \"{name}\" is deleted." : null;
            if (text is not null) batch.Unknown.Add((kind, name));
            if (text is not null && !notes.Contains(text)) notes.Add(text);
            return name;
        });
    }
}
