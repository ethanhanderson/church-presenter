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
}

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
/// shader code, words, a media item or a shape, each with its filters, or a filter that changes all that is below it. A filter
/// and a transition have one text of code.
/// </summary>
public sealed class Shader : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public ShaderUse Use { get; init; }
    string _name = "", _note = "", _code = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Note { get => _note; set => Set(ref _note, value); }
    /// <summary>The HLSL of a filter or a transition. A background has its code in its layers.</summary>
    public string Code { get => _code; set => Set(ref _code, value); }
    /// <summary>The layers of a background, bottom first.</summary>
    [Stored] public ObservableCollection<CanvasObject> Layers { get; } = [];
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

/// <summary>A filter or a transition, from the app or from the library.</summary>
public sealed record Effect(string Name, ShaderUse Use, string Category, string Code, string Note = "")
{
    public IReadOnlyList<ShaderInput> Inputs => ShaderCode.InputsOf(Code);
}

/// <summary>
/// The shaders of the open library, and the filters and transitions that the app has. The ones of the app cannot change, so a show
/// never loses them; a copy of one in the library is the user's own.
/// </summary>
public static class ShaderCatalog
{
    /// <summary>The category of the filters and transitions in the library.</summary>
    public const string Mine = "My own";
    public static List<Shader> All { get; } = [];
    public static IEnumerable<Shader> Backgrounds => All.Where(s => s.Use == ShaderUse.Background);

    static readonly Lazy<Effect[]> Filters = new(() => Read("Filters.hlsl", ShaderUse.Filter));
    static readonly Lazy<Effect[]> Moves = new(() => Read("Transitions.hlsl", ShaderUse.Transition));
    static Effect[] Built(ShaderUse use) => use switch { ShaderUse.Filter => Filters.Value, ShaderUse.Transition => Moves.Value, _ => [] };

    /// <summary>The code of the transition that always works. Every thread can read it.</summary>
    public static string DissolveCode => Moves.Value.First(e => e.Name == Transition.DissolveName).Code;

    /// <summary>A background by its name, or null.</summary>
    public static Shader? Find(string name) => name.Length == 0 ? null : Backgrounds.FirstOrDefault(s => s.Name == name);

    /// <summary>The filters or the transitions, by name. The library comes with those of the app.</summary>
    public static IReadOnlyList<Effect> Effects(ShaderUse use) =>
        Built(use).Concat(All.Where(s => s.Use == use).Select(Of)).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    static Effect Of(Shader s) => new(s.Name, s.Use, Mine, s.Code, s.Note);
    public static Effect? FindEffect(ShaderUse use, string name) =>
        All.FirstOrDefault(s => s.Use == use && s.Name == name) is { } own ? Of(own) : Built(use).FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The names that a new shader of this use cannot have. A background is a media item, so it shares its names with those. Filters and transitions share theirs.</summary>
    public static IEnumerable<string> Taken(ShaderUse use, Shader? but = null) =>
        use == ShaderUse.Background
            ? All.Where(s => s.Id != but?.Id && s.Use == use).Select(s => s.Name).Concat(MediaBin.Items.Where(i => i.Id != but?.Id).Select(i => i.Name))
            : All.Where(s => s.Id != but?.Id && s.Use != ShaderUse.Background).Select(s => s.Name).Concat(Filters.Value.Concat(Moves.Value).Select(e => e.Name)).Append(Transition.CutName);

    /// <summary>The code that a shader layer draws: its own, or the one of the first code layer when it only names a background.</summary>
    public static string CodeOf(CanvasObject layer) => layer.Code.Length > 0 ? layer.Code : Find(layer.Shader)?.Layers.FirstOrDefault(l => l.Kind == CanvasKind.Shader && l.Code.Length > 0)?.Code ?? "";

    /// <summary>The inputs of a shader object: those of its own code, or those of the background that it names.</summary>
    public static IReadOnlyList<ShaderInput> InputsOf(CanvasObject o) => o.Code.Length > 0 ? ShaderCode.InputsOf(o.Code) : Find(o.Shader)?.Inputs ?? [];

    /// <summary>Whether the layers of a background lead back to itself, which would never end.</summary>
    public static bool IsLoop(string name, IEnumerable<CanvasObject> layers, int depth = 0) =>
        depth > 8 || layers.Any(l => l.Kind == CanvasKind.Shader && l.Code.Length == 0 && l.Shader.Length > 0 && (l.Shader == name || Find(l.Shader) is { } s && IsLoop(name, s.Layers, depth + 1)));

    /// <summary>The videos and pictures that these objects show, also inside the backgrounds that they name.</summary>
    public static IEnumerable<string> MediaIn(IEnumerable<CanvasObject> objects, int depth = 0) => depth > 8 ? [] : objects.SelectMany(o => o.Kind switch
    {
        CanvasKind.Media => new[] { o.MediaFile },
        CanvasKind.Shader when o.Code.Length == 0 && Find(o.Shader) is { } s => MediaIn(s.Layers, depth + 1),
        _ => Array.Empty<string>(),
    });

    /// <summary>Whether these layers show a timer, so they change each second.</summary>
    public static bool ShowsTimer(IEnumerable<CanvasObject> objects, int depth = 0) => depth <= 8 && objects.Any(o =>
        o.Kind == CanvasKind.Text && o.Text.Contains("{timer:", StringComparison.OrdinalIgnoreCase) || o.Kind == CanvasKind.Shader && o.Code.Length == 0 && Find(o.Shader) is { } s && ShowsTimer(s.Layers, depth + 1));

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

    /// <summary>The code that a new shader of this use starts with. It does something at once, so the user can see what each part is.</summary>
    public static string StarterCode(ShaderUse use) => use switch
    {
        ShaderUse.Filter => "input float Strength = 0.5 (0 to 1);\ninput color Tint = #3B82F6;\n\nfloat4 Draw(float2 uv)\n{\n    float4 c = Picture(uv);\n    float gray = Luma(c.rgb);\n    c.rgb = lerp(c.rgb, gray * Tint.rgb * 1.6, Strength);\n    return c;\n}",
        ShaderUse.Transition => "input float Softness = 0.2 (0.01 to 1);\n\nfloat4 Draw(float2 uv)\n{\n    float edge = Progress * (1 + Softness);\n    float t = smoothstep(edge, edge - Softness, uv.x);\n    return lerp(From(uv), To(uv), t);\n}",
        _ => "input float Speed = 0.3 (0 to 2);\ninput color Low = #0F172A;\ninput color High = #2563EB;\n\nfloat4 Draw(float2 uv)\n{\n    float2 p = float2(uv.x * Aspect, uv.y) * 2;\n    float n = Fbm(p + Time * Speed * 0.3);\n    return float4(lerp(Low.rgb, High.rgb, n), 1);\n}",
    };

    /// <summary>A new shader with a free name. It is not in the library yet.</summary>
    public static Shader Blank(ShaderUse use)
    {
        var s = new Shader { Use = use, Name = Library.FreeName(use switch { ShaderUse.Filter => "New filter", ShaderUse.Transition => "New transition", _ => "New shader" }, Taken(use)) };
        if (use == ShaderUse.Background) s.Layers.Add(CodeLayer("Clouds", StarterCode(use))); else s.Code = StarterCode(use);
        return s;
    }

    /// <summary>Puts a copy of a filter or a transition of the app in the library, where the user can change its code.</summary>
    public static Shader CopyOf(Effect e)
    {
        var s = new Shader { Use = e.Use, Name = Library.FreeName($"My {e.Name}", Taken(e.Use)), Note = e.Note, Code = e.Code };
        ContentLists.Add(e.Use == ShaderUse.Filter ? "Copy a filter" : "Copy a transition", s);
        return s;
    }

    /// <summary>The backgrounds that a new library starts with.</summary>
    public static List<Shader> Samples()
    {
        var code = Read("Backgrounds.hlsl", ShaderUse.Background).ToDictionary(e => e.Name);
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
