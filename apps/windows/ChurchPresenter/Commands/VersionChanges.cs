using System.Text.Json.Nodes;
using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>The command versions: songs with more than one version. The work is in <see cref="SongVersions"/>; here it becomes a change that an agent can undo.</summary>
static class VersionChanges
{
    /// <summary>One change for each presentation that gets other values.</summary>
    public static List<Change> Of(List<SongVersions.State> before, List<SongVersions.State> after)
    {
        var pairs = before.Zip(after).Where(p => p.First != p.Second).ToList();
        return pairs.Select((p, at) =>
        {
            var (was, now) = p;
            var lines = new List<string>();
            if (was.Title != now.Title) lines.Add($"name: {was.Title} → {now.Title}");
            if (was.Song != now.Song) lines.Add($"Song: {was.Song?.ToString() ?? "none"} → {now.Song?.ToString() ?? "none"}");
            if (was.VersionName != now.VersionName) lines.Add($"VersionName: {was.VersionName} → {now.VersionName}");
            if (was.Info != now.Info) lines.Add("Info: blank details from the other versions");
            return new Change
            {
                Kind = Kinds.Presentation, Id = was.Id.ToString(), Name = now.Title, Verb = "updated", Differences = lines,
                // The lists look again once, after the last one.
                Redo = () => { SongVersions.PutOne(now); if (at == pairs.Count - 1) SongVersions.Refresh(); },
                Undo = () => { SongVersions.PutOne(was); if (at == 0) SongVersions.Refresh(); },
            };
        }).ToList();
    }

    /// <summary>The songs with versions, and the pairs that may be one song.</summary>
    public static JsonObject List() => new()
    {
        ["songs"] = Array(Library.All.Where(e => e.Song is not null).GroupBy(e => e.Song).Where(g => g.Count() > 1).Select(g => SongVersions.Of(g.First())), g => new()
        {
            ["name"] = g[0].Title, ["versions"] = Array(g, e => new() { ["version"] = SongVersions.Label(e), ["id"] = e.Id.ToString() }),
        }),
        ["maybeOneSong"] = Array(SongVersions.Likely(), p => new()
        {
            ["agreement"] = Math.Round(p.Agreement, 2), ["sameTitle"] = p.SameTitle, ["joinAll"] = p.IsSure,
            ["songs"] = Array(new[] { p.A, p.B }, e => new() { ["name"] = e.Title, ["folder"] = e.Folder, ["id"] = e.Id.ToString() }),
        }),
    };

    static JsonArray Array<T>(IEnumerable<T> items, Func<T, JsonObject> item) => new(items.Select(i => (JsonNode?)item(i)).ToArray());

    public static JsonObject Join(IReadOnlyList<IReadOnlyList<LibraryEntry>> groups, bool dryRun)
    {
        var (before, after) = SongVersions.Joined(groups);
        return Editor.Commit(Of(before, after), new(), dryRun, groups.Count == 1 ? $"Join {groups[0][0].Title}" : $"Join {groups.Count} songs");
    }

    public static JsonObject Split(LibraryEntry e, bool dryRun)
    {
        if (SongVersions.Of(e).Count < 2) throw CommandException.Invalid($"{e.Title} has one version, so there is nothing to split.");
        var now = SongVersions.Now(e);
        return Editor.Commit(Of([now], [now with { Song = null }]), new(), dryRun);
    }

    public static JsonObject New(LibraryEntry from, string folder, bool dryRun)
    {
        if (from.Kind != ItemKind.Song) throw CommandException.Invalid($"{from.Title} is no song, so it has no versions.");
        var batch = new Batch { KeepsIds = true };
        var now = SongVersions.Now(from);
        var copy = SongVersions.CopyFor(from, now.Song ?? Guid.CreateVersion7());
        var changes = Of([now], [now with { Song = copy.Song }]);
        changes.Add(Kinds.Presentation.ChangeTo(new(Kinds.Presentation, null, null, from.Title, folder, Json.Object(), from.Title), copy, folder, batch));
        return Editor.Commit(changes, batch, dryRun);
    }
}
