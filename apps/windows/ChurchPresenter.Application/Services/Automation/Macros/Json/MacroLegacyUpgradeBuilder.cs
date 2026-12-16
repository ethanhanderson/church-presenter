using System.Text;
using System.Text.Json;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>The work of <see cref="MacroLegacyUpgrade.Upgrade"/>: maps legacy commands and command ids to version 2 actions.</summary>
internal static class MacroLegacyUpgradeBuilder
{
    private static readonly Dictionary<string, Func<ShowMacroCommandDefinition, MacroAction>> CommandKinds = new(StringComparer.Ordinal)
    {
        ["clearGroup"] = command => ClearGroupOrAll(Target(command)),
        ["clearLayer"] = command => new ClearLayersAction(Layers(command.TargetId)),
        ["message"] = command => new MessageAction(Target(command), Show: true),
        ["prop"] = command => new PropAction(Target(command), Show: true),
        ["stageLayout"] = command => new SetStageLayoutAction(command.ScreenId ?? string.Empty, Target(command), StageAudienceCommandMode.StageAndAudience),
        ["timer"] = command => new TimerAction(Target(command), MacroTimerVerb.Start),
    };

    private static readonly (string Prefix, Func<string, MacroAction> Make)[] CommandIdPrefixes =
    [
        ("clear:", rest => new ClearLayersAction(Layers(rest))),
        ("clearGroup:", ClearGroupOrAll),
        ("message:", rest => new MessageAction(rest, Show: true)),
        ("prop:", rest => new PropAction(rest, Show: true)),
        ("timer:", rest => new TimerAction(rest, MacroTimerVerb.Start)),
    ];

    /// <summary>Upgrades one legacy macro. Never throws for a well-formed legacy record.</summary>
    public static MacroDefinition Upgrade(ShowMacroDefinition legacy)
    {
        var actions = new List<MacroAction>();
        foreach (var command in legacy.Commands ?? [])
            actions.Add(UpgradeCommand(command, actions.Count));
        foreach (var commandId in legacy.CommandIds ?? [])
            actions.Add(UpgradeCommandId(commandId ?? string.Empty, actions.Count));

        return new MacroDefinition
        {
            Id = legacy.Id,
            Name = legacy.Name,
            CollectionIds = string.IsNullOrWhiteSpace(legacy.CollectionId) ? [] : [legacy.CollectionId],
            Color = legacy.AccentColor,
            Icon = legacy.IconKey,
            Actions = actions,
        };
    }

    private static MacroAction UpgradeCommand(ShowMacroCommandDefinition command, int index)
    {
        var id = ActionId(index);
        var kind = command.Kind ?? string.Empty;
        // UnknownKind is the original kind; RawJson carries "legacy.{kind}" on purpose so a re-read is distinguishable.
        return CommandKinds.TryGetValue(kind, out var make)
            ? make(command) with { Id = id }
            : new UnsupportedMacroAction(kind, UnknownRawJson(id, command)) { Id = id };
    }

    private static MacroAction UpgradeCommandId(string commandId, int index)
    {
        var id = ActionId(index);
        foreach (var (prefix, make) in CommandIdPrefixes)
        {
            if (commandId.StartsWith(prefix, StringComparison.Ordinal))
                return make(commandId[prefix.Length..]) with { Id = id };
        }

        return ClearGroupOrAll(commandId) with { Id = id };
    }

    // The old Show Controls default saved Clear All as clear group "clear-all", which no Look defines; it meant Clear All.
    private static MacroAction ClearGroupOrAll(string clearGroupId) =>
        string.Equals(clearGroupId, LegacyClearAllGroupId, StringComparison.OrdinalIgnoreCase)
            ? new ClearAllAction()
            : new ClearGroupAction(clearGroupId);

    private const string LegacyClearAllGroupId = "clear-all";

    private static string ActionId(int index) => $"legacy-{index}";

    private static string Target(ShowMacroCommandDefinition command) => command.TargetId ?? string.Empty;

    private static List<string> Layers(string? layerId) => string.IsNullOrWhiteSpace(layerId) ? [] : [layerId];

    private static string UnknownRawJson(string id, ShowMacroCommandDefinition command)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("id", id);
            writer.WriteString("kind", "legacy." + command.Kind);
            writer.WriteStartObject("legacy");
            writer.WriteString("id", command.Id ?? string.Empty);
            writer.WriteString("kind", command.Kind ?? string.Empty);
            MacroJson.WriteOpt(writer, "targetId", command.TargetId);
            MacroJson.WriteOpt(writer, "screenId", command.ScreenId);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
