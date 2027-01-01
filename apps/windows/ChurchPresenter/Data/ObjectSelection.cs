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
    public ObservableCollection<CanvasObject>? Objects { get; set { if (!ReferenceEquals(field, value)) Changing?.Invoke(); field = value; Set(_all.Select(Here)); Keep(); } }

    /// <summary>The same object as this editor shows it now: another version when the editor shows the slide for other screens.</summary>
    CanvasObject Here(CanvasObject o) => Objects is null || Objects.Contains(o) ? o : Objects.FirstOrDefault(x => x.Whole == o.Whole) ?? o;

    /// <summary>The size of the frame that the objects are on.</summary>
    internal SlideSize Size { get; set; } = SlideSize.Normal;

    /// <summary>What a paste can put in this editor; null for everything.</summary>
    public Func<CanvasObject, bool>? Takes { get; set; }

    /// <summary>One object with words must stay, because the slides of a theme take their look from it.</summary>
    public bool NeedsText { get; set; }

    /// <summary>The selected objects, in the order in which they were picked.</summary>
    public IReadOnlyList<CanvasObject> All => _all;
    /// <summary>The object that was picked last, or null.</summary>
    public CanvasObject? Main => _all.Count > 0 ? _all[^1] : null;
    /// <summary>How the objects are in groups now.</summary>
    public ObjectTree Tree => new(Objects ?? []);
    /// <summary>The selected objects and groups that an edit can change, the lowest first. What is in a selected group is not here for itself.</summary>
    public List<CanvasObject> Units { get { var tree = Tree; return tree.All.Where(o => !o.IsLocked && _all.Contains(o) && !tree.Above(o).Any(_all.Contains)).ToList(); } }
    /// <summary>The objects that an edit can change, the lowest first: the selected ones, and in place of a group all that is in it.</summary>
    public List<CanvasObject> Free => Parts(false);
    /// <summary>The same with the groups: the selected ones, and those in them.</summary>
    public List<CanvasObject> FreeWithGroups => Parts(true);
    List<CanvasObject> Parts(bool groups)
    {
        var tree = Tree;
        var under = Units.SelectMany(tree.Under).Where(o => !o.IsLocked && (groups || o.Kind != CanvasKind.Group)).ToHashSet();
        return tree.All.Where(under.Contains).ToList();
    }
    public bool Contains(CanvasObject o) => _all.Contains(o);
    /// <summary>The object is selected, or a group that it is in.</summary>
    public bool Holds(CanvasObject o) => Contains(o) || Tree.Above(o).Any(_all.Contains);
    /// <summary>The groups that the user is in, because something in them is selected.</summary>
    public HashSet<CanvasObject> Open { get { var tree = Tree; return _all.SelectMany(tree.Above).ToHashSet(); } }

    public event Action? Changed;
    /// <summary>Raised before the selection changes. A panel writes here what the user typed and did not enter, while it is still about the right objects.</summary>
    public event Action? Changing;

    public void Set(params CanvasObject[] objects) => Set(objects.AsEnumerable());
    public void Set(IEnumerable<CanvasObject> objects)
    {
        var next = objects.Select(Here).Distinct().ToList();
        if (next.SequenceEqual(_all)) return;
        Changing?.Invoke();
        _all.Clear();
        _all.AddRange(next);
        Changed?.Invoke();
    }

    /// <summary>Selects one object, or nothing.</summary>
    public void Only(CanvasObject? o) { if (o is null) Clear(); else Set(o); }
    public void Clear() => Set(Array.Empty<CanvasObject>());
    public void Toggle(CanvasObject o) => Set(Contains(o) ? _all.Where(x => x != o) : _all.Append(o));
    /// <summary>Selects all, or all that is in the group in which the user is.</summary>
    public void SelectAll()
    {
        var (tree, open) = (Tree, Open);
        var all = tree.All.Where(o => o is { IsLocked: false, IsOnCanvas: true } && o.Kind != CanvasKind.Group);
        if (Main is { } main && tree.Parent(main) is { } g) all = all.Where(o => tree.Above(o).Contains(g));
        Set(all.Select(o => tree.Reach(o, open)));
    }
    /// <summary>Goes into the selected group: to what is at this object, or to all that is in it. Returns false when no group alone is selected.</summary>
    public bool Enter(CanvasObject? at = null)
    {
        if (_all is not [{ Kind: CanvasKind.Group } group]) return false;
        var tree = Tree;
        if (at is not null && !tree.Above(at).Contains(group)) return false;
        Set(at is null ? tree.Kids(group).Where(o => !o.IsLocked) : new[] { tree.Reach(at, Open.Append(group).ToHashSet()) });
        return true;
    }
    /// <summary>Goes out of a group: the group is selected then. Outside of a group nothing is.</summary>
    public void Leave() => Only(Main is { } main ? Tree.Parent(main) : null);
    /// <summary>Selects the next object, or the one before, beside the last picked one. Returns false at the end, and when nothing is selected.</summary>
    public bool Next(bool forward)
    {
        var tree = Tree;
        if (Main is not { } main || !tree.All.Contains(main)) return false;
        var row = tree.Kids(tree.Parent(main)).Where(o => o == main || o is { IsLocked: false, IsOnCanvas: true }).ToList();
        int to = row.IndexOf(main) + (forward ? 1 : -1);
        if (to < 0 || to >= row.Count) return false;
        Only(row[to]);
        return true;
    }

    /// <summary>Drops what is not in the editor any more.</summary>
    public void Keep() => Set(_all.Where(o => Objects?.Contains(o) == true));

    /// <summary>"Move Title", or "Move 3 objects".</summary>
    static string Label(string verb, IReadOnlyList<CanvasObject> on) => on.Count == 1 ? $"{verb} {on[0].Name}" : $"{verb} {on.Count} objects";

    // ---- Which objects there are ----

    public void Delete() => Delete("Delete");

    /// <summary>Whether a delete does something: it can take the words of a slide off some screens, but not off all of them.</summary>
    public bool CanDelete => Going().Count > 0;
    bool CanGo(CanvasObject o) => Objects is VersionList && (o.IsSlideText || o.ShowsElsewhere) ? o.Show != ShowRule.Never : !o.IsSlideText;

    /// <summary>What a delete takes out.</summary>
    List<CanvasObject> Going()
    {
        var gone = FreeWithGroups.Where(CanGo).ToList();
        if (!NeedsText || Objects is not { } shown) return gone;
        var words = ((shown as VersionList)?.Whole ?? shown).Where(o => o.Kind == CanvasKind.Text).ToList();
        if (words.Count > 0 && words.TrueForAll(o => gone.Exists(g => g.Whole == o && !(shown is VersionList && g.ShowsElsewhere)))) gone.RemoveAll(g => g.Whole == words[0]);
        return gone;
    }

    /// <summary>On a slide for some screens, an object that others show too only goes from these.</summary>
    void Delete(string verb)
    {
        var gone = Going();
        if (gone.Count == 0 || Objects is not { } list) return;
        var named = Units is { Count: > 0 } units && units.Count <= gone.Count ? units : gone;
        var off = list is VersionList ? gone.Where(o => o.IsSlideText || o.ShowsElsewhere).Select(o => (Object: o, o.Show)).ToList() : [];
        // A group with nothing in it goes too.
        var tree = Tree;
        for (bool more = true; more;)
        {
            var left = gone.Except(off.Select(o => o.Object)).ToHashSet();
            var empty = tree.All.Where(o => o.Kind == CanvasKind.Group && !gone.Contains(o) && tree.Kids(o) is { Count: > 0 } kids && kids.All(left.Contains)).ToList();
            more = empty.Count > 0;
            gone.AddRange(empty);
        }
        var before = _all.ToList();
        var places = gone.Except(off.Select(o => o.Object)).Select(o => (Object: o, At: list.IndexOf(o))).OrderBy(o => o.At).ToList();
        ObjectPlaces.Do(list, Label(verb, named), () =>
        {
            foreach (var (o, _) in off) o.Show = ShowRule.Never;
            foreach (var (o, _) in places) list.Remove(o);
            Clear();
        }, () =>
        {
            foreach (var (o, show) in off) o.Show = show;
            foreach (var (o, at) in places) list.Insert(Math.Min(at, list.Count), o);
            Set(before);
        });
    }

    public void Duplicate()
    {
        if (Units is not { Count: > 0 } from || Objects is not { } list) return;
        Add("Duplicate", Clones(from, true), list.IndexOf(from[^1]) + 1);
    }

    /// <summary>Copies of objects and of all that is in them, the lowest first. A copy of a group has a key of its own, so its objects are in it and not in the first one.</summary>
    /// <param name="stay">A copy of something in a group is in that group too.</param>
    List<CanvasObject> Clones(IEnumerable<CanvasObject> units, bool stay)
    {
        var tree = Tree;
        return Rekeyed(units.SelectMany(tree.Under).Select(Copied).ToList(), key => stay ? key : "");
    }

    static List<CanvasObject> Rekeyed(List<CanvasObject> made, Func<string, string> outside)
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var m in made) if (m.Kind == CanvasKind.Group) keys[m.GroupKey] = m.GroupKey = NewKey();
        foreach (var m in made) m.Within = keys.GetValueOrDefault(m.Within) ?? outside(m.Within);
        return made;
    }
    internal static string NewKey() => Guid.CreateVersion7().ToString("N");

    /// <summary>A copy is an object of its own: the next theme does not take it out, and it does not hold the words of the slide.</summary>
    static CanvasObject Copied(CanvasObject o) { var copy = o.Clone(); copy.FromTheme = false; return copy; }

    /// <summary>The name of a copy: "Text 3" after "Text 2", and not "Text 2 2".</summary>
    static string NameOf(CanvasObject o, IEnumerable<string> taken)
    {
        var used = taken.ToList();
        return used.Contains(o.Name, StringComparer.OrdinalIgnoreCase) ? Library.FreeName(o.Name.TrimEnd("0123456789".ToCharArray()) is { } start && start.Length > 1 && start.EndsWith(' ') ? start.TrimEnd() : o.Name, used) : o.Name;
    }

    /// <summary>The selected objects as text, for the clipboard; empty when there are none.</summary>
    public string Copy() => Objects is { } list && _all.Count > 0 ? ContentJson.Write(Tree is var tree ? list.Where(o => _all.Contains(o) || tree.Above(o).Any(_all.Contains)).Select(Copied).ToArray() : []) : "";

    public void Cut() => Delete("Cut");

    /// <summary>Puts a new object on top, such as a picture from another app, and selects it.</summary>
    public void Insert(string verb, CanvasObject o) { if (Objects is { } list && Takes?.Invoke(o) != false) Add(verb, new[] { o }, list.Count); }

    /// <summary>Puts objects from <see cref="Copy"/> on top. Text that is something else does nothing.</summary>
    /// <param name="inPlace">They go where they were, also when something is there. Otherwise they move a little, so the user sees them.</param>
    public void Paste(string text, bool inPlace = false)
    {
        CanvasObject[] made;
        try { made = ContentJson.Read<CanvasObject[]>(text); } catch (System.Text.Json.JsonException) { return; }
        if (Takes is { } takes) made = Array.FindAll(made, o => takes(o));
        if (made.Length > 0 && Objects is { } list) Add("Paste", Rekeyed([.. made], _ => ""), list.Count, inPlace);
    }

    void Add(string verb, IReadOnlyList<CanvasObject> made, int at, bool inPlace = false)
    {
        if (Objects is not { } list) return;
        // All of them move by the same distance, so a group keeps its form.
        double by = 0;
        while (!inPlace && by < 400 && made.Any(m => !(m.W >= Size.W && m.H >= Size.H) && list.Any(o => o.X == m.X + by && o.Y == m.Y + by && o.W == m.W && o.H == m.H))) by += 40;
        var names = list.Select(o => o.Name).ToList();
        foreach (var m in made)
        {
            if (!(m.W >= Size.W && m.H >= Size.H)) (m.X, m.Y) = (m.X + by, m.Y + by);
            names.Add(m.Name = NameOf(m, names));
        }
        var before = _all.ToList();
        var tree = new ObjectTree(made);
        ObjectPlaces.Do(list, Label(verb, tree.Roots), () => { for (int i = 0; i < made.Count; i++) list.Insert(Math.Min(at + i, list.Count), made[i]); Set(tree.Roots); },
            () => { foreach (var m in made) list.Remove(m); Set(before.Where(list.Contains)); });
    }

    /// <summary>Puts copies in the place of the selected objects and selects them, for a drag that copies. It is no step yet; <see cref="KeepCopies"/> makes it one.</summary>
    public List<CanvasObject> Copies()
    {
        if (Objects is not { } list) return [];
        var made = Clones(Units, true);
        foreach (var m in made) { m.Name = NameOf(m, list.Select(o => o.Name)); list.Add(m); }
        Set(new ObjectTree(made).Roots);
        return made;
    }

    public void KeepCopies(List<CanvasObject> made)
    {
        if (Objects is not { } list || made.Count == 0) return;
        var was = new ObjectPlaces(list);
        var roots = new ObjectTree(made).Roots;
        ObjectPlaces.Settle(list);
        UndoStack.Edit.Record(Label("Copy", roots), () => { foreach (var m in made) list.Add(m); Set(roots); ObjectPlaces.Settle(list); }, () => { foreach (var m in made) list.Remove(m); Clear(); was.Restore(); });
    }

    // ---- The order ----

    /// <summary>Moves the selected objects by one place over the others, or under them; or to the top or the bottom.</summary>
    public void Order(bool up, bool allTheWay)
    {
        if (Objects is null || Units is not { Count: > 0 } units) return;
        var tree = Tree;
        var next = new Dictionary<CanvasObject, List<CanvasObject>>();
        var roots = tree.Roots;
        // A selected object stays in its group.
        foreach (var of in units.GroupBy(tree.Parent))
        {
            var kids = Moved(tree.Kids(of.Key), of.ToList(), up, allTheWay);
            if (of.Key is null) roots = kids; else next[of.Key] = kids;
        }
        Arrange(Label(allTheWay ? up ? "Bring to front" : "Send to back" : up ? "Bring forward" : "Send backward", units), roots.SelectMany(Flat).ToList());
        IEnumerable<CanvasObject> Flat(CanvasObject o) => (next.GetValueOrDefault(o) ?? tree.Kids(o.Kind == CanvasKind.Group ? o : s_nothing)).SelectMany(Flat).Append(o);
    }
    static readonly CanvasObject s_nothing = new();

    static List<CanvasObject> Moved(IReadOnlyList<CanvasObject> from, List<CanvasObject> mine, bool up, bool allTheWay)
    {
        List<CanvasObject> next = [.. from];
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
        return next;
    }

    /// <summary>Gives the objects this order, the lowest first. Requires: they are the same objects.</summary>
    public void Arrange(string name, IReadOnlyList<CanvasObject> order)
    {
        if (Objects is { } list && !list.SequenceEqual(order)) Rebuild(name, order, new Dictionary<CanvasObject, string>(), _all);
    }

    // ---- Groups ----

    /// <summary>
    /// Makes these the objects of the editor, in this order and in these groups, as one step. The groups and the order are the same on all
    /// screens. Ensures: each group is in one piece, and a group with nothing in it goes.
    /// </summary>
    /// <param name="within">The objects that go to another group, with its key.</param>
    void Rebuild(string name, IEnumerable<CanvasObject> order, IReadOnlyDictionary<CanvasObject, string> within, IEnumerable<CanvasObject> pick)
    {
        if (Objects is not { } shown) return;
        var list = (shown as VersionList)?.Whole ?? shown;
        var (next, before, picked, now) = (order.Select(o => o.Whole).ToList(), list.ToList(), _all.ToList(), pick.ToList());
        var was = within.Keys.Select(o => (Object: o.Whole, o.Within)).ToList();
        ObjectPlaces.Do(list, name, () =>
        {
            foreach (var (o, key) in within) o.Whole.Within = key;
            var tree = new ObjectTree(next);
            while (tree.All.Any(IsEmpty)) tree = new(tree.All.Where(o => !IsEmpty(o)).ToList());
            Put(tree.InOrder());
            Set(now);
            bool IsEmpty(CanvasObject o) => o.Kind == CanvasKind.Group && tree.Kids(o).Count == 0;
        }, () =>
        {
            foreach (var (o, key) in was) o.Within = key;
            Put(before);
            Set(picked);
        });

        void Put(IReadOnlyList<CanvasObject> to)
        {
            for (int i = list.Count - 1; i >= 0; i--) if (!to.Contains(list[i])) list.RemoveAt(i);
            for (int i = 0; i < to.Count; i++)
                if (list.IndexOf(to[i]) is var at && at < 0) list.Insert(i, to[i]);
                else if (at != i) list.Move(at, i);
        }
    }

    public bool CanGroup => Units.Count > 0;
    public bool CanUngroup => Units.Exists(o => o.Kind == CanvasKind.Group);

    /// <summary>Puts the selected objects in a new group, at the place of the highest one.</summary>
    public void Group()
    {
        if (Objects is not { } list || Units is not { Count: > 0 } units) return;
        var tree = Tree;
        var parents = units.Select(tree.Parent).Distinct().ToList();
        var group = new CanvasObject { Kind = CanvasKind.Group, Name = Library.FreeName("Group", list.Select(o => o.Name)), GroupKey = NewKey(), Within = parents is [{ } one] ? one.GroupKey : "", Shadow = false };
        var order = tree.InOrder();
        var mine = units.SelectMany(tree.Under).ToHashSet();
        int last = order.FindLastIndex(mine.Contains), at = order.Take(last).Count(o => !mine.Contains(o));
        var next = order.Where(o => !mine.Contains(o)).ToList();
        next.InsertRange(at, order.Where(mine.Contains).Append(group));
        Rebuild(Label("Group", units), next, units.ToDictionary(o => o, _ => group.GroupKey), new[] { group });
    }

    /// <summary>Takes the selected groups away. What was in them stays where it is.</summary>
    public void Ungroup()
    {
        if (Units.Where(o => o.Kind == CanvasKind.Group).ToList() is not { Count: > 0 } groups) return;
        var tree = Tree;
        var kids = groups.SelectMany(tree.Kids).ToList();
        Rebuild(Label("Ungroup", groups), tree.InOrder().Except(groups), kids.ToDictionary(o => o, o => tree.Parent(o)!.Within), Units.Except(groups).Concat(kids));
    }

    /// <summary>Puts objects in another place of the list, with all that is in them.</summary>
    /// <param name="group">The group to put them in; null for none. Requires: it is not in one of them.</param>
    /// <param name="over">What is right over them there, or null when they are the highest.</param>
    public void MoveTo(IReadOnlyList<CanvasObject> objects, CanvasObject? group, CanvasObject? over)
    {
        var tree = Tree;
        var units = tree.InOrder().Where(o => objects.Contains(o) && !tree.Above(o).Any(objects.Contains)).ToList();
        var mine = units.SelectMany(tree.Under).ToHashSet();
        if (units.Count == 0 || group is not null && mine.Contains(group) || over is not null && mine.Contains(over)) return;
        var next = tree.InOrder().Where(o => !mine.Contains(o)).ToList();
        int at = over is not null ? next.IndexOf(tree.Under(over).First(o => !mine.Contains(o))) : group is not null ? next.IndexOf(group) : next.Count;
        next.InsertRange(at, units.SelectMany(tree.Under));
        var key = group?.GroupKey ?? "";
        if (next.SequenceEqual(tree.All) && units.TrueForAll(o => o.Within == key)) return;
        Rebuild(Label("Move", units), next, units.ToDictionary(o => o, _ => key), _all);
    }

    /// <summary>Puts objects where a drag in a list dropped them.</summary>
    /// <param name="above">The object in the row over the drop; null at the top.</param>
    /// <param name="isOpen">That row is a group whose objects have rows of their own.</param>
    /// <param name="below">The object in the row under the drop; null at the end.</param>
    public void Drop(IReadOnlyList<CanvasObject> objects, CanvasObject? above, bool isOpen, CanvasObject? below)
    {
        if (above is null || objects.Count == 0) { MoveTo(objects, null, null); return; }
        if (above.Kind == CanvasKind.Group && isOpen) { MoveTo(objects, above, null); return; }
        // At the end of a group, the place is in the group for what was there, and after it for the others.
        var tree = Tree;
        var group = below is null ? null : tree.Parent(below);
        if (tree.Parent(objects[0]) is { } old && objects.All(o => tree.Parent(o) == old) && tree.Above(above).TakeWhile(g => g != group).Contains(old)) group = old;
        MoveTo(objects, group, tree.Above(above).Prepend(above).FirstOrDefault(o => tree.Parent(o) == group));
    }

    /// <summary>Hides or locks objects, or shows or unlocks them, as one step. A group does it for all that is in it.</summary>
    public void Flag(IReadOnlyList<CanvasObject> on, bool? hide = null, bool? locks = null)
    {
        var tree = Tree;
        var all = on.SelectMany(tree.Under).Distinct().ToList();
        if (hide is { } h) SetAll(Label(h ? "Hide" : "Show", on), all, o => o.IsHidden, (o, v) => o.IsHidden = v, h);
        if (locks is { } l) SetAll(Label(l ? "Lock" : "Unlock", on), all, o => o.IsLocked, (o, v) => o.IsLocked = v, l);
    }

    /// <summary>Gives a property of objects a value, as one step. Nothing happens when all of them have it.</summary>
    public void SetAll<T>(string name, IReadOnlyList<CanvasObject> on, Func<CanvasObject, T> get, Action<CanvasObject, T> set, T value)
    {
        var was = on.Select(o => (Object: o, Was: get(o))).Where(o => !EqualityComparer<T>.Default.Equals(o.Was, value)).ToList();
        if (was.Count == 0 || Objects is not { } list) return;
        ObjectPlaces.Do(list, name, () => was.ForEach(o => set(o.Object, value)), () => was.ForEach(o => set(o.Object, o.Was)));
    }

    /// <summary>Gives the selected words one of two values: the second one when all of them have the first.</summary>
    public void Turn<T>(string name, Func<CanvasObject, T> get, Action<CanvasObject, T> set, Func<T, bool> isOn, T on, T off)
    {
        var words = FreeWithGroups.Where(o => o.Kind == CanvasKind.Text).ToList();
        SetAll(name, words, get, set, words.TrueForAll(o => isOn(get(o))) ? off : on);
    }

    // ---- The style ----

    /// <summary>The style that was copied last. All editors share it, so a style can go from a slide to a prop.</summary>
    static CanvasObject? s_style;
    /// <summary>A copied look names the media and the styles of its library, so it does not go to another one.</summary>
    internal static void ForgetStyle() => s_style = null;
    public bool CanCopyStyle => Units is [{ Kind: not CanvasKind.Group }] || Units.Count == 0 && All is [{ Kind: not CanvasKind.Group }];
    public bool CanPasteStyle => s_style is not null && Free.Count > 0;
    public void CopyStyle() { if (CanCopyStyle) s_style = Main?.Clone(); }

    public void PasteStyle()
    {
        if (s_style?.Clone() is not { } style || Free is not { Count: > 0 } all) return;
        var before = all.Select(o => (Object: o, Was: o.Clone())).ToList();
        UndoStack.Edit.Do("Paste style", () => all.ForEach(o => o.CopyStyleFrom(style, false)), () => before.ForEach(b => b.Object.CopyStyleFrom(b.Was, false)));
    }

    // ---- Where they are ----

    /// <summary>The places of the objects that an edit can change, to give to <see cref="Record"/> after they moved.</summary>
    public List<(CanvasObject Object, TurnedBox Was)> Places() => FreeWithGroups.Select(o => (o, TurnedBox.Of(o))).ToList();

    /// <summary>Records one step for objects that moved already, and puts the stacks right. Nothing happens when all are where they were.</summary>
    public void Record(string verb, IReadOnlyList<(CanvasObject Object, TurnedBox Was)> places)
    {
        var moved = places.Where(p => TurnedBox.Of(p.Object) != p.Was).Select(p => (p.Object, p.Was, Now: TurnedBox.Of(p.Object))).ToList();
        if (moved.Count == 0) return;
        void Go() { moved.ForEach(m => m.Now.To(m.Object)); ObjectPlaces.Settle(Objects); }
        void Back() => moved.ForEach(m => m.Was.To(m.Object));
        // The places from before are those of all objects while these are back.
        Back();
        var was = new ObjectPlaces(Objects);
        var start = Boxes();
        Go();
        if (start is not null && start.SequenceEqual(Boxes()!)) return;
        var on = Units.Where(o => moved.Exists(m => m.Object == o)).ToList();
        UndoStack.Edit.Record(Label(verb, on.Count > 0 ? on : moved.Select(m => m.Object).ToList()), Go, () => { Back(); was.Restore(); });
        List<TurnedBox>? Boxes() => Objects?.Select(TurnedBox.Of).ToList();
    }

    /// <summary>Lines up one object with the frame, or several with the box around them.</summary>
    public void Align(AlignTo side)
    {
        var (places, units) = (Places(), Boxed());
        if (units.Count == 0) return;
        var to = units.Count == 1 ? Size.Box : TurnedBox.Around(units.Select(p => p.Box));
        foreach (var (o, b) in units)
        {
            var (dx, dy) = side switch
            {
                AlignTo.Left => (to.X - b.X, 0.0), AlignTo.Center => (to.CenterX - b.CenterX, 0), AlignTo.Right => (to.Right - b.Right, 0),
                AlignTo.Top => (0, to.Y - b.Y), AlignTo.Middle => (0, to.CenterY - b.CenterY), _ => (0, to.Bottom - b.Bottom),
            };
            Shift(places, o, dx, dy);
        }
        Record("Align", places);
    }

    /// <summary>The selected objects and groups with the straight box around each.</summary>
    List<(CanvasObject Object, TurnedBox Box)> Boxed() { var tree = Tree; return Units.Select(o => (o, Box: tree.BoxOf(o)?.Outer)).Where(o => o.Box is not null).Select(o => (o.o, o.Box!.Value)).ToList(); }

    /// <summary>Moves an object, or a group with all that is in it, from where it was.</summary>
    void Shift(List<(CanvasObject Object, TurnedBox Was)> places, CanvasObject unit, double dx, double dy)
    {
        var under = Tree.Under(unit).ToHashSet();
        foreach (var (o, was) in places) if (under.Contains(o)) (o.X, o.Y) = (Math.Round(was.X + dx), Math.Round(was.Y + dy));
    }

    /// <summary>Makes the distances between three or more objects equal. The outer two stay. When there is no room for a distance, the steps between the centers are equal.</summary>
    public void Distribute(bool across)
    {
        var (places, units) = (Places(), Boxed());
        if (units.Count < 3) return;
        double Start(TurnedBox b) => across ? b.X : b.Y;
        double Size(TurnedBox b) => across ? b.W : b.H;
        var row = units.Select(p => (p.Object, Outer: p.Box)).OrderBy(p => Start(p.Outer) + Size(p.Outer) / 2).ToList();
        double gap = (Start(row[^1].Outer) + Size(row[^1].Outer) - Start(row[0].Outer) - row.Sum(p => Size(p.Outer))) / (row.Count - 1);
        double at = Start(row[0].Outer), center = at + Size(row[0].Outer) / 2;
        double step = (Start(row[^1].Outer) + Size(row[^1].Outer) / 2 - center) / (row.Count - 1);
        foreach (var (o, outer) in row)
        {
            double by = gap < 0 ? center - Size(outer) / 2 - Start(outer) : at - Start(outer);
            center += step;
            Shift(places, o, across ? by : 0, across ? 0 : by);
            at += Size(outer) + gap;
        }
        Record("Distribute", places);
    }
}
