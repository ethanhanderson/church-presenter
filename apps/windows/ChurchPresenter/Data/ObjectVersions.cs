using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// How an object looks on some screens, when that is not as on all others: the name of a layer set, and the values that differ there. It
/// never changes; an edit makes another one. The words, the name and the locks of an object are the same on every screen.
/// </summary>
[JsonConverter(typeof(Json))]
public sealed class ObjectVersions : IEquatable<ObjectVersions>
{
    /// <summary>A property that a version can have for itself.</summary>
    internal sealed record Part(string Name, Type Type, Func<object, object?> Get, Action<object, object?> Set);

    // What is not here can differ, so a new property of an object can too.
    static readonly string[] Shared = [nameof(CanvasObject.StyleOwn), nameof(CanvasObject.Kind), nameof(CanvasObject.Name), nameof(CanvasObject.Text), nameof(CanvasObject.Marks), nameof(CanvasObject.IsLocked), nameof(CanvasObject.IsHidden), nameof(CanvasObject.IsSlideText), nameof(CanvasObject.FromTheme), nameof(CanvasObject.Versions), nameof(CanvasObject.GroupKey), nameof(CanvasObject.Within)];

    static readonly Lazy<Dictionary<string, Part>> Table = new(() => ContentJson.Info(typeof(CanvasObject)).Properties
        .Where(p => p is { Get: not null, Set: not null } && !Shared.Contains(((MemberInfo)p.AttributeProvider!).Name))
        .Select(p => new Part(((MemberInfo)p.AttributeProvider!).Name, p.PropertyType, p.Get!, p.Set!)).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase));
    internal static IReadOnlyDictionary<string, Part> Parts => Table.Value;

    public static ObjectVersions None { get; } = new(new(StringComparer.Ordinal));

    readonly SortedDictionary<string, SortedDictionary<string, object?>> _sets;
    ObjectVersions(SortedDictionary<string, SortedDictionary<string, object?>> sets) => _sets = sets;

    /// <summary>The number of layer sets that have something for themselves.</summary>
    public int Count => _sets.Count;
    public IReadOnlyCollection<string> Sets => _sets.Keys;
    public bool Has(string set) => _sets.ContainsKey(set);
    public bool Has(string set, string name) => _sets.TryGetValue(set, out var own) && own.ContainsKey(name);
    /// <summary>The names of the properties that differ in a layer set.</summary>
    public IReadOnlyCollection<string> In(string set) => _sets.TryGetValue(set, out var own) ? own.Keys : Array.Empty<string>();
    internal bool TryGet(string set, string name, out object? value) { value = null; return _sets.TryGetValue(set, out var own) && own.TryGetValue(name, out value); }

    /// <summary>Filters and fills are lists, and two lists with the same things are the same value.</summary>
    internal static bool Same(object? a, object? b) => (a, b) switch
    {
        (IReadOnlyList<FilterUse> x, IReadOnlyList<FilterUse> y) => x.SequenceEqual(y),
        (IReadOnlyList<FillUse> x, IReadOnlyList<FillUse> y) => x.SequenceEqual(y),
        (IReadOnlyList<string> x, IReadOnlyList<string> y) => x.SequenceEqual(y),
        _ => Equals(a, b),
    };

    SortedDictionary<string, SortedDictionary<string, object?>> Copy(string set)
    {
        var next = new SortedDictionary<string, SortedDictionary<string, object?>>(_sets, StringComparer.Ordinal);
        if (next.TryGetValue(set, out var own)) next[set] = new(own, StringComparer.Ordinal);
        return next;
    }

    internal ObjectVersions With(string set, string name, object? value)
    {
        if (TryGet(set, name, out var now) && Same(now, value)) return this;
        var next = Copy(set);
        if (!next.TryGetValue(set, out var own)) next[set] = own = new(StringComparer.Ordinal);
        own[name] = value;
        return new(next);
    }

    /// <summary>These properties are as on all screens again.</summary>
    public ObjectVersions Without(string set, params string[] names)
    {
        if (!names.Any(n => Has(set, n))) return this;
        var next = Copy(set);
        foreach (var n in names) next[set].Remove(n);
        if (next[set].Count == 0) next.Remove(set);
        return new(next);
    }

    /// <summary>With the values that another object has for a layer set, in place of the ones here.</summary>
    public ObjectVersions Taking(string set, ObjectVersions from)
    {
        var next = Copy(set);
        next.Remove(set);
        if (from._sets.TryGetValue(set, out var own)) next[set] = own;
        return new(next);
    }

    /// <summary>With other names, for a rename. Value gets the other values of the same version, the name of the property, and what it is now.</summary>
    internal ObjectVersions Mapped(Func<string, string> set, Func<IReadOnlyDictionary<string, object?>, string, object?, object?> value)
    {
        var next = new SortedDictionary<string, SortedDictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var (name, own) in _sets) next[set(name)] = new(own.ToDictionary(p => p.Key, p => value(own, p.Key, p.Value)), StringComparer.Ordinal);
        return new(next);
    }

    public bool Equals(ObjectVersions? other) => other is not null && (ReferenceEquals(this, other) || _sets.Count == other._sets.Count
        && _sets.All(s => other._sets.TryGetValue(s.Key, out var own) && own.Count == s.Value.Count && s.Value.All(p => own.TryGetValue(p.Key, out var v) && Same(p.Value, v))));
    public override bool Equals(object? obj) => Equals(obj as ObjectVersions);
    public override int GetHashCode() { var h = new HashCode(); foreach (var (set, own) in _sets) { h.Add(set); foreach (var name in own.Keys) h.Add(name); } return h.ToHashCode(); }

    /// <summary>{"Lower third": {"FontSize": 56, "Y": 820}}.</summary>
    sealed class Json : JsonConverter<ObjectVersions>
    {
        public override ObjectVersions Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var all = JsonElement.ParseValue(ref r);
            if (all.ValueKind != JsonValueKind.Object || all.EnumerateObject().Any(s => s.Value.ValueKind != JsonValueKind.Object)) throw new JsonException("Write the versions as {\"name of a layer set\": {\"FontSize\": 56}}.");
            var next = new SortedDictionary<string, SortedDictionary<string, object?>>(StringComparer.Ordinal);
            foreach (var set in all.EnumerateObject())
            {
                var own = new SortedDictionary<string, object?>(StringComparer.Ordinal);
                foreach (var p in set.Value.EnumerateObject())
                    if (Parts.TryGetValue(p.Name, out var part)) own[part.Name] = p.Value.Deserialize(part.Type, o);
                    // Another release can have a property that this one does not know. An agent gets to know its mistake.
                    else if (o.UnmappedMemberHandling == JsonUnmappedMemberHandling.Disallow) throw new JsonException($"A version cannot have {p.Name}. It can have {string.Join(", ", Parts.Keys)}.");
                if (own.Count > 0) next[set.Name] = own;
            }
            return next.Count == 0 ? None : new(next);
        }

        public override void Write(Utf8JsonWriter w, ObjectVersions v, JsonSerializerOptions o)
        {
            w.WriteStartObject();
            foreach (var (set, own) in v._sets)
            {
                w.WriteStartObject(set);
                foreach (var (name, value) in own) { w.WritePropertyName(name); JsonSerializer.Serialize(w, value, Parts[name].Type, o); }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
    }
}

// The versions of one object. A version is an object of its own that an editor can change like any other: it writes what differs back
// into the whole object, and it follows the whole object in all the rest.
public sealed partial class CanvasObject
{
    CanvasObject? _whole;
    Look? _set;
    Dictionary<Look, CanvasObject>? _made;
    ObjectVersions _versions = ObjectVersions.None;

    /// <summary>What differs on the screens of a layer set. It is on the whole object only; a version has none.</summary>
    [SkipEmpty] public ObjectVersions Versions
    {
        get => _versions;
        set
        {
            value ??= ObjectVersions.None;
            if (_whole is not null || value.Equals(_versions)) return;
            _versions = value;
            foreach (var v in _made?.Values.ToArray() ?? []) v.Take();
            Raise(nameof(Versions));
            Raise(nameof(Differs));
            foreach (var v in _made?.Values.ToArray() ?? []) v.Raise(nameof(Differs));
        }
    }

    /// <summary>The object that is on all screens: this one, or the one that this is a version of.</summary>
    internal CanvasObject Whole => _whole ?? this;
    /// <summary>The layer set that this version is for, or null.</summary>
    internal Look? VersionOf => _set;
    /// <summary>A version that is not as on all screens, or an object with such a version.</summary>
    public bool Differs => _whole is { } w ? w._versions.Has(_set!.Name) : _versions.Count > 0;

    /// <summary>The object as the screens of a layer set show it, for a drawing. It is this one when nothing differs.</summary>
    internal CanvasObject In(Look? set) => set is not null && _whole is null && _versions.Has(set.Name) ? VersionFor(set) : this;

    /// <summary>The object as the screens of a layer set show it, for an editor. Ensures: the same one each time, so undo steps can hold it.</summary>
    internal CanvasObject VersionFor(Look set)
    {
        if (_whole is not null) return _whole.VersionFor(set);
        _made ??= [];
        if (_made.TryGetValue(set, out var known)) return known;
        var made = Clone();
        (made._versions, made._preview, made._whole, made._set) = (ObjectVersions.None, _preview, this, set);
        _made[set] = made;
        made.Take();
        return made;
    }

    /// <summary>Makes this new object a version, for one that shows only on the screens of a layer set. Returns the whole object.</summary>
    internal CanvasObject OnlyIn(Look set)
    {
        if (_whole is not null) return _whole;
        var whole = Clone();
        (whole._show, whole._versions, whole._made) = (ShowRule.Never, ObjectVersions.None.With(set.Name, nameof(Show), _show == ShowRule.Never ? ShowRule.Always : _show), new() { [set] = this });
        (_versions, _whole, _set) = (ObjectVersions.None, whole, set);
        Take();
        return whole;
    }

    /// <summary>The object, and each version of it.</summary>
    internal IEnumerable<CanvasObject> Everywhere() => _whole is not null || _versions.Count == 0 ? new[] { this }
        : _versions.Sets.Select(n => LookCatalog.All.Find(l => l.Name == n)).OfType<Look>().Select(VersionFor).Prepend(this);

    /// <summary>Whether some other screens show it.</summary>
    internal bool ShowsElsewhere => Whole.Everywhere().Any(o => o != this && o.Show != ShowRule.Never);

    /// <summary>Takes all values from the whole object, or from what differs.</summary>
    void Take()
    {
        foreach (var part in ObjectVersions.Parts.Values)
        {
            var value = _whole!._versions.TryGet(_set!.Name, part.Name, out var own) ? own : part.Get(_whole);
            if (!ObjectVersions.Same(part.Get(this), value)) part.Set(this, value);
        }
    }

    // This runs before others hear of the change, so a drawing that starts with it has the new values everywhere.
    protected override void OnChanged(string? name)
    {
        if (name is null) return;
        if (_whole is { } whole)
        {
            if (!ObjectVersions.Parts.TryGetValue(name, out var part)) Copy(this, whole, name);
            else
            {
                var value = part.Get(this);
                whole.Versions = ObjectVersions.Same(value, part.Get(whole)) ? whole._versions.Without(_set!.Name, part.Name) : whole._versions.With(_set!.Name, part.Name, value);
            }
        }
        else foreach (var v in _made?.Values.ToArray() ?? [])
        {
            if (!ObjectVersions.Parts.TryGetValue(name, out var part)) Copy(this, v, name);
            else if (!_versions.Has(v._set!.Name, part.Name) && part.Get(this) is var value && !ObjectVersions.Same(part.Get(v), value)) part.Set(v, value);
        }
    }

    /// <summary>What is the same on every screen.</summary>
    static void Copy(CanvasObject from, CanvasObject to, string name)
    {
        switch (name)
        {
            case nameof(Name): to.Name = from.Name; break;
            case nameof(Text): to.Text = from.Text; break;
            case nameof(Marks): to.Marks = from.Marks; break;
            case nameof(IsLocked): to.IsLocked = from.IsLocked; break;
            case nameof(IsHidden): to.IsHidden = from.IsHidden; break;
            case nameof(GroupKey): to.GroupKey = from.GroupKey; break;
            case nameof(Within): to.Within = from.Within; break;
            case nameof(PreviewText): to.PreviewText = from.PreviewText; break;
        }
    }
}

/// <summary>
/// The objects of a slide, a theme slide or a prop as the screens of one layer set show them, for an editor. Ensures: it has the version
/// of each object, in the same order; a change of this list changes the whole one, and the other way round. An object that comes in here
/// shows only on these screens.
/// </summary>
public sealed partial class VersionList : ObservableCollection<CanvasObject>
{
    static readonly ConditionalWeakTable<ObservableCollection<CanvasObject>, Dictionary<Look, VersionList>> Known = [];

    readonly ObservableCollection<CanvasObject> _whole;
    bool _follows;

    /// <summary>The list for a layer set: the same one each time, so undo steps can hold it.</summary>
    public static VersionList Of(ObservableCollection<CanvasObject> whole, Look set)
    {
        var made = Known.GetOrCreateValue(whole);
        return made.TryGetValue(set, out var known) ? known : made[set] = new(whole, set);
    }

    VersionList(ObservableCollection<CanvasObject> whole, Look set)
    {
        (_whole, Set) = (whole, set);
        whole.CollectionChanged += (_, _) => Follow();
        Follow();
    }

    public Look Set { get; }
    /// <summary>The objects as all screens have them.</summary>
    internal ObservableCollection<CanvasObject> Whole => _whole;

    void Follow()
    {
        var next = _whole.Select(o => o.VersionFor(Set)).ToList();
        _follows = true;
        try
        {
            for (int i = Count - 1; i >= 0; i--) if (!next.Contains(this[i])) RemoveAt(i);
            for (int i = 0; i < next.Count; i++)
                if (IndexOf(next[i]) is var at && at < 0) Insert(i, next[i]);
                else if (at != i) Move(at, i);
        }
        finally { _follows = false; }
    }

    protected override void InsertItem(int index, CanvasObject item) { if (_follows) base.InsertItem(index, item); else _whole.Insert(index, item.OnlyIn(Set)); }
    protected override void RemoveItem(int index) { if (_follows) base.RemoveItem(index); else _whole.RemoveAt(index); }
    protected override void MoveItem(int from, int to) { if (_follows) base.MoveItem(from, to); else _whole.Move(from, to); }
    protected override void SetItem(int index, CanvasObject item) => _whole[index] = item.OnlyIn(Set);
    protected override void ClearItems() => _whole.Clear();
}

/// <summary>The layer sets that a slide can look different for.</summary>
public static class ScreenVersions
{
    /// <param name="layer">The layer that the objects are on: "props", or the key of a layer that takes slides.</param>
    /// <returns>Those that some screen or look uses and that show the layer, and those that the objects have a version for.</returns>
    public static List<Look> For(string layer, IEnumerable<CanvasObject> objects)
    {
        var used = LiveState.Current.ScreensIn(ScreenGroup.Audience).Select(s => s.Look).Concat(LookPresets.All.SelectMany(p => p.Layers.Values)).ToHashSet();
        var own = objects.SelectMany(o => o.Whole.Versions.Sets).ToHashSet();
        return LookCatalog.All.Where(l => own.Contains(l.Name) || used.Contains(l.Name) && l.ShowsLayer(layer)).ToList();
    }

    /// <summary>The screens that have a layer set now or in some look, such as "Stream, Lobby".</summary>
    public static string ScreensOf(Look set) => string.Join(", ", LiveState.Current.ScreensIn(ScreenGroup.Audience)
        .Where(s => s.Look == set.Name || LookPresets.All.Any(p => p.Layers.GetValueOrDefault(s.Key) == set.Name)).Select(s => s.Name));

    /// <summary>What can differ, as the property panel has it: a section, the name of a value there, and its properties.</summary>
    internal static readonly (string Section, string Label, string[] Names)[] Values =
    [
        ("Position", "Position", [nameof(CanvasObject.X), nameof(CanvasObject.Y)]),
        ("Position", "Size", [nameof(CanvasObject.W), nameof(CanvasObject.H)]),
        ("Position", "Rotation", [nameof(CanvasObject.Rotation)]),
        ("Position", "Corner radius", [nameof(CanvasObject.CornerRadius)]),
        ("Position", "Flip", [nameof(CanvasObject.Flip)]),
        ("Layout", "Stack", [nameof(CanvasObject.Stack), nameof(CanvasObject.Gap), nameof(CanvasObject.StackAlign)]),
        ("Layout", "Side", [nameof(CanvasObject.HoldX), nameof(CanvasObject.HoldY)]),
        ("Shape", "Form", [nameof(CanvasObject.Form), nameof(CanvasObject.Points), nameof(CanvasObject.Depth)]),
        ("Fill", "Material", [nameof(CanvasObject.Material)]),
        ("Shader", "Shader", [nameof(CanvasObject.Shader), nameof(CanvasObject.Code)]),
        ("Shape", "Values", [nameof(CanvasObject.Values)]),
        ("Shows", "Picture", [nameof(CanvasObject.Source)]),
        ("Text", "Saved style", [nameof(CanvasObject.TextStyle)]),
        ("Text color", "Saved style", [nameof(CanvasObject.TextColorStyle)]),
        ("Fill", "Saved style", [nameof(CanvasObject.FillStyle)]),
        ("Border", "Saved style", [nameof(CanvasObject.BorderStyle)]),
        ("Text", "Font", [nameof(CanvasObject.FontFamily)]),
        ("Text", "Text size", [nameof(CanvasObject.FontSize)]),
        ("Text", "Weight and style", [nameof(CanvasObject.Bold), nameof(CanvasObject.Weight), nameof(CanvasObject.FontWidth), nameof(CanvasObject.Italic), nameof(CanvasObject.Underline), nameof(CanvasObject.Strike)]),
        ("Text", "Type details", [nameof(CanvasObject.Features)]),
        ("Text", "List", [nameof(CanvasObject.List)]),
        ("Text color", "Color", [nameof(CanvasObject.TextColor), nameof(CanvasObject.TextFills)]),
        ("Text", "Capitals", [nameof(CanvasObject.Case)]),
        ("Text", "Alignment", [nameof(CanvasObject.Align), nameof(CanvasObject.VAlign)]),
        ("Text", "Spacing", [nameof(CanvasObject.LetterSpacing), nameof(CanvasObject.LineSpacing), nameof(CanvasObject.ParagraphSpacing), nameof(CanvasObject.Inset)]),
        ("Text", "Shrink to fit", [nameof(CanvasObject.ScaleToFit)]),
        ("Fill", "Fill", [nameof(CanvasObject.Fill), nameof(CanvasObject.Fills)]),
        ("Border", "Border", [nameof(CanvasObject.StrokeWidth), nameof(CanvasObject.StrokeColor), nameof(CanvasObject.StrokeFills), nameof(CanvasObject.StrokePlace), nameof(CanvasObject.StrokeDash), nameof(CanvasObject.StrokeGap)]),
        ("Shadow", "Shadow", [nameof(CanvasObject.Shadow), nameof(CanvasObject.ShadowDistance), nameof(CanvasObject.ShadowAngle), nameof(CanvasObject.ShadowBlur), nameof(CanvasObject.ShadowColor)]),
        ("Layer", "Filters", [nameof(CanvasObject.Filters)]),
        ("Layer", "Media", [nameof(CanvasObject.MediaFile)]),
        ("Layer", "Opacity", [nameof(CanvasObject.Opacity)]),
        ("Layer", "Mix", [nameof(CanvasObject.Blend)]),
        ("Layer", "On the screens", [nameof(CanvasObject.Show), nameof(CanvasObject.ShowFor)]),
    ];

    /// <summary>Makes these values of versions the ones of all screens again, or all values when there are no names. It is one undo step.</summary>
    /// <param name="list">All objects of the editor, because a stack can close up then.</param>
    internal static void Reset(IEnumerable<CanvasObject> list, IReadOnlyList<CanvasObject> versions, params string[] names)
    {
        // Without its Show, an object that only these screens have would be on no screen.
        var on = versions.Where(v => v.VersionOf is not null && v.Differs && v.Whole.Show != ShowRule.Never).ToList();
        if (on.Count == 0) return;
        var set = on[0].VersionOf!;
        var before = on.Select(v => (Object: v.Whole, v.Whole.Versions)).ToList();
        ObjectPlaces.Do(list, "Same as all screens", () => before.ForEach(b => b.Object.Versions = b.Versions.Without(set.Name, names.Length > 0 ? names : b.Versions.In(set.Name).ToArray())), () => before.ForEach(b => b.Object.Versions = b.Versions));
    }

    /// <summary>Gives the words a version that starts as the plate of <see cref="Look.LowerThird"/>, as one undo step.</summary>
    internal static void StartWithPlate(CanvasObject words, Look set)
    {
        var before = words.Versions;
        UndoStack.Edit.Do("Start with the plate", () =>
        {
            var v = words.VersionFor(set);
            (v.X, v.Y, v.W, v.H, v.Rotation) = (120, 800, 1680, 190, 0);
            (v.FontSize, v.ShownWeight, v.Align, v.VAlign, v.TextColor, v.Shadow, v.StrokeWidth) = (56, 600, TextAlign.Left, TextVAlign.Middle, Color.FromArgb(255, 255, 255, 255), false, 0);
            (v.Fill, v.CornerRadius, v.Inset) = (Color.FromArgb(0xCC, 0, 0, 0), 12, 48);
            v.Fills = v.TextFills = v.StrokeFills = [];
        }, () => words.Versions = before);
    }

    /// <summary>Whether a slide has its own look for a layer set. Then the theme and the lower third of the set do not change it.</summary>
    public static bool Has(IEnumerable<CanvasObject> objects, Look set) => objects.Any(o => o.Whole.Versions.Has(set.Name));
}
