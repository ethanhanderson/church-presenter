using System.Globalization;
using System.Text.Json;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// Shared read and write helpers of the macro JSON converters. Readers work on a parsed <see cref="JsonElement"/> so no
/// converter depends on the caller's <see cref="JsonSerializerOptions"/>. A wrong type or a missing required field throws <see cref="JsonException"/>.
/// </summary>
internal static class MacroJson
{
    /// <summary>Creates the exception that every reader throws.</summary>
    public static JsonException Fail(string message) => new(message);

    /// <summary>Requires: <paramref name="element"/> is a JSON object.</summary>
    public static void RequireObject(JsonElement element, string what)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw Fail($"{what} must be a JSON object.");
    }

    /// <summary>True when the property exists and is not JSON null.</summary>
    public static bool TryGet(JsonElement element, string name, out JsonElement value) =>
        element.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;

    /// <summary>The property value. Requires: the property exists and is not null.</summary>
    public static JsonElement Required(JsonElement element, string name) =>
        TryGet(element, name, out var value) ? value : throw Fail($"Missing required field '{name}'.");

    // ---------------------------------------------------------------- scalars

    /// <summary>Reads a required string (an empty string is a value).</summary>
    public static string RequiredString(JsonElement element, string name) => AsString(Required(element, name), name);

    /// <summary>Reads an optional string; absent and null give null.</summary>
    public static string? OptString(JsonElement element, string name) =>
        TryGet(element, name, out var value) ? AsString(value, name) : null;

    /// <summary>Reads a required boolean.</summary>
    public static bool RequiredBool(JsonElement element, string name) => AsBool(Required(element, name), name);

    /// <summary>Reads an optional boolean with a default.</summary>
    public static bool BoolOr(JsonElement element, string name, bool fallback) =>
        TryGet(element, name, out var value) ? AsBool(value, name) : fallback;

    /// <summary>Reads an optional boolean; absent and null give null.</summary>
    public static bool? OptBool(JsonElement element, string name) =>
        TryGet(element, name, out var value) ? AsBool(value, name) : null;

    /// <summary>Reads a required integer.</summary>
    public static int RequiredInt(JsonElement element, string name) => AsInt(Required(element, name), name);

    /// <summary>Reads an optional integer with a default.</summary>
    public static int IntOr(JsonElement element, string name, int fallback) =>
        TryGet(element, name, out var value) ? AsInt(value, name) : fallback;

    /// <summary>Reads an optional integer; absent and null give null.</summary>
    public static int? OptInt(JsonElement element, string name) =>
        TryGet(element, name, out var value) ? AsInt(value, name) : null;

    private static string AsString(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Fail($"Field '{name}' must be a string.");

    private static bool AsBool(JsonElement value, string name) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Fail($"Field '{name}' must be a boolean."),
    };

    private static int AsInt(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : throw Fail($"Field '{name}' must be an integer.");

    // ---------------------------------------------------------------- time

    /// <summary>Reads a required time span (<c>[d.]hh:mm:ss[.fffffff]</c>).</summary>
    public static TimeSpan RequiredSpan(JsonElement element, string name) => ParseSpan(RequiredString(element, name), name);

    /// <summary>Reads an optional time span with a default.</summary>
    public static TimeSpan SpanOr(JsonElement element, string name, TimeSpan fallback) =>
        TryGet(element, name, out var value) ? ParseSpan(AsString(value, name), name) : fallback;

    /// <summary>Reads an optional time span; absent and null give null.</summary>
    public static TimeSpan? OptSpan(JsonElement element, string name) =>
        TryGet(element, name, out var value) ? ParseSpan(AsString(value, name), name) : null;

    /// <summary>Reads a required time of day (<c>HH:mm</c>, <c>HH:mm:ss</c>, or with a fraction).</summary>
    public static TimeOnly RequiredTime(JsonElement element, string name) => ParseTime(RequiredString(element, name), name);

    private static TimeSpan ParseSpan(string text, string name) =>
        TimeSpan.TryParseExact(text, "c", CultureInfo.InvariantCulture, out var span) ? span : throw Fail($"Field '{name}' is not a time span.");

    private static TimeOnly ParseTime(string text, string name) =>
        TimeOnly.TryParseExact(text, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : throw Fail($"Field '{name}' is not a time of day.");

    private static readonly string[] TimeFormats = ["HH:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF"];

    /// <summary>Formats a time of day as <c>HH:mm</c> when it has no seconds, else with seconds (and a fraction when present).</summary>
    public static string FormatTime(TimeOnly time) =>
        time.Ticks % TimeSpan.TicksPerMinute == 0
            ? time.ToString("HH:mm", CultureInfo.InvariantCulture)
            : time.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- arrays

    /// <summary>Reads a required array with <paramref name="item"/> for each element.</summary>
    public static List<T> RequiredList<T>(JsonElement element, string name, Func<JsonElement, T> item) =>
        ReadArray(Required(element, name), name, item);

    /// <summary>Reads an optional array; absent and null give null.</summary>
    public static List<T>? OptList<T>(JsonElement element, string name, Func<JsonElement, T> item) =>
        TryGet(element, name, out var value) ? ReadArray(value, name, item) : null;

    /// <summary>Reads a required array of strings.</summary>
    public static List<string> RequiredStrings(JsonElement element, string name) =>
        RequiredList(element, name, value => AsString(value, name));

    /// <summary>Reads an optional array of strings; absent and null give null.</summary>
    public static List<string>? OptStrings(JsonElement element, string name) =>
        OptList(element, name, value => AsString(value, name));

    /// <summary>Reads an array value that is already in hand.</summary>
    public static List<T> ReadArray<T>(JsonElement array, string name, Func<JsonElement, T> item)
    {
        if (array.ValueKind != JsonValueKind.Array)
            throw Fail($"Field '{name}' must be an array.");

        var result = new List<T>(array.GetArrayLength());
        foreach (var child in array.EnumerateArray())
            result.Add(item(child));
        return result;
    }

    // ---------------------------------------------------------------- enums

    /// <summary>Reads a required camelCase enum name.</summary>
    public static T RequiredEnum<T>(JsonElement element, string name) where T : struct, Enum =>
        CamelEnum<T>.Parse(RequiredString(element, name), name);

    /// <summary>Reads an optional camelCase enum name with a default.</summary>
    public static T EnumOr<T>(JsonElement element, string name, T fallback) where T : struct, Enum =>
        TryGet(element, name, out var value) ? CamelEnum<T>.Parse(AsString(value, name), name) : fallback;

    /// <summary>Reads an optional camelCase enum name; absent and null give null.</summary>
    public static T? OptEnum<T>(JsonElement element, string name) where T : struct, Enum =>
        TryGet(element, name, out var value) ? CamelEnum<T>.Parse(AsString(value, name), name) : null;

    // ---------------------------------------------------------------- values

    /// <summary>Reads a <see cref="MacroValue"/> from a JSON scalar.</summary>
    public static MacroValue ReadValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null => MacroValue.None,
        JsonValueKind.String => MacroValue.Of(element.GetString()!),
        JsonValueKind.Number => element.TryGetDouble(out var number) && double.IsFinite(number) ? MacroValue.Of(number) : throw Fail("A macro value number is out of range."),
        JsonValueKind.True => MacroValue.Of(true),
        JsonValueKind.False => MacroValue.Of(false),
        _ => throw Fail("A macro value must be null, a string, a number, or a boolean."),
    };

    /// <summary>Writes a <see cref="MacroValue"/> as a JSON scalar (None as null).</summary>
    public static void WriteValue(Utf8JsonWriter writer, MacroValue value)
    {
        if (value.Text is not null)
            writer.WriteStringValue(value.Text);
        else if (value.Number is { } number)
            writer.WriteNumberValue(number);
        else if (value.Flag is { } flag)
            writer.WriteBooleanValue(flag);
        else
            writer.WriteNullValue();
    }

    // ---------------------------------------------------------------- writers

    /// <summary>Writes a string property, or nothing for null.</summary>
    public static void WriteOpt(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
            writer.WriteString(name, value);
    }

    /// <summary>Writes an integer property, or nothing for null.</summary>
    public static void WriteOpt(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
            writer.WriteNumber(name, number);
    }

    /// <summary>Writes a boolean property, or nothing for null.</summary>
    public static void WriteOpt(Utf8JsonWriter writer, string name, bool? value)
    {
        if (value is { } flag)
            writer.WriteBoolean(name, flag);
    }

    /// <summary>Writes a time span property in the schema <c>timeSpan</c> format.</summary>
    public static void WriteSpan(Utf8JsonWriter writer, string name, TimeSpan value) =>
        writer.WriteString(name, value.ToString("c", CultureInfo.InvariantCulture));

    /// <summary>Writes a time span property, or nothing for null.</summary>
    public static void WriteOptSpan(Utf8JsonWriter writer, string name, TimeSpan? value)
    {
        if (value is { } span)
            WriteSpan(writer, name, span);
    }

    /// <summary>Writes a time of day property.</summary>
    public static void WriteTime(Utf8JsonWriter writer, string name, TimeOnly value) =>
        writer.WriteString(name, FormatTime(value));

    /// <summary>Writes an array of strings.</summary>
    public static void WriteStrings(Utf8JsonWriter writer, string name, IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
            writer.WriteStringValue(value);
        writer.WriteEndArray();
    }

    /// <summary>Writes an array of strings, or nothing for null.</summary>
    public static void WriteOptStrings(Utf8JsonWriter writer, string name, IEnumerable<string>? values)
    {
        if (values is not null)
            WriteStrings(writer, name, values);
    }

    /// <summary>Writes an enum value as its camelCase name.</summary>
    public static void WriteEnum<T>(Utf8JsonWriter writer, string name, T value) where T : struct, Enum =>
        writer.WriteString(name, CamelEnum<T>.Name(value));

    /// <summary>Writes an enum value as its camelCase name, or nothing for null.</summary>
    public static void WriteOptEnum<T>(Utf8JsonWriter writer, string name, T? value) where T : struct, Enum
    {
        if (value is { } present)
            WriteEnum(writer, name, present);
    }
}

/// <summary>Maps the members of an enum to camelCase JSON names and back (ordinal, case-sensitive).</summary>
internal static class CamelEnum<T> where T : struct, Enum
{
    private static readonly Dictionary<string, T> ByName = Enum.GetValues<T>().ToDictionary(value => ToCamel(value.ToString()), StringComparer.Ordinal);

    private static readonly Dictionary<T, string> ByValue = ByName.ToDictionary(pair => pair.Value, pair => pair.Key);

    /// <summary>Parses <paramref name="text"/>. Throws <see cref="JsonException"/> for a name this enum does not have.</summary>
    public static T Parse(string text, string field) =>
        ByName.TryGetValue(text, out var value) ? value : throw MacroJson.Fail($"Field '{field}' has the unknown value '{text}'.");

    /// <summary>The JSON name of <paramref name="value"/>.</summary>
    public static string Name(T value) =>
        ByValue.TryGetValue(value, out var name) ? name : throw MacroJson.Fail($"The value '{value}' has no JSON name.");

    private static string ToCamel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}

/// <summary>One kind of a closed hierarchy: how to read it from, and write it to, JSON.</summary>
internal sealed record KindCodec<TBase>(Func<JsonElement, TBase> Read, Action<Utf8JsonWriter, TBase> Write) where TBase : class;

/// <summary>Builds and uses kind-to-codec tables (ordinal kind match).</summary>
internal static class KindCodecs
{
    /// <summary>One table entry for the derived type <typeparamref name="T"/>.</summary>
    public static KeyValuePair<string, KindCodec<TBase>> Of<TBase, T>(string kind, Func<JsonElement, T> read, Action<Utf8JsonWriter, T> write)
        where TBase : class
        where T : class, TBase =>
        new(kind, new KindCodec<TBase>(element => read(element), (writer, value) => write(writer, (T)value)));

    /// <summary>Builds the table.</summary>
    public static Dictionary<string, KindCodec<TBase>> Table<TBase>(params KeyValuePair<string, KindCodec<TBase>>[] entries) where TBase : class =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);

    /// <summary>Reads the <c>kind</c> discriminator. Throws <see cref="JsonException"/> for a missing, non-string, or empty kind.</summary>
    public static string ReadKind(JsonElement element, string what)
    {
        MacroJson.RequireObject(element, what);
        var kind = MacroJson.RequiredString(element, "kind");
        return kind.Length > 0 ? kind : throw MacroJson.Fail($"{what} has an empty 'kind'.");
    }
}
