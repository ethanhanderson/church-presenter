using System.Text.Json;
using System.Text.RegularExpressions;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>
/// The files of the bins that nothing in the library uses. An item is in use when one of these is true: content has a link to it; its
/// name stands in any text of the library, also of deleted content that can come back; or it was on the screens since the app started.
/// So an item with a common word as its name can be missing here, and an item that something uses is never here.
/// </summary>
public static partial class UnusedMedia
{
    /// <summary>Problem says why there is no list. Items is empty then.</summary>
    public sealed record Found(IReadOnlyList<BinItem> Items, string Problem = "");

    public static Found Find() => Ask(out var no) is { } search ? Take(search()) : no;

    /// <summary>The same, with the texts read on another thread.</summary>
    public static async Task<Found> FindAsync() => Ask(out var no) is { } search ? Take(await Task.Run(search)) : no;

    /// <summary>An item can be deleted while the search runs, so the bins of now have the last word.</summary>
    static Found Take((HashSet<Guid> Unused, string Problem) r) => new(MediaBin.Items.Where(i => r.Unused.Contains(i.Id)).ToArray(), r.Problem);

    /// <summary>Reads what the search needs from the UI thread. Null when there can be no answer; no then says why.</summary>
    static Func<(HashSet<Guid>, string)>? Ask(out Found no)
    {
        no = new([], "");
        if (!AppLibrary.IsOpen) { no = new([], "The library is not open."); return null; }
        if (!AppLibrary.SaveNow()) { no = new([], $"The library cannot be saved now, so this list would not be right. {AppLibrary.SaveError}"); return null; }
        if (AppLibrary.Unreadable.Count > 0) { no = new([], "Some items of the library cannot be read, and they can use media. Settings › Library lists them."); return null; }
        var shown = Shown();
        var files = MediaBin.Items.Where(i => i is { Content: null, Input: "", IsMissing: false, File.Length: > 0 } && !shown.Contains(i.Name)).Select(i => (i.Id, i.Name, File: Path.GetFileName(i.File))).ToList();
        var store = AppLibrary.Store!;
        return () => Search(store, files);
    }

    /// <summary>What is on a layer now, is held, or was on since the app started, because the history can bring it back.</summary>
    static HashSet<string> Shown()
    {
        var live = LiveState.Current;
        var moments = live.History.SelectMany(h => new[] { h.After, h.BeforeMacro }).Append(live.Snapshot()).OfType<OutputSnapshot>();
        return [.. moments.SelectMany(m => m.Layers.Values).SelectMany(l => new[] { l.Content, l.Cue?.Source }).Concat(live.Layers.Select(l => l.Held?.Source)).OfType<string>()];
    }

    static (HashSet<Guid>, string) Search(LibraryStore store, List<(Guid Id, string Name, string File)> files)
    {
        var (linked, stored) = store.Read(db => (
            db.References.Select(r => r.TargetId).ToHashSet(),
            db.Documents.Select(d => d.Json).AsEnumerable().Concat(db.Documents.Select(d => d.Summary).AsEnumerable()).Concat(db.Settings.Select(s => s.Json).AsEnumerable()).ToList()));
        var texts = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var json in stored.Where(j => j.Length > 0)) { using var d = JsonDocument.Parse(json); Texts(d.RootElement, texts); }
        }
        catch (JsonException) { return ([], "Some items of the library cannot be read, and they can use media."); }
        var left = files.Where(f => !linked.Contains(f.Id)).ToList();
        // A script can put a name together while it runs, as in play("Clip " + n). Each part of such a name protects what has it.
        if (texts.Any(Computes))
        {
            var parts = texts.SelectMany(t => Quoted().Matches(t)).Select(m => m.Groups[1].Value).Where(p => p.Trim().Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            left.RemoveAll(f => parts.Any(p => f.Name.Contains(p, StringComparison.OrdinalIgnoreCase)));
        }
        foreach (var t in texts) left.RemoveAll(f => t.Contains(f.Name, StringComparison.OrdinalIgnoreCase) || t.Contains(f.File, StringComparison.OrdinalIgnoreCase));
        return ([.. left.Select(f => f.Id)], "");
    }

    static void Texts(JsonElement e, HashSet<string> into)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.String: into.Add(e.GetString()!); break;
            case JsonValueKind.Array: foreach (var x in e.EnumerateArray()) Texts(x, into); break;
            // A name can be a key too, as in the loop choices of a playlist.
            case JsonValueKind.Object: foreach (var p in e.EnumerateObject()) { into.Add(p.Name); Texts(p.Value, into); } break;
        }
    }

    static bool Computes(string text) => Plays().Count(text) > PlaysText().Count(text);

    /// <summary>The bytes that go to Trash with these items: a file that another item plays stays.</summary>
    public static long Bytes(IReadOnlyCollection<BinItem> items)
    {
        var stay = MediaBin.Items.Except(items).Select(i => i.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return items.Where(i => !stay.Contains(i.File)).DistinctBy(i => i.File, StringComparer.OrdinalIgnoreCase).Sum(i => i.Bytes);
    }

    [GeneratedRegex("\"([^\"]+)\"")] private static partial Regex Quoted();
    [GeneratedRegex(@"\b(play|ready|layer)\s*\(", RegexOptions.IgnoreCase)] private static partial Regex Plays();
    [GeneratedRegex("""\b((play|ready)\s*\(\s*"[^"]*"\s*\)|layer\s*\(\s*"[^"]*"\s*,\s*"[^"]*"\s*\))""", RegexOptions.IgnoreCase)] private static partial Regex PlaysText();
}
