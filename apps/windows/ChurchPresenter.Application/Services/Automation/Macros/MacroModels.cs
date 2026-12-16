using System.Text.Json.Serialization;
using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// A stored macro: the portable record in <c>Configurations/Show.json</c> under <c>macros</c>
/// (schema <c>schemas/configurations.macros.schema.json</c>). Every source addresses a macro by <see cref="Id"/> (I119).
/// Slides, playlist cues, event triggers, and hardware maps store this id, never a copy of the actions.
/// </summary>
public sealed record MacroDefinition
{
    /// <summary>Current stored shape version. Version 1 is the legacy <c>commandIds</c>/<c>commands</c> shape (<see cref="MacroLegacyUpgrade"/>).</summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>Stored shape version.</summary>
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Stable id. Requires: holds a non-white-space character; unique among macros and unreadable macros (case-insensitive).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Operator-facing name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Collection ids this macro is in, in no order. Empty: only the implicit "All" view.</summary>
    public IReadOnlyList<string> CollectionIds { get; init; } = Array.Empty<string>();

    /// <summary>Color as <c>#RRGGBB</c>, shown on the panel tile and as the M badge on slides that reference the macro.</summary>
    public string? Color { get; init; }

    /// <summary>Icon: a built-in glyph key, or a content-relative image path under <c>Media/</c>.</summary>
    public string? Icon { get; init; }

    /// <summary>Ordered actions. <c>/v1/macros</c> reports their count as <c>actionCount</c> (top level only).</summary>
    public IReadOnlyList<MacroAction> Actions { get; init; } = Array.Empty<MacroAction>();

    /// <summary>Whether the macro starts once after startup (<see cref="IMacroTriggerService.StartAsync"/>), after configuration and the layer stack load.</summary>
    public bool RunOnStartup { get; init; }

    /// <summary>What a new trigger does while a run of this macro is still active.</summary>
    public MacroRetriggerPolicy Retrigger { get; init; } = MacroRetriggerPolicy.Restart;

    /// <summary>Event triggers that start this macro (phase 3). Hardware and key maps are machine-local, not here (I119).</summary>
    public IReadOnlyList<MacroEventTrigger> EventTriggers { get; init; } = Array.Empty<MacroEventTrigger>();
}

/// <summary>
/// What happens when a macro is triggered while one of its runs is still active. Any two triggers can overlap (a run is active
/// from its start to its end, waits or not). The decision and the run registration are one atomic step.
/// </summary>
public enum MacroRetriggerPolicy
{
    /// <summary>Cancel the active runs of the macro before the new run's first action, then run the new one (default).</summary>
    Restart,

    /// <summary>Ignore the new trigger; the result is Ignored.</summary>
    Ignore,

    /// <summary>Start another run next to the active one.</summary>
    Parallel,
}

/// <summary>
/// A macro collection (a folder in the Macros panel). Stored under <c>macroCollections</c>; the legacy
/// <c>{id, name}</c> shape reads unchanged. Membership is <see cref="MacroDefinition.CollectionIds"/>, not this record.
/// </summary>
public sealed record MacroCollection
{
    /// <summary>Stable id.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Display order of members. Ensures (<see cref="MacroCatalogOrder.MembersOf"/>): members listed here come first in
    /// this order; other members follow by name; ids that are not members are ignored. MIDI and Stream Deck index maps use this order.
    /// </summary>
    public IReadOnlyList<string> Order { get; init; } = Array.Empty<string>();

    /// <summary>False: MIDI and Stream Deck index maps ignore this collection.</summary>
    public bool HardwareEnabled { get; init; } = true;
}

/// <summary>The one ordering rule for collection members.</summary>
public static class MacroCatalogOrder
{
    /// <summary>
    /// Members of a collection in display order. A null <paramref name="collectionId"/> gives every macro by name.
    /// Ensures: deterministic for the same catalog; see <see cref="MacroCollection.Order"/>.
    /// </summary>
    public static IReadOnlyList<MacroDefinition> MembersOf(MacroCatalog catalog, string? collectionId)
    {
        var members = catalog.Macros.Values
            .Where(macro => collectionId is null || macro.CollectionIds.Contains(collectionId, StringComparer.OrdinalIgnoreCase))
            .ToList();
        var collection = collectionId is null
            ? null
            : catalog.Collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.OrdinalIgnoreCase));
        var ordered = collection is null ? [] : TakeInOrder(members, collection.Order);
        var listed = ordered.Select(macro => macro.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rest = members.Where(macro => !listed.Contains(macro.Id)).OrderBy(macro => macro.Name, StringComparer.OrdinalIgnoreCase).ThenBy(macro => macro.Id, StringComparer.Ordinal);
        return [.. ordered, .. rest];
    }

    private static List<MacroDefinition> TakeInOrder(List<MacroDefinition> members, IReadOnlyList<string> order)
    {
        var byId = members.GroupBy(macro => macro.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var result = new List<MacroDefinition>();
        foreach (var id in order)
        {
            if (byId.Remove(id, out var macro))
                result.Add(macro);
        }

        return result;
    }
}

/// <summary>
/// An event that starts a macro. Closed hierarchy; JSON discriminator <c>kind</c>, read and written by
/// <see cref="MacroEventTriggerJsonConverter"/>. Every kind fires on a state edge (a difference between two
/// <see cref="MacroTriggerState"/> values), never on a level (I168).
/// </summary>
[JsonConverter(typeof(MacroEventTriggerJsonConverter))]
public abstract record MacroEventTrigger
{
    /// <summary>
    /// Shortest time between two starts from this trigger. Default 500 ms. Requires: at least <see cref="MacroLimits.MinTriggerInterval"/>;
    /// a lower stored value is clamped up to it (the validator warns, the file keeps the stored value). See I168.
    /// </summary>
    public TimeSpan MinInterval { get; init; } = MacroLimits.MinTriggerInterval;

    /// <summary>A countdown timer reaches zero (its id enters <see cref="MacroTriggerState.ExpiredTimerIds"/>).</summary>
    public sealed record TimerEnded(string TimerId) : MacroEventTrigger;

    /// <summary>
    /// A layer goes from occupied to empty: a clear, or a payload that ends. Releasing a clear makes the layer occupied again
    /// and can fire <see cref="LayerBecameOccupied"/>.
    /// </summary>
    public sealed record LayerBecameEmpty(string LayerId) : MacroEventTrigger;

    /// <summary>A layer goes from empty to occupied (a take, or a released clear).</summary>
    public sealed record LayerBecameOccupied(string LayerId) : MacroEventTrigger;

    /// <summary>
    /// A slide of the presentation goes live on a layer (null: any slide layer); with <paramref name="SlideId"/>, that slide only.
    /// Fires when the live (presentation, slide) pair of the layer changes; retaking the slide that is already live does not fire (intended).
    /// </summary>
    public sealed record PresentationWentLive(string ContentRelativePath, string? LayerId = null, string? SlideId = null) : MacroEventTrigger;

    /// <summary>A Look becomes the active audience Look (the active Look id changes to it).</summary>
    public sealed record LookActivated(string LookId) : MacroEventTrigger;

    /// <summary>
    /// A session variable changes value. With <paramref name="When"/>, only when <paramref name="When"/> is true; Detect
    /// evaluates it against <c>after.Variables</c> only (no live state). Requires: <paramref name="When"/> holds only
    /// VariableCompare, All, Any, and Not conditions (else the validator returns InvalidParameter).
    /// </summary>
    public sealed record VariableChanged(string Name, MacroCondition? When = null) : MacroEventTrigger;

    /// <summary>
    /// Local clock time on the listed days (null or empty: every day). Fires when <c>before.LocalTime &lt; Time &lt;= after.LocalTime</c>
    /// on a listed day of <c>after.LocalTime</c>. No catch-up: when the app starts after the time, it does not fire that day.
    /// A backward clock jump does not refire it within <see cref="MinInterval"/>.
    /// </summary>
    public sealed record AtTime(TimeOnly Time, IReadOnlyList<DayOfWeek>? Days = null) : MacroEventTrigger;
}

/// <summary>Reads and writes <see cref="MacroEventTrigger"/> by its <c>kind</c> discriminator (camelCase of the record name).</summary>
public sealed class MacroEventTriggerJsonConverter : JsonConverter<MacroEventTrigger>
{
    /// <inheritdoc />
    public override MacroEventTrigger? Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
        MacroTriggerJson.Read(System.Text.Json.JsonElement.ParseValue(ref reader));

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, MacroEventTrigger value, System.Text.Json.JsonSerializerOptions options) =>
        MacroTriggerJson.Write(writer, value);
}

/// <summary>A consistent read of all macros and collections, keyed by id (case-insensitive).</summary>
/// <param name="Macros">Macros by id.</param>
/// <param name="Collections">Collections in panel order.</param>
/// <param name="Version">Increases on every library change.</param>
public sealed record MacroCatalog(
    IReadOnlyDictionary<string, MacroDefinition> Macros,
    IReadOnlyList<MacroCollection> Collections,
    long Version)
{
    /// <summary>
    /// Stored macro elements that did not read (a JSON error, or a <c>schemaVersion</c> above <see cref="MacroDefinition.CurrentSchemaVersion"/>),
    /// in file order. They never run (Rejected with Unreadable) and are written back unchanged, in place, on every save.
    /// </summary>
    public IReadOnlyList<UnreadableMacro> Unreadable { get; init; } = Array.Empty<UnreadableMacro>();

    /// <summary>An empty catalog.</summary>
    public static MacroCatalog Empty { get; } = new(
        new Dictionary<string, MacroDefinition>(StringComparer.OrdinalIgnoreCase),
        Array.Empty<MacroCollection>(),
        0);
}

/// <summary>A stored macro element the library could not read. Kept so a save never loses it.</summary>
/// <param name="Id">The element's <c>id</c> when it could be read, else null.</param>
/// <param name="RawJson">The whole stored element, written back byte-for-byte on save at its original position.</param>
/// <param name="Reason">Plain words for the operator, for example "schemaVersion 3 is newer than this build".</param>
public sealed record UnreadableMacro(string? Id, string RawJson, string Reason);

/// <summary>
/// Reads one element of <c>Show.json</c> <c>macros</c>. Target storage type of <c>ShowConfig.Macros</c>.
/// Ensures, by <c>schemaVersion</c>: 2 reads as written; 1 reads as legacy. Without <c>schemaVersion</c>: an element with
/// <c>actions</c> reads as version 2; an element with <c>commandIds</c> or <c>commands</c> and no <c>actions</c> reads as legacy;
/// any other element (for example only <c>id</c> and <c>name</c>) reads as version 2 with no actions. Legacy reads as
/// <see cref="ShowMacroDefinition"/> and returns <see cref="MacroLegacyUpgrade.Upgrade"/>.
/// Ensures: a <c>schemaVersion</c> above <see cref="MacroDefinition.CurrentSchemaVersion"/> throws <c>JsonException</c>, and the
/// library keeps the element as <see cref="UnreadableMacro"/>. Writing always writes version 2.
/// Ensures (all macro converters): work with default <c>JsonSerializerOptions</c>: they read and write camelCase enum names and <c>TimeOnly</c> as <c>HH:mm</c> themselves;
/// the <c>kind</c> discriminator matches ordinally (case-sensitive); an <see cref="UnsupportedMacroAction"/> with no usable id gets <c>unsupported-{index}</c> from this converter.
/// </summary>
public sealed class MacroDefinitionJsonConverter : JsonConverter<MacroDefinition>
{
    /// <inheritdoc />
    public override MacroDefinition? Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
        MacroDefinitionJson.Read(System.Text.Json.JsonElement.ParseValue(ref reader));

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, MacroDefinition value, System.Text.Json.JsonSerializerOptions options) =>
        MacroDefinitionJson.Write(writer, value);
}

/// <summary>Upgrades the legacy stored shape (<see cref="ShowMacroDefinition"/>, schema version 1).</summary>
public static class MacroLegacyUpgrade
{
    /// <summary>
    /// Ensures: each legacy command maps in order (<c>commands</c> first, then <c>commandIds</c>, as the old runner did):
    /// <c>clearGroup</c> → <see cref="ClearGroupAction"/>; <c>clearLayer</c> → <see cref="ClearLayersAction"/> with one layer id;
    /// <c>message</c> → <see cref="MessageAction"/> (Show); <c>prop</c> → <see cref="PropAction"/> (Show);
    /// <c>clear-all</c> (bare id, <c>clearGroup:</c> prefix, or a <c>clearGroup</c> command target id; case-insensitive) → <see cref="ClearAllAction"/>;
    /// <c>stageLayout</c> → <see cref="SetStageLayoutAction"/> (<c>screenId</c> is the screen, <c>targetId</c> the layout); <c>timer</c> → <see cref="TimerAction"/> (Start);
    /// <c>commandIds</c> prefixes <c>clear:</c> (a layer, as <c>clearLayer</c>), <c>clearGroup:</c>, <c>message:</c>, <c>prop:</c>, <c>timer:</c>, and a bare id
    /// (a clear group). An unknown legacy kind becomes <see cref="UnsupportedMacroAction"/> with <c>RawJson</c> synthesized as
    /// <c>{"id":"legacy-{index}","kind":"legacy.{originalKind}","legacy":&lt;the original command object&gt;}</c>, so it reads again as an unsupported action. Macro id, name, color, icon,
    /// and the single collection id carry over (a null collection id gives an empty <see cref="MacroDefinition.CollectionIds"/>).
    /// Action ids are deterministic: <c>legacy-{index}</c>, the 0-based index in the upgraded list (legacy command ids are not kept).
    /// Retrigger is <see cref="MacroRetriggerPolicy.Restart"/>, RunOnStartup false, no event triggers. Never throws for a well-formed legacy record.
    /// </summary>
    public static MacroDefinition Upgrade(ShowMacroDefinition legacy) => MacroLegacyUpgradeBuilder.Upgrade(legacy);
}
