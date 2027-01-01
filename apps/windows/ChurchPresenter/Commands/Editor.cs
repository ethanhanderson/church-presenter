using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>
/// Changes that agents ask for. Ensures: every document is checked before the first change; one call is one undo step; a step
/// that fails in the middle is taken back as a whole. Runs on the UI thread, with the library open.
/// </summary>
static class Editor
{
    /// <summary>What a step made, so that an agent can take back only its own work and never a later change of someone else.</summary>
    sealed class Step(List<Change> changes)
    {
        public string By { get; } = Caller.Now.Name;
        public List<Change> Changes { get; } = changes;
        /// <summary>The revision of each item after the step.</summary>
        public Dictionary<Change, string> After { get; set; } = [];
    }

    sealed record Removed(List<(Kind Kind, string Id, string Name)> Items) { public string By { get; } = Caller.Now.Name; }

    // The steps and the deletes of agents, the newest last.
    static readonly List<object> _mine = [];

    /// <summary>Forgets what agents did. For a test that opens another library.</summary>
    internal static void Forget() => _mine.Clear();

    // ---- Documents ----

    static readonly string[] Parts = ["kind", "id", "revision", "name", "folder", "info", "content"];

    /// <summary>Reads the documents of some texts. A text has one document, or a list of them.</summary>
    public static List<Document> Parse(IEnumerable<(string Name, string Text)> inputs)
    {
        var docs = new List<Document>();
        foreach (var (file, text) in inputs)
        {
            JsonNode? node;
            try { node = Json.Parse(text); }
            catch (JsonException e) { throw CommandException.Invalid($"{file}: this is not JSON. {e.Message}"); }
            var list = node is JsonArray a ? a.ToList() : new List<JsonNode?> { node };
            for (int i = 0; i < list.Count; i++)
            {
                var where = node is JsonArray ? $"{file}[{i}]" : file;
                if (list[i] is not JsonObject o) throw CommandException.Invalid($"{where}: a document is an object with kind, name and content.");
                if (o.Select(p => p.Key).FirstOrDefault(k => !Parts.Contains(k, StringComparer.OrdinalIgnoreCase)) is { } other)
                    throw CommandException.Invalid($"{where}: a document has no \"{other}\". It has {string.Join(", ", Parts)}. The item's own properties go in content.");
                if (Text("kind") is not { } word) throw CommandException.Invalid($"{where}: it needs a kind, such as \"theme\".");
                if (o["content"] is { } c && c is not JsonObject) throw CommandException.Invalid($"{where}: content is an object.");
                docs.Add(new(Kinds.Of(word), Text("id"), Text("revision"), Text("name"), Text("folder"), o["content"] as JsonObject ?? Json.Object(), where));

                string? Text(string name) => o[name] switch
                {
                    null => null,
                    JsonValue v when v.TryGetValue<string>(out var s) => s,
                    _ => throw CommandException.Invalid($"{where}: {name} is a text."),
                };
            }
        }
        return docs.Count > 0 ? docs : throw CommandException.Usage("There is no document to apply.");
    }

    /// <summary>Checks the documents, and makes the app have these items unless it is a dry run.</summary>
    public static JsonObject Apply(List<Document> docs, bool dryRun, bool force)
    {
        SaveFirst();
        var batch = new Batch { Force = force };
        return Commit(docs.OrderBy(d => d.Kind.Order).Select(d => d.Kind.Prepare(d, batch)).ToList(), batch, dryRun);
    }

    /// <summary>What is on screen must be in the library first. If that fails, a new change would only be lost with it.</summary>
    public static void SaveFirst()
    {
        if (!AppLibrary.IsOpen) throw new CommandException("not-open", AppLibrary.Problem.Length > 0 ? AppLibrary.Problem : "The library is not open now. A design scenario can cover it.");
        if (!AppLibrary.SaveNow()) throw new CommandException("not-saved", $"The app cannot save now, so it did not start this change. {AppLibrary.SaveError}");
        // A save does these two as well, but only when it has something to compare.
        ContentNames.Sync();
        AppLibrary.ReadCurrentPlan();
    }

    /// <summary>Does the changes as one undo step and saves them, or says what they are.</summary>
    /// <param name="label">The name of the step in the undo menu; null for who does it and what.</param>
    public static JsonObject Commit(List<Change> changes, Batch batch, bool dryRun, string? label = null)
    {
        foreach (var check in batch.Later) check();
        var todo = changes.Where(c => c.Verb != "unchanged").ToList();
        var onAir = todo.Find(c => c.OnAir is not null);
        if (onAir is not null && !dryRun && !Caller.Now.CanGoLive) throw CommandException.Live($"{onAir.Name}: {onAir.OnAir}");
        if (!dryRun && todo.Count > 0)
        {
            var step = new Step(todo);
            var name = label ?? (todo.Count == 1 ? $"{Caller.Now.Label}: {todo[0].Name}" : $"{Caller.Now.Label}: {todo.Count} items");
            try { UndoStack.Edit.Do(name, () => Redo(todo), () => Undo(todo), step); }
            catch (Exception e) when (AppLibrary.IsDiskError(e)) { throw new CommandException("not-saved", $"Nothing changed, because the disk refused it: {(e.InnerException ?? e).Message}"); }
            ContentNames.Refresh();
            Remember(step);
            Saved();
            step.After = todo.ToDictionary(c => c, c => c.Kind.Revision(c.Id));
            if (label is null) LiveState.Current.Announce(todo.Count == 1 ? $"{Caller.Now.Subject} {todo[0].Verb} {todo[0].Name}" : $"{Caller.Now.Subject} changed {todo.Count} items", NoteKind.Undo);
        }

        var result = new JsonObject();
        if (dryRun) result["dryRun"] = true;
        if (dryRun && onAir is not null && !Caller.Now.CanGoLive) result["needsLivePermission"] = $"{onAir.Name}: {onAir.OnAir}";
        result["items"] = new JsonArray(changes.Select(c =>
        {
            var item = new JsonObject { ["kind"] = c.Kind.Key, ["name"] = c.Name, ["result"] = c.Verb };
            // The id of a dry run is not the one that the item will get.
            if (!dryRun || c.Verb != "created") item["id"] = c.Id;
            if (!dryRun) item["revision"] = c.Kind.Revision(c.Id);
            if (c.Differences.Count > 0) item["changes"] = Lines(c.Differences);
            if (c.Notes.Count > 0) item["notes"] = Lines(c.Notes);
            return (JsonNode?)item;
        }).ToArray());
        return result;
    }

    public static JsonArray Lines(IEnumerable<string> lines) => new(lines.Select(l => (JsonNode?)l).ToArray());

    internal static void Redo(List<Change> changes)
    {
        int at = 0;
        try
        {
            for (; at < changes.Count; at++)
            {
                changes[at].Redo();
                // What uses the item by its name must follow before the next change looks for it.
                ContentNames.Sync();
            }
        }
        catch
        {
            // The one that failed can be half done. Its undo puts back what it can.
            try { changes[at].Undo(); } catch (Exception e) { App.LogCrash("Agent step", e); }
            Undo(changes.Take(at));
            throw;
        }
    }

    internal static void Undo(IEnumerable<Change> changes)
    {
        foreach (var c in changes.Reverse()) { c.Undo(); ContentNames.Sync(); }
    }

    static void Saved()
    {
        if (!AppLibrary.SaveNow()) throw new CommandException("not-saved", $"The app has the change, but the disk refused to store it: {AppLibrary.SaveError} The app tries again every few seconds. Use status to see if it is saved.");
    }

    static void Remember(object step)
    {
        _mine.Add(step);
        if (_mine.Count > 100) _mine.RemoveAt(0);
    }

    // ---- Delete, restore and undo ----

    /// <summary>
    /// Deletes the items, or says what a delete would do. A dry run refuses what the real one refuses before it starts, but it cannot
    /// see a rule that only the first deletes of the command break, such as "one theme must stay".
    /// </summary>
    public static JsonObject Delete(Kind kind, List<Listed> items, bool dryRun, bool force)
    {
        string? live = null;
        if (!kind.CanDelete) throw CommandException.Invalid($"A {kind.Key} cannot be deleted.");
        SaveFirst();
        foreach (var i in items)
        {
            if (kind.OnAir(i.Id) is { } why && !Caller.Now.CanGoLive)
            {
                if (!dryRun) throw CommandException.Live($"{i.Name}: {why}");
                live ??= $"{i.Name}: {why}";
            }
            if (kind.Kept(i.Id) is { Length: > 0 } kept) throw new CommandException("in-use", $"{i.Name} cannot be deleted: {kept}.");
            if (!force && Guid.TryParse(i.Id, out var id) && AppLibrary.UsedBy(id) is { Count: > 0 } users)
                throw new CommandException("in-use", $"{i.Name} is used by {string.Join(", ", users.Take(8))}{(users.Count > 8 ? $" and {users.Count - 8} more" : "")}. Use --force to delete it anyway.");
        }
        if (dryRun)
        {
            var would = new JsonObject { ["dryRun"] = true };
            if (live is not null) would["needsLivePermission"] = live;
            would["wouldDelete"] = Lines(items.Select(i => i.Name));
            return would;
        }
        foreach (var i in items)
        {
            // A rule such as "one theme must stay" can hold only after the delete before this one.
            if (kind.Kept(i.Id) is { Length: > 0 } kept) throw new CommandException("in-use", $"{i.Name} was not deleted: {kept}. The items before it in your command are deleted.");
            try { kind.Delete(i.Id); }
            catch (Exception e) when (AppLibrary.IsDiskError(e)) { throw new CommandException("not-saved", $"{i.Name} was not deleted: {(e.InnerException ?? e).Message}"); }
            // One entry for each, so that what is deleted can come back also when a later one fails.
            Remember(new Removed([(kind, i.Id, i.Name)]));
        }
        // The deletes of one command come back as one.
        var all = _mine.TakeLast(items.Count).Cast<Removed>().SelectMany(r => r.Items).ToList();
        _mine.RemoveRange(_mine.Count - items.Count, items.Count);
        Remember(new Removed(all));
        Saved();
        return new() { ["deleted"] = Lines(items.Select(i => i.Name)) };
    }

    public static JsonArray Deleted() => new(AppLibrary.RecentlyDeleted().Select(d => (JsonNode?)new JsonObject { ["kind"] = Kinds.WordFor(d.Kind), ["name"] = d.Name, ["id"] = d.Id.ToString(), ["deleted"] = d.At.ToLocalTime().ToString("s") }).ToArray());

    public static JsonObject Restore(string idOrName)
    {
        SaveFirst();
        var all = AppLibrary.RecentlyDeleted();
        var found = all.Where(d => d.Id.ToString().Equals(idOrName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) found = all.Where(d => d.Name.Equals(idOrName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) throw CommandException.NotFound($"No deleted item has the name or id \"{idOrName}\". Use restore with no name for the list.");
        if (found.Count > 1) throw CommandException.Invalid($"{found.Count} deleted items have that name. Use an id: {string.Join(", ", found.Select(d => $"{d.Id} ({Kinds.WordFor(d.Kind)}, deleted {d.At.ToLocalTime():MMM d, HH:mm})"))}.");
        var item = Bring(found[0].Id, found[0].Name);
        Saved();
        return new() { ["restored"] = Lines(new[] { item }) };
    }

    /// <summary>Puts a deleted item back in its place when the app still knows it, or else at the end. Returns its name.</summary>
    static string Bring(Guid id, string name)
    {
        try
        {
            if (Trash.Restore(id)) return name;
            if (AppLibrary.RecentlyDeleted().Find(d => d.Id == id) is not { } row) throw CommandException.NotFound($"{name} is not in Recently deleted any more.");
            AppLibrary.RestoreDeleted(row);
            return name;
        }
        catch (Exception e) when (AppLibrary.IsDiskError(e) || e is InvalidDataException) { throw new CommandException("not-saved", $"{name} did not come back: {(e.InnerException ?? e).Message}"); }
    }

    /// <summary>Takes back the last step or delete of an agent. Refuses when it would also take back something newer.</summary>
    public static JsonObject UndoLast()
    {
        SaveFirst();
        UndoStack.Edit.Settle();
        if (_mine.Count == 0) throw CommandException.NotFound("There is no change to undo.");
        if ((_mine[^1] is Removed r ? r.By : ((Step)_mine[^1]).By) != Caller.Now.Name) throw new CommandException("conflict", "Someone else made the last change after yours. Use get and apply to change the item.");
        if (_mine[^1] is Removed gone)
        {
            foreach (var (_, id, name) in gone.Items.AsEnumerable().Reverse()) Bring(Guid.Parse(id), name);
            _mine.RemoveAt(_mine.Count - 1);
            Saved();
            return new() { ["undone"] = Lines(gone.Items.Select(i => $"deleted {i.Name}")) };
        }
        var step = (Step)_mine[^1];
        if (!ReferenceEquals(UndoStack.Edit.UndoBy, step)) throw new CommandException("conflict", "Your last change is not the newest one any more: someone changed something after it, undid it, or opened another service. Use get and apply to change the item.");
        foreach (var c in step.Changes)
        {
            if (c.Kind.Item(c.Id) is null || c.Kind.Revision(c.Id) != step.After.GetValueOrDefault(c)) throw new CommandException("conflict", $"Someone changed {c.Name} after you, so undo would take that away too. Use get and apply to change it.");
            if ((c.IsLiveAction ? c.OnAir : c.Kind.OnAir(c.Id)) is { } why && !Caller.Now.CanGoLive) throw CommandException.Live($"{c.Name}: {why}");
        }
        try { UndoStack.Edit.Undo(); }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { throw new CommandException("not-saved", $"The undo did not finish: {(e.InnerException ?? e).Message}"); }
        _mine.RemoveAt(_mine.Count - 1);
        Saved();
        LiveState.Current.Announce($"{Caller.Now.Subject} undid its change to {(step.Changes.Count == 1 ? step.Changes[0].Name : $"{step.Changes.Count} items")}");
        return new() { ["undone"] = Lines(step.Changes.Select(c => $"{c.Verb} {c.Name}")) };
    }
}
