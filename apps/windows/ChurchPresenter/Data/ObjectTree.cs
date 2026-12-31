namespace ChurchPresenter.Data;

/// <summary>How a group puts its objects.</summary>
public enum StackWay { None, Row, Column }
/// <summary>Where the objects of a stack are across its direction: at the top or left, in the middle, or at the bottom or right.</summary>
public enum StackAlign { Start, Middle, End }
/// <summary>
/// The side of the picture that an object keeps its distance to when the picture is wider or higher than a slide. Usual is the middle,
/// or for a prop the side of the prop. Both keeps the two distances, so the object gets wider or higher.
/// </summary>
public enum HoldTo { Usual, Start, Middle, End, Both }

/// <summary>
/// The groups in a list of objects. The list stays flat: a group is an object of its own with a key, and its objects name that key in
/// <see cref="CanvasObject.Within"/>. The group comes right after its objects, because it is over them in the list of an editor.
/// Ensures: an object whose group is not in the list, or that is in a loop of groups, counts as one that is in no group.
/// </summary>
public sealed class ObjectTree
{
    readonly Dictionary<CanvasObject, CanvasObject> _parents = [];
    readonly Dictionary<CanvasObject, List<CanvasObject>> _kids = [];

    public ObjectTree(IEnumerable<CanvasObject> all)
    {
        All = all as IReadOnlyList<CanvasObject> ?? all.ToList();
        var groups = new Dictionary<string, CanvasObject>(StringComparer.Ordinal);
        foreach (var o in All) if (o is { Kind: CanvasKind.Group, GroupKey.Length: > 0 }) { groups.TryAdd(o.GroupKey, o); _kids[o] = []; }
        foreach (var o in All)
        {
            if (o.Within.Length > 0 && groups.TryGetValue(o.Within, out var g) && g != o && !Above(g).Contains(o)) { _parents[o] = g; _kids[g].Add(o); }
            else Roots.Add(o);
        }
    }

    public IReadOnlyList<CanvasObject> All { get; }
    /// <summary>What is in no group, the lowest first.</summary>
    public List<CanvasObject> Roots { get; } = [];

    /// <summary>The group that the object is in, or null.</summary>
    public CanvasObject? Parent(CanvasObject o) => _parents.GetValueOrDefault(o);
    /// <summary>What is straight in a group, the lowest first. All that is in no group for null.</summary>
    public IReadOnlyList<CanvasObject> Kids(CanvasObject? group) => group is null ? Roots : _kids.GetValueOrDefault(group) ?? [];
    /// <summary>The groups around an object, the nearest first.</summary>
    public IEnumerable<CanvasObject> Above(CanvasObject o) { for (var g = Parent(o); g is not null; g = Parent(g)) yield return g; }
    /// <summary>The object and, for a group, all that is in it. A group comes after its objects.</summary>
    public IEnumerable<CanvasObject> Under(CanvasObject o) => Kids(o is { Kind: CanvasKind.Group } ? o : s_none).SelectMany(Under).Append(o);
    /// <summary>The objects that draw something: the object itself, or all of them in a group.</summary>
    public IEnumerable<CanvasObject> Leaves(CanvasObject o) => Under(o).Where(x => x.Kind != CanvasKind.Group);
    static readonly CanvasObject s_none = new();

    /// <summary>All objects with each group in one piece.</summary>
    public List<CanvasObject> InOrder() => Roots.SelectMany(Under).ToList();

    /// <summary>
    /// What a pick on the canvas selects for an object under the pointer: the largest group around it that is not open.
    /// </summary>
    /// <param name="open">The groups that the user is in.</param>
    public CanvasObject Reach(CanvasObject o, IReadOnlySet<CanvasObject> open)
    {
        while (Parent(o) is { } g && !open.Contains(g)) o = g;
        return o;
    }

    /// <summary>The straight box around a group as its objects are now, or the box of an object. Null for a group with nothing in it.</summary>
    public TurnedBox? BoxOf(CanvasObject o) => o.Kind != CanvasKind.Group ? TurnedBox.Of(o) : Leaves(o).Where(l => l.Show != ShowRule.Never).Select(TurnedBox.Of).ToList() is { Count: > 0 } boxes ? TurnedBox.Around(boxes) : null;

    /// <summary>Gives an object another box. The objects in a group go with it, and get larger or smaller with it.</summary>
    public void Put(CanvasObject o, TurnedBox to)
    {
        var from = TurnedBox.Of(o);
        if (o.Kind == CanvasKind.Group) foreach (var x in Under(o).Where(x => x != o && !x.IsLocked).ToList()) to.Carry(from, TurnedBox.Of(x)).To(x);
        to.To(o);
    }

    /// <summary>
    /// Puts the objects of each stack in their places, and gives each group the box of its objects. Only the places change. Ensures: it is
    /// the same each time that it starts from the same objects, and a second time changes nothing.
    /// </summary>
    internal static void Settle(IEnumerable<CanvasObject> all)
    {
        var tree = new ObjectTree(all);
        if (tree._kids.Count == 0) return;
        var layout = new ObjectLayout(tree, o => o.Show != ShowRule.Never);
        foreach (var o in tree.All)
            if (layout.Find(o) is { } box && box != TurnedBox.Of(o)) box.To(o);
    }

    /// <summary>Changes the way of a stack. A row that turns into a column, or back, keeps the order of its objects.</summary>
    public void Turn(CanvasObject group, StackWay way)
    {
        if (group.Stack != StackWay.None && way != StackWay.None && group.Stack != way)
        {
            bool row = way == StackWay.Row;
            double at = 0;
            foreach (var o in Kids(group).OrderBy(o => TurnedBox.Of(o) is var b && row ? b.CenterY : TurnedBox.Of(o).CenterX).ToList())
            {
                var b = TurnedBox.Of(o);
                Put(o, row ? b with { X = group.X + at } : b with { Y = group.Y + at });
                at += row ? b.W : b.H;
            }
        }
        group.Stack = way;
    }

    /// <summary>The space between the objects of a group now, for a stack that starts. Overlapping objects give the usual one.</summary>
    public double GapOf(CanvasObject group, StackWay way)
    {
        bool row = way == StackWay.Row;
        var boxes = Kids(group).Select(BoxOf).OfType<TurnedBox>().Select(b => (Start: row ? b.X : b.Y, Size: row ? b.W : b.H)).OrderBy(b => b.Start + b.Size / 2).ToList();
        if (boxes.Count < 2) return CanvasObject.UsualGap;
        double gap = (boxes[^1].Start + boxes[^1].Size - boxes[0].Start - boxes.Sum(b => b.Size)) / (boxes.Count - 1);
        return gap >= 0 ? Math.Round(gap) : CanvasObject.UsualGap;
    }
}

/// <summary>
/// The places of all objects of a list at one moment, also in their versions. An edit can move objects that it does not name, because
/// a stack closes up. So a step takes this before it, and gives it back when it is undone.
/// </summary>
public sealed class ObjectPlaces
{
    readonly List<(CanvasObject Object, TurnedBox Box, ObjectVersions Versions)> _all;

    /// <summary>Takes the places. Without a group nothing moves by itself, and then this holds nothing.</summary>
    public ObjectPlaces(IEnumerable<CanvasObject>? list) => _all = HasGroup(list) ? Whole(list!).Select(o => (o, TurnedBox.Of(o), o.Versions)).ToList() : [];

    static bool HasGroup(IEnumerable<CanvasObject>? list) => list?.Any(o => o.Kind == CanvasKind.Group) == true;
    static IEnumerable<CanvasObject> Whole(IEnumerable<CanvasObject> list) => list.Select(o => o.Whole);

    public void Restore()
    {
        foreach (var (o, box, versions) in _all) { box.To(o); o.Versions = versions; }
    }

    /// <summary>Puts the objects of each stack in their places, for all screens and in each version.</summary>
    public static void Settle(IEnumerable<CanvasObject>? list)
    {
        if (!HasGroup(list)) return;
        var whole = Whole(list!).ToList();
        ObjectTree.Settle(whole);
        foreach (var name in whole.SelectMany(o => o.Versions.Sets).Distinct().ToList())
            if (LookCatalog.All.Find(l => l.Name == name) is { } set) ObjectTree.Settle(whole.Select(o => o.VersionFor(set)).ToList());
    }

    /// <summary>One step of <see cref="UndoStack.Edit"/> on the objects of a list, with what moves because of it.</summary>
    public static void Do(IEnumerable<CanvasObject> list, string name, Action redo, Action undo)
    {
        var was = new ObjectPlaces(list);
        UndoStack.Edit.Do(name, () => { redo(); Settle(list); }, () => { undo(); was.Restore(); });
    }
}

/// <summary>
/// Where the objects are on a picture: stacks in their places with no hole for what does not show, and each object at the side that it
/// holds to. It never changes an object. Boxes are in the units of a slide, before the slide goes to its place on a larger picture.
/// </summary>
public sealed class ObjectLayout
{
    readonly Dictionary<CanvasObject, TurnedBox> _boxes = [];
    readonly HashSet<CanvasObject> _hidden = [];
    readonly ObjectTree _tree;
    readonly (double X, double Y) _more;
    readonly (HoldTo X, HoldTo Y) _usual;

    /// <summary>The layout of these objects, or null when each of them is where it says and none is in a group.</summary>
    /// <param name="isEdited">The objects are in an editor, where they are as they were put. So a drag in a stack follows the pointer.</param>
    public static ObjectLayout? Of(IReadOnlyCollection<CanvasObject> all, Func<ObjectTree, CanvasObject, bool> shows, double moreW = 0, double moreH = 0, HoldTo usualX = HoldTo.Middle, HoldTo usualY = HoldTo.Middle, bool isEdited = false)
    {
        if (!all.Any(o => o.Kind == CanvasKind.Group || moreW != 0 && o.HoldX != HoldTo.Usual || moreH != 0 && o.HoldY != HoldTo.Usual)) return null;
        var tree = new ObjectTree(all);
        return new(tree, o => shows(tree, o), moreW, moreH, usualX, usualY, isEdited);
    }

    /// <param name="moreW">How much wider the picture is than a slide.</param>
    /// <param name="usualX">The side of an object that holds to none, so the picture puts the slide there.</param>
    internal ObjectLayout(ObjectTree tree, Func<CanvasObject, bool> shows, double moreW = 0, double moreH = 0, HoldTo usualX = HoldTo.Middle, HoldTo usualY = HoldTo.Middle, bool isEdited = false)
    {
        (_tree, _more, _usual) = (tree, (moreW, moreH), (usualX, usualY));
        // A group that these screens do not have does nothing, and its objects stay.
        foreach (var o in tree.All) if (!(shows(o) || IsOff(o)) || tree.Above(o).Any(g => !IsOff(g) && !shows(g))) _hidden.Add(o);
        foreach (var o in tree.All) if (o.Kind != CanvasKind.Group) _boxes[o] = TurnedBox.Of(o);
        if (!isEdited) foreach (var o in tree.Roots) Stack(o);
        if (moreW != 0 || moreH != 0) foreach (var o in tree.Roots) Hold(o, 0, 0, moreW, moreH);
        Items = Shown(tree.Roots);
    }

    static bool IsOff(CanvasObject o) => o is { Kind: CanvasKind.Group, Show: ShowRule.Never };

    /// <summary>What to draw, the lowest first. A group is here only when it makes one picture of its objects; see <see cref="Members"/>.</summary>
    public IReadOnlyList<CanvasObject> Items { get; }
    /// <summary>What a group that makes one picture has in it, the lowest first.</summary>
    public IReadOnlyList<CanvasObject> Members(CanvasObject group) => Shown(_tree.Kids(group));

    /// <summary>A group with a look of its own: its objects become one picture, and that gets the filters, the opacity and the mix.</summary>
    public static bool IsPicture(CanvasObject o) => o.Kind == CanvasKind.Group && o.Show != ShowRule.Never && (o.Opacity < 1 || o.Blend != PictureBlend.Normal || o.Filters.Any(f => f.IsOn) || (o.Whole.ComesIn ?? o.Whole.GoesOut) is not null);

    List<CanvasObject> Shown(IEnumerable<CanvasObject> all) => all.Where(o => !_hidden.Contains(o)).SelectMany(o => o.Kind != CanvasKind.Group || IsPicture(o) ? Find(o) is null ? Enumerable.Empty<CanvasObject>() : new[] { o } : Shown(_tree.Kids(o)).AsEnumerable()).ToList();

    /// <summary>The place of an object, or of all that shows in a group.</summary>
    public TurnedBox BoxOf(CanvasObject o) => Find(o) ?? TurnedBox.Of(o);
    internal TurnedBox? Find(CanvasObject o) => o.Kind != CanvasKind.Group ? _boxes.TryGetValue(o, out var box) ? box : null : Around(o, true);

    TurnedBox? Around(CanvasObject o, bool shown) => _tree.Leaves(o).Where(l => l.Show != ShowRule.Never && (!shown || !_hidden.Contains(l))).Select(l => _boxes[l]).ToList() is { Count: > 0 } boxes ? TurnedBox.Around(boxes) : null;

    void Move(CanvasObject o, double dx, double dy) { if (dx != 0 || dy != 0) foreach (var l in _tree.Leaves(o)) _boxes[l] = _boxes[l].Moved(dx, dy); }

    /// <summary>
    /// The objects go one after the other, in the order in which they are now. The stack starts at the place of the group. When some do not
    /// show, the others close up to the side that the group holds to.
    /// </summary>
    void Stack(CanvasObject group)
    {
        if (group.Kind != CanvasKind.Group) return;
        var kids = _tree.Kids(group);
        foreach (var k in kids) Stack(k);
        if (group.Stack == StackWay.None || IsOff(group)) return;
        bool row = group.Stack == StackWay.Row;
        var all = kids.Select(k => (Object: k, Box: Around(k, false))).Where(k => k.Box is not null).Select(k => (k.Object, Start: row ? k.Box!.Value.X : k.Box!.Value.Y, Size: row ? k.Box.Value.W : k.Box.Value.H,
            Cross: row ? k.Box.Value.Y : k.Box.Value.X, Wide: row ? k.Box.Value.H : k.Box.Value.W, Shows: Around(k.Object, true) is not null)).OrderBy(k => k.Start + k.Size / 2).ToList();
        if (all.Count == 0) return;
        var shown = all.Where(k => k.Shows).ToList();
        double Length(IReadOnlyCollection<double> sizes) => sizes.Sum() + group.Gap * Math.Max(0, sizes.Count - 1);
        double left = Length(all.Select(k => k.Size).ToList()) - Length(shown.Select(k => k.Size).ToList());
        double at = (row ? group.X : group.Y) + left * (row ? group.HoldX : group.HoldY) switch { HoldTo.End => 1, HoldTo.Middle => 0.5, _ => 0 };
        double cross = row ? group.Y : group.X, wide = all.Max(k => k.Wide);
        foreach (var k in shown)
        {
            double by = Math.Round(at) - k.Start, over = Math.Round(cross + (wide - k.Wide) * group.StackAlign switch { StackAlign.End => 1, StackAlign.Middle => 0.5, _ => 0 }) - k.Cross;
            Move(k.Object, row ? by : over, row ? over : by);
            at += k.Size + group.Gap;
        }
    }

    /// <param name="dx">How far the box around the object went.</param>
    /// <param name="moreW">How much wider that box is now.</param>
    void Hold(CanvasObject o, double dx, double dy, double moreW, double moreH, StackWay stack = StackWay.None)
    {
        var (x, w) = One(o.HoldX, _usual.X, dx, moreW, stack == StackWay.Row);
        var (y, h) = One(o.HoldY, _usual.Y, dy, moreH, stack == StackWay.Column);
        if (o.Kind != CanvasKind.Group)
        {
            var b = _boxes[o].Moved(x, y);
            _boxes[o] = b with { W = Math.Max(8, b.W + w), H = Math.Max(8, b.H + h) };
        }
        else foreach (var k in _tree.Kids(o)) Hold(k, x, y, w, h, o.Stack);

        // A turned box has no side that is straight, so it does not get wider. In the direction of a stack nothing does.
        (double By, double More) One(HoldTo hold, HoldTo usual, double by, double more, bool inStack)
        {
            if (hold == HoldTo.Both && (inStack || o.Rotation != 0)) hold = inStack ? HoldTo.Start : HoldTo.Middle;
            bool top = _tree.Parent(o) is null;
            double home = Part(usual);
            double part = hold == HoldTo.Usual ? inStack ? 0 : top ? home : 0.5 : Part(hold);
            // The picture already puts a slide in its usual place.
            return (by + more * (part - (top ? home : 0)), hold == HoldTo.Both ? more : 0);
        }
        static double Part(HoldTo hold) => hold switch { HoldTo.Middle => 0.5, HoldTo.End => 1, _ => 0 };
    }
}
