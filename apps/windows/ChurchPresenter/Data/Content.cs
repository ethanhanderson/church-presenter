using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>A content item that the library stores: a presentation, a theme, a macro and so on. The id never changes; the name can.</summary>
public interface IContent
{
    Guid Id { get; }
    string Name { get; set; }
}

/// <summary>Marks a list that content keeps and stores. A list has no setter, so the reader fills the one that is there.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class StoredAttribute : Attribute;

/// <summary>Marks a value that is stored only when there is something in it. Content from before the value then stays as it was saved.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SkipEmptyAttribute : Attribute;

/// <summary>The content does not store this value, because it is the one that everybody has.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SkipUsualAttribute(object value) : Attribute { public object Value => value; }

/// <summary>
/// How content is stored as JSON. The model classes are the format: each property with a public setter is stored, and each
/// list marked [Stored]; [JsonIgnore] marks live state. To rename a stored property, give it [JsonPropertyName] with the old
/// name, or content that is already saved loses it.
/// </summary>
public static class ContentJson
{
    static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // A number box can give NaN. Without this, one such value would stop every later save of that item.
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(), new ColorText(), new ThicknessText(), new PassageText() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { KeepStored } },
    };

    /// <summary>
    /// For content that comes from outside the app. A property that the format does not have is an error and not a silent loss,
    /// and the case of the names is free.
    /// </summary>
    static readonly JsonSerializerOptions Strict = new(Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, PropertyNameCaseInsensitive = true, AllowDuplicateProperties = false,
        AllowOutOfOrderMetadataProperties = true, NumberHandling = JsonNumberHandling.Strict, RespectNullableAnnotations = true,
    };

    /// <summary>More than any size, time or volume in the app. A picture with such a number cannot be drawn.</summary>
    const double MostNumber = 1e9;

    /// <summary>Refuses what the types cannot say: an empty place in a list, and a number without meaning.</summary>
    static void CheckValues(JsonNode? node, string path)
    {
        if (node is JsonObject o) foreach (var (name, value) in o) { if (value is not null) CheckValues(value, $"{path}.{name}"); }
        else if (node is JsonArray list)
            for (int i = 0; i < list.Count; i++)
                if (list[i] is { } item) CheckValues(item, $"{path}[{i}]"); else throw new JsonException("a list cannot have an empty place.", $"{path}[{i}]", null, null);
        else if (node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && !(v.TryGetValue<double>(out var n) && Math.Abs(n) <= MostNumber || v.TryGetValue<int>(out _) || v.TryGetValue<long>(out var l) && Math.Abs(l) <= MostNumber))
            throw new JsonException("this number is too large.", path, null, null);
    }

    static void KeepStored(JsonTypeInfo type)
    {
        for (int i = type.Properties.Count - 1; i >= 0; i--)
        {
            var p = type.Properties[i];
            if (p.AttributeProvider?.IsDefined(typeof(SkipEmptyAttribute), true) == true) p.ShouldSerialize = (_, v) => v is not (null or "" or PictureBlend.Normal or ShapeForm.Box or ShaderValues { Count: 0 } or ObjectVersions { Count: 0 } or System.Collections.ICollection { Count: 0 });
            if (p.AttributeProvider?.GetCustomAttributes(typeof(SkipUsualAttribute), true) is [SkipUsualAttribute usual, ..]) p.ShouldSerialize = (_, v) => !usual.Value.Equals(v);
            if (p.AttributeProvider?.IsDefined(typeof(StoredAttribute), true) == true) p.ObjectCreationHandling = JsonObjectCreationHandling.Populate;
            // A record's constructor sets its properties, so those have an init setter and stay.
            else if (p.Set is null) type.Properties.RemoveAt(i);
        }
    }

    public static string Write(object value) => JsonSerializer.Serialize(value, value.GetType(), Options);
    public static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value, value.GetType(), Options);
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("The content is empty.");
    /// <summary>Reads content that a person or an agent wrote. Throws a JsonException with the path of what is wrong.</summary>
    public static object ReadStrict(JsonNode json, Type type)
    {
        CheckValues(json, "$");
        return json.Deserialize(type, Strict) ?? throw new JsonException("The content is empty.");
    }
    /// <summary>What is stored of a type.</summary>
    public static JsonTypeInfo Info(Type type) => Options.GetTypeInfo(type);

    /// <summary>The JSON schema of a type, with the text formats of colors, margins and passages.</summary>
    public static JsonNode Schema(Type type) => JsonSchemaExporter.GetJsonSchemaAsNode(Strict, type, new()
    {
        TreatNullObliviousAsNonNullable = true,
        TransformSchemaNode = (at, schema) =>
            at.TypeInfo.Type == typeof(Color) || at.TypeInfo.Type == typeof(Color?) ? Text("A color: #RRGGBB, or #AARRGGBB with an alpha")
            : at.TypeInfo.Type == typeof(Thickness) ? Text("Margins: left,top,right,bottom")
            : at.TypeInfo.Type == typeof(ObjectVersions) ? new JsonObject { ["type"] = "object", ["description"] = $"How the object looks on the screens of a layer set, by the name of the set: only the values that differ, such as {{\"Lower third\": {{\"FontSize\": 56}}}}. A version can have {string.Join(", ", ObjectVersions.Parts.Keys)}" }
            : at.TypeInfo.Type == typeof(Passage) ? Text("A chapter, such as John 3")
            : schema,
    });
    static JsonObject Text(string note) => new() { ["type"] = "string", ["description"] = note };

    /// <summary>A color as content stores it.</summary>
    public static string ColorOf(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    public static object Read(JsonElement json, Type type) => json.Deserialize(type, Options) ?? throw new JsonException("The content is empty.");

    /// <summary>"#AARRGGBB". It also reads "#RRGGBB", which has no transparency.</summary>
    sealed class ColorText : JsonConverter<Color>
    {
        public override Color Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var text = r.TokenType == JsonTokenType.String ? r.GetString()! : "";
            if (text.Length is not (7 or 9) || text[0] != '#' || !uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
                throw new JsonException($"\"{text}\" is not a color. Write #RRGGBB or #AARRGGBB.");
            if (text.Length == 7) v |= 0xFF000000;
            return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }
        public override void Write(Utf8JsonWriter w, Color c, JsonSerializerOptions o) => w.WriteStringValue(ContentJson.ColorOf(c));
    }

    /// <summary>"left,top,right,bottom".</summary>
    sealed class ThicknessText : JsonConverter<Thickness>
    {
        public override Thickness Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var text = r.TokenType == JsonTokenType.String ? r.GetString()! : "";
            var v = text.Split(',').Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : double.NaN).ToArray();
            // A stored value can hold a NaN by its name, and that one must still open.
            if (v.Length != 4 || v.Any(double.IsNaN) && !text.Contains("NaN")) throw new JsonException($"\"{text}\" is not a margin. Write left,top,right,bottom.");
            return new(v[0], v[1], v[2], v[3]);
        }
        public override void Write(Utf8JsonWriter w, Thickness v, JsonSerializerOptions o) =>
            w.WriteStringValue(string.Create(CultureInfo.InvariantCulture, $"{v.Left:R},{v.Top:R},{v.Right:R},{v.Bottom:R}"));
    }

    /// <summary>A chapter as "John 3". Its verses come from the Bible text, not from each presentation that quotes it.</summary>
    sealed class PassageText : JsonConverter<Passage>
    {
        public override Passage Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var heading = r.TokenType == JsonTokenType.String ? r.GetString()! : "";
            if (Scripture.All.FirstOrDefault(p => p.Heading == heading) is { } known) return known;
            int cut = heading.LastIndexOf(' ');
            if (cut <= 0 || !int.TryParse(heading.AsSpan(cut + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var chapter)) throw new JsonException($"\"{heading}\" is not a chapter. Write a book and a number, such as John 3.");
            return new() { Book = heading[..cut], Chapter = chapter };
        }
        public override void Write(Utf8JsonWriter w, Passage p, JsonSerializerOptions o) => w.WriteStringValue(p.Heading);
    }
}
