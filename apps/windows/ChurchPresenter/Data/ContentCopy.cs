using System.Collections;

namespace ChurchPresenter.Data;

/// <summary>
/// Gives an item the content of another copy of it, in place. Pages, editors and undo steps hold the objects inside an item, so
/// each object that both copies have stays the same object and gets the new values. The properties are the stored ones, so a
/// new stored property needs no line here.
/// </summary>
public static class ContentCopy
{
    /// <param name="target">The item that the app uses.</param>
    /// <param name="source">A copy that nothing else uses: its parts can become parts of the target.</param>
    /// <param name="known">Parts that the item had before, by id. One that comes back is the same object again.</param>
    public static void Into(object target, object source, Dictionary<Guid, object>? known = null)
    {
        foreach (var p in ContentJson.Info(target.GetType()).Properties)
        {
            if (p.Get is null || p.Name is "Id" or nameof(CanvasObject.StyleOwn)) continue;
            var (mine, other) = (p.Get(target), p.Get(source));
            if (mine is IList { IsFixedSize: false, IsReadOnly: false } to && other is IList from) List(to, from, known);
            else if (mine is IDictionary map && other is IDictionary next)
            {
                foreach (var key in map.Keys.Cast<object>().Where(k => !next.Contains(k)).ToList()) map.Remove(key);
                foreach (DictionaryEntry e in next) if (!map.Contains(e.Key) || !Equals(map[e.Key], e.Value)) map[e.Key] = e.Value;
            }
            else if (mine is ISet<string> set && other is ISet<string> wanted) { if (!set.SetEquals(wanted)) { set.Clear(); set.UnionWith(wanted); } }
            else if (p.Set is not null && !Equals(mine, other)) p.Set(target, other);
        }
    }

    /// <summary>Makes a list equal to another one, with the objects that are here already where both have them.</summary>
    public static void List(IList target, IList source, Dictionary<Guid, object>? known = null)
    {
        var left = target.Cast<object?>().ToList();
        foreach (var o in left) if (IdOf(o) is { } id) known?.TryAdd(id, o!);
        var next = new List<object?>();
        for (int i = 0; i < source.Count; i++)
        {
            var s = source[i];
            // A value, or a record that cannot change, is replaced.
            if (s is not Observable) { next.Add(s); continue; }
            var twin = IdOf(s) is { } id ? left.Find(o => IdOf(o) == id) ?? known?.GetValueOrDefault(id)
                : left.Find(o => Alike(o, s)) ?? (i < target.Count && left.Contains(target[i]) && target[i]?.GetType() == s.GetType() && !source.Cast<object?>().Any(o => Alike(o, target[i])) ? target[i] : null);
            if (twin is null || twin.GetType() != s.GetType()) { next.Add(s); continue; }
            left.Remove(twin);
            Into(twin, s, known);
            next.Add(twin);
        }
        if (target.Count == next.Count && target.Cast<object?>().Zip(next).All(p => p.First is Observable ? ReferenceEquals(p.First, p.Second) : Equals(p.First, p.Second))) return;
        target.Clear();
        foreach (var o in next) target.Add(o);
    }

    static Guid? IdOf(object? o) => o switch { Slide s => s.Id, ThemeSlide t => t.Id, SongArrangement a => a.Id, _ => null };

    /// <summary>True when two parts with no id are probably the same one: the words of a slide, or objects with one name.</summary>
    static bool Alike(object? a, object? b) => (a, b) switch
    {
        (CanvasObject x, CanvasObject y) => x.Kind == y.Kind && x.IsSlideText == y.IsSlideText && (x.IsSlideText || x.Name == y.Name),
        (MessageField x, MessageField y) => x.Name == y.Name,
        (MacroStep x, MacroStep y) => x.GetType() == y.GetType() && ContentJson.Write(x) == ContentJson.Write(y),
        _ => false,
    };
}
