using System.Text.Json;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Services.Show.Take;
using static ChurchPresenter.Services.Automation.Macros.MacroJson;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>Reads and writes one <see cref="MacroAction"/> through a kind-to-codec table (no big switch; see I132).</summary>
internal static class MacroActionJson
{
    private static readonly Dictionary<string, KindCodec<MacroAction>> Codecs = KindCodecs.Table(
        A<ClearLayersAction>(MacroActionKinds.ClearLayers, e => new ClearLayersAction(RequiredStrings(e, "layerIds")), (w, a) => WriteStrings(w, "layerIds", a.LayerIds)),
        A<ClearGroupAction>(MacroActionKinds.ClearGroup, e => new ClearGroupAction(RequiredString(e, "clearGroupId")), (w, a) => w.WriteString("clearGroupId", a.ClearGroupId)),
        A<ClearAllAction>(MacroActionKinds.ClearAll, _ => new ClearAllAction(), (_, _) => { }),
        A<SetLookAction>(MacroActionKinds.SetLook, e => new SetLookAction(RequiredString(e, "lookId")), (w, a) => w.WriteString("lookId", a.LookId)),
        A<SetStageLayoutAction>(MacroActionKinds.SetStageLayout, ReadSetStageLayout, WriteSetStageLayout),
        A<StageMessageAction>(MacroActionKinds.StageMessage, e => new StageMessageAction(OptString(e, "text"), RequiredBool(e, "show")), WriteStageMessage),
        A<TimerAction>(MacroActionKinds.Timer, ReadTimer, WriteTimer),
        A<MessageAction>(MacroActionKinds.Message, ReadMessage, WriteMessage),
        A<PropAction>(MacroActionKinds.Prop, e => new PropAction(RequiredString(e, "propId"), RequiredBool(e, "show"), OptSpan(e, "autoClearAfter")), WriteProp),
        A<AudioCueAction>(MacroActionKinds.AudioCue, e => new AudioCueAction(RequiredString(e, "audioCueId"), BoolOr(e, "fadeIn", false)), (w, a) => { w.WriteString("audioCueId", a.AudioCueId); w.WriteBoolean("fadeIn", a.FadeIn); }),
        A<MediaItemAction>(MacroActionKinds.MediaItem, e => new MediaItemAction(RequiredString(e, "mediaItemId"), OptString(e, "layerId")), (w, a) => { w.WriteString("mediaItemId", a.MediaItemId); WriteOpt(w, "layerId", a.LayerId); }),
        A<RunMacroAction>(MacroActionKinds.RunMacro, e => new RunMacroAction(RequiredString(e, "macroId")), (w, a) => w.WriteString("macroId", a.MacroId)),
        A<TakeSlideAction>(MacroActionKinds.TakeSlide, ReadTakeSlide, WriteTakeSlide),
        A<TakePlaylistItemAction>(MacroActionKinds.TakePlaylistItem, ReadTakePlaylistItem, WriteTakePlaylistItem),
        A<NextBuildAction>(MacroActionKinds.NextBuild, e => new NextBuildAction(OptString(e, "layerId"), IntOr(e, "delta", 1)), (w, a) => { WriteOpt(w, "layerId", a.LayerId); w.WriteNumber("delta", a.Delta); }),
        A<ReleaseClearAction>(MacroActionKinds.ReleaseClear, e => new ReleaseClearAction(RequiredStrings(e, "layerIds")), (w, a) => WriteStrings(w, "layerIds", a.LayerIds)),
        A<WaitAction>(MacroActionKinds.Wait, e => new WaitAction(RequiredSpan(e, "duration")), (w, a) => WriteSpan(w, "duration", a.Duration)),
        A<WaitUntilAction>(MacroActionKinds.WaitUntil, ReadWaitUntil, WriteWaitUntil),
        A<IfAction>(MacroActionKinds.If, ReadIf, WriteIf),
        A<SetVariableAction>(MacroActionKinds.SetVariable, ReadSetVariable, WriteSetVariable),
        A<StopMacroAction>(MacroActionKinds.StopMacro, e => new StopMacroAction(OptString(e, "macroId")), (w, a) => WriteOpt(w, "macroId", a.MacroId)),
        A<MidiOutAction>(MacroActionKinds.MidiOut, ReadMidiOut, WriteMidiOut),
        A<SetSlideDestinationAction>(MacroActionKinds.SetSlideDestination, e => new SetSlideDestinationAction(RequiredString(e, "layerId")), (w, a) => w.WriteString("layerId", a.LayerId)),
        A<CaptureAction>(MacroActionKinds.Capture, e => new CaptureAction(RequiredEnum<MacroCaptureVerb>(e, "verb"), OptString(e, "screenId")), (w, a) => { WriteEnum(w, "verb", a.Verb); WriteOpt(w, "screenId", a.ScreenId); }),
        A<VideoInputAction>(MacroActionKinds.VideoInput, e => new VideoInputAction(RequiredString(e, "inputId"), OptString(e, "layerId")), (w, a) => { w.WriteString("inputId", a.InputId); WriteOpt(w, "layerId", a.LayerId); }));

    private static KeyValuePair<string, KindCodec<MacroAction>> A<T>(string kind, Func<JsonElement, T> read, Action<Utf8JsonWriter, T> write)
        where T : MacroAction =>
        KindCodecs.Of<MacroAction, T>(kind, read, write);

    /// <summary>Reads one action. An unknown kind reads as <see cref="UnsupportedMacroAction"/>.</summary>
    public static MacroAction Read(JsonElement element)
    {
        var kind = KindCodecs.ReadKind(element, "A macro action");
        if (!Codecs.TryGetValue(kind, out var codec))
            return ReadUnsupported(kind, element);

        return codec.Read(element) with
        {
            Id = RequiredString(element, "id"),
            Enabled = BoolOr(element, "enabled", true),
            Note = OptString(element, "note"),
        };
    }

    /// <summary>Writes one action. An <see cref="UnsupportedMacroAction"/> writes its raw JSON unchanged.</summary>
    public static void Write(Utf8JsonWriter writer, MacroAction action)
    {
        if (action is UnsupportedMacroAction unsupported)
        {
            WriteRaw(writer, unsupported.RawJson);
            return;
        }

        if (!Codecs.TryGetValue(action.Kind, out var codec))
            throw Fail($"The action kind '{action.Kind}' has no JSON writer.");

        writer.WriteStartObject();
        writer.WriteString("kind", action.Kind);
        writer.WriteString("id", action.Id);
        if (!action.Enabled)
            writer.WriteBoolean("enabled", false);
        WriteOpt(writer, "note", action.Note);
        codec.Write(writer, action);
        writer.WriteEndObject();
    }

    private static void WriteRaw(Utf8JsonWriter writer, string rawJson)
    {
        try
        {
            using var check = JsonDocument.Parse(rawJson);
        }
        catch (JsonException)
        {
            throw Fail("The raw JSON of an unsupported action is not valid JSON.");
        }

        writer.WriteRawValue(rawJson, skipInputValidation: true);
    }

    /// <summary>Reads an array of actions.</summary>
    public static List<MacroAction> ReadList(JsonElement array, string name) => ReadArray(array, name, Read);

    /// <summary>Writes an array property of actions.</summary>
    public static void WriteList(Utf8JsonWriter writer, string name, IEnumerable<MacroAction> actions)
    {
        writer.WriteStartArray(name);
        foreach (var action in actions)
            Write(writer, action);
        writer.WriteEndArray();
    }

    private static UnsupportedMacroAction ReadUnsupported(string kind, JsonElement element) =>
        new(kind, element.GetRawText())
        {
            Id = LenientString(element, "id") ?? string.Empty,
            Enabled = LenientBool(element, "enabled") ?? true,
            Note = LenientString(element, "note"),
        };

    private static string? LenientString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool? LenientBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    // ---------------------------------------------------------------- per kind

    private static SetStageLayoutAction ReadSetStageLayout(JsonElement e) =>
        new(RequiredString(e, "screenId"), RequiredString(e, "layoutId"), EnumOr(e, "delivery", StageAudienceCommandMode.StageAndAudience));

    private static void WriteSetStageLayout(Utf8JsonWriter w, SetStageLayoutAction a)
    {
        w.WriteString("screenId", a.ScreenId);
        w.WriteString("layoutId", a.LayoutId);
        WriteEnum(w, "delivery", a.Delivery);
    }

    private static void WriteStageMessage(Utf8JsonWriter w, StageMessageAction a)
    {
        WriteOpt(w, "text", a.Text);
        w.WriteBoolean("show", a.Show);
    }

    private static TimerAction ReadTimer(JsonElement e) =>
        new(RequiredString(e, "timerId"), RequiredEnum<MacroTimerVerb>(e, "verb"), TryGet(e, "override", out var o) ? ReadTimerOverride(o) : null);

    private static MacroTimerOverride ReadTimerOverride(JsonElement o)
    {
        RequireObject(o, "A timer override");
        return new MacroTimerOverride(
            OptString(o, "kind"),
            OptInt(o, "durationSeconds"),
            OptBool(o, "allowOverrun"),
            TryGet(o, "targetTime", out _) ? RequiredTime(o, "targetTime") : null);
    }

    private static void WriteTimer(Utf8JsonWriter w, TimerAction a)
    {
        w.WriteString("timerId", a.TimerId);
        WriteEnum(w, "verb", a.Verb);
        if (a.Override is null)
            return;

        w.WriteStartObject("override");
        WriteOpt(w, "kind", a.Override.Kind);
        WriteOpt(w, "durationSeconds", a.Override.DurationSeconds);
        WriteOpt(w, "allowOverrun", a.Override.AllowOverrun);
        if (a.Override.TargetTime is { } targetTime)
            WriteTime(w, "targetTime", targetTime);
        w.WriteEndObject();
    }

    private static MessageAction ReadMessage(JsonElement e) =>
        new(RequiredString(e, "messageId"), RequiredBool(e, "show"), TryGet(e, "tokens", out var t) ? ReadTokens(t) : null);

    private static Dictionary<string, string> ReadTokens(JsonElement tokens)
    {
        RequireObject(tokens, "Message tokens");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in tokens.EnumerateObject())
            result[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : throw Fail("A message token must be a string.");
        return result;
    }

    private static void WriteMessage(Utf8JsonWriter w, MessageAction a)
    {
        w.WriteString("messageId", a.MessageId);
        w.WriteBoolean("show", a.Show);
        if (a.Tokens is null)
            return;

        w.WriteStartObject("tokens");
        foreach (var token in a.Tokens)
            w.WriteString(token.Key, token.Value);
        w.WriteEndObject();
    }

    private static void WriteProp(Utf8JsonWriter w, PropAction a)
    {
        w.WriteString("propId", a.PropId);
        w.WriteBoolean("show", a.Show);
        WriteOptSpan(w, "autoClearAfter", a.AutoClearAfter);
    }

    private static TakeSlideAction ReadTakeSlide(JsonElement e) =>
        new(
            MacroReferenceJson.ReadPresentation(Required(e, "presentation")),
            MacroReferenceJson.ReadSlide(Required(e, "slide")),
            OptString(e, "layerId"),
            BoolOr(e, "runSlideActions", true));

    private static void WriteTakeSlide(Utf8JsonWriter w, TakeSlideAction a)
    {
        w.WritePropertyName("presentation");
        MacroReferenceJson.WritePresentation(w, a.Presentation);
        w.WritePropertyName("slide");
        MacroReferenceJson.WriteSlide(w, a.Slide);
        WriteOpt(w, "layerId", a.LayerId);
        w.WriteBoolean("runSlideActions", a.RunSlideActions);
    }

    private static TakePlaylistItemAction ReadTakePlaylistItem(JsonElement e) =>
        new(RequiredString(e, "playlistId"), OptString(e, "itemId"), OptEnum<SlideStep>(e, "step"));

    private static void WriteTakePlaylistItem(Utf8JsonWriter w, TakePlaylistItemAction a)
    {
        w.WriteString("playlistId", a.PlaylistId);
        WriteOpt(w, "itemId", a.ItemId);
        WriteOptEnum(w, "step", a.Step);
    }

    private static WaitUntilAction ReadWaitUntil(JsonElement e) =>
        new(
            MacroConditionJson.Read(Required(e, "condition")),
            RequiredSpan(e, "timeout"),
            EnumOr(e, "onTimeout", MacroTimeoutBehavior.Continue));

    private static void WriteWaitUntil(Utf8JsonWriter w, WaitUntilAction a)
    {
        w.WritePropertyName("condition");
        MacroConditionJson.Write(w, a.Condition);
        WriteSpan(w, "timeout", a.Timeout);
        WriteEnum(w, "onTimeout", a.OnTimeout);
    }

    private static IfAction ReadIf(JsonElement e) =>
        new(
            MacroConditionJson.Read(Required(e, "condition")),
            ReadList(Required(e, "then"), "then"),
            TryGet(e, "else", out var otherwise) ? ReadList(otherwise, "else") : null);

    private static void WriteIf(Utf8JsonWriter w, IfAction a)
    {
        w.WritePropertyName("condition");
        MacroConditionJson.Write(w, a.Condition);
        WriteList(w, "then", a.Then);
        if (a.Else is not null)
            WriteList(w, "else", a.Else);
    }

    private static SetVariableAction ReadSetVariable(JsonElement e) =>
        new(
            RequiredString(e, "name"),
            RequiredEnum<MacroVariableOperation>(e, "operation"),
            e.TryGetProperty("value", out var value) ? ReadValue(value) : null);

    private static void WriteSetVariable(Utf8JsonWriter w, SetVariableAction a)
    {
        w.WriteString("name", a.Name);
        WriteEnum(w, "operation", a.Operation);
        if (a.Value is not { } value)
            return;

        w.WritePropertyName("value");
        WriteValue(w, value);
    }

    private static MidiOutAction ReadMidiOut(JsonElement e)
    {
        var message = RequiredEnum<MidiMessageType>(e, "message");
        var data2 = message == MidiMessageType.ProgramChange ? IntOr(e, "data2", 0) : RequiredInt(e, "data2");
        return new MidiOutAction(OptString(e, "deviceId"), message, RequiredInt(e, "channel"), RequiredInt(e, "data1"), data2);
    }

    private static void WriteMidiOut(Utf8JsonWriter w, MidiOutAction a)
    {
        WriteOpt(w, "deviceId", a.DeviceId);
        WriteEnum(w, "message", a.Message);
        w.WriteNumber("channel", a.Channel);
        w.WriteNumber("data1", a.Data1);
        w.WriteNumber("data2", a.Data2);
    }
}
