using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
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

    static void KeepStored(JsonTypeInfo type)
    {
        for (int i = type.Properties.Count - 1; i >= 0; i--)
        {
            var p = type.Properties[i];
            if (p.AttributeProvider?.IsDefined(typeof(StoredAttribute), true) == true) p.ObjectCreationHandling = JsonObjectCreationHandling.Populate;
            // A record's constructor sets its properties, so those have an init setter and stay.
            else if (p.Set is null) type.Properties.RemoveAt(i);
        }
    }

    public static string Write(object value) => JsonSerializer.Serialize(value, value.GetType(), Options);
    public static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value, value.GetType(), Options);
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("The content is empty.");
    public static object Read(JsonElement json, Type type) => json.Deserialize(type, Options) ?? throw new JsonException("The content is empty.");

    /// <summary>"#AARRGGBB".</summary>
    sealed class ColorText : JsonConverter<Color>
    {
        public override Color Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var v = uint.Parse(r.GetString()!.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }
        public override void Write(Utf8JsonWriter w, Color c, JsonSerializerOptions o) => w.WriteStringValue($"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}");
    }

    /// <summary>"left,top,right,bottom".</summary>
    sealed class ThicknessText : JsonConverter<Thickness>
    {
        public override Thickness Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            var v = r.GetString()!.Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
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
            var heading = r.GetString()!;
            if (Scripture.All.FirstOrDefault(p => p.Heading == heading) is { } known) return known;
            int cut = heading.LastIndexOf(' ');
            return new() { Book = heading[..cut], Chapter = int.Parse(heading.AsSpan(cut + 1), CultureInfo.InvariantCulture) };
        }
        public override void Write(Utf8JsonWriter w, Passage p, JsonSerializerOptions o) => w.WriteStringValue(p.Heading);
    }
}
