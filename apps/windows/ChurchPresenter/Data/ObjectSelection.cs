using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

public enum AlignTo { Left, Center, Right, Top, Middle, Bottom }

/// <summary>
/// The selected objects of one editor, and what can be done with all of them. The canvas, the object list and the inspector of the
/// editor share it. Ensures: each edit is one step of <see cref="UndoStack.Edit"/>; a locked object does not change, and the words of
/// a slide stay on it.
/// </summary>
public sealed class ObjectSelection
{
    readonly List<CanvasObject> _all = [];

    /// <summary>All objects of the editor, the lowest first.</summary>
    public ObservableCollection<CanvasObject>? Objects { get; set { field = value; Set(_all.Select(Here)); Keep(); } }

    /// <summary>The same object as this editor shows it now: another version when the editor shows the slide for other screens.</summary>
    CanvasObject Here(CanvasObject o) => Objects is null || Objects.Contains(o) ? o : Objects.FirstOrDefault(x => x.Whole == o.Whole) ?? o;

    /// <summary>What a paste can put in this editor; null for everything.</summary>
    public Func<CanvasObject, bool>? Takes { get; set; }

    /// <summary>The selected objects, in the order in which they were picked.</summary>
    public IReadOnlyList<CanvasObject> All => _all;
    /// <summary>The object that was picked last, or null.</summary>
    public CanvasObject? Main => _all.Count > 0 ? _all[^1] : null;
    /// <summary>The selected objects that an edit can change, the lowest first.</summary>
    public List<CanvasObject> Free => Objects?.Where(o => !o.IsLocked && _all.Contains(o)).ToList() ?? [];
    public bool Contains(CanvasObject o) => _all.Contains(o);

    public event Action? Changed;

    public void Set(params CanvasObject[] objects) => Set(objects.AsEnumerable());
    public void Set(IEnumerable<CanvasObject> objects)
    {
        var next = objects.Select(Here).Distinct().ToList();
        if (next.SequenceEqual(_all)) return;
        _all.Clear();
        _all.AddRange(next);
        Changed?.Invoke();
    }

    /// <summary>Selects one object, or nothing.</summary>
    public void Only(CanvasObject? o) { if (o is null) Clear(); else Set(o); }
    public void Clear() => Set(Array.Empty<CanvasObject>());
    public void Toggle(CanvasObject o) => Set(Contains(o) ? _all.Where(x => x != o) : _all.Append(o));
    public void SelectAll() => Set((Objects ?? []).Where(o => o is { IsLocked: false, IsOnCanvas: true }));
    /// <summary>Drops what is not in the editor any more.</summary>
    public void Keep() => Set(_all.Where(o => Objects?.Contains(o) == true));

    /// <summary>"Move Title", or "Move 3 objects".</summary>
    static string Label(string verb, IReadOnlyList<CanvasObject> on) => on.Count == 1 ? $"{verb} {on[0].Name}" : $"{verb} {on.Count} objects";

    // ---- Which objects there are ----

    public void Delete() => Delete("Delete");

    /// <summary>Whether a delete does something: it can take the words of a slide off some screens, but not off all of them.</summary>
    public bool CanDelete => Free.Exists(CanGo);
    bool CanGo(CanvasObject o) => Objects is VersionList && (o.IsSlideText || o.ShowsElsewhere) ? o.Show != ShowRule.Never : !o.IsSlideText;

    /// <summary>On a slide for some screens, an object that others show too only goes from these.</summary>
    void Delete(string verb)
    {
        var gone = Free.Where(CanGo).ToList();
        if (gone.Count == 0 || Objects is not { } list) return;
        var off = list is VersionList ? gone.Where(o => o.IsSlideText || o.ShowsElsewhere).Select(o => (Object: o, o.Show)).ToList() : [];
        var places = gone.Except(off.Select(o => o.Object)).Select(o => (Object: o, At: list.IndexOf(o))).ToList();
        UndoStack.Edit.Do(Label(verb, gone), () =>
        {
            foreach (var (o, _) in off) o.Show = ShowRule.Never;
            foreach (var (o, _) in places) list.Remove(o);
            Clear();
        }, () =>
        {
            foreach (var (o, show) in off) o.Show = show;
            foreach (var (o, at) in places) list.Insert(Math.Min(at, list.Count), o);
            Set(gone);
        });
    }

    public void Duplicate()
    {
        if (Free is not { Count: > 0 } from || Objects is not { } list) return;
        Add("Duplicate", from.Select(Copied).ToList(), list.IndexOf(from[^1]) + 1);
    }

    /// <summary>A copy is an object of its own: the next theme does not take it out, and it does not hold the words of the slide.</summary>
    static CanvasObject Copied(CanvasObject o) { var copy = o.Clone(); copy.FromTheme = false; return copy; }

    /// <summary>The name of a copy: "Text 3" after "Text 2", and not "Text 2 2".</summary>
    static string NameOf(CanvasObject o, IEnumerable<string> taken)
    {
        var used = taken.ToList();
        return used.Contains(o.Name, StringComparer.OrdinalIgnoreCase) ? Library.FreeName(o.Name.TrimEnd("0123456789".ToCharArray()) is { } start && start.Length > 1 && start.EndsWith(' ') ? start.TrimEnd() : o.Name, used) : o.Name;
    }

    /// <summary>The selected objects as text, for the clipboard; empty when there are none.</summary>
    public string Copy() => Objects is { } list && _all.Count > 0 ? ContentJson.Write(list.Where(_all.Contains).Select(Copied).ToArray()) : "";

    public void Cut() => Delete("Cut");

    /// <summary>Puts objects from <see cref="Copy"/> on top. Text that is something else does nothing.</summary>
    public void Paste(string text)
    {
        CanvasObject[] made;
        try { made = ContentJson.Read<CanvasObject[]>(text); } catch (System.Text.Json.JsonException) { return; }
        if (Takes is { } takes) made = Array.FindAll(made, o => takes(o));
        if (made.Length > 0 && Objects is { } list) Add("Paste", made, list.Count);
    }

    void Add(string verb, IReadOnlyList<CanvasObject> made, int at)
    {
        if (Objects is not { } list) return;
        // All of them move by the same distance, so a group keeps its form.
        double by = 0;
        while (by < 400 && made.Any(m => !(m.W >= 1920 && m.H >= 1080) && list.Any(o => o.X == m.X + by && o.Y == m.Y + by && o.W == m.W && o.H == m.H))) by += 40;
        var names = list.Select(o => o.Name).ToList();
        foreach (var m in made)
        {
            if (!(m.W >= 1920 && m.H >= 1080)) (m.X, m.Y) = (m.X + by, m.Y + by);
            names.Add(m.Name = NameOf(m, names));
        }
        var before = _all.ToList();
        UndoStack.Edit.Do(Label(verb, made), () => { for (int i = 0; i < made.Count; i++) list.Insert(Math.Min(at + i, list.Count), made[i]); Set(made); },
            () => { foreach (var m in made) list.Remove(m); Set(before.Where(list.Contains)); });
    }

    /// <summary>Puts copies in the place of the selected objects and selects them, for a drag that copies. It is no step yet; <see cref="KeepCopies"/> makes it one.</summary>
    public List<CanvasObject> Copies()
    {
        if (Objects is not { } list) return [];
        var made = Free.Select(Copied).ToList();
        foreach (var m in made) { m.Name = NameOf(m, list.Select(o => o.Name)); list.Add(m); }
        Set(made);
        return made;
    }

    public void KeepCopies(List<CanvasObject> made)
    {
        if (Objects is { } list && made.Count > 0) UndoStack.Edit.Record(Label("Copy", made), () => { foreach (var m in made) list.Add(m); Set(made); }, () => { foreach (var m in made) list.Remove(m); Clear(); });
    }

    // ---- The order ----

    /// <summary>Moves the selected objects by one place over the others, or under them; or to the top or the bottom.</summary>
    public void Order(bool up, bool allTheWay)
    {
        if (Objects is not { } list || Free is not { Count: > 0 } mine) return;
        List<CanvasObject> next = [.. list];
        if (allTheWay)
        {
            next.RemoveAll(mine.Contains);
            next.InsertRange(up ? next.Count : 0, mine);
        }
        else
        {
            // The first one in the direction goes first, so that two selected ones do not pass each other.
            foreach (var o in up ? Enumerable.Reverse(mine) : mine)
            {
                int at = next.IndexOf(o), to = at + (up ? 1 : -1);
                if (to >= 0 && to < next.Count && !mine.Contains(next[to])) (next[at], next[to]) = (next[to], next[at]);
            }
        }
        Arrange(Label(allTheWay ? up ? "Bring to front" : "Send to back" : up ? "Bring forward" : "Send backward", mine), next);
    }

    /// <summary>Gives the objects this order, the lowest first. Requires: they are the same objects.</summary>
    public void Arrange(string name, IReadOnlyList<CanvasObject> order)
    {
        if (Objects is not { } list || list.SequenceEqual(order)) return;
        var before = list.ToList();
        void Put(IReadOnlyList<CanvasObject> to) { for (int i = 0; i < to.Count; i++) if (list.IndexOf(to[i]) is var at && at > i) list.Move(at, i); }
        UndoStack.Edit.Do(name, () => Put(order), () => Put(before));
    }

    // ---- Where they are ----

    /// <summary>The places of the objects that an edit can change, to give to <see cref="Record"/> after they moved.</summary>
    public List<(CanvasObject Object, TurnedBox Was)> Places() => Free.Select(o => (o, TurnedBox.Of(o))).ToList();

    /// <summary>Records one step for objects that moved already. Nothing happens when they are where they were.</summary>
    public static void Record(string verb, IReadOnlyList<(CanvasObject Object, TurnedBox Was)> places)
    {
        var moved = places.Where(p => TurnedBox.Of(p.Object) != p.Was).Select(p => (p.Object, p.Was, Now: TurnedBox.Of(p.Object))).ToList();
        if (moved.Count > 0) UndoStack.Edit.Record(Label(verb, moved.Select(m => m.Object).ToList()), () => moved.ForEach(m => m.Now.To(m.Object)), () => moved.ForEach(m => m.Was.To(m.Object)));
    }

    /// <summary>Lines up one object with the frame, or several with the box around them.</summary>
    public void Align(AlignTo side)
    {
        var places = Places();
        if (places.Count == 0) return;
        var to = places.Count == 1 ? TurnedBox.Frame : TurnedBox.Around(places.Select(p => p.Was));
        foreach (var (o, was) in places)
        {
            var b = was.Outer;
            var (dx, dy) = side switch
            {
                AlignTo.Left => (to.X - b.X, 0.0), AlignTo.Center => (to.CenterX - b.CenterX, 0), AlignTo.Right => (to.Right - b.Right, 0),
                AlignTo.Top => (0, to.Y - b.Y), AlignTo.Middle => (0, to.CenterY - b.CenterY), _ => (0, to.Bottom - b.Bottom),
            };
            (o.X, o.Y) = (Math.Round(was.X + dx), Math.Round(was.Y + dy));
        }
        Record("Align", places);
    }

    /// <summary>Makes the distances between three or more objects equal. The outer two stay. When there is no room for a distance, the steps between the centers are equal.</summary>
    public void Distribute(bool across)
    {
        var places = Places();
        if (places.Count < 3) return;
        double Start(TurnedBox b) => across ? b.X : b.Y;
        double Size(TurnedBox b) => across ? b.W : b.H;
        var row = places.Select(p => (p.Object, p.Was, Outer: p.Was.Outer)).OrderBy(p => Start(p.Outer) + Size(p.Outer) / 2).ToList();
        double gap = (Start(row[^1].Outer) + Size(row[^1].Outer) - Start(row[0].Outer) - row.Sum(p => Size(p.Outer))) / (row.Count - 1);
        double at = Start(row[0].Outer), center = at + Size(row[0].Outer) / 2;
        double step = (Start(row[^1].Outer) + Size(row[^1].Outer) / 2 - center) / (row.Count - 1);
        foreach (var (o, was, outer) in row)
        {
            double by = gap < 0 ? center - Size(outer) / 2 - Start(outer) : at - Start(outer);
            center += step;
            if (across) o.X = Math.Round(was.X + by); else o.Y = Math.Round(was.Y + by);
            at += Size(outer) + gap;
        }
        Record("Distribute", places);
    }
}
