using System.Text.Json;
using static ChurchPresenter.Services.Automation.Macros.MacroJson;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>Reads and writes one <see cref="MacroEventTrigger"/> through a kind-to-codec table. An unknown kind throws <see cref="JsonException"/>.</summary>
internal static class MacroTriggerJson
{
    private static readonly Dictionary<string, KindCodec<MacroEventTrigger>> Codecs = KindCodecs.Table(
        T<MacroEventTrigger.TimerEnded>("timerEnded", e => new(RequiredString(e, "timerId")), (w, t) => w.WriteString("timerId", t.TimerId)),
        T<MacroEventTrigger.LayerBecameEmpty>("layerBecameEmpty", e => new(RequiredString(e, "layerId")), (w, t) => w.WriteString("layerId", t.LayerId)),
        T<MacroEventTrigger.LayerBecameOccupied>("layerBecameOccupied", e => new(RequiredString(e, "layerId")), (w, t) => w.WriteString("layerId", t.LayerId)),
        T<MacroEventTrigger.PresentationWentLive>("presentationWentLive", e => new(RequiredString(e, "contentRelativePath"), OptString(e, "layerId"), OptString(e, "slideId")), WritePresentationWentLive),
        T<MacroEventTrigger.LookActivated>("lookActivated", e => new(RequiredString(e, "lookId")), (w, t) => w.WriteString("lookId", t.LookId)),
        T<MacroEventTrigger.VariableChanged>("variableChanged", e => new(RequiredString(e, "name"), MacroConditionJson.ReadOptional(e, "when")), WriteVariableChanged),
        T<MacroEventTrigger.AtTime>("atTime", e => new(RequiredTime(e, "time"), MacroDays.Read(e)), (w, t) => { WriteTime(w, "time", t.Time); MacroDays.Write(w, t.Days); }));

    private static KeyValuePair<string, KindCodec<MacroEventTrigger>> T<TTrigger>(string kind, Func<JsonElement, TTrigger> read, Action<Utf8JsonWriter, TTrigger> write)
        where TTrigger : MacroEventTrigger =>
        KindCodecs.Of<MacroEventTrigger, TTrigger>(kind, read, write);

    /// <summary>Reads one trigger. The stored <c>minInterval</c> is kept as stored (the validator warns, the runtime clamps).</summary>
    public static MacroEventTrigger Read(JsonElement element)
    {
        var kind = KindCodecs.ReadKind(element, "A macro event trigger");
        if (!Codecs.TryGetValue(kind, out var codec))
            throw Fail($"Unknown event trigger kind '{kind}'.");

        return codec.Read(element) with { MinInterval = SpanOr(element, "minInterval", MacroLimits.MinTriggerInterval) };
    }

    /// <summary>Writes one trigger as an object.</summary>
    public static void Write(Utf8JsonWriter writer, MacroEventTrigger trigger)
    {
        var kind = KindName(trigger);
        writer.WriteStartObject();
        writer.WriteString("kind", kind);
        WriteSpan(writer, "minInterval", trigger.MinInterval);
        Codecs[kind].Write(writer, trigger);
        writer.WriteEndObject();
    }

    private static string KindName(MacroEventTrigger trigger) => trigger switch
    {
        MacroEventTrigger.TimerEnded => "timerEnded",
        MacroEventTrigger.LayerBecameEmpty => "layerBecameEmpty",
        MacroEventTrigger.LayerBecameOccupied => "layerBecameOccupied",
        MacroEventTrigger.PresentationWentLive => "presentationWentLive",
        MacroEventTrigger.LookActivated => "lookActivated",
        MacroEventTrigger.VariableChanged => "variableChanged",
        MacroEventTrigger.AtTime => "atTime",
        _ => throw Fail($"The trigger type '{trigger.GetType().Name}' has no JSON writer."),
    };

    private static void WritePresentationWentLive(Utf8JsonWriter writer, MacroEventTrigger.PresentationWentLive trigger)
    {
        writer.WriteString("contentRelativePath", trigger.ContentRelativePath);
        WriteOpt(writer, "layerId", trigger.LayerId);
        WriteOpt(writer, "slideId", trigger.SlideId);
    }

    private static void WriteVariableChanged(Utf8JsonWriter writer, MacroEventTrigger.VariableChanged trigger)
    {
        writer.WriteString("name", trigger.Name);
        if (trigger.When is null)
            return;

        writer.WritePropertyName("when");
        MacroConditionJson.Write(writer, trigger.When);
    }
}
