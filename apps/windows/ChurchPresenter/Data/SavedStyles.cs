using System.Collections.ObjectModel;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>What a saved style sets. The names are in the stored text.</summary>
public enum StyleUse { Text, Fill }

/// <summary>The look of letters: all that a text style sets. The color, the side and the box of the words are not in it. It never changes.</summary>
public sealed record TextLook
{
    public string FontFamily { get; init; } = "Segoe UI";
    public double FontSize { get; init; } = 96;
    public int Weight { get; init; } = 400;
    [SkipUsual(5)] public int FontWidth { get; init; } = 5;
    [SkipUsual(false)] public bool Italic { get; init; }
    [SkipUsual(false)] public bool Underline { get; init; }
    [SkipUsual(false)] public bool Strike { get; init; }
    [SkipUsual(TextCase.AsTyped)] public TextCase Case { get; init; }
    [SkipUsual(0.0)] public double LetterSpacing { get; init; }
    [SkipUsual(1.0)] public double LineSpacing { get; init; } = 1;
    [SkipUsual(0.0)] public double ParagraphSpacing { get; init; }
    [SkipEmpty] public IReadOnlyList<string> Features { get; init; } = [];

    /// <summary>One value of the look, and where an object has it.</summary>
    internal sealed record Part(string Name, Func<TextLook, object> Of, Func<CanvasObject, object> Get, Action<CanvasObject, object> Set);
    internal static readonly Part[] Parts =
    [
        new(nameof(FontFamily), l => l.FontFamily, o => o.FontFamily, (o, v) => o.FontFamily = (string)v),
        new(nameof(FontSize), l => l.FontSize, o => o.FontSize, (o, v) => o.FontSize = (double)v),
        new(nameof(Weight), l => l.Weight, o => o.ShownWeight, (o, v) => o.ShownWeight = (int)v),
        new(nameof(FontWidth), l => l.FontWidth, o => o.FontWidth, (o, v) => o.FontWidth = (int)v),
        new(nameof(Italic), l => l.Italic, o => o.Italic, (o, v) => o.Italic = (bool)v),
        new(nameof(Underline), l => l.Underline, o => o.Underline, (o, v) => o.Underline = (bool)v),
        new(nameof(Strike), l => l.Strike, o => o.Strike, (o, v) => o.Strike = (bool)v),
        new(nameof(Case), l => l.Case, o => o.Case, (o, v) => o.Case = (TextCase)v),
        new(nameof(LetterSpacing), l => l.LetterSpacing, o => o.LetterSpacing, (o, v) => o.LetterSpacing = (double)v),
        new(nameof(LineSpacing), l => l.LineSpacing, o => o.LineSpacing, (o, v) => o.LineSpacing = (double)v),
        new(nameof(ParagraphSpacing), l => l.ParagraphSpacing, o => o.ParagraphSpacing, (o, v) => o.ParagraphSpacing = (double)v),
        new(nameof(Features), l => l.Features, o => o.Features, (o, v) => o.Features = (IReadOnlyList<string>)v),
    ];

    public static TextLook Of(CanvasObject o) => new()
    {
        FontFamily = o.FontFamily, FontSize = o.FontSize, Weight = o.ShownWeight, FontWidth = o.FontWidth, Italic = o.Italic, Underline = o.Underline, Strike = o.Strike,
        Case = o.Case, LetterSpacing = o.LetterSpacing, LineSpacing = o.LineSpacing, ParagraphSpacing = o.ParagraphSpacing, Features = o.Features,
    };

    public bool Equals(TextLook? o) => o is not null && Parts.All(p => ObjectVersions.Same(p.Of(this), p.Of(o)));
    public override int GetHashCode() => HashCode.Combine(FontFamily, FontSize, Weight);
}

/// <summary>
/// A look of letters, or a list of fills, that has a name. Objects name it, and a change of it reaches all of them. An object can still
/// have some values of its own: see <see cref="SavedStyles"/>.
/// </summary>
public sealed class SavedStyle : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public StyleUse Use { get; init; }
    string _name = "";
    TextLook _text = new();
    IReadOnlyList<FillUse> _fills = [];
    public string Name { get => _name; set => Set(ref _name, value); }

    /// <summary>For the use Text. Ensures: in the open library, each object with this style has the new look too, but for its own values.</summary>
    public TextLook Text { get => _text; set { var was = _text; if (Set(ref _text, value ?? new())) SavedStyles.Spread(this, was, _fills); } }
    /// <summary>For the use Fill, the lowest one first. It reaches the objects in the same way.</summary>
    [SkipEmpty] public IReadOnlyList<FillUse> Fills
    {
        get => _fills;
        set
        {
            if (_fills.SequenceEqual(value ?? [])) return;
            var was = _fills;
            _fills = value?.ToArray() ?? [];
            Raise(nameof(Fills));
            SavedStyles.Spread(this, _text, was);
        }
    }

    /// <summary>What it is in a few words, for a list.</summary>
    public string Meta => Use == StyleUse.Fill ? Fills.Count == 1 ? "1 fill" : $"{Fills.Count} fills" : $"{Text.FontFamily}, {Text.FontSize:0.#}";
    public override string ToString() => Name;
}

/// <summary>
/// The saved styles of the open library, and what they do to objects. An object has the values of its styles in its own properties, so
/// everything that draws it needs no style. A value that is not the one of the style is the object's own, and a change of the
/// style leaves it alone. The stored form says which ones those are, because a style can change while the object is not in memory.
/// </summary>
public static class SavedStyles
{
    public static List<SavedStyle> All { get; } = [];
    /// <summary>The styles that an import is about to add. Content that comes with them can use them already.</summary>
    internal static IReadOnlyList<SavedStyle> Coming { get; set; } = [];
    public static SavedStyle? Find(StyleUse use, string name) => name.Length == 0 ? null : (All.Find(s => s.Name == name) ?? Coming.FirstOrDefault(s => s.Name == name)) is { } found && found.Use == use ? found : null;

    /// <summary>One place of an object that can have a style.</summary>
    internal sealed record Slot(string Name, StyleUse Use, PaintPart? Paint, Func<CanvasObject, string> Get, Action<CanvasObject, string> Set);
    internal static readonly Slot Text = new(nameof(CanvasObject.TextStyle), StyleUse.Text, null, o => o.TextStyle, (o, v) => o.TextStyle = v);
    internal static readonly Slot Fill = new(nameof(CanvasObject.FillStyle), StyleUse.Fill, PaintPart.Box, o => o.FillStyle, (o, v) => o.FillStyle = v);
    internal static readonly Slot TextColor = new(nameof(CanvasObject.TextColorStyle), StyleUse.Fill, PaintPart.Words, o => o.TextColorStyle, (o, v) => o.TextColorStyle = v);
    internal static readonly Slot Border = new(nameof(CanvasObject.BorderStyle), StyleUse.Fill, PaintPart.Border, o => o.BorderStyle, (o, v) => o.BorderStyle = v);
    internal static readonly Slot[] Slots = [Text, Fill, TextColor, Border];

    internal static bool HasStyle(CanvasObject o) => o.TextStyle.Length > 0 || o.FillStyle.Length > 0 || o.TextColorStyle.Length > 0 || o.BorderStyle.Length > 0;

    // ---- What an object has for itself ----

    /// <summary>The values that an object has in place of those of its styles. A fill counts as one value, with the name of its slot.</summary>
    internal static IEnumerable<string> OwnOf(CanvasObject o)
    {
        foreach (var slot in Slots) if (slot.Get(o).Length > 0) foreach (var name in OwnOf(o, slot)) yield return name;
    }

    /// <summary>The same for one of its styles. An object whose style is gone keeps all that it has.</summary>
    internal static IEnumerable<string> OwnOf(CanvasObject o, Slot slot)
    {
        var style = Find(slot.Use, slot.Get(o));
        if (slot.Paint is { } paint) return style is null || !o.Paints(paint).SequenceEqual(style.Fills) ? new[] { slot.Name } : Array.Empty<string>();
        return TextLook.Parts.Where(p => style is null || !ObjectVersions.Same(p.Get(o), p.Of(style.Text))).Select(p => p.Name);
    }

    /// <summary>Gives an object the values of a style, but for some of them.</summary>
    internal static void Put(CanvasObject o, Slot slot, SavedStyle style, Func<string, bool> keeps)
    {
        if (slot.Paint is { } paint) { if (!keeps(slot.Name)) o.Restore(paint, o.With(paint, style.Fills, o.StateOf(paint))); return; }
        foreach (var p in TextLook.Parts) if (!keeps(p.Name) && !ObjectVersions.Same(p.Get(o), p.Of(style.Text))) p.Set(o, p.Of(style.Text));
    }

    // ---- A change of a style ----

    /// <summary>A style of the open library got other values. Objects that had the old ones get the new ones.</summary>
    internal static void Spread(SavedStyle style, TextLook text, IReadOnlyList<FillUse> fills)
    {
        if (!All.Contains(style)) return;
        foreach (var o in Users(style))
            foreach (var here in o.Everywhere().ToList())
                foreach (var slot in Slots)
                {
                    if (slot.Use != style.Use || slot.Get(here) != style.Name) continue;
                    if (slot.Paint is { } paint) Put(here, slot, style, _ => !here.Paints(paint).SequenceEqual(fills));
                    else { var own = TextLook.Parts.Where(p => !ObjectVersions.Same(p.Get(here), p.Of(text))).Select(p => p.Name).ToHashSet(); Put(here, slot, style, own.Contains); }
                }
    }

    /// <summary>The objects in memory that have a style on some screens, with those of a slide on the screens whose service is not open.</summary>
    internal static List<CanvasObject> Users(SavedStyle style) => AppLibrary.Loaded().Concat(LiveState.Current.SlidesTaken.Select(s => s.Item)).Distinct()
        .SelectMany(ObjectsOf).Where(o => o.Everywhere().Any(v => Slots.Any(s => s.Use == style.Use && s.Get(v) == style.Name))).ToList();

    /// <summary>The style of an object that was read. Its values that are not its own are those of the style now. The names of the styles are right already.</summary>
    internal static void Settle(CanvasObject o)
    {
        var own = o.TakeOwn();
        if (All.Count + Coming.Count == 0 || !o.Everywhere().Any(HasStyle)) return;
        foreach (var here in o.Everywhere().ToList())
        {
            var mine = own.Where(n => n.Set == (here.VersionOf?.Name ?? "")).Select(n => n.Part).ToHashSet();
            foreach (var slot in Slots) if (Find(slot.Use, slot.Get(here)) is { } style) Put(here, slot, style, mine.Contains);
        }
    }

    /// <summary>The library reads its content now. The styles and the layer sets are not all there, so objects wait.</summary>
    internal static bool Waits { get; set; }
    internal static void Settle(object content) { if (!Waits) foreach (var o in ObjectsOf(content).ToList()) Settle(o); }

    /// <summary>The objects in one item of content, as they are on all screens.</summary>
    public static IEnumerable<CanvasObject> ObjectsOf(object content) => content switch
    {
        ServiceItem i => i.Slides.SelectMany(s => s.StoredObjects ?? []),
        Slide s => s.StoredObjects ?? [],
        PresentationSummary p => p.First?.StoredObjects ?? [],
        Theme t => t.Slides.SelectMany(s => s.Objects),
        PropItem p => p.Objects,
        StageLayout l => l.Objects,
        Mask m => m.Objects,
        Shader s => s.Layers,
        _ => [],
    };

    // ---- For an editor ----

    /// <summary>A new style from what an object has now.</summary>
    internal static SavedStyle From(CanvasObject o, Slot slot, string name) => slot.Paint is { } paint
        ? new() { Use = StyleUse.Fill, Name = Library.FreeName(name, All.Select(s => s.Name)), Fills = o.Paints(paint) }
        : new() { Use = StyleUse.Text, Name = Library.FreeName(name, All.Select(s => s.Name)), Text = TextLook.Of(o) };

    /// <summary>Makes a new style and gives it to objects that look like it, as one undo step.</summary>
    internal static void Save(SavedStyle style, Slot slot, IReadOnlyList<CanvasObject> objects)
    {
        var before = objects.Select(o => (Object: o, Name: slot.Get(o))).ToList();
        ContentLists.Edit("Save as a style", style, () => { All.Add(style); before.ForEach(b => slot.Set(b.Object, style.Name)); }, () => { before.ForEach(b => slot.Set(b.Object, b.Name)); All.Remove(style); });
    }

    /// <summary>Gives a style the look of an object, and with it all that uses the style, as one undo step.</summary>
    internal static void Update(SavedStyle style, CanvasObject from, Slot slot)
    {
        var (text, fills) = (style.Text, style.Fills);
        var next = From(from, slot, style.Name);
        // A value that is by chance the new one is the object's own. The undo must leave it, so it puts back what each object had.
        var before = Users(style).Select(o => (Object: o, Look: TextLook.Of(o), Box: o.StateOf(PaintPart.Box), Words: o.StateOf(PaintPart.Words), Border: o.StateOf(PaintPart.Border), o.Versions)).ToList();
        ContentLists.Edit("Update style", style, () => (style.Text, style.Fills) = (next.Text, next.Fills), () =>
        {
            (style.Text, style.Fills) = (text, fills);
            foreach (var b in before)
            {
                if (style.Use == StyleUse.Text) foreach (var p in TextLook.Parts) p.Set(b.Object, p.Of(b.Look));
                else { b.Object.Restore(PaintPart.Box, b.Box); b.Object.Restore(PaintPart.Words, b.Words); b.Object.Restore(PaintPart.Border, b.Border); }
                b.Object.Versions = b.Versions;
            }
        });
    }
}

// The styles of one object.
public sealed partial class CanvasObject
{
    string _textStyle = "", _fillStyle = "", _textColorStyle = "", _borderStyle = "";
    /// <summary>The saved style of the letters, by name; empty for none. ContentLinks keeps it right after a rename.</summary>
    [SkipEmpty] public string TextStyle { get => _textStyle; set => Set(ref _textStyle, value ?? ""); }
    /// <summary>The saved fill of the box, of the words and of the border.</summary>
    [SkipEmpty] public string FillStyle { get => _fillStyle; set => Set(ref _fillStyle, value ?? ""); }
    [SkipEmpty] public string TextColorStyle { get => _textColorStyle; set => Set(ref _textColorStyle, value ?? ""); }
    [SkipEmpty] public string BorderStyle { get => _borderStyle; set => Set(ref _borderStyle, value ?? ""); }

    IReadOnlyList<string>? _own;
    /// <summary>
    /// For the stored form: the names of the values that are not those of the styles, such as "FontSize". For a version it is "Lower
    /// third/FontSize". It says what a change of a style must leave alone.
    /// </summary>
    [SkipEmpty] public IReadOnlyList<string> StyleOwn
    {
        get => _whole is not null ? Array.Empty<string>() : _own ?? Everywhere().Where(SavedStyles.HasStyle).SelectMany(o => SavedStyles.OwnOf(o).Select(n => o._set is null ? n : $"{o._set.Name}/{n}")).ToArray();
        set => _own = value is { Count: > 0 } ? value : null;
    }

    /// <summary>What was read into StyleOwn, one time. From then on it comes from the values.</summary>
    internal List<(string Set, string Part)> TakeOwn()
    {
        var own = _own;
        _own = null;
        return (own ?? []).Select(n => n.LastIndexOf('/') is >= 0 and var at ? (n[..at], n[(at + 1)..]) : ("", n)).ToList();
    }
}
