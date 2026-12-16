using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// Validates one macro against a catalog without running or dispatching anything (I126). Structure errors (cycle, depth, size,
/// action ids, schema id rules, trigger shape) refuse the macro. Shape findings, missing handlers, and unresolved references are warnings.
/// </summary>
/// <remarks>
/// Reference warnings skip audio cue, media item, playlist, and playlist item ids: their catalog methods are not built yet (C811).
/// Conditions are not checked for unresolved references; only their id rules are checked.
/// A <see cref="RunMacroAction"/> to an unreadable macro is treated like one to an unknown id: not an error for the holder.
/// </remarks>
public sealed class MacroValidator(IMacroActionHandlerRegistry handlers, IMacroReferenceCatalog references) : IMacroValidator
{
    private readonly IMacroActionHandlerRegistry _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
    private readonly IMacroReferenceCatalog _references = references ?? throw new ArgumentNullException(nameof(references));

    /// <inheritdoc />
    public MacroValidationResult Validate(string macroId, MacroCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(macroId))
            return new MacroValidationResult(MacroValidationError.UnknownMacroId, macroId, "No macro has this id.");

        MacroDefinition? macro = MacroValidationWalk.Find(catalog, macroId);
        if (macro is not null)
            return new MacroValidationWalk(catalog, _handlers, _references).Run(macro);

        return catalog.Unreadable.Any(entry => string.Equals(entry.Id, macroId, StringComparison.OrdinalIgnoreCase))
            ? new MacroValidationResult(MacroValidationError.Unreadable, macroId, "The macro could not be read.")
            : new MacroValidationResult(MacroValidationError.UnknownMacroId, macroId, "No macro has this id.");
    }
}

/// <summary>One validation pass over one top-level macro. Stops at the first error; collects warnings on the way.</summary>
internal sealed class MacroValidationWalk(MacroCatalog catalog, IMacroActionHandlerRegistry handlers, IMacroReferenceCatalog references)
{
    private readonly List<MacroValidationResult> _warnings = [];
    private readonly HashSet<string> _actionIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _chain = [];
    private MacroValidationResult? _error;
    private int _count;

    /// <summary>Finds a readable macro by id, case-insensitively.</summary>
    public static MacroDefinition? Find(MacroCatalog catalog, string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        return catalog.Macros.TryGetValue(id, out MacroDefinition? exact)
            ? exact
            : catalog.Macros.Values.FirstOrDefault(macro => string.Equals(macro.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Walks the macro, then its event triggers.</summary>
    public MacroValidationResult Run(MacroDefinition macro)
    {
        _chain.Add(macro.Id);
        bool valid = Walk(macro.Actions, macro.Id, 1, holder: true) && CheckTriggers(macro);
        return valid
            ? new MacroValidationResult(MacroValidationError.None) { Warnings = _warnings }
            : _error! with { Warnings = _warnings };
    }

    private bool Walk(IReadOnlyList<MacroAction>? actions, string path, int level, bool holder)
    {
        foreach (MacroAction action in actions ?? [])
        {
            if (!Visit(action, $"{path}/{action.Id}", level, holder))
                return false;
        }

        return true;
    }

    private bool Visit(MacroAction action, string path, int level, bool holder) =>
        (!holder || CheckHolder(action, path)) && CheckLimits(action, path, level) && Descend(action, path, level, holder);

    // Checks that apply to the macro that holds the actions, not to the macros it runs.
    private bool CheckHolder(MacroAction action, string path)
    {
        bool empty = string.IsNullOrEmpty(action.Id);
        if (empty || !_actionIds.Add(action.Id))
            return Fail(MacroValidationError.DuplicateActionId, path, empty ? "An action id is empty." : $"The action id '{action.Id}' is used twice.");

        string? problem = MacroIdRules.Problem(action);
        if (problem is not null)
            return Fail(MacroValidationError.InvalidParameter, path, problem);

        if (action.Enabled)
            AddWarnings(action, path);

        return true;
    }

    // Order at one action: cycle, depth, size.
    private bool CheckLimits(MacroAction action, string path, int level)
    {
        MacroDefinition? target = action is RunMacroAction run ? Find(catalog, run.MacroId) : null;
        if (target is not null && _chain.Contains(target.Id, StringComparer.OrdinalIgnoreCase))
            return Fail(MacroValidationError.MacroCycle, path, $"Macro '{target.Id}' runs itself: {string.Join(" > ", _chain)} > {target.Id}.");

        if ((target is not null || action is IfAction) && level + 1 > MacroLimits.MaxNestingDepth)
            return Fail(MacroValidationError.NestingTooDeep, path, $"Nesting is deeper than {MacroLimits.MaxNestingDepth} levels.");

        return ++_count <= MacroLimits.MaxExpandedActions
            || Fail(MacroValidationError.TooManyActions, path, $"The macro expands to more than {MacroLimits.MaxExpandedActions} actions.");
    }

    private bool Descend(MacroAction action, string path, int level, bool holder)
    {
        if (action is IfAction branch)
            return Walk(branch.Then, $"{path}/then", level + 1, holder) && Walk(branch.Else, $"{path}/else", level + 1, holder);

        MacroDefinition? target = action is RunMacroAction run ? Find(catalog, run.MacroId) : null;
        return target is null || WalkNested(target, path, level);
    }

    private bool WalkNested(MacroDefinition target, string path, int level)
    {
        _chain.Add(target.Id);
        try
        {
            return Walk(target.Actions, $"{path}/{target.Id}", level + 1, holder: false);
        }
        finally
        {
            _chain.RemoveAt(_chain.Count - 1);
        }
    }

    private bool CheckTriggers(MacroDefinition macro)
    {
        for (int index = 0; index < macro.EventTriggers.Count; index++)
        {
            MacroEventTrigger trigger = macro.EventTriggers[index];
            string path = $"{macro.Id}/eventTriggers/{index}";
            string? problem = MacroIdRules.Problem(trigger);
            if (problem is not null)
                return Fail(MacroValidationError.InvalidParameter, path, problem);

            if (trigger.MinInterval < MacroLimits.MinTriggerInterval)
                _warnings.Add(new MacroValidationResult(MacroValidationError.InvalidParameter, path, "MinInterval is under the floor and is clamped up (I168)."));
        }

        return true;
    }

    private void AddWarnings(MacroAction action, string path)
    {
        if (handlers.TryGet(action.GetType(), out IMacroActionHandler handler))
            AddShapeWarning(handler.ValidateShape(action), path);
        else if (action is not UnsupportedMacroAction && !MacroEngineNativeKinds.Types.Contains(action.GetType()))
            _warnings.Add(new MacroValidationResult(MacroValidationError.NoHandler, path, $"No handler for kind {action.Kind}."));

        foreach (string missing in MacroIdRules.Unresolved(action, references))
            _warnings.Add(new MacroValidationResult(MacroValidationError.UnresolvedReference, path, $"{missing} does not exist."));
    }

    private void AddShapeWarning(MacroValidationResult shape, string path)
    {
        if (!shape.IsValid)
            _warnings.Add(new MacroValidationResult(shape.Error, shape.Path ?? path, shape.Message));
    }

    private bool Fail(MacroValidationError error, string path, string message)
    {
        _error = new MacroValidationResult(error, path, message);
        return false;
    }
}

/// <summary>Maps one closed-hierarchy type to one read function, so no member switches over every kind (I132).</summary>
internal sealed class TypeTable<TBase, TResult>
    where TBase : class
{
    private readonly Dictionary<Type, Func<TBase, TResult>> _map = [];

    public TypeTable<TBase, TResult> Add<T>(Func<T, TResult> read)
        where T : TBase
    {
        _map[typeof(T)] = value => read((T)value);
        return this;
    }

    public bool TryGet(TBase value, out Func<TBase, TResult> read) => _map.TryGetValue(value.GetType(), out read!);
}

/// <summary>
/// The schema id rules (an id the schema needs may not be empty; a reference id may be empty but not white space only) and the
/// reference lookups, one table row per action, condition, or trigger kind.
/// </summary>
internal static class MacroIdRules
{
    private static readonly TypeTable<MacroCondition, IEnumerable<string?>> ConditionIds = new TypeTable<MacroCondition, IEnumerable<string?>>()
        .Add<MacroCondition.LayerOccupied>(c => [c.LayerId])
        .Add<MacroCondition.LayerShows>(c => [c.ContentRelativePath])
        .Add<MacroCondition.LookActive>(c => [c.LookId])
        .Add<MacroCondition.TimerIs>(c => [c.TimerId])
        .Add<MacroCondition.VariableCompare>(c => [c.Name])
        .Add<MacroCondition.All>(c => c.Conditions.SelectMany(IdsOf))
        .Add<MacroCondition.Any>(c => c.Conditions.SelectMany(IdsOf))
        .Add<MacroCondition.Not>(c => IdsOf(c.Condition));

    private static readonly TypeTable<MacroAction, IEnumerable<string?>> RequiredIds = new TypeTable<MacroAction, IEnumerable<string?>>()
        .Add<ClearLayersAction>(a => NonEmpty(a.LayerIds))
        .Add<TakeSlideAction>(a => PresentationIds(a.Presentation).Concat(SlideIds(a.Slide)))
        .Add<IfAction>(a => IdsOf(a.Condition))
        .Add<WaitUntilAction>(a => IdsOf(a.Condition));

    private static readonly TypeTable<MacroAction, IEnumerable<string?>> ReferenceIds = new TypeTable<MacroAction, IEnumerable<string?>>()
        .Add<ClearGroupAction>(a => [a.ClearGroupId])
        .Add<SetLookAction>(a => [a.LookId])
        .Add<SetStageLayoutAction>(a => [a.ScreenId, a.LayoutId])
        .Add<TimerAction>(a => [a.TimerId])
        .Add<MessageAction>(a => [a.MessageId])
        .Add<PropAction>(a => [a.PropId])
        .Add<AudioCueAction>(a => [a.AudioCueId])
        .Add<MediaItemAction>(a => [a.MediaItemId])
        .Add<RunMacroAction>(a => [a.MacroId])
        .Add<TakePlaylistItemAction>(a => [a.PlaylistId])
        .Add<SetVariableAction>(a => [a.Name])
        .Add<SetSlideDestinationAction>(a => [a.LayerId])
        .Add<VideoInputAction>(a => [a.InputId])
        .Add<MidiOutAction>(a => [a.DeviceId]);

    // Audio cue, media item, playlist, and playlist item are left out: their catalog methods are not built (C811).
    private static readonly TypeTable<MacroAction, Func<IMacroReferenceCatalog, IEnumerable<string>>> Resolvable =
        new TypeTable<MacroAction, Func<IMacroReferenceCatalog, IEnumerable<string>>>()
            .Add<ClearLayersAction>(a => r => Layers(a.LayerIds, r))
            .Add<ReleaseClearAction>(a => r => Layers(a.LayerIds, r))
            .Add<ClearGroupAction>(a => r => Missing("Clear group", a.ClearGroupId, r.ClearGroupExists))
            .Add<SetLookAction>(a => r => Missing("Look", a.LookId, r.LookExists))
            .Add<SetStageLayoutAction>(a => r => Missing("Stage screen", a.ScreenId, r.StageScreenExists)
                .Concat(Missing("Stage layout", a.LayoutId, layout => r.StageLayoutExists(a.ScreenId, layout))))
            .Add<TimerAction>(a => r => Missing("Timer", a.TimerId, r.TimerExists))
            .Add<MessageAction>(a => r => Missing("Message", a.MessageId, r.MessageExists))
            .Add<PropAction>(a => r => Missing("Prop", a.PropId, r.PropExists))
            .Add<MediaItemAction>(a => r => Missing("Layer", a.LayerId, r.LayerExists))
            .Add<TakeSlideAction>(a => r => Missing("Layer", a.LayerId, r.LayerExists).Concat(LiveLayer(a.Presentation, r)))
            .Add<NextBuildAction>(a => r => Missing("Layer", a.LayerId, r.LayerExists))
            .Add<SetSlideDestinationAction>(a => r => Missing("Layer", a.LayerId, r.LayerExists))
            .Add<VideoInputAction>(a => r => Missing("Live input", a.InputId, r.LiveInputExists).Concat(Missing("Layer", a.LayerId, r.LayerExists)));

    private static readonly TypeTable<MacroEventTrigger, IEnumerable<string?>> TriggerIds = new TypeTable<MacroEventTrigger, IEnumerable<string?>>()
        .Add<MacroEventTrigger.TimerEnded>(t => [t.TimerId])
        .Add<MacroEventTrigger.LayerBecameEmpty>(t => [t.LayerId])
        .Add<MacroEventTrigger.LayerBecameOccupied>(t => [t.LayerId])
        .Add<MacroEventTrigger.PresentationWentLive>(t => [t.ContentRelativePath])
        .Add<MacroEventTrigger.LookActivated>(t => [t.LookId])
        .Add<MacroEventTrigger.VariableChanged>(t => new[] { t.Name }.Concat(IdsOf(t.When)));

    /// <summary>The first schema id problem of an action, or null.</summary>
    public static string? Problem(MacroAction action) =>
        IsWhiteSpaceOnly(action.Id) ? "The action id has only white space."
        : Read(RequiredIds, action).Any(string.IsNullOrWhiteSpace) ? "An id that the schema needs is empty or has only white space."
        : Read(ReferenceIds, action).Any(IsWhiteSpaceOnly) ? "A reference id has only white space."
        : null;

    /// <summary>The first schema id or shape problem of an event trigger, or null.</summary>
    public static string? Problem(MacroEventTrigger trigger) =>
        Read(TriggerIds, trigger).Any(string.IsNullOrWhiteSpace) ? "A trigger id is empty or has only white space."
        : trigger is MacroEventTrigger.VariableChanged { When: { } when } && !OnlyVariableConditions(when) ? "A variable trigger condition may hold only VariableCompare, All, Any, and Not."
        : null;

    /// <summary>Descriptions of the references of an enabled action that the catalog does not resolve. Empty ids are placeholders and are skipped.</summary>
    public static IEnumerable<string> Unresolved(MacroAction action, IMacroReferenceCatalog references) =>
        Resolvable.TryGet(action, out Func<MacroAction, Func<IMacroReferenceCatalog, IEnumerable<string>>>? read) ? read(action)(references) : [];

    private static IEnumerable<string?> Read<T>(TypeTable<T, IEnumerable<string?>> table, T value)
        where T : class =>
        table.TryGet(value, out Func<T, IEnumerable<string?>>? read) ? read(value) : [];

    private static IEnumerable<string?> IdsOf(MacroCondition? condition) =>
        condition is null ? [] : Read(ConditionIds, condition);

    private static IEnumerable<string?> NonEmpty(IReadOnlyList<string> ids) => ids.Count == 0 ? [string.Empty] : ids;

    private static IEnumerable<string?> PresentationIds(PresentationRef presentation) =>
        presentation is PresentationRef.ByPath byPath ? [byPath.ContentRelativePath] : [];

    private static IEnumerable<string?> SlideIds(SlideRef slide) => slide switch
    {
        SlideRef.ById byId => [byId.SlideId],
        SlideRef.ByGroup byGroup => [byGroup.GroupLabel],
        _ => [],
    };

    private static bool IsWhiteSpaceOnly(string? value) => value is { Length: > 0 } && string.IsNullOrWhiteSpace(value);

    private static bool OnlyVariableConditions(MacroCondition condition) => condition switch
    {
        MacroCondition.VariableCompare => true,
        MacroCondition.All all => all.Conditions.All(OnlyVariableConditions),
        MacroCondition.Any any => any.Conditions.All(OnlyVariableConditions),
        MacroCondition.Not not => OnlyVariableConditions(not.Condition),
        _ => false,
    };

    private static IEnumerable<string> Layers(IReadOnlyList<string> layerIds, IMacroReferenceCatalog references) =>
        layerIds.SelectMany(id => Missing("Layer", id, references.LayerExists));

    private static IEnumerable<string> LiveLayer(PresentationRef presentation, IMacroReferenceCatalog references) =>
        presentation is PresentationRef.Live live ? Missing("Layer", live.LayerId, references.LayerExists) : [];

    private static IEnumerable<string> Missing(string what, string? id, Func<string, bool> exists) =>
        string.IsNullOrWhiteSpace(id) || exists(id) ? [] : [$"{what} '{id}'"];
}
