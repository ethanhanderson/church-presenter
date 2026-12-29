using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>What a shader is for. It never changes after the shader is made, because each use has its own list of names.</summary>
public enum ShaderUse
{
    /// <summary>A media item: a stack of layers that a slide, a layer or the media bin can show.</summary>
    Background,
    /// <summary>Changes the picture of one object, or of all that is below it.</summary>
    Filter,
    /// <summary>Brings a new picture in place of an old one.</summary>
    Transition,
    /// <summary>What a shape on a slide is made of, such as glass. It can show and bend what is behind the shape.</summary>
    Shape,
}

/// <summary>A code in a content item.</summary>
/// <param name="IsFull">It works on a picture with all lines of the output. Code that only makes light has 1080 lines at most, also behind words.</param>
public readonly record struct CodeUse(string Code, bool IsFull = false);

/// <summary>How a layer mixes with what is below it.</summary>
public enum PictureBlend { Normal, Add, Screen, Multiply, Overlay, SoftLight }

/// <summary>
/// The values that somebody set for the inputs of a shader, by name: a number, a color as #RRGGBB, true or false, or the word of a
/// choice. An input that is not here has the default of its code. It cannot change, so two objects can share it.
/// </summary>
[JsonConverter(typeof(Json))]
public sealed class ShaderValues : IEnumerable<KeyValuePair<string, string>>, IEquatable<ShaderValues>
{
    public static ShaderValues None { get; } = new();
    readonly SortedDictionary<string, string> _values;

    public ShaderValues(IEnumerable<KeyValuePair<string, string>>? values = null)
    {
        _values = new(StringComparer.Ordinal);
        foreach (var (name, value) in values ?? []) _values[name] = value;
    }

    public int Count => _values.Count;
    public string? this[string name] => _values.GetValueOrDefault(name);
    /// <summary>A copy with this value. Null takes the value away, so the input goes back to its default.</summary>
    public ShaderValues With(string name, string? value)
    {
        var next = new ShaderValues(_values);
        if (value is null) next._values.Remove(name); else next._values[name] = value;
        return next;
    }

    /// <summary>A copy in which each number that changes by itself is another one. The same object when nothing changes.</summary>
    public ShaderValues Mapped(Func<Follow, string> change)
    {
        ShaderValues? next = null;
        foreach (var (name, value) in _values)
            if (Follow.Of(value) is { } f && change(f) is var now && now != value) next = (next ?? this).With(name, now);
        return next ?? this;
    }
    /// <summary>With the largest number that each value gets to. For the speed: more rounds and more light take longer.</summary>
    internal ShaderValues Highest => Mapped(f => Math.Max(f.From, f.To).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
    /// <summary>A number goes somewhere from the moment that its slide goes live.</summary>
    internal bool FollowsLive => _values.Values.Any(v => Follow.Of(v) is { Source: FollowSource.Live });
    /// <summary>For a plan: when its slide went live.</summary>
    internal ShaderValues From(double? began) => began is null ? this : Mapped(f => f.Source == FollowSource.Live ? (f with { Began = began }).ToString() : f.ToString());

    public bool Equals(ShaderValues? other) => other is not null && _values.SequenceEqual(other._values);
    public override bool Equals(object? obj) => Equals(obj as ShaderValues);
    public override int GetHashCode() { var h = new HashCode(); foreach (var (n, v) in _values) { h.Add(n); h.Add(v); } return h.ToHashCode(); }
    public override string ToString() => string.Join(", ", _values.Select(p => $"{p.Key}={p.Value}"));
    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => _values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _values.GetEnumerator();

    /// <summary>An object with one property for each value. It also reads a number and true or false, because people write them so.</summary>
    sealed class Json : JsonConverter<ShaderValues>
    {
        public override ShaderValues Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var all = JsonElement.ParseValue(ref r);
            if (all.ValueKind != JsonValueKind.Object) throw new JsonException("Write the values as an object, such as {\"Speed\": 0.5}.");
            return new(all.EnumerateObject().Select(p => KeyValuePair.Create(p.Name, p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText())));
        }
        public override void Write(Utf8JsonWriter w, ShaderValues v, JsonSerializerOptions o)
        {
            w.WriteStartObject();
            foreach (var (name, value) in v) w.WriteString(name, value);
            w.WriteEndObject();
        }
    }
}

/// <summary>One filter on an object: its name in the catalog and the values that it has there. The first one in a list comes first.</summary>
public sealed record FilterUse(string Name, ShaderValues? Values = null, bool IsOn = true);

/// <summary>
/// A shader that the library keeps. A background is a stack of layers, and each layer is a <see cref="CanvasObject"/>, as on a slide:
/// shader code, words, a media item or a shape, each with its filters, or a filter that changes all that is below it. A filter, a
/// transition and a shape have one text of code. A filter with a list of filters in place of code is a preset.
/// </summary>
public sealed class Shader : Observable, IBinContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public ShaderUse Use { get; init; }
    string _name = "", _note = "", _code = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Note { get => _note; set => Set(ref _note, value); }
    /// <summary>The HLSL of a filter, a transition or a shape. A background has its code in its layers.</summary>
    public string Code { get => _code; set => Set(ref _code, value); }
    /// <summary>The layers of a background, bottom first.</summary>
    [Stored] public ObservableCollection<CanvasObject> Layers { get; } = [];
    IReadOnlyList<FilterUse> _filters = [];
    /// <summary>For a background, the filters over all its layers. For a filter, what a preset is made of; it then has no code.</summary>
    [SkipEmpty] public IReadOnlyList<FilterUse> Filters { get => _filters; set { if (_filters.SequenceEqual(value ?? [])) return; _filters = value?.ToArray() ?? []; Raise(nameof(Filters)); } }
    [JsonIgnore] public bool IsPreset => Use == ShaderUse.Filter && Code.Length == 0;
    /// <summary>The folder of the media bin that shows it.</summary>
    public Guid? FolderId { get; set => Set(ref field, value); }
    /// <summary>The transition that brings it on a media layer; null for the one of all media.</summary>
    public Transition? Transition { get; set => Set(ref field, value); }

    /// <summary>The inputs that a use of this background can change: those of its code layers. Two layers share an input of one name.</summary>
    [JsonIgnore] public IReadOnlyList<ShaderInput> Inputs => Use == ShaderUse.Background
        ? Layers.Where(l => l.Kind == CanvasKind.Shader).SelectMany(l => ShaderCode.InputsOf(ShaderCatalog.CodeOf(l)).Select(i => i with { Default = l.Values[i.Name] ?? i.Default })).DistinctBy(i => i.Name).ToArray()
        : ShaderCode.InputsOf(Code);

    public override string ToString() => Name;
}

/// <summary>One shader of the app, or one of the library that is not a background. Filters are what a preset is made of; other effects have code.</summary>
public sealed record Effect(string Name, ShaderUse Use, string Category, string Code, string Note = "")
{
    public IReadOnlyList<FilterUse> Filters { get; init; } = [];
    public bool IsPreset => Use == ShaderUse.Filter && Code.Length == 0;
    public IReadOnlyList<ShaderInput> Inputs => ShaderCode.InputsOf(Code);
}

/// <summary>
/// The shaders of the open library, and the backgrounds, filters, transitions and shapes that the app has. The ones of the app cannot change, so a show
/// never loses them; a copy of one in the library is the user's own.
/// </summary>
public static class ShaderCatalog
{
    /// <summary>The category of the effects in the library.</summary>
    public const string Mine = "My own";
    /// <summary>The category of the lists of filters in the library.</summary>
    public const string Presets = "Presets";
    /// <summary>The category of <see cref="PlainShape"/>.</summary>
    public const string Plain = "Plain";
    public static List<Shader> All { get; } = [];
    public static IEnumerable<Shader> Backgrounds => All.Where(s => s.Use == ShaderUse.Background);

    static readonly Lazy<Effect[]> Filters = new(() => Read("Filters.hlsl", ShaderUse.Filter));
    static readonly Lazy<Effect[]> Moves = new(() => Read("Transitions.hlsl", ShaderUse.Transition));
    static readonly Lazy<Effect[]> Scenes = new(() => Read("Backgrounds.hlsl", ShaderUse.Background));
    static readonly Lazy<Effect[]> Materials = new(() => Read("Shapes.hlsl", ShaderUse.Shape));
    static readonly Lazy<HashSet<string>> Codes = new(() => [.. Enum.GetValues<ShaderUse>().SelectMany(Built).Select(e => e.Code)]);
    static Effect[] Built(ShaderUse use) => use switch { ShaderUse.Filter => Filters.Value, ShaderUse.Transition => Moves.Value, ShaderUse.Shape => Materials.Value, _ => Scenes.Value };

    /// <summary>One color with a line around it, for a form that Windows does not draw. It stands for a shape without a material.</summary>
    public static Effect PlainShape { get; } = new("Color", ShaderUse.Shape, Plain, """
        input color Fill = #FFFFFF;
        input color Line = #000000;
        input float Width = 0 (0 to 24);
        input float Out = 0 (0 to 1);
        float4 Draw(float2 uv)
        {
            float d = Shape(uv).x, line_ = Width > 0 ? Cover(d - Width * Out) - Cover(d + Width * (1 - Out)) : 0;
            float4 fill = float4(Fill.rgb * Fill.a, Fill.a) * Cover(d + max(Width * (1 - Out) - 1, 0)), edge = float4(Line.rgb * Line.a, Line.a) * line_;
            return Over(edge, fill);
        }
        """, "One color, with a line around it");

    /// <summary>Whether this is code of the app. It stays compiled after its first use. Every thread can ask.</summary>
    public static bool IsKept(string code) => code == PlainShape.Code || Codes.Value.Contains(code);

    /// <summary>The codes of the library that this shader draws with: its own, those of its layers, and those of its filters.</summary>
    public static IEnumerable<CodeUse> CodesOf(Shader s) => (s.Code.Length > 0 ? [new(s.Code, true)] : Array.Empty<CodeUse>()).Concat(CodesOfLayers(s)).Distinct();
    public static IEnumerable<CodeUse> CodesOf(Effect e) => e.IsPreset ? CodesOf(e.Filters) : new CodeUse[] { new(e.Code, e.Use != ShaderUse.Background) };
    public static IEnumerable<CodeUse> CodesOf(IEnumerable<FilterUse> filters, bool full = true) => Expand(filters).Select(f => new CodeUse(f.Filter.Code, full));

    /// <summary>The codes of the objects of a slide. They make one picture only when one of them works on what is below it.</summary>
    /// <param name="behind">The slide has a background shader below its objects.</param>
    public static IEnumerable<CodeUse> CodesOf(IReadOnlyCollection<CanvasObject> objects, bool behind = false)
    {
        // Some screens can have another version of an object.
        if (objects.Any(o => o.Versions.Count > 0)) objects = objects.SelectMany(o => o.Everywhere()).ToList();
        return CodesOf(objects, objects.Any(NeedsBelow) && (behind || objects.Any(HasEdges)), 0);
    }

    /// <summary>The codes of the layers and the filters of a background, which always make one picture. A preset has only filters.</summary>
    static IEnumerable<CodeUse> CodesOfLayers(Shader s, int depth = 0)
    {
        bool full = s.Layers.Count == 0 || s.Layers.Any(HasEdges);
        return CodesOf(s.Layers, full, depth).Concat(CodesOf(s.Filters, full));
    }

    static IEnumerable<CodeUse> CodesOf(IEnumerable<CanvasObject> objects, bool full, int depth) => depth > 8 ? Array.Empty<CodeUse>() : objects.SelectMany(o => (o.Kind switch
    {
        CanvasKind.Shader when o.Code.Length > 0 => new CodeUse[] { new(o.Code, full && IsCode(o) && ReadsBelow(o.Code)) },
        CanvasKind.Shader when Find(o.Shader) is { } s => CodesOfLayers(s, depth + 1),
        CanvasKind.Shape when MaterialOf(o) is { } m => new CodeUse[] { new(m.Code, true) },
        _ => Array.Empty<CodeUse>(),
    }).Concat(PaintsOf(o).SelectMany(f => CodesOf(f, depth))).Concat(CodesOf(o.Filters, full || o.Kind != CanvasKind.Filter)));

    /// <summary>The codes that draw one fill.</summary>
    internal static IEnumerable<CodeUse> CodesOf(FillUse f, int depth = 0) => f.Kind switch
    {
        FillKind.Shader when Find(f.Name) is { } s => CodesOfLayers(s, depth + 1),
        FillKind.Shader when FindEffect(ShaderUse.Background, f.Name) is { } e => new CodeUse[] { new(e.Code) },
        FillKind.Material when FindEffect(ShaderUse.Shape, f.Name) is { } m => new CodeUse[] { new(m.Code, true) },
        _ => Array.Empty<CodeUse>(),
    };

    /// <summary>The fills in the lists of an object that are on.</summary>
    static IEnumerable<FillUse> PaintsOf(CanvasObject o) => o.Fills.Concat(o.TextFills).Concat(o.StrokeFills).Where(f => f.IsOn);

    // ---- How objects make one picture. The plan and the marks of the speed use the same rules. ----

    /// <summary>Whether an object works on what is below it, or mixes with it. Then all objects make one picture.</summary>
    public static bool NeedsBelow(CanvasObject o) => o.Kind == CanvasKind.Filter || o.Blend != PictureBlend.Normal || ReadsBelow(o.Code) || MaterialOf(o) is not null || o.Fills.Any(f => f is { Kind: FillKind.Material, IsOn: true });
    public static bool ReadsBelow(string code) => code.Contains("Picture", StringComparison.Ordinal) || code.Contains("Soft", StringComparison.Ordinal);

    /// <summary>What a shape is made of, or null for a shape with a plain color and for other objects.</summary>
    public static Effect? MaterialOf(CanvasObject o) => o is { Kind: CanvasKind.Shape, Material.Length: > 0 } ? FindEffect(ShaderUse.Shape, o.Material) : null;
    public static bool HasFilters(CanvasObject o) => o.Filters.Count > 0 && Expand(o.Filters).Any();

    /// <summary>Whether an object in such a picture is only code, which draws straight on it.</summary>
    public static bool IsCode(CanvasObject o) => o is { Kind: CanvasKind.Shader, Code.Length: > 0, Rotation: 0, CornerRadius: 0, HasPaint: false } && !HasFilters(o);

    /// <summary>Whether an object can have words or edges, such as media, text or a shape. Then the picture has the full size of the output.</summary>
    static bool HasEdges(CanvasObject o) => o.Kind is not (CanvasKind.Filter or CanvasKind.Group) && !IsCode(o);

    /// <summary>The name of the shader in the library that has this code, or empty.</summary>
    public static string NameOf(string code) => All.Find(s => s.Code == code || s.Layers.Any(l => l.Code == code))?.Name ?? "";

    /// <summary>The code of the transition that always works. Every thread can read it.</summary>
    public static string DissolveCode => Moves.Value.First(e => e.Name == Transition.DissolveName).Code;

    /// <summary>A background by its name, or null.</summary>
    public static Shader? Find(string name) => name.Length == 0 ? null : Backgrounds.FirstOrDefault(s => s.Name == name);

    /// <summary>The effects of one use, by name. Those of the library come with those of the app. A background of the library is a media item, so it is not here.</summary>
    public static IReadOnlyList<Effect> Effects(ShaderUse use) =>
        Built(use).Concat(use == ShaderUse.Background ? [] : All.Where(s => s.Use == use).Select(Of)).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    static Effect Of(Shader s) => new(s.Name, s.Use, s.IsPreset ? Presets : Mine, s.Code, s.Note) { Filters = s.Filters };
    public static Effect? FindEffect(ShaderUse use, string name) =>
        use != ShaderUse.Background && All.FirstOrDefault(s => s.Use == use && s.Name == name) is { } own ? Of(own) : Built(use).FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The filters of a list as the graphics card runs them: without the ones that are off or gone, and with the filters of a preset in its place.</summary>
    public static IEnumerable<(Effect Filter, ShaderValues Values)> Expand(IEnumerable<FilterUse> uses, int depth = 0) => depth > 4 ? [] : uses.Where(f => f.IsOn).SelectMany(f =>
        FindEffect(ShaderUse.Filter, f.Name) is not { } e ? [] : e.IsPreset ? Expand(e.Filters, depth + 1) : new[] { (e, f.Values ?? ShaderValues.None) });

    /// <summary>Whether the filters of a preset lead back to it, which would never end.</summary>
    public static bool IsLoop(string preset, IEnumerable<FilterUse> filters, int depth = 0) =>
        depth > 4 || filters.Any(f => f.Name == preset || FindEffect(ShaderUse.Filter, f.Name) is { IsPreset: true } e && IsLoop(preset, e.Filters, depth + 1));

    /// <summary>The names that a new shader of this use cannot have. A background is a media item, so it shares its names with those. The others share theirs.</summary>
    public static IEnumerable<string> Taken(ShaderUse use, Shader? but = null) =>
        use == ShaderUse.Background
            ? All.Where(s => s.Id != but?.Id && s.Use == use).Select(s => s.Name).Concat(MediaBin.Items.Where(i => i.Id != but?.Id).Select(i => i.Name))
            : All.Where(s => s.Id != but?.Id && s.Use != ShaderUse.Background).Select(s => s.Name).Concat(Filters.Value.Concat(Moves.Value).Concat(Materials.Value).Select(e => e.Name)).Append(Transition.CutName);

    /// <summary>The code that a shader layer draws: its own, or the one of the first code layer when it only names a background.</summary>
    public static string CodeOf(CanvasObject layer) => layer.Code.Length > 0 ? layer.Code : Find(layer.Shader)?.Layers.FirstOrDefault(l => l.Kind == CanvasKind.Shader && l.Code.Length > 0)?.Code ?? "";

    /// <summary>The inputs of a shader object: those of its own code, or those of the background that it names.</summary>
    public static IReadOnlyList<ShaderInput> InputsOf(CanvasObject o) => o.Code.Length > 0 ? ShaderCode.InputsOf(o.Code) : Find(o.Shader)?.Inputs ?? [];

    /// <summary>Whether the layers of a background lead back to itself, which would never end.</summary>
    public static bool IsLoop(string name, IEnumerable<CanvasObject> layers, int depth = 0)
    {
        return depth > 8 || layers.Any(l => l.Kind == CanvasKind.Shader && l.Code.Length == 0 && l.Shader.Length > 0 && Leads(l.Shader) || PaintsOf(l).Any(f => f.Kind == FillKind.Shader && Leads(f.Name)));
        bool Leads(string to) => to == name || Find(to) is { } s && IsLoop(name, s.Layers, depth + 1);
    }

    /// <summary>The videos and pictures that these objects show, also inside the backgrounds that they name.</summary>
    public static IEnumerable<string> MediaIn(IEnumerable<CanvasObject> objects, int depth = 0) => depth > 8 ? [] : objects.SelectMany(o => o.Everywhere()).SelectMany(o => (o.Kind switch
    {
        CanvasKind.Media => new[] { o.MediaFile },
        CanvasKind.Shader when o.Code.Length == 0 && Find(o.Shader) is { } s => MediaIn(s.Layers, depth + 1),
        _ => Array.Empty<string>(),
    }).Concat(PaintsOf(o).SelectMany(f => f.Kind == FillKind.Picture ? new[] { f.Name } : f.Kind == FillKind.Shader && Find(f.Name) is { } s ? MediaIn(s.Layers, depth + 1) : Array.Empty<string>())));

    /// <summary>Whether these layers show the time, a timer or a recording, so they change each second. A screen in an object can have one.</summary>
    public static bool ShowsTimer(IEnumerable<CanvasObject> objects, int depth = 0) => depth <= 8 && objects.SelectMany(o => o.Everywhere()).Any(o =>
        o.Show is ShowRule.TimerRuns or ShowRule.Captures || o.Kind == CanvasKind.Live && LiveParts.ScreenOf(o.Source) is not null || o.Kind == CanvasKind.Text && LiveParts.Ticks(o.Text) || o.Kind == CanvasKind.Shader && o.Code.Length == 0 && Find(o.Shader) is { } s && ShowsTimer(s.Layers, depth + 1)
        || PaintsOf(o).Any(f => f.Kind == FillKind.Shader && Find(f.Name) is { } fill && ShowsTimer(fill.Layers, depth + 1)));

    // ---- The files of the app ----

    /// <summary>Each part of a file starts with a line "//# Name | Category | note".</summary>
    static Effect[] Read(string file, ShaderUse use) =>
        [.. File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "Shaders", file)).Replace("\r\n", "\n").Split("\n//# ").Skip(1).Select(part =>
        {
            int line = part.IndexOf('\n');
            var head = part[..line].Split('|', StringSplitOptions.TrimEntries);
            return new Effect(head[0], use, head[1], part[(line + 1)..].Trim(), head.ElementAtOrDefault(2) ?? "");
        })];

    static CanvasObject Full(CanvasKind kind, string name) => new() { Kind = kind, Name = name, X = 0, Y = 0, W = 1920, H = 1080 };
    /// <summary>A new layer that draws with code, over the whole picture.</summary>
    public static CanvasObject CodeLayer(string name, string code) { var o = Full(CanvasKind.Shader, name); o.Code = code; return o; }
    public static CanvasObject FilterLayer(string filter) { var o = Full(CanvasKind.Filter, filter); o.Filters = new FilterUse[] { new(filter) }; return o; }

    /// <summary>A new shape in the middle of the slide: a box with a color, or one of this material.</summary>
    public static CanvasObject ShapeOf(Effect material)
    {
        var o = new CanvasObject { Kind = CanvasKind.Shape, Name = "Shape", X = 720, Y = 380, W = 480, H = 320, CornerRadius = 24, Fill = Color.FromArgb(255, 59, 130, 246) };
        if (material == PlainShape) return o;
        // Glass on a small box shows little of what is behind it.
        (o.Name, o.Material, o.X, o.Y, o.W, o.H, o.CornerRadius) = (material.Name, material.Name, 560, 290, 800, 500, 60);
        return o;
    }

    /// <summary>The code that a new shader of this use starts with. It does something at once, so the user can see what each part is.</summary>
    public static string StarterCode(ShaderUse use) => use switch
    {
        ShaderUse.Filter => "input float Strength = 0.5 (0 to 1);\ninput color Tint = #3B82F6;\n\nfloat4 Draw(float2 uv)\n{\n    float4 c = Picture(uv);\n    float gray = Luma(c.rgb);\n    c.rgb = lerp(c.rgb, gray * Tint.rgb * 1.6, Strength);\n    return c;\n}",
        ShaderUse.Transition => "input float Softness = 0.2 (0.01 to 1);\n\nfloat4 Draw(float2 uv)\n{\n    float edge = Progress * (1 + Softness);\n    float t = smoothstep(edge, edge - Softness, uv.x);\n    return lerp(From(uv), To(uv), t);\n}",
        ShaderUse.Shape => "input color Tint = #3B82F6;\ninput float Bend = 30 (0 to 200);\ninput float Blur = 12 (0 to 100);\n\nfloat4 Draw(float2 uv)\n{\n    float3 edge = Shape(uv);\n    float rim = saturate(1 + edge.x / 60);\n    float3 c = Soft(uv - edge.yz * rim * rim * Bend * Unit, Blur).rgb;\n    c = lerp(c, Tint.rgb, 0.2) + rim * rim * 0.25;\n    return float4(c, 1) * Cover(edge.x);\n}",
        _ => "input float Speed = 0.3 (0 to 2);\ninput color Low = #0F172A;\ninput color High = #2563EB;\n\nfloat4 Draw(float2 uv)\n{\n    float2 p = float2(uv.x * Aspect, uv.y) * 2;\n    float n = Fbm(p + Time * Speed * 0.3);\n    return float4(lerp(Low.rgb, High.rgb, n), 1);\n}",
    };

    /// <summary>A new shader with a free name. It is not in the library yet.</summary>
    public static Shader Blank(ShaderUse use)
    {
        var s = new Shader { Use = use, Name = Library.FreeName(use switch { ShaderUse.Filter => "New filter", ShaderUse.Transition => "New transition", ShaderUse.Shape => "New shape", _ => "New shader" }, Taken(use)) };
        if (use == ShaderUse.Background) s.Layers.Add(CodeLayer("Clouds", StarterCode(use))); else s.Code = StarterCode(use);
        return s;
    }

    /// <summary>
    /// A background of the library that shows a background of the app. Ensures: the same one again when the library has it with its
    /// first values, so a user who tries many slides does not fill the media bin with copies.
    /// </summary>
    public static Shader InLibrary(Effect background)
    {
        if (Backgrounds.FirstOrDefault(b => b.Name.StartsWith(background.Name, StringComparison.Ordinal) && b.Filters.Count == 0 && b.Layers is [{ Kind: CanvasKind.Shader, Filters.Count: 0, Values.Count: 0, Opacity: 1, X: 0, Y: 0, W: 1920, H: 1080 } only] && only.Code == background.Code) is { } known) return known;
        var s = Made(background);
        ContentLists.Add($"Add {s.Name}", s);
        return s;
    }

    /// <summary>A new background with the code of one of the app. It is not in the library yet.</summary>
    public static Shader Made(Effect background)
    {
        var s = new Shader { Name = Library.FreeName(background.Name, Taken(ShaderUse.Background)), Note = background.Note };
        s.Layers.Add(CodeLayer(background.Name, background.Code));
        return s;
    }

    /// <summary>A new preset with these filters. It is not in the library yet.</summary>
    public static Shader Preset(string name, IEnumerable<FilterUse> filters) =>
        new() { Use = ShaderUse.Filter, Name = Library.FreeName(name, Taken(ShaderUse.Filter)), Filters = filters.ToArray() };

    /// <summary>Puts a copy of a filter, a transition or a shape of the app in the library, where the user can change its code.</summary>
    public static Shader CopyOf(Effect e)
    {
        var s = new Shader { Use = e.Use, Name = Library.FreeName($"My {e.Name}", Taken(e.Use)), Note = e.Note, Code = e.Code, Filters = e.Filters };
        ContentLists.Add($"Copy {e.Name}", s);
        return s;
    }

    /// <summary>The backgrounds that a new library starts with.</summary>
    public static List<Shader> Samples()
    {
        var code = Scenes.Value.ToDictionary(e => e.Name);
        Shader Make(string name, string note, params CanvasObject[] layers)
        {
            var s = new Shader { Name = name, Note = note };
            foreach (var l in layers) s.Layers.Add(l);
            return s;
        }
        CanvasObject Part(string name) => CodeLayer(name, code[name].Code);
        var glow = Part("Bokeh"); (glow.Blend, glow.Opacity) = (PictureBlend.Screen, 0.7);
        var words = Full(CanvasKind.Text, "Live words");
        (words.Text, words.FontSize, words.Opacity, words.Shadow, words.X, words.W) = ("{words}", 220, 0.22, false, -160, 2240);
        words.Filters = new FilterUse[] { new("Blur", ShaderValues.None.With("Radius", "14")), new("Wave") };
        return
        [
            Make("Aurora", code["Aurora"].Note, Part("Aurora")),
            Make("Light rays", code["Light rays"].Note, Part("Light rays")),
            Make("Bokeh", code["Bokeh"].Note, Part("Bokeh")),
            Make("Waves", code["Waves"].Note, Part("Waves")),
            Make("Aurora with words", "The live words drift behind the slide, in front of the aurora", Part("Aurora"), glow, words, FilterLayer("Vignette")),
        ];
    }
}
