using System.Text.Json;
using ChurchPresenter.Models.Settings;
using static ChurchPresenter.Services.Automation.Macros.MacroJson;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>Reads and writes one stored macro element (version 2 as written, version 1 through <see cref="MacroLegacyUpgrade"/>).</summary>
internal static class MacroDefinitionJson
{
    /// <summary>Reads a stored macro. Throws <see cref="JsonException"/> for an unreadable element or a newer <c>schemaVersion</c>.</summary>
    public static MacroDefinition Read(JsonElement element)
    {
        RequireObject(element, "A macro");
        var version = OptInt(element, "schemaVersion");
        if (version > MacroDefinition.CurrentSchemaVersion)
            throw Fail($"schemaVersion {version} is newer than this build.");

        return IsLegacy(element, version) ? MacroLegacyUpgrade.Upgrade(ReadLegacy(element)) : ReadCurrent(element);
    }

    /// <summary>Writes a macro as version 2.</summary>
    public static void Write(Utf8JsonWriter writer, MacroDefinition macro)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", MacroDefinition.CurrentSchemaVersion);
        writer.WriteString("id", macro.Id);
        writer.WriteString("name", macro.Name);
        WriteStrings(writer, "collectionIds", macro.CollectionIds);
        WriteOpt(writer, "color", macro.Color);
        WriteOpt(writer, "icon", macro.Icon);
        MacroActionJson.WriteList(writer, "actions", macro.Actions);
        writer.WriteBoolean("runOnStartup", macro.RunOnStartup);
        WriteEnum(writer, "retrigger", macro.Retrigger);
        writer.WriteStartArray("eventTriggers");
        foreach (var trigger in macro.EventTriggers)
            MacroTriggerJson.Write(writer, trigger);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static bool IsLegacy(JsonElement element, int? version) => version switch
    {
        1 => !element.TryGetProperty("actions", out _) ? true : throw Fail("A schemaVersion 1 macro must not have actions."),
        2 => false,
        null => !element.TryGetProperty("actions", out _)
            && (element.TryGetProperty("commandIds", out _) || element.TryGetProperty("commands", out _)),
        _ => throw Fail($"schemaVersion {version} is not supported."),
    };

    private static MacroDefinition ReadCurrent(JsonElement element)
    {
        var index = 0;
        var actions = TryGet(element, "actions", out var array)
            ? AssignUnsupportedIds(MacroActionJson.ReadList(array, "actions"), ref index)
            : [];
        return new MacroDefinition
        {
            Id = RequiredString(element, "id"),
            Name = OptString(element, "name") ?? string.Empty,
            CollectionIds = OptStrings(element, "collectionIds") ?? [],
            Color = OptString(element, "color"),
            Icon = OptString(element, "icon"),
            Actions = actions,
            RunOnStartup = BoolOr(element, "runOnStartup", false),
            Retrigger = EnumOr(element, "retrigger", MacroRetriggerPolicy.Restart),
            EventTriggers = OptList(element, "eventTriggers", MacroTriggerJson.Read) ?? [],
        };
    }

    private static List<MacroAction> AssignUnsupportedIds(IReadOnlyList<MacroAction> actions, ref int index)
    {
        var result = new List<MacroAction>(actions.Count);
        foreach (var action in actions)
            result.Add(AssignUnsupportedId(action, ref index));
        return result;
    }

    private static MacroAction AssignUnsupportedId(MacroAction action, ref int index)
    {
        var own = index++;
        return action switch
        {
            UnsupportedMacroAction unsupported when string.IsNullOrWhiteSpace(unsupported.Id) => unsupported with { Id = $"unsupported-{own}" },
            IfAction ifAction => ifAction with
            {
                Then = AssignUnsupportedIds(ifAction.Then, ref index),
                Else = ifAction.Else is null ? null : AssignUnsupportedIds(ifAction.Else, ref index),
            },
            _ => action,
        };
    }

    // ---------------------------------------------------------------- legacy read shape

    private static ShowMacroDefinition ReadLegacy(JsonElement element)
    {
        var legacy = new ShowMacroDefinition
        {
            Id = RequiredString(element, "id"),
            Name = OptString(element, "name") ?? string.Empty,
            CollectionId = OptString(element, "collectionId"),
            IconKey = OptString(element, "iconKey"),
            AccentColor = OptString(element, "accentColor"),
        };
        legacy.CommandIds.AddRange(OptStrings(element, "commandIds") ?? []);
        legacy.Commands.AddRange(OptList(element, "commands", ReadLegacyCommand) ?? []);
        return legacy;
    }

    private static ShowMacroCommandDefinition ReadLegacyCommand(JsonElement element)
    {
        RequireObject(element, "A legacy macro command");
        return new ShowMacroCommandDefinition
        {
            Id = OptString(element, "id") ?? string.Empty,
            Kind = OptString(element, "kind") ?? string.Empty,
            TargetId = OptString(element, "targetId"),
            ScreenId = OptString(element, "screenId"),
        };
    }
}
