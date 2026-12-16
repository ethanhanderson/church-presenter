using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

/// <summary>How the conditions of an editable condition list combine.</summary>
public enum MacroConditionMatch
{
    /// <summary>Every condition is true (<see cref="MacroCondition.All"/>).</summary>
    All,

    /// <summary>At least one condition is true (<see cref="MacroCondition.Any"/>).</summary>
    Any,
}

/// <summary>One row of an editable condition list.</summary>
/// <param name="Condition">A leaf condition (not All, Any, or Not).</param>
/// <param name="Negated">True when the stored row is <c>Not(Condition)</c>.</param>
public sealed record MacroConditionItem(MacroCondition Condition, bool Negated);

/// <summary>
/// The condition leaf kinds and their fields (C808), and the flat list reading of a condition. The editor edits any tree with
/// <see cref="MacroConditionTree"/>; <see cref="TryRead"/> and <see cref="Compose"/> read and write the one-level list form. Pure.
/// </summary>
public static class MacroConditionList
{
    private static readonly IReadOnlyDictionary<string, Func<MacroCondition>> Defaults = new Dictionary<string, Func<MacroCondition>>(StringComparer.Ordinal)
    {
        [nameof(MacroCondition.LayerOccupied)] = () => new MacroCondition.LayerOccupied(BuiltInLayerIds.Slide),
        [nameof(MacroCondition.LayerShows)] = () => new MacroCondition.LayerShows(null, string.Empty),
        [nameof(MacroCondition.LookActive)] = () => new MacroCondition.LookActive(string.Empty),
        [nameof(MacroCondition.TimerIs)] = () => new MacroCondition.TimerIs(string.Empty, MacroTimerState.Running),
        [nameof(MacroCondition.VariableCompare)] = () => new MacroCondition.VariableCompare(string.Empty, MacroCompareOperator.Equal, MacroValue.None),
        [nameof(MacroCondition.TimeOfDay)] = () => new MacroCondition.TimeOfDay(new TimeOnly(0, 0), new TimeOnly(23, 59)),
    };

    private static readonly IReadOnlyDictionary<Type, IReadOnlyList<MacroFieldSpec<MacroCondition>>> Tables = BuildTables();

    /// <summary>The leaf kinds, in menu order.</summary>
    public static IReadOnlyList<MacroChoice> KindChoices { get; } =
    [
        new(nameof(MacroCondition.LayerOccupied), "Layer has content"),
        new(nameof(MacroCondition.LayerShows), "Layer shows presentation"),
        new(nameof(MacroCondition.LookActive), "Look is active"),
        new(nameof(MacroCondition.TimerIs), "Timer state"),
        new(nameof(MacroCondition.VariableCompare), "Variable compare"),
        new(nameof(MacroCondition.TimeOfDay), "Time of day"),
    ];

    /// <summary>
    /// Reads a condition as an editable list. Returns false for a tree this editor cannot show (a group inside a group, or a Not of a group).
    /// Ensures: an All or Any reads as its rows; a single leaf or Not of a leaf reads as one All row.
    /// </summary>
    public static bool TryRead(MacroCondition condition, out MacroConditionMatch match, out IReadOnlyList<MacroConditionItem> items)
    {
        ArgumentNullException.ThrowIfNull(condition);
        (match, IReadOnlyList<MacroCondition> rows) = condition switch
        {
            MacroCondition.All all => (MacroConditionMatch.All, all.Conditions),
            MacroCondition.Any any => (MacroConditionMatch.Any, any.Conditions),
            _ => (MacroConditionMatch.All, (IReadOnlyList<MacroCondition>)[condition]),
        };
        List<MacroConditionItem> read = [.. rows.Select(AsItem).OfType<MacroConditionItem>()];
        items = read;
        return read.Count == rows.Count;
    }

    /// <summary>The condition for a list: <see cref="MacroCondition.All"/> or <see cref="MacroCondition.Any"/> of the rows (a negated row as Not).</summary>
    public static MacroCondition Compose(MacroConditionMatch match, IReadOnlyList<MacroConditionItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        IReadOnlyList<MacroCondition> rows = [.. items.Select(item => item.Negated ? new MacroCondition.Not(item.Condition) : item.Condition)];
        return match == MacroConditionMatch.Any ? new MacroCondition.Any(rows) : new MacroCondition.All(rows);
    }

    /// <summary>The kind key of a leaf (a <see cref="KindChoices"/> key).</summary>
    public static string KindOf(MacroCondition condition) => condition.GetType().Name;

    /// <summary>A new leaf of the kind, or null for an unknown key.</summary>
    public static MacroCondition? CreateDefault(string kind) => Defaults.TryGetValue(kind, out Func<MacroCondition>? create) ? create() : null;

    /// <summary>The fields of a leaf; empty for a group.</summary>
    public static IReadOnlyList<MacroFieldSpec<MacroCondition>> FieldsOf(MacroCondition condition) =>
        Tables.TryGetValue(condition.GetType(), out IReadOnlyList<MacroFieldSpec<MacroCondition>>? fields) ? fields : [];

    private static MacroConditionItem? AsItem(MacroCondition condition) => condition switch
    {
        MacroCondition.Not { Condition: var inner } when IsLeaf(inner) => new MacroConditionItem(inner, true),
        _ when IsLeaf(condition) => new MacroConditionItem(condition, false),
        _ => null,
    };

    private static bool IsLeaf(MacroCondition condition) => condition is not (MacroCondition.All or MacroCondition.Any or MacroCondition.Not);

    private static MacroFieldSpec<MacroCondition> F<TCondition>(string key, string label, MacroFieldKind kind, Func<TCondition, string> read, Func<TCondition, string, TCondition> write)
        where TCondition : MacroCondition =>
        new(key, label, kind, c => read((TCondition)c), (c, v) => write((TCondition)c, v));

    private static Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroCondition>>> BuildTables() => new()
    {
        [typeof(MacroCondition.LayerOccupied)] = [F<MacroCondition.LayerOccupied>("layerId", "Layer", MacroFieldKind.Reference, c => c.LayerId, (c, v) => c with { LayerId = v }) with { Reference = MacroReferenceKind.Layer }],
        [typeof(MacroCondition.LayerShows)] =
        [
            F<MacroCondition.LayerShows>("layerId", "Layer", MacroFieldKind.Reference, c => c.LayerId ?? string.Empty, (c, v) => c with { LayerId = MacroFieldText.OrNull(v) }) with { Reference = MacroReferenceKind.Layer, EmptyLabel = "Any slide layer" },
            F<MacroCondition.LayerShows>("path", "Presentation", MacroFieldKind.Reference, c => c.ContentRelativePath, (c, v) => c with { ContentRelativePath = v }) with { Reference = MacroReferenceKind.Presentation },
            F<MacroCondition.LayerShows>("slideId", "Slide", MacroFieldKind.Reference, c => c.SlideId ?? string.Empty, (c, v) => c with { SlideId = MacroFieldText.OrNull(v) })
                with { Reference = MacroReferenceKind.Slide, EmptyLabel = "Any slide", Context = c => ((MacroCondition.LayerShows)c).ContentRelativePath },
        ],
        [typeof(MacroCondition.LookActive)] = [F<MacroCondition.LookActive>("lookId", "Look", MacroFieldKind.Reference, c => c.LookId, (c, v) => c with { LookId = v }) with { Reference = MacroReferenceKind.Look }],
        [typeof(MacroCondition.TimerIs)] =
        [
            F<MacroCondition.TimerIs>("timerId", "Timer", MacroFieldKind.Reference, c => c.TimerId, (c, v) => c with { TimerId = v }) with { Reference = MacroReferenceKind.Timer },
            F<MacroCondition.TimerIs>("state", "State", MacroFieldKind.Choice, c => c.State.ToString(), (c, v) => c with { State = MacroFieldText.Parse<MacroTimerState>(v) }) with { Choices = MacroFieldText.Choices<MacroTimerState>() },
        ],
        [typeof(MacroCondition.VariableCompare)] =
        [
            F<MacroCondition.VariableCompare>("name", "Variable", MacroFieldKind.Text, c => c.Name, (c, v) => c with { Name = v }),
            F<MacroCondition.VariableCompare>("operator", "Compare", MacroFieldKind.Choice, c => c.Operator.ToString(), (c, v) => c with { Operator = MacroFieldText.Parse<MacroCompareOperator>(v) }) with { Choices = MacroFieldText.Choices<MacroCompareOperator>() },
            F<MacroCondition.VariableCompare>("value", "Value", MacroFieldKind.Text, c => MacroFieldText.Value(c.Value), (c, v) => c with { Value = MacroFieldText.ParseValue(v) }),
        ],
        [typeof(MacroCondition.TimeOfDay)] =
        [
            F<MacroCondition.TimeOfDay>("from", "From (HH:mm)", MacroFieldKind.Time, c => MacroFieldText.Time(c.From), (c, v) => c with { From = MacroFieldText.ParseTime(v) }),
            F<MacroCondition.TimeOfDay>("to", "To (HH:mm)", MacroFieldKind.Time, c => MacroFieldText.Time(c.To), (c, v) => c with { To = MacroFieldText.ParseTime(v) }),
            F<MacroCondition.TimeOfDay>("days", "Days (none for every day)", MacroFieldKind.ReferenceList, c => MacroFieldText.Join(c.Days?.Select(d => d.ToString())), (c, v) => c with { Days = MacroFieldText.ParseDays(v) }) with { Choices = MacroFieldText.DayChoices },
        ],
    };
}

/// <summary>The event trigger editor as data (C806, C808): kinds, defaults, and one field table per trigger type. Pure.</summary>
public static class MacroTriggerFields
{
    private static readonly IReadOnlyDictionary<string, Func<MacroEventTrigger>> Defaults = new Dictionary<string, Func<MacroEventTrigger>>(StringComparer.Ordinal)
    {
        [nameof(MacroEventTrigger.TimerEnded)] = () => new MacroEventTrigger.TimerEnded(string.Empty),
        [nameof(MacroEventTrigger.LayerBecameEmpty)] = () => new MacroEventTrigger.LayerBecameEmpty(BuiltInLayerIds.Slide),
        [nameof(MacroEventTrigger.LayerBecameOccupied)] = () => new MacroEventTrigger.LayerBecameOccupied(BuiltInLayerIds.Slide),
        [nameof(MacroEventTrigger.PresentationWentLive)] = () => new MacroEventTrigger.PresentationWentLive(string.Empty),
        [nameof(MacroEventTrigger.LookActivated)] = () => new MacroEventTrigger.LookActivated(string.Empty),
        [nameof(MacroEventTrigger.VariableChanged)] = () => new MacroEventTrigger.VariableChanged(string.Empty),
        [nameof(MacroEventTrigger.AtTime)] = () => new MacroEventTrigger.AtTime(new TimeOnly(9, 0)),
    };

    private static readonly MacroFieldSpec<MacroEventTrigger> MinIntervalField =
        new("minInterval", "Minimum time between starts (seconds)", MacroFieldKind.Duration, t => MacroFieldText.Seconds(t.MinInterval), (t, v) => t with { MinInterval = MacroFieldText.ParseRequiredSeconds(v) });

    private static readonly IReadOnlyDictionary<Type, IReadOnlyList<MacroFieldSpec<MacroEventTrigger>>> Tables = BuildTables();

    /// <summary>The trigger kinds, in menu order.</summary>
    public static IReadOnlyList<MacroChoice> KindChoices { get; } =
    [
        new(nameof(MacroEventTrigger.TimerEnded), "Timer ends"),
        new(nameof(MacroEventTrigger.LayerBecameEmpty), "Layer becomes empty"),
        new(nameof(MacroEventTrigger.LayerBecameOccupied), "Layer gets content"),
        new(nameof(MacroEventTrigger.PresentationWentLive), "Presentation goes live"),
        new(nameof(MacroEventTrigger.LookActivated), "Look becomes active"),
        new(nameof(MacroEventTrigger.VariableChanged), "Variable changes"),
        new(nameof(MacroEventTrigger.AtTime), "At a time of day"),
    ];

    /// <summary>The kind key of a trigger (a <see cref="KindChoices"/> key).</summary>
    public static string KindOf(MacroEventTrigger trigger) => trigger.GetType().Name;

    /// <summary>The display name of a trigger's kind.</summary>
    public static string LabelOf(MacroEventTrigger trigger) =>
        KindChoices.FirstOrDefault(choice => choice.Key == KindOf(trigger))?.Label ?? KindOf(trigger);

    /// <summary>A new trigger of the kind with <paramref name="minInterval"/>, or null for an unknown key.</summary>
    public static MacroEventTrigger? CreateDefault(string kind, TimeSpan? minInterval = null) =>
        Defaults.TryGetValue(kind, out Func<MacroEventTrigger>? create) ? create() with { MinInterval = minInterval ?? MacroLimits.MinTriggerInterval } : null;

    /// <summary>The fields of a trigger, its own first, then the minimum interval.</summary>
    public static IReadOnlyList<MacroFieldSpec<MacroEventTrigger>> FieldsOf(MacroEventTrigger trigger) =>
        [.. Tables.TryGetValue(trigger.GetType(), out IReadOnlyList<MacroFieldSpec<MacroEventTrigger>>? fields) ? fields : [], MinIntervalField];

    /// <summary>True for a trigger that takes a When filter (<see cref="MacroEventTrigger.VariableChanged"/>).</summary>
    public static bool HasWhen(MacroEventTrigger trigger) => trigger is MacroEventTrigger.VariableChanged;

    /// <summary>The When filter of a Variable Changed trigger, or null (no filter, or another kind).</summary>
    public static MacroCondition? WhenOf(MacroEventTrigger trigger) => (trigger as MacroEventTrigger.VariableChanged)?.When;

    /// <summary>The trigger with a new When filter (null removes it); other kinds come back unchanged.</summary>
    public static MacroEventTrigger WithWhen(MacroEventTrigger trigger, MacroCondition? when) =>
        trigger is MacroEventTrigger.VariableChanged changed ? changed with { When = when } : trigger;

    private static MacroFieldSpec<MacroEventTrigger> F<TTrigger>(string key, string label, MacroFieldKind kind, Func<TTrigger, string> read, Func<TTrigger, string, TTrigger> write)
        where TTrigger : MacroEventTrigger =>
        new(key, label, kind, t => read((TTrigger)t), (t, v) => write((TTrigger)t, v));

    private static Dictionary<Type, IReadOnlyList<MacroFieldSpec<MacroEventTrigger>>> BuildTables() => new()
    {
        [typeof(MacroEventTrigger.TimerEnded)] = [F<MacroEventTrigger.TimerEnded>("timerId", "Timer", MacroFieldKind.Reference, t => t.TimerId, (t, v) => t with { TimerId = v }) with { Reference = MacroReferenceKind.Timer }],
        [typeof(MacroEventTrigger.LayerBecameEmpty)] = [F<MacroEventTrigger.LayerBecameEmpty>("layerId", "Layer", MacroFieldKind.Reference, t => t.LayerId, (t, v) => t with { LayerId = v }) with { Reference = MacroReferenceKind.Layer }],
        [typeof(MacroEventTrigger.LayerBecameOccupied)] = [F<MacroEventTrigger.LayerBecameOccupied>("layerId", "Layer", MacroFieldKind.Reference, t => t.LayerId, (t, v) => t with { LayerId = v }) with { Reference = MacroReferenceKind.Layer }],
        [typeof(MacroEventTrigger.PresentationWentLive)] =
        [
            F<MacroEventTrigger.PresentationWentLive>("path", "Presentation", MacroFieldKind.Reference, t => t.ContentRelativePath, (t, v) => t with { ContentRelativePath = v }) with { Reference = MacroReferenceKind.Presentation },
            F<MacroEventTrigger.PresentationWentLive>("layerId", "Layer", MacroFieldKind.Reference, t => t.LayerId ?? string.Empty, (t, v) => t with { LayerId = MacroFieldText.OrNull(v) }) with { Reference = MacroReferenceKind.Layer, EmptyLabel = "Any slide layer" },
            F<MacroEventTrigger.PresentationWentLive>("slideId", "Slide", MacroFieldKind.Reference, t => t.SlideId ?? string.Empty, (t, v) => t with { SlideId = MacroFieldText.OrNull(v) })
                with { Reference = MacroReferenceKind.Slide, EmptyLabel = "Any slide", Context = t => ((MacroEventTrigger.PresentationWentLive)t).ContentRelativePath },
        ],
        [typeof(MacroEventTrigger.LookActivated)] = [F<MacroEventTrigger.LookActivated>("lookId", "Look", MacroFieldKind.Reference, t => t.LookId, (t, v) => t with { LookId = v }) with { Reference = MacroReferenceKind.Look }],
        [typeof(MacroEventTrigger.VariableChanged)] = [F<MacroEventTrigger.VariableChanged>("name", "Variable", MacroFieldKind.Text, t => t.Name, (t, v) => t with { Name = v })],
        [typeof(MacroEventTrigger.AtTime)] =
        [
            F<MacroEventTrigger.AtTime>("time", "Time (HH:mm)", MacroFieldKind.Time, t => MacroFieldText.Time(t.Time), (t, v) => t with { Time = MacroFieldText.ParseTime(v) }),
            F<MacroEventTrigger.AtTime>("days", "Days (none for every day)", MacroFieldKind.ReferenceList, t => MacroFieldText.Join(t.Days?.Select(d => d.ToString())), (t, v) => t with { Days = MacroFieldText.ParseDays(v) }) with { Choices = MacroFieldText.DayChoices },
        ],
    };
}
