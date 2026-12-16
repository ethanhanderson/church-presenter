using System.Text.Json;
using static ChurchPresenter.Services.Automation.Macros.MacroJson;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>Reads and writes one <see cref="MacroCondition"/> through a kind-to-codec table. An unknown kind throws <see cref="JsonException"/>.</summary>
internal static class MacroConditionJson
{
    private static readonly Dictionary<string, KindCodec<MacroCondition>> Codecs = KindCodecs.Table(
        C<MacroCondition.LayerOccupied>("layerOccupied", e => new(RequiredString(e, "layerId")), (w, c) => w.WriteString("layerId", c.LayerId)),
        C<MacroCondition.LayerShows>("layerShows", e => new(OptString(e, "layerId"), RequiredString(e, "contentRelativePath"), OptString(e, "slideId")), WriteLayerShows),
        C<MacroCondition.LookActive>("lookActive", e => new(RequiredString(e, "lookId")), (w, c) => w.WriteString("lookId", c.LookId)),
        C<MacroCondition.TimerIs>("timerIs", e => new(RequiredString(e, "timerId"), RequiredEnum<MacroTimerState>(e, "state")), WriteTimerIs),
        C<MacroCondition.VariableCompare>("variableCompare", ReadVariableCompare, WriteVariableCompare),
        C<MacroCondition.TimeOfDay>("timeOfDay", ReadTimeOfDay, WriteTimeOfDay),
        C<MacroCondition.All>("all", e => new(RequiredList(e, "conditions", Read)), (w, c) => WriteList(w, c.Conditions)),
        C<MacroCondition.Any>("any", e => new(RequiredList(e, "conditions", Read)), (w, c) => WriteList(w, c.Conditions)),
        C<MacroCondition.Not>("not", e => new(Read(Required(e, "condition"))), WriteNot));

    private static KeyValuePair<string, KindCodec<MacroCondition>> C<T>(string kind, Func<JsonElement, T> read, Action<Utf8JsonWriter, T> write)
        where T : MacroCondition =>
        KindCodecs.Of<MacroCondition, T>(kind, read, write);

    /// <summary>Reads one condition.</summary>
    public static MacroCondition Read(JsonElement element)
    {
        var kind = KindCodecs.ReadKind(element, "A macro condition");
        return Codecs.TryGetValue(kind, out var codec) ? codec.Read(element) : throw Fail($"Unknown condition kind '{kind}'.");
    }

    /// <summary>Writes one condition as an object.</summary>
    public static void Write(Utf8JsonWriter writer, MacroCondition condition)
    {
        var kind = KindName(condition);
        writer.WriteStartObject();
        writer.WriteString("kind", kind);
        Codecs[kind].Write(writer, condition);
        writer.WriteEndObject();
    }

    /// <summary>Reads an optional condition property; absent and null give null.</summary>
    public static MacroCondition? ReadOptional(JsonElement element, string name) =>
        TryGet(element, name, out var value) ? Read(value) : null;

    private static string KindName(MacroCondition condition) => condition switch
    {
        MacroCondition.LayerOccupied => "layerOccupied",
        MacroCondition.LayerShows => "layerShows",
        MacroCondition.LookActive => "lookActive",
        MacroCondition.TimerIs => "timerIs",
        MacroCondition.VariableCompare => "variableCompare",
        MacroCondition.TimeOfDay => "timeOfDay",
        MacroCondition.All => "all",
        MacroCondition.Any => "any",
        MacroCondition.Not => "not",
        _ => throw Fail($"The condition type '{condition.GetType().Name}' has no JSON writer."),
    };

    private static void WriteList(Utf8JsonWriter writer, IEnumerable<MacroCondition> conditions)
    {
        writer.WriteStartArray("conditions");
        foreach (var condition in conditions)
            Write(writer, condition);
        writer.WriteEndArray();
    }

    private static void WriteNot(Utf8JsonWriter writer, MacroCondition.Not not)
    {
        writer.WritePropertyName("condition");
        Write(writer, not.Condition);
    }

    private static void WriteLayerShows(Utf8JsonWriter writer, MacroCondition.LayerShows shows)
    {
        WriteOpt(writer, "layerId", shows.LayerId);
        writer.WriteString("contentRelativePath", shows.ContentRelativePath);
        WriteOpt(writer, "slideId", shows.SlideId);
    }

    private static void WriteTimerIs(Utf8JsonWriter writer, MacroCondition.TimerIs timerIs)
    {
        writer.WriteString("timerId", timerIs.TimerId);
        WriteEnum(writer, "state", timerIs.State);
    }

    private static MacroCondition.VariableCompare ReadVariableCompare(JsonElement e)
    {
        var name = RequiredString(e, "name");
        var op = RequiredEnum<MacroCompareOperator>(e, "operator");
        return e.TryGetProperty("value", out var value)
            ? new MacroCondition.VariableCompare(name, op, ReadValue(value))
            : throw Fail("Missing required field 'value'.");
    }

    private static void WriteVariableCompare(Utf8JsonWriter writer, MacroCondition.VariableCompare compare)
    {
        writer.WriteString("name", compare.Name);
        WriteEnum(writer, "operator", compare.Operator);
        writer.WritePropertyName("value");
        WriteValue(writer, compare.Value);
    }

    private static MacroCondition.TimeOfDay ReadTimeOfDay(JsonElement e) =>
        new(RequiredTime(e, "from"), RequiredTime(e, "to"), MacroDays.Read(e));

    private static void WriteTimeOfDay(Utf8JsonWriter writer, MacroCondition.TimeOfDay timeOfDay)
    {
        WriteTime(writer, "from", timeOfDay.From);
        WriteTime(writer, "to", timeOfDay.To);
        MacroDays.Write(writer, timeOfDay.Days);
    }
}

/// <summary>The optional <c>days</c> list shared by <c>timeOfDay</c> and <c>atTime</c>.</summary>
internal static class MacroDays
{
    /// <summary>Reads <c>days</c>; absent and null give null.</summary>
    public static IReadOnlyList<DayOfWeek>? Read(JsonElement element) =>
        OptList(element, "days", day => day.ValueKind == JsonValueKind.String
            ? CamelEnum<DayOfWeek>.Parse(day.GetString()!, "days")
            : throw Fail("A day must be a string."));

    /// <summary>Writes <c>days</c> when it is not null.</summary>
    public static void Write(Utf8JsonWriter writer, IReadOnlyList<DayOfWeek>? days)
    {
        if (days is null)
            return;

        writer.WriteStartArray("days");
        foreach (var day in days)
            writer.WriteStringValue(CamelEnum<DayOfWeek>.Name(day));
        writer.WriteEndArray();
    }
}
