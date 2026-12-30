using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// A Filter object draws nothing of its own: its filters change all that is below it, inside its box. A Live object shows the picture of
/// something else: a slide or a screen. A Group draws nothing of its own: it holds other objects together; see <see cref="ObjectTree"/>.
/// </summary>
public enum CanvasKind { Text, Shape, Media, Shader, Filter, Live, Group }
/// <summary>
/// When an object is on the screens. HasWords counts only the live parts of its words, so a label goes with what it is for. Never is for
/// an object that only some screens have; see <see cref="ObjectVersions"/>.
/// </summary>
public enum ShowRule { Always, HasWords, TimerRuns, Captures, Never }

/// <summary>How a picture is a mirror image: left to right, top to bottom, or both, which is a half turn.</summary>
public enum Flip { None = 0, Horizontal = 1, Vertical = 2, Both = Horizontal | Vertical }
/// <summary>The form of a shape. Functions.hlsl draws each one from its number, so the numbers never change. A box has the corners of the object.</summary>
public enum ShapeForm { Box, Ellipse, Polygon, Star, Flower, Heart, Drop, Crescent, Ring, Arc, Cross, Trapezoid, Parallelogram, Lens }
/// <summary>Justify makes each line as wide as the box, but for the last one.</summary>
public enum TextAlign { Left, Center, Right, Justify }
public enum TextVAlign { Top, Middle, Bottom }
/// <summary>How the screen writes the words: as typed, ALL CAPS, Title Case or lower case.</summary>
public enum TextCase { AsTyped, Upper, Title, Lower }

/// <summary>
/// One object on an editor canvas: a slide, a prop or a theme slide. Coordinates are output pixels on a 1920×1080 frame.
/// The words of a slide live in its first text object; that object writes them back to <see cref="Owner"/>, so the Show page,
/// the outputs and Reflow see every edit.
/// Ensures: W and H stay at least 8; Opacity stays in 0..1.
/// </summary>
public sealed partial class CanvasObject : Observable
{
    CanvasKind _kind;
    string _name = "", _text = "", _font = "Segoe UI Variable Display", _media = "";
    double _x, _y, _w = 400, _h = 200, _rotation, _opacity = 1, _fontSize = 96, _radius, _stroke;
    double _shadowDistance = 4, _shadowAngle = 45;
    bool _locked, _hidden, _bold = true, _italic, _fit = true, _shadow = true;
    TextAlign _align = TextAlign.Center;
    TextVAlign _valign = TextVAlign.Middle;
    TextCase _case;
    Flip _flip;
    Color _textColor = Color.FromArgb(255, 255, 255, 255), _fill = Color.FromArgb(0, 0, 0, 0);
    Color _strokeColor = Color.FromArgb(255, 0, 0, 0), _shadowColor = Color.FromArgb(0x99, 0, 0, 0);

    /// <summary>The place over the shaders and pictures at the back, and under all the rest.</summary>
    internal static int BackgroundPlace(IEnumerable<CanvasObject> objects) => objects.TakeWhile(o => o.Kind is CanvasKind.Shader or CanvasKind.Media).Count();

    /// <summary>
    /// Makes a new object ready to join the others: its name is its own, and it does not lie exactly on another one, where nobody would
    /// see that there are two. One that fills the frame stays in its place.
    /// </summary>
    internal CanvasObject Among(IReadOnlyCollection<CanvasObject> others)
    {
        Name = Library.FreeName(Name, others.Select(o => o.Name));
        if (W >= 1920 && H >= 1080) return this;
        while (others.Any(o => o.X == X && o.Y == Y && o.W == W && o.H == H) && X + 80 < 1920 && Y + 80 < 1080) (X, Y) = (X + 40, Y + 40);
        return this;
    }

    public CanvasKind Kind { get => _kind; set => Set(ref _kind, value); }
    public string Name { get => _name; set => Set(ref _name, value); }
    public double X { get => _x; set => Set(ref _x, value); }
    public double Y { get => _y; set => Set(ref _y, value); }
    public double W { get => _w; set => Set(ref _w, Math.Max(8, value)); }
    public double H { get => _h; set => Set(ref _h, Math.Max(8, value)); }
    public double Rotation { get => _rotation; set => Set(ref _rotation, value); }
    /// <summary>For a media object: its picture is a mirror image. It comes on top of the flip that the media item has.</summary>
    [SkipUsual(Flip.None)] public Flip Flip { get => _flip; set => Set(ref _flip, value); }
    public double Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0, 1)); }
    /// <summary>Locked objects cannot be selected on the canvas or changed in the inspector, as in ProPresenter.</summary>
    public bool IsLocked { get => _locked; set => Set(ref _locked, value); }
    /// <summary>Hidden in the editor only. The screens still draw it.</summary>
    public bool IsHidden { get => _hidden; set => Set(ref _hidden, value); }
    /// <summary>The canvas of an editor shows it.</summary>
    internal bool IsOnCanvas => !IsHidden && Show != ShowRule.Never;

    public string Text
    {
        get => _text;
        set
        {
            var marks = TextMarks.After(_marks, _text, value);
            if (!Set(ref _text, value)) return;
            Marks = marks;
            if (Owner is not null && IsSlideText) Owner.Text = value;
        }
    }
    public string FontFamily { get => _font; set => Set(ref _font, value); }
    public double FontSize { get => _fontSize; set => Set(ref _fontSize, Math.Max(8, value)); }
    public bool Bold { get => _bold; set => Set(ref _bold, value); }
    public bool Italic { get => _italic; set => Set(ref _italic, value); }
    public TextAlign Align { get => _align; set => Set(ref _align, value); }
    /// <summary>Where the words sit in the box when they do not fill it.</summary>
    public TextVAlign VAlign { get => _valign; set => Set(ref _valign, value); }
    public Color TextColor { get => _textColor; set => Set(ref _textColor, value); }
    public TextCase Case { get => _case; set { if (Set(ref _case, value)) Raise(nameof(AllCaps)); } }
    /// <summary>Shorthand for Case == Upper, kept for the seed themes.</summary>
    [JsonIgnore] public bool AllCaps { get => _case == TextCase.Upper; set => Case = value ? TextCase.Upper : TextCase.AsTyped; }
    /// <summary>Shrink the words until they fit the box.</summary>
    public bool ScaleToFit { get => _fit; set => Set(ref _fit, value); }
    public bool Shadow { get => _shadow; set => Set(ref _shadow, value); }
    /// <summary>Shadow offset in output pixels for 96 px text; it grows and shrinks with the text size.</summary>
    public double ShadowDistance { get => _shadowDistance; set => Set(ref _shadowDistance, Math.Clamp(value, 0, 48)); }
    /// <summary>Shadow direction in degrees: 0 is right, 90 is down.</summary>
    public double ShadowAngle { get => _shadowAngle; set => Set(ref _shadowAngle, value); }
    public Color ShadowColor { get => _shadowColor; set => Set(ref _shadowColor, value); }
    double _shadowBlur, _spacing, _lines = 1;
    /// <summary>How soft the edge of the shadow is, in output pixels for 96 px text. 0 is a hard edge.</summary>
    [SkipUsual(0.0)] public double ShadowBlur { get => _shadowBlur; set => Set(ref _shadowBlur, Math.Clamp(value, 0, 96)); }
    /// <summary>More room between the letters, in output pixels; less when it is below 0.</summary>
    [SkipUsual(0.0)] public double LetterSpacing { get => _spacing; set => Set(ref _spacing, Math.Clamp(value, -20, 100)); }
    /// <summary>The height of a line, as a part of its usual height.</summary>
    [SkipUsual(1.0)] public double LineSpacing { get => _lines; set => Set(ref _lines, Math.Clamp(value, 0.5, 3)); }
    /// <summary>The empty space between the box and its words on each side, for words on a fill. Half of it is above and below them.</summary>
    [SkipUsual(0.0)] public double Inset { get; set => Set(ref field, Math.Clamp(value, 0, 400)); }
    /// <summary>The outline around the words of a text object, or the border of a shape. 0 is none.</summary>
    public double StrokeWidth { get => _stroke; set => Set(ref _stroke, Math.Clamp(value, 0, 24)); }
    public Color StrokeColor { get => _strokeColor; set => Set(ref _strokeColor, value); }

    /// <summary>The box fill. Transparent by default for text.</summary>
    public Color Fill { get => _fill; set => Set(ref _fill, value); }
    public double CornerRadius { get => _radius; set => Set(ref _radius, Math.Max(0, value)); }
    /// <summary>The media bin item that a media object shows, by name. ContentLinks keeps it right after a rename.</summary>
    public string MediaFile { get => _media; set => Set(ref _media, value); }

    string _shader = "", _code = "";
    ShaderValues _values = ShaderValues.None;
    /// <summary>The background of the library that a shader object shows, by name. ContentLinks keeps it right after a rename.</summary>
    [SkipEmpty] public string Shader { get => _shader; set => Set(ref _shader, value); }
    /// <summary>The HLSL that a shader object draws, in place of a background of the library; empty for none.</summary>
    [SkipEmpty] public string Code { get => _code; set => Set(ref _code, value); }
    /// <summary>What this object sets for the inputs of its shader.</summary>
    [SkipEmpty] public ShaderValues Values { get => _values; set => Set(ref _values, value ?? ShaderValues.None); }
    IReadOnlyList<FilterUse> _filters = [];
    /// <summary>The filters on this object, the first one first. A change is a new list.</summary>
    [SkipEmpty] public IReadOnlyList<FilterUse> Filters { get => _filters; set { if (_filters.SequenceEqual(value ?? [])) return; _filters = value?.ToArray() ?? []; Raise(nameof(Filters)); } }
    ShapeForm _form;
    int _points = 5;
    double _depth = 0.5;
    string _material = "";
    /// <summary>The form of a shape object. It fills the box of the object.</summary>
    [SkipEmpty] public ShapeForm Form { get => _form; set => Set(ref _form, value); }
    /// <summary>The corners of a polygon, the points of a star, or the petals of a flower.</summary>
    [SkipUsual(5)] public int Points { get => _points; set => Set(ref _points, Math.Clamp(value, 3, 24)); }
    /// <summary>From 0 to 1: how deep a star or a flower goes in, how thick a ring or a cross is, how far an arc goes, or how much a side leans.</summary>
    [SkipUsual(0.5)] public double Depth { get => _depth; set => Set(ref _depth, Math.Clamp(value, 0, 1)); }
    /// <summary>What a shape is made of, such as Glass: the name of a shader with the use Shape. Empty for a plain color. Its values are in Values.</summary>
    [SkipEmpty] public string Material { get => _material; set => Set(ref _material, value); }

    string _source = "", _showFor = "";
    ShowRule _show;
    /// <summary>What a Live object shows: "slide", "next", or "screen:" and the key of a screen.</summary>
    [SkipEmpty] public string Source { get => _source; set => Set(ref _source, value); }
    /// <summary>When the object is on the screens. An editor always shows it, but for Never.</summary>
    [SkipUsual(ShowRule.Always)] public ShowRule Show { get => _show; set => Set(ref _show, value); }
    /// <summary>The timer or the capture that Show is about, by name; empty for any of them. ContentLinks keeps it right after a rename.</summary>
    [SkipEmpty] public string ShowFor { get => _showFor; set => Set(ref _showFor, value); }

    string _key = "", _within = "";
    StackWay _stack;
    StackAlign _stackAlign;
    HoldTo _holdX, _holdY;
    internal const double UsualGap = 24;
    double _gap = UsualGap;
    /// <summary>For a group: what its objects have in Within. It is only for the objects of one list.</summary>
    [SkipEmpty] public string GroupKey { get => _key; set => Set(ref _key, value); }
    /// <summary>The key of the group that the object is in; empty for none.</summary>
    [SkipEmpty] public string Within { get => _within; set => Set(ref _within, value); }
    /// <summary>A group that stacks puts its objects in a row or a column, from its own X and Y.</summary>
    [SkipEmpty] public StackWay Stack { get => _stack; set => Set(ref _stack, value); }
    /// <summary>The space between the objects of a stack.</summary>
    [SkipUsual(UsualGap)] public double Gap { get => _gap; set => Set(ref _gap, Math.Clamp(value, -1000, 1000)); }
    [SkipEmpty] public StackAlign StackAlign { get => _stackAlign; set => Set(ref _stackAlign, value); }
    /// <summary>The side that the object keeps its distance to on a picture that is wider than a slide.</summary>
    [SkipEmpty] public HoldTo HoldX { get => _holdX; set => Set(ref _holdX, value); }
    /// <summary>The same for a picture that is higher than a slide: Start is the top.</summary>
    [SkipEmpty] public HoldTo HoldY { get => _holdY; set => Set(ref _holdY, value); }

    PictureBlend _blend;
    /// <summary>How the object mixes with what is below it.</summary>
    [SkipEmpty] public PictureBlend Blend { get => _blend; set => Set(ref _blend, value); }

    /// <summary>The slide whose words this object holds; null for other objects.</summary>
    [JsonIgnore] public Slide? Owner { get => _whole is null ? field : _whole.Owner; set; }
    /// <summary>True for the one text object that holds the slide's words.</summary>
    public bool IsSlideText { get => _whole?.IsSlideText ?? field; set; }

    /// <summary>The object came into a slide with a theme. The next theme takes it out again.</summary>
    [SkipUsual(false)] public bool FromTheme { get => _whole?.FromTheme ?? field; set; }

    public string Glyph => Kind switch { CanvasKind.Text => "\uE8D2", CanvasKind.Shape => "\uE739", CanvasKind.Shader => "\uE790", CanvasKind.Filter => "\uE71C", CanvasKind.Live => "\uE7F4", CanvasKind.Group => "\uECA5", _ => "\uEB9F" };

    /// <summary>A copy with no owner and no listeners.</summary>
    public CanvasObject Clone() => new CanvasObject
    {
        Kind = Kind, Name = Name, Text = Text, Marks = Marks, MediaFile = MediaFile, Shader = Shader, Code = Code, Values = Values,
        Form = Form, Points = Points, Depth = Depth, Material = Material, Source = Source, Show = Show, ShowFor = ShowFor,
        X = X, Y = Y, W = W, H = H, Rotation = Rotation, Flip = Flip, Opacity = Opacity, IsLocked = IsLocked, IsHidden = IsHidden, FromTheme = FromTheme, Versions = Versions,
        GroupKey = GroupKey, Within = Within, Stack = Stack, Gap = Gap, StackAlign = StackAlign, HoldX = HoldX, HoldY = HoldY,
    }.WithStyleOf(this);

    CanvasObject WithStyleOf(CanvasObject other) { CopyStyleFrom(other, false); return this; }

    /// <summary>Copies the text and box style (font, size, weight, alignment, colors, case, spacing, lists, fit, shadow, outline, fill, radius, filters, blend, and the names of the saved styles) and, if <paramref name="geometry"/>, X, Y, W and H and the versions for other screens. Never copies Text or Name.</summary>
    public void CopyStyleFrom(CanvasObject other, bool geometry)
    {
        FontFamily = other.FontFamily; FontSize = other.FontSize; Bold = other.Bold; Italic = other.Italic;
        Weight = other.Weight; FontWidth = other.FontWidth; Underline = other.Underline; Strike = other.Strike; List = other.List; ParagraphSpacing = other.ParagraphSpacing; Features = other.Features;
        Align = other.Align; VAlign = other.VAlign; TextColor = other.TextColor; Case = other.Case; ScaleToFit = other.ScaleToFit; TextFills = other.TextFills;
        Shadow = other.Shadow; ShadowDistance = other.ShadowDistance; ShadowAngle = other.ShadowAngle; ShadowColor = other.ShadowColor;
        ShadowBlur = other.ShadowBlur; LetterSpacing = other.LetterSpacing; LineSpacing = other.LineSpacing; Inset = other.Inset;
        StrokeWidth = other.StrokeWidth; StrokeColor = other.StrokeColor; Fill = other.Fill; CornerRadius = other.CornerRadius;
        Fills = other.Fills; StrokeFills = other.StrokeFills; StrokePlace = other.StrokePlace; StrokeDash = other.StrokeDash; StrokeGap = other.StrokeGap;
        Filters = other.Filters; Blend = other.Blend;
        foreach (var slot in SavedStyles.Slots) slot.Set(this, slot.Get(other));
        // A material belongs to a shape, so words that take the style of a shape do not get it, and a shader layer keeps its own values.
        if (Kind == CanvasKind.Shape && other.Kind == CanvasKind.Shape) { Material = other.Material; Values = other.Values; }
        if (!geometry) return;
        X = other.X; Y = other.Y; W = other.W; H = other.H;
        HoldX = other.HoldX; HoldY = other.HoldY; Within = other.Within;
        Versions = other.Versions;
    }

    string? _preview;
    /// <summary>Words that the Themes editor shows in place of Text, to try a style on a real slide. They are never stored.</summary>
    [JsonIgnore] public string? PreviewText { get => _preview; set => Set(ref _preview, value); }

    /// <summary>The words as the screen shows them, after Case.</summary>
    public string ShownText => ShowCase(PreviewText ?? Text);
    internal string ShowCase(string text) => Case switch
    {
        TextCase.Upper => text.ToUpperInvariant(),
        TextCase.Lower => text.ToLowerInvariant(),
        TextCase.Title => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant()),
        _ => text,
    };

    /// <summary>The size the screen draws: a slide's words also follow the item's text size (the Show page menu and the Slides editor set it).</summary>
    public double ShownSize => IsSlideText && Owner?.Item is { } item ? FontSize * item.TextScale : FontSize;

    // List rows and UI Automation read the name from ToString.
    public override string ToString() => Name;

    /// <summary>The words object of a slide. Text is set before Owner so that the first value does not write back.</summary>
    public static CanvasObject SlideText(Slide owner) => new()
    {
        Kind = CanvasKind.Text, Name = "Words", Text = owner.Text,
        X = 160, Y = 300, W = 1600, H = 480, FontSize = 96,
        Owner = owner, IsSlideText = true,
    };
}

/// <summary>A named order of a song's groups. Groups may repeat.</summary>
public sealed class SongArrangement : Observable
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    [Stored] public ObservableCollection<string> Order { get; } = [];
    // A ComboBox reads ToString() for its UI Automation value; the name is the useful one.
    public override string ToString() => Name;
}

/// <summary>
/// Edits to a song or presentation's slides. Every edit renumbers the item, rebuilds the live slide list (the live slide keeps
/// its place) and raises <see cref="ServiceItem.SlidesChanged"/>.
/// </summary>
public static partial class SongEdit
{
    /// <summary>The words as Reflow shows them: "[Group]" lines start a group, a blank line between slides.</summary>
    public static string ToReflow(ServiceItem item)
    {
        var lines = new List<string>();
        string? previous = null;
        foreach (var slide in item.Slides)
        {
            if (slide.Group != previous) { if (previous is not null) lines.Add(""); lines.Add($"[{slide.Group}]"); }
            else lines.Add("");
            lines.Add(slide.Text);
            previous = slide.Group;
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Rebuilds the slides from Reflow text. A "[Name]" line starts a group; a blank line starts a slide; other lines are words.
    /// Text before any group line goes in a group named "Verse 1" if the item has no group yet.
    /// Ensures: existing slides are reused in order, so their style, notes and media stay; a known group keeps its color and a new
    /// group takes the color of the library's group, or the next palette color; a new slide has the word style of the slide before it; empty slides are dropped.
    /// </summary>
    public static void ApplyReflow(ServiceItem item, string text)
    {
        var colors = item.Slides.GroupBy(s => s.Group).ToDictionary(g => g.Key, g => g.First().GroupColor);
        var parsed = ParseReflow(text, item.Slides.Count > 0 ? item.Slides[0].Group : "Verse 1");
        if (parsed.Count == 0) parsed.Add((item.Slides.Count > 0 ? item.Slides[0].Group : "Verse 1", ""));
        var old = item.Slides.ToList();
        var template = old.Count > 0 ? old[0] : null;
        var result = new List<Slide>();
        for (int i = 0; i < parsed.Count; i++)
        {
            var (group, words) = parsed[i];
            if (!colors.TryGetValue(group, out var color)) colors[group] = color = GroupCatalog.Find(group)?.Color ?? GroupPalette.Next(colors.Values);
            var slide = i < old.Count ? old[i] : NewSlide(item, template, group, color);
            if (i >= old.Count && old.Count > 0) ThemeCatalog.CopyLook(old[^1], slide);
            ThemeCatalog.Regroup(slide, group);
            slide.GroupColor = color;
            slide.Text = words;
            result.Add(slide);
        }
        item.Slides.Clear();
        item.Slides.AddRange(result);
        Finish(item);
    }

    /// <summary>
    /// Reads Reflow text into (group, words) pairs. Empty slides are dropped. With <paramref name="headings"/>, the text is a
    /// pasted song: a line such as "Verse 1", "Chorus:" or "(Bridge)" starts a group too. A heading with no words plays its group
    /// again, a verse with no number gets the next one, and a second chorus with other words is Chorus 2.
    /// </summary>
    internal static List<(string Group, string Text)> ParseReflow(string text, string defaultGroup, bool headings = false)
    {
        var result = new List<(string Group, string Text)>();
        var group = defaultGroup;
        var buffer = new List<string>();
        var known = new Dictionary<string, List<string>>();
        int start = 0;
        void Flush()
        {
            if (buffer.Count > 0) result.Add((group, string.Join("\n", buffer)));
            buffer.Clear();
        }
        void EndGroup()
        {
            Flush();
            if (!headings) return;
            var words = result.Skip(start).Select(r => r.Text).ToList();
            if (words.Count == 0 && known.TryGetValue(group, out var again)) result.AddRange(again.Select(w => (group, w)));
            else if (words.Count > 0 && !char.IsAsciiDigit(group[^1]))
            {
                var name = group;
                for (int n = 2; known.TryGetValue(name, out var other) && !other.SequenceEqual(words); n++) name = $"{group} {n}";
                for (int i = start; i < result.Count; i++) result[i] = (name, words[i - start]);
                known.TryAdd(name, words);
            }
            else if (words.Count > 0) known.TryAdd(group, words);
            start = result.Count;
        }
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.TrimEnd();
            if (headings && HeadingIn(line) is { } heading)
            {
                EndGroup();
                group = heading != "Verse" ? heading : $"Verse {known.Keys.Select(k => VerseNumber().Match(k)).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty().Max() + 1}";
            }
            else if (IsGroupLine(line)) { EndGroup(); group = line.Trim()[1..^1].Trim(); }
            else if (line.Trim().Length == 0) Flush();
            else buffer.Add(line);
        }
        EndGroup();
        return result;
    }

    // The words that lyrics use for a part of a song, with no hyphen and no space. One letter needs a number: "V1".
    static readonly Dictionary<string, string> Parts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["verse"] = "Verse", ["stanza"] = "Verse", ["chorus"] = "Chorus", ["refrain"] = "Refrain", ["prechorus"] = "Pre-Chorus", ["postchorus"] = "Post-Chorus", ["bridge"] = "Bridge", ["tag"] = "Tag",
        ["intro"] = "Intro", ["introduction"] = "Intro", ["outro"] = "Outro", ["ending"] = "Ending", ["interlude"] = "Interlude", ["instrumental"] = "Instrumental", ["coda"] = "Coda", ["vamp"] = "Vamp", ["hook"] = "Hook", ["turnaround"] = "Turnaround",
    };
    static readonly Dictionary<string, string> Letters = new(StringComparer.OrdinalIgnoreCase) { ["v"] = "Verse", ["c"] = "Chorus", ["b"] = "Bridge" };

    [GeneratedRegex(@"^Verse (\d{1,2})$")] private static partial Regex VerseNumber();
    [GeneratedRegex(@"\s*[(\[]?\s*\b(x\s*\d|\d\s*x)\s*[)\]]?$", RegexOptions.IgnoreCase)] private static partial Regex PlayedTwice();
    [GeneratedRegex(@"^(\p{L}[\p{L}\- ]*?)?\s*(\d{1,2})?$")] private static partial Regex PartAndNumber();

    /// <summary>
    /// The group that a line of pasted lyrics starts, or null when it is a line of words. A part of a song needs no sign; another
    /// group of the library needs a colon, because its name can also be sung.
    /// </summary>
    static string? HeadingIn(string line)
    {
        var t = line.Trim();
        bool square = IsGroupLine(t), round = t.Length > 2 && t[0] == '(' && t[^1] == ')';
        if (square || round) t = t[1..^1].Trim();
        var whole = t;
        // "[Chorus: Choir]" says who sings it.
        if (square && t.IndexOf(':') is > 0 and var colon) t = t[..colon];
        bool marked = square || t.EndsWith(':');
        t = PlayedTwice().Replace(t.TrimEnd(':').TrimEnd(), "").Trim();
        if (!square && !round && t.Length is 2 or 3 && t[^1] is '.' or ')' && t[..^1].All(char.IsAsciiDigit)) t = t[..^1]; // "2." is a verse of a hymn.
        if (PartAndNumber().Match(t) is { Success: true } m && t.Length > 0)
        {
            string word = m.Groups[1].Value.Replace("-", "").Replace(" ", ""), number = m.Groups[2].Value.TrimStart('0');
            var part = word.Length == 0 ? "Verse" : Parts.GetValueOrDefault(word) ?? (number.Length > 0 ? Letters.GetValueOrDefault(word) : null);
            if (part is not null && (word.Length > 0 || number.Length > 0)) return number.Length > 0 ? $"{part} {number}" : part;
        }
        if (marked && GroupCatalog.All.Find(g => g.Name.Equals(t, StringComparison.OrdinalIgnoreCase)) is { } group) return group.Name;
        return square ? whole : null;
    }

    /// <summary>
    /// A new song or presentation with the slides of a text; null when the text has no words. With <paramref name="headings"/>, one
    /// line above the first heading is the title and no slide, unless <paramref name="title"/> is another one. With no title, the
    /// item takes that line, or else <paramref name="file"/>, the name of the file with the text, or else its first line of words.
    /// </summary>
    public static ServiceItem? FromText(string title, ItemKind kind, string text, bool headings, string file = "")
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        var first = lines.Select((l, i) => (Text: l.Trim(), At: i)).Where(l => l.Text.Length > 0).Take(2).ToList();
        title = title.Trim();
        if (headings && first is [var top, var next] && HeadingIn(top.Text) is null && HeadingIn(next.Text) is not null && (title.Length == 0 || title.Equals(top.Text, StringComparison.OrdinalIgnoreCase)))
        {
            title = top.Text;
            lines.RemoveAt(top.At);
        }
        var words = ParseReflow(string.Join('\n', lines), kind == ItemKind.Song ? "Verse 1" : "Slide", headings);
        if (words.Count == 0) return null;
        if (title.Length == 0) title = file.Trim();
        if (title.Length == 0) title = words[0].Text.Split('\n')[0].Trim().TrimEnd(',', ';', '.', ':');
        if (title.Length > 60) title = title[..60].TrimEnd();
        return ThemeCatalog.DressNew(LiveState.Make(title, kind, Library.SectionName, "", [.. words], groupColors: kind == ItemKind.Song ? [.. words.Select(w => ColorFor(w.Group))] : null));
    }

    /// <summary>"Chorus 2" has the color of the chorus when the library does not have it.</summary>
    static Color ColorFor(string group) => (GroupCatalog.Find(group) ?? GroupCatalog.Find(GroupCatalog.Family(group)))?.Color ?? GroupPalette.Slate;

    static bool IsGroupLine(string line)
    {
        var t = line.Trim();
        return t.Length > 2 && t[0] == '[' && t[^1] == ']' && t[1..^1].Trim().Length > 0;
    }

    /// <summary>Splits a slide at a caret position in its words. Requires: 0 &lt; caret &lt; Text.Length. Returns the new slide.</summary>
    public static Slide Split(ServiceItem item, Slide slide, int caret)
    {
        var right = slide.Text[caret..].TrimStart();
        int from = slide.Text.Length - right.Length;
        var marks = TextMarks.Part(MarksOf(slide), slide.Text.Length, from, right.Length);
        slide.Text = slide.Text[..caret].TrimEnd();
        var added = CopyOf(item, slide, right, full: false);
        WordsOf(added).Marks = marks;
        item.Slides.Insert(item.Slides.IndexOf(slide) + 1, added);
        Finish(item);
        return added;
    }

    /// <summary>Joins a slide's words onto the slide before it and removes it. Requires: slide is not the first. Returns the slide kept.</summary>
    public static Slide MergeWithPrevious(ServiceItem item, Slide slide)
    {
        int index = item.Slides.IndexOf(slide);
        var previous = item.Slides[index - 1];
        string first = previous.Text.TrimEnd(), second = slide.Text.TrimStart(), all = first.Length > 0 && second.Length > 0 ? $"{first}\n{second}" : first + second;
        var marks = TextMarks.Clean(MarksOf(previous), first.Length).Concat(TextMarks.Later(MarksOf(slide), all.Length - slide.Text.Length)).ToList();
        previous.Text = all;
        WordsOf(previous).Marks = TextMarks.Clean(marks, all.Length);
        item.Slides.RemoveAt(index);
        Finish(item);
        return previous;
    }

    static CanvasObject WordsOf(Slide s) => s.Objects.First(o => o.IsSlideText);
    static IReadOnlyList<TextMark> MarksOf(Slide s) => WordsOf(s).Marks;

    public static Slide Duplicate(ServiceItem item, Slide slide)
    {
        var added = CopyOf(item, slide, slide.Text, full: true);
        item.Slides.Insert(item.Slides.IndexOf(slide) + 1, added);
        Finish(item);
        return added;
    }

    /// <summary>Inserts an empty slide after <paramref name="after"/> (or at the end), in the same group.</summary>
    public static Slide InsertAfter(ServiceItem item, Slide? after)
    {
        var reference = after ?? item.Slides.LastOrDefault();
        var added = reference is null ? NewSlide(item, null, "Verse 1", GroupCatalog.ColorOf("Verse 1")) : CopyOf(item, reference, "", full: false);
        int at = after is null ? item.Slides.Count : item.Slides.IndexOf(after) + 1;
        item.Slides.Insert(at, added);
        Finish(item);
        return added;
    }

    /// <summary>Requires: the item keeps at least one slide.</summary>
    public static void Remove(ServiceItem item, Slide slide)
    {
        if (item.Slides.Count <= 1 || !item.Slides.Remove(slide)) return;
        Finish(item);
    }

    /// <summary>Moves a slide by <paramref name="delta"/> places, clamped to the list.</summary>
    public static void Move(ServiceItem item, Slide slide, int delta)
    {
        int from = item.Slides.IndexOf(slide);
        if (from < 0) return;
        int to = Math.Clamp(from + delta, 0, item.Slides.Count - 1);
        if (to == from) return;
        item.Slides.RemoveAt(from);
        item.Slides.Insert(to, slide);
        Finish(item);
    }

    /// <summary>
    /// The most slides that a text can give one item. A service uses far fewer. With this many, the pages that show the item took
    /// at most about one second to open, and a file of 512 KB can have many times more.
    /// </summary>
    public const int MostSlides = 3000;

    /// <summary>The slides of an item, their order, words and groups, and the order of each arrangement, for undo.</summary>
    public sealed record Snapshot(IReadOnlyList<Slide> Slides, IReadOnlyList<(string Text, IReadOnlyList<TextMark>? Marks, string Group, Color GroupColor, string Label, bool Enabled)> State,
        IReadOnlyList<(SongArrangement Arrangement, IReadOnlyList<string> Order)> Orders)
    {
        /// <summary>The look of each slide, for a theme that matches by itself: a slide in another group has another look. Null for other presentations.</summary>
        internal IReadOnlyList<ThemeCatalog.SlideLook>? Looks { get; init; }
    }

    public static Snapshot Take(ServiceItem item) =>
        new(item.Slides.ToList(), item.Slides.Select(s => (s.Text, s.Marks, s.Group, s.GroupColor, s.SlideLabel, s.IsEnabled)).ToList(),
            item.Arrangements.Select(a => (a, (IReadOnlyList<string>)a.Order.ToList())).ToList()) { Looks = ThemeCatalog.Matches(item.Theme) ? item.Slides.Select(ThemeCatalog.LookOf).ToList() : null };

    /// <summary>Puts the item back as the snapshot had it: the same slide objects, in that order, with those words and groups.</summary>
    public static void Restore(ServiceItem item, Snapshot snapshot)
    {
        item.Slides.Clear();
        item.Slides.AddRange(snapshot.Slides);
        for (int i = 0; i < snapshot.Slides.Count; i++)
        {
            var (text, marks, group, color, label, enabled) = snapshot.State[i];
            var slide = snapshot.Slides[i];
            if (slide.Group != group && snapshot.Looks is { } looks) ThemeCatalog.Put(slide, looks[i]);
            slide.Text = text;
            if (marks is not null) WordsOf(slide).Marks = marks;
            slide.Group = group; slide.GroupColor = color; slide.SlideLabel = label; slide.IsEnabled = enabled;
        }
        foreach (var (arrangement, order) in snapshot.Orders)
        {
            if (arrangement.Order.SequenceEqual(order)) continue;
            arrangement.Order.Clear();
            foreach (var g in order) arrangement.Order.Add(g);
        }
        item.KnownGroups = Groups(item); // The orders above are complete, so no group here is new.
        Finish(item);
    }

    /// <summary>Moves a slide to a group; the item's color for the group is reused; a group that is new to it takes the library's color.</summary>
    public static void SetGroup(ServiceItem item, Slide slide, string group)
    {
        if (slide.Group == group) return;
        var color = GroupColor(item, group);
        ThemeCatalog.Regroup(slide, group);
        slide.GroupColor = color;
        Finish(item);
    }

    /// <summary>The group names of the item, in first-use order.</summary>
    public static IReadOnlyList<string> Groups(ServiceItem item) => item.Slides.Select(s => s.Group).Distinct().ToList();

    /// <summary>The color a group has in this item, else in the library, else the next free palette color.</summary>
    public static Color GroupColor(ServiceItem item, string group) =>
        item.Slides.FirstOrDefault(s => s.Group == group)?.GroupColor ?? GroupCatalog.Find(group)?.Color ?? GroupPalette.Next(item.Slides.Select(s => s.GroupColor));

    /// <summary>Slides that have a line longer than <paramref name="maxChars"/> or more than <paramref name="maxLines"/> lines.</summary>
    public static IReadOnlyList<Slide> TooLong(ServiceItem item, int maxChars, int maxLines) =>
        item.Slides.Where(s => LinesOf(s.Text) is var lines && (lines.Length > maxLines || lines.Any(l => l.Length > maxChars))).ToList();

    /// <summary>Breaks every line longer than <paramref name="maxChars"/> at the space nearest its middle. Returns the lines changed.</summary>
    public static int SplitLongLines(ServiceItem item, int maxChars)
    {
        int changed = 0;
        foreach (var slide in item.Slides)
        {
            var lines = LinesOf(slide.Text).SelectMany(l => l.Length > maxChars ? BreakLine(l) : new[] { l }).ToList();
            int count = lines.Count - LinesOf(slide.Text).Length;
            if (count == 0) continue;
            changed += count;
            slide.Text = string.Join("\n", lines);
        }
        if (changed > 0) Finish(item);
        return changed;
    }

    /// <summary>
    /// Creates the item's arrangements on first use. "Default" plays the slides as they were written, and a song's "Short"
    /// plays each group once.
    /// </summary>
    public static void EnsureArrangements(ServiceItem item)
    {
        if (item.Arrangements.Count == 0)
        {
            item.Arrangements.Add(Arrangement("Default", item.IsSong ? FoldRepeats(item) : Groups(item)));
            if (item.IsSong) item.Arrangements.Add(Arrangement("Short", Groups(item)));
        }
        if (item.Arrangement.Length == 0 || item.Arrangements.All(a => a.Name != item.Arrangement)) item.Arrangement = item.Arrangements[0].Name;
        item.KnownGroups ??= Groups(item);
    }

    /// <summary>The arrangement the show plays. Requires: EnsureArrangements ran for the item.</summary>
    public static SongArrangement PlayingArrangement(ServiceItem item) =>
        item.Arrangements.FirstOrDefault(a => a.Name == item.Arrangement) ?? item.Arrangements[0];

    /// <summary>
    /// The song's default arrangement: the one marked in the library, else the one named "Default", else the first one.
    /// Requires: EnsureArrangements ran for the item.
    /// </summary>
    public static SongArrangement DefaultArrangement(ServiceItem item) =>
        Library.IsOpened(item) ? PlayingArrangement(item)
            : item.MarkedArrangement!;

    /// <summary>
    /// The slides the show plays for an item, in order. A song follows its arrangement, so one slide can appear more than
    /// once; other items play their slides as written. Ensures: an arrangement with nothing to play gives every slide, so
    /// an item never disappears from the show.
    /// </summary>
    public static IReadOnlyList<Slide> Playing(ServiceItem item)
    {
        if (!item.IsSong) return item.Slides;
        EnsureArrangements(item);
        var slides = SlidesOf(item, PlayingArrangement(item));
        return slides.Count > 0 ? slides : item.Slides;
    }

    /// <summary>The slides an arrangement plays, in order (a group's slides each time the group appears).</summary>
    public static IReadOnlyList<Slide> SlidesOf(ServiceItem item, SongArrangement arrangement) =>
        arrangement.Order.SelectMany(name => item.Slides.Where(s => s.Group == name)).ToList();

    // Helpers

    /// <summary>Renumbers the slides, then tells the live list and the editors. Every edit ends here.</summary>
    internal static void Finish(ServiceItem item)
    {
        for (int i = 0; i < item.Slides.Count; i++) { item.Slides[i].Number = i + 1; item.Slides[i].Item = item; }
        if (item.KnownGroups is { } known && item.Arrangements.FirstOrDefault(a => a.Name == item.Arrangement) is { } playing) AddNewGroups(item, playing, known);
        item.KnownGroups = Groups(item);
        if (item.Kind == ItemKind.Presentation && item.Detail.EndsWith("slides", StringComparison.Ordinal)) item.Detail = $"{item.Slides.Count} slides";
        LiveState.Current.RebuildSlides();
        item.RaiseSlidesChanged();
    }

    /// <summary>
    /// Adds the groups that an edit just made (those not in <paramref name="known"/>) to an arrangement, each after the group
    /// before it in the slides. The arrangement the show plays gets them after every edit, so a new verse reaches the screens;
    /// Reflow also adds them to the arrangement it shows. An empty arrangement plays every slide, so it stays empty.
    /// </summary>
    public static void AddNewGroups(ServiceItem item, SongArrangement arrangement, IReadOnlyList<string> known)
    {
        if (arrangement.Order.Count == 0) return;
        var groups = Groups(item);
        for (int i = 0; i < groups.Count; i++)
        {
            if (known.Contains(groups[i]) || arrangement.Order.Contains(groups[i])) continue;
            int before = i == 0 ? -1 : arrangement.Order.ToList().LastIndexOf(groups[i - 1]);
            arrangement.Order.Insert(i == 0 ? 0 : before < 0 ? arrangement.Order.Count : before + 1, groups[i]);
        }
    }

    static string[] LinesOf(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    /// <summary>Two lines, cut at the space nearest the middle. A line with no space stays whole.</summary>
    static string[] BreakLine(string line)
    {
        int middle = line.Length / 2, best = -1;
        for (int i = 0; i < line.Length; i++)
            if (line[i] == ' ' && (best < 0 || Math.Abs(i - middle) < Math.Abs(best - middle))) best = i;
        if (best <= 0 || best >= line.Length - 1) return [line];
        return [line[..best].TrimEnd(), line[(best + 1)..].TrimStart()];
    }

    static Slide NewSlide(ServiceItem item, Slide? template, string group, Color color) => new()
    {
        Item = item, Group = group, GroupColor = color,
        BgA = template?.BgA ?? default, BgB = template?.BgB ?? default,
        IsTransparent = template?.IsTransparent ?? false, IsMedia = template?.IsMedia ?? false, Shader = template?.Shader ?? "", Transition = template?.Transition,
    };

    /// <summary>A new slide in the group and look of <paramref name="source"/>, with its object styles. A full copy keeps media, actions, notes and label.</summary>
    internal static Slide CopyOf(ServiceItem item, Slide source, string text, bool full)
    {
        var copy = NewSlide(item, source, source.Group, source.GroupColor);
        copy.Text = text;
        copy.Theme = source.Theme;
        foreach (var o in source.Objects)
        {
            if (o.IsSlideText)
            {
                WordsOf(copy).CopyStyleFrom(o, geometry: true);
                if (text == source.Text) WordsOf(copy).Marks = o.Marks;
            }
            else copy.Objects.Add(o.Clone());
        }
        if (!full) return copy;
        copy.Media = source.Media; copy.Seconds = source.Seconds; copy.Notes = source.Notes; copy.SlideLabel = source.SlideLabel; copy.IsEnabled = source.IsEnabled;
        foreach (var step in source.Actions.Steps) copy.Actions.InsertExisting(copy.Actions.Count, step.Copy());
        return copy;
    }

    /// <summary>An independent copy of an item for the same service: slides, actions, arrangements, theme and text size.</summary>
    public static ServiceItem CopyOf(ServiceItem source)
    {
        var item = new ServiceItem
        {
            Title = source.Title, Detail = source.Detail, Section = source.Section, Kind = source.Kind,
            Arrangement = source.Arrangement, Theme = source.Theme, Scripture = source.Scripture, TextScale = source.TextScale, Transition = source.Transition, Seconds = source.Seconds, Loops = source.Loops, Destination = source.Destination, OwnLayer = source.OwnLayer,
        };
        foreach (var slide in source.Slides)
        {
            var copy = CopyOf(item, slide, slide.Text, full: true);
            (copy.Number, copy.HotKey) = (slide.Number, slide.HotKey);
            item.Slides.Add(copy);
        }
        foreach (var a in source.Arrangements) item.Arrangements.Add(Arrangement(a.Name, a.Order));
        item.KnownGroups = Groups(item);
        return item;
    }

    static SongArrangement Arrangement(string name, IEnumerable<string> order)
    {
        var a = new SongArrangement { Name = name };
        foreach (var g in order) a.Order.Add(g);
        return a;
    }

    /// <summary>
    /// Returns the groups in the order the slides play them: Verse 1, Chorus, Verse 2, Chorus. A song written out in full
    /// repeats a group's slides, and those copies are removed here: the order plays the one group again, and an edit to it
    /// changes every repeat. A later run of a group with other words stays, and plays with the rest of its group.
    /// </summary>
    static List<string> FoldRepeats(ServiceItem item)
    {
        var order = new List<string>();
        var first = new Dictionary<string, List<string>>();
        var kept = new List<Slide>();
        for (int i = 0; i < item.Slides.Count;)
        {
            var group = item.Slides[i].Group;
            var run = item.Slides.Skip(i).TakeWhile(s => s.Group == group).ToList();
            i += run.Count;
            var words = run.Select(s => s.Text).ToList();
            bool repeat = first.TryGetValue(group, out var before) && before.SequenceEqual(words);
            if (before is null) first[group] = words;
            if (before is null || repeat) order.Add(group);
            if (!repeat) kept.AddRange(run);
        }
        item.Slides.Clear();
        item.Slides.AddRange(kept);
        for (int i = 0; i < kept.Count; i++) kept[i].Number = i + 1;
        return order;
    }
}

/// <summary>
/// Undo and redo for every edit of the app. Each step is a pair of actions; Do runs the redo action once.
/// Ensures: a new step clears the redo list; CanUndo and CanRedo raise change notifications.
/// </summary>
public sealed class UndoStack : Observable
{
    const int Limit = 100;
    readonly List<(string Name, Action Redo, Action Undo, object? By, object? About, DateTime Time)> _undo = [], _redo = [];
    // An undo action can change properties that the editors record again. This flag drops those records.
    bool _running;

    public static UndoStack Edit { get; } = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    /// <summary>The name of the step Undo would undo, for the tooltip.</summary>
    public string UndoName => _undo.Count > 0 ? _undo[^1].Name : "";
    public string RedoName => _redo.Count > 0 ? _redo[^1].Name : "";
    /// <summary>Who made the step that Undo would undo; null for the operator.</summary>
    public object? UndoBy => _undo.Count > 0 ? _undo[^1].By : null;
    /// <summary>The item that the step is about, for a page that undoes only its own steps; null when the step does not say.</summary>
    public object? UndoAbout => _undo.Count > 0 ? _undo[^1].About : null;
    public object? RedoAbout => _redo.Count > 0 ? _redo[^1].About : null;
    public DateTime UndoTime => _undo.Count > 0 ? _undo[^1].Time : default;
    /// <summary>When the last new step came, also when it was taken back since.</summary>
    public DateTime LastTime { get; private set; }

    /// <summary>Does a step. One that throws is not recorded.</summary>
    public void Do(string name, Action redo, Action undo, object? by = null, object? about = null)
    {
        bool nested = _running;
        Run(redo);
        if (!nested) Push(name, redo, undo, by, about);
    }

    /// <summary>Records a step that already happened (an edit typed in a field).</summary>
    public void Record(string name, Action redo, Action undo)
    {
        if (_running) return;
        Push(name, redo, undo);
    }

    /// <summary>Asks the editors for the changes that still wait for a pause of the user. Each one becomes a step now.</summary>
    public void Settle() { if (!_running) Settling?.Invoke(); }
    /// <summary>Raised before Undo and Redo. An editor that records its step later, such as for a slider, records it here.</summary>
    public event Action? Settling;

    public void Undo()
    {
        Settle();
        if (_undo.Count == 0 || _running) return;
        var step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(step);
        Run(step.Undo);
        ContentNames.Refresh(); // A step holds the names of its time.
        Notify();
    }

    public void Redo()
    {
        Settle();
        if (_redo.Count == 0 || _running) return;
        var step = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(step);
        Run(step.Redo);
        ContentNames.Refresh();
        Notify();
    }

    /// <summary>Forgets every step, because the content that they change is not open any more.</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        LastTime = DateTime.Now;
        Notify();
    }

    /// <summary>Raised after Do, Record, Undo or Redo, so pages redraw.</summary>
    public event Action? Changed;
    void RaiseChanged() => Changed?.Invoke();

    void Push(string name, Action redo, Action undo, object? by = null, object? about = null)
    {
        _undo.Add((name, redo, undo, by, about, LastTime = DateTime.Now));
        if (_undo.Count > Limit) _undo.RemoveAt(0);
        _redo.Clear();
        Notify();
    }

    void Run(Action action)
    {
        var was = _running;
        _running = true;
        try { action(); }
        finally { _running = was; }
    }

    void Notify()
    {
        Raise(nameof(CanUndo)); Raise(nameof(CanRedo)); Raise(nameof(UndoName)); Raise(nameof(RedoName));
        RaiseChanged();
    }
}
