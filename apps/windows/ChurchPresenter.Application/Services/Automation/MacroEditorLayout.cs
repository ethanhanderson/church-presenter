using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

// The macro editor's list layout, testable without WinUI (C808). The host action list shows these rows; drag, Add, and the
// validation markers map back to MacroDraftEdits through them. Pure: no member reads or writes the library.

/// <summary>What a row of the flattened editor list shows.</summary>
public enum MacroEditorRowKind
{
    /// <summary>One action of the draft.</summary>
    Action,

    /// <summary>The header of one branch of an <see cref="IfAction"/>; a drop target for an empty branch.</summary>
    BranchHeader,
}

/// <summary>One row of the flattened action list.</summary>
/// <param name="Kind">Action or branch header.</param>
/// <param name="Action">The action; for a branch header, the <see cref="IfAction"/> that owns the branch.</param>
/// <param name="Depth">0 at top level; 1 or more inside If branches. A branch header has the depth of its children.</param>
/// <param name="Slot">The list the action sits in; for a branch header, the branch it heads.</param>
/// <param name="Index">The index of the action in <paramref name="Slot"/>; 0 for a branch header.</param>
public sealed record MacroEditorRow(MacroEditorRowKind Kind, MacroAction Action, int Depth, MacroActionSlot Slot, int Index)
{
    /// <summary>The action id the row stands for; for a branch header, <c>{ifId}#then</c> or <c>{ifId}#else</c>.</summary>
    public string Key => Kind == MacroEditorRowKind.Action ? Action.Id : $"{Action.Id}#{Slot.Branch.ToString().ToLowerInvariant()}";
}

/// <summary>A place in the draft: a list and an index in it.</summary>
/// <param name="Slot">The list.</param>
/// <param name="Index">The index in the list.</param>
public readonly record struct MacroEditorTarget(MacroActionSlot Slot, int Index);

/// <summary>One "Move to" choice of the keyboard move.</summary>
/// <param name="Key">A stable key (<c>top</c>, <c>{ifId}#then</c>, <c>{ifId}#else</c>) for the UI Automation id.</param>
/// <param name="Label">The operator-facing text.</param>
/// <param name="Target">Where the action goes, counted after it is taken out.</param>
public sealed record MacroMoveTarget(string Key, string Label, MacroEditorTarget Target);

/// <summary>
/// Flattens a draft for the editor list and maps list positions and validation paths back to the draft (C808).
/// Ensures (all): pure; ids compare case-insensitively, as in <see cref="MacroDraftEdits"/>.
/// </summary>
public static class MacroEditorLayout
{
    private const string TriggerSegment = "eventTriggers/";

    /// <summary>
    /// The rows of the draft, depth first: each If action is followed by a Then header, its Then actions, an Else header, and its Else actions.
    /// </summary>
    public static IReadOnlyList<MacroEditorRow> Flatten(MacroDefinition macro)
    {
        ArgumentNullException.ThrowIfNull(macro);
        List<MacroEditorRow> rows = [];
        AddRows(rows, macro.Actions, MacroActionSlot.TopLevel, 0);
        return rows;
    }

    /// <summary>
    /// The id of the draft action that a validator path names (<c>{macroId}/{actionId}/then/{actionId}…</c>), or null.
    /// Ensures: walks the segments down the draft tree and stops at the first segment outside it, so a path into a nested
    /// <see cref="RunMacroAction"/> macro names the Run Macro action.
    /// </summary>
    public static string? ActionIdForPath(MacroDefinition macro, string? path)
    {
        ArgumentNullException.ThrowIfNull(macro);
        if (RelativePath(macro, path) is not { } relative)
            return null;

        var walk = new PathWalk(macro.Actions);
        foreach (string segment in relative.Split('/'))
        {
            if (!walk.Advance(segment))
                break;
        }

        return walk.Found;
    }

    /// <summary>The event trigger index that a validator path names (<c>{macroId}/eventTriggers/{index}</c>), or null.</summary>
    public static int? TriggerIndexForPath(MacroDefinition macro, string? path)
    {
        ArgumentNullException.ThrowIfNull(macro);
        string? relative = RelativePath(macro, path);
        if (relative is null || !relative.StartsWith(TriggerSegment, StringComparison.Ordinal))
            return null;

        return int.TryParse(relative.AsSpan(TriggerSegment.Length), out int index) ? index : null;
    }

    /// <summary>
    /// Where a new action goes for Add: after the selected action in its list; at the start of a selected branch; at the end of the
    /// top-level list when nothing is selected or the key is unknown.
    /// </summary>
    public static MacroEditorTarget InsertTarget(MacroDefinition macro, string? selectedKey)
    {
        ArgumentNullException.ThrowIfNull(macro);
        MacroEditorRow? row = Flatten(macro).FirstOrDefault(candidate => KeyEquals(candidate.Key, selectedKey));
        return row switch
        {
            null => new MacroEditorTarget(MacroActionSlot.TopLevel, macro.Actions.Count),
            { Kind: MacroEditorRowKind.BranchHeader } => new MacroEditorTarget(row.Slot, 0),
            _ => new MacroEditorTarget(row.Slot, row.Index + 1),
        };
    }

    /// <summary>
    /// Where a drop before row <paramref name="rowIndex"/> of <paramref name="rows"/> puts the action: before that action in its list, at the start of a
    /// branch header's branch, or (an index at or past the end) at the end of the top-level list. With <paramref name="movedActionId"/>, the index counts
    /// the target list after that action is taken out, as <see cref="MacroDraftEdits.Move"/> requires. Returns null when the target is inside the moved
    /// action or is the moved action itself.
    /// </summary>
    public static MacroEditorTarget? DropTarget(MacroDefinition macro, IReadOnlyList<MacroEditorRow> rows, int rowIndex, string? movedActionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(rows);
        MacroEditorTarget target = rowIndex >= 0 && rowIndex < rows.Count
            ? RowTarget(rows[rowIndex])
            : new MacroEditorTarget(MacroActionSlot.TopLevel, macro.Actions.Count);
        if (movedActionId is null)
            return target;

        return InsideMoved(macro, target.Slot, movedActionId) ? null : AfterRemoval(macro, target, movedActionId);
    }

    /// <summary>
    /// Where a drop in the gap before row <paramref name="gapIndex"/> of <paramref name="rows"/> (the gap after the row above) puts the action:
    /// after the action above in its list, or at the start of the branch whose header is above. Below the last action of a branch that is also the
    /// end of its If block, a <paramref name="depthHint"/> (the pointer's indent level) lower than that depth moves the drop out, after the If, one
    /// level per step. So every branch end and every place after an If is reachable. With <paramref name="movedActionId"/>, the index counts the
    /// target list after that action is taken out (<see cref="MacroDraftEdits.Move"/>); null when the target is inside the moved action.
    /// </summary>
    public static MacroEditorTarget? GapTarget(MacroDefinition macro, IReadOnlyList<MacroEditorRow> rows, int gapIndex, int depthHint, string? movedActionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(rows);
        int gap = Math.Clamp(gapIndex, 0, rows.Count);
        MacroEditorTarget target = gap == 0 ? new MacroEditorTarget(MacroActionSlot.TopLevel, 0) : Climb(rows, gap, depthHint);
        if (movedActionId is null)
            return target;

        return InsideMoved(macro, target.Slot, movedActionId) ? null : AfterRemoval(macro, target, movedActionId);
    }

    /// <summary>
    /// The places an action can move to with the keyboard ("Move to"): the end of the top-level list, then the end of the Then and the Else
    /// branch of each If action, in list order. Skips the action's own branches and those inside it. Indexes count after the action is taken out.
    /// </summary>
    public static IReadOnlyList<MacroMoveTarget> MoveTargets(MacroDefinition macro, string actionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        if (MacroActionTree.Find(macro.Actions, actionId) is null)
            return [];

        List<MacroMoveTarget> targets = [EndOf(macro, MacroActionSlot.TopLevel, "top", "Top level (end)", actionId)];
        int ordinal = 0;
        foreach (IfAction branch in Flatten(macro).Where(row => row.Kind == MacroEditorRowKind.Action).Select(row => row.Action).OfType<IfAction>())
        {
            ordinal++;
            if (InsideMoved(macro, new MacroActionSlot(branch.Id, MacroIfBranch.Then), actionId))
                continue;

            string name = string.IsNullOrWhiteSpace(branch.Note) ? $"If {ordinal}" : $"If {ordinal} ({branch.Note.Trim()})";
            targets.Add(EndOf(macro, new MacroActionSlot(branch.Id, MacroIfBranch.Then), $"{branch.Id}#then", $"{name}: Then (end)", actionId));
            targets.Add(EndOf(macro, new MacroActionSlot(branch.Id, MacroIfBranch.Else), $"{branch.Id}#else", $"{name}: Else (end)", actionId));
        }

        return targets;
    }

    /// <summary>
    /// The target that moves the action one place up (<paramref name="delta"/> -1) or down (+1) in its own list, or null at the edge or for an unknown id.
    /// </summary>
    public static MacroEditorTarget? StepTarget(MacroDefinition macro, string actionId, int delta)
    {
        ArgumentNullException.ThrowIfNull(macro);
        MacroEditorRow? row = Flatten(macro).FirstOrDefault(candidate => candidate.Kind == MacroEditorRowKind.Action && KeyEquals(candidate.Action.Id, actionId));
        if (row is null)
            return null;

        int next = row.Index + delta;
        return next < 0 || next >= ListOf(macro, row.Slot).Count ? null : new MacroEditorTarget(row.Slot, next);
    }

    /// <summary>
    /// Appends (<paramref name="index"/> equal to the count), replaces, or removes (<paramref name="trigger"/> null) one event trigger.
    /// The index keys the trigger fire log (I168). Requires: <paramref name="index"/> is 0 to the count, and a null trigger names an existing index
    /// (else <see cref="ArgumentOutOfRangeException"/>).
    /// </summary>
    public static MacroDefinition SetTrigger(MacroDefinition macro, int index, MacroEventTrigger? trigger)
    {
        ArgumentNullException.ThrowIfNull(macro);
        List<MacroEventTrigger> triggers = [.. macro.EventTriggers];
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, trigger is null ? triggers.Count - 1 : triggers.Count);
        if (trigger is null)
            triggers.RemoveAt(index);
        else if (index == triggers.Count)
            triggers.Add(trigger);
        else
            triggers[index] = trigger;

        return macro with { EventTriggers = triggers };
    }

    private static void AddRows(List<MacroEditorRow> rows, IReadOnlyList<MacroAction> actions, MacroActionSlot slot, int depth)
    {
        for (int index = 0; index < actions.Count; index++)
        {
            MacroAction action = actions[index];
            rows.Add(new MacroEditorRow(MacroEditorRowKind.Action, action, depth, slot, index));
            if (action is IfAction branch)
                AddBranches(rows, branch, depth + 1);
        }
    }

    private static void AddBranches(List<MacroEditorRow> rows, IfAction branch, int depth)
    {
        var then = new MacroActionSlot(branch.Id, MacroIfBranch.Then);
        rows.Add(new MacroEditorRow(MacroEditorRowKind.BranchHeader, branch, depth, then, 0));
        AddRows(rows, branch.Then, then, depth);
        var other = new MacroActionSlot(branch.Id, MacroIfBranch.Else);
        rows.Add(new MacroEditorRow(MacroEditorRowKind.BranchHeader, branch, depth, other, 0));
        AddRows(rows, branch.Else ?? [], other, depth);
    }

    private static string? RelativePath(MacroDefinition macro, string? path)
    {
        string prefix = macro.Id + "/";
        return path is not null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : null;
    }

    // The place after the row above the gap, moved out one If block per level while the pointer is left of it and the block ends at the gap.
    private static MacroEditorTarget Climb(IReadOnlyList<MacroEditorRow> rows, int gap, int depthHint)
    {
        MacroEditorRow above = rows[gap - 1];
        MacroEditorTarget target = above.Kind == MacroEditorRowKind.BranchHeader ? new MacroEditorTarget(above.Slot, 0) : new MacroEditorTarget(above.Slot, above.Index + 1);
        int depth = above.Depth;
        int nextDepth = gap < rows.Count ? rows[gap].Depth : 0;
        while (depthHint < depth && nextDepth < depth && OwnerRow(rows, target.Slot) is { } owner)
        {
            target = new MacroEditorTarget(owner.Slot, owner.Index + 1);
            depth = owner.Depth;
        }

        return target;
    }

    private static MacroEditorRow? OwnerRow(IReadOnlyList<MacroEditorRow> rows, MacroActionSlot slot) =>
        slot.IfActionId is null ? null : rows.FirstOrDefault(row => row.Kind == MacroEditorRowKind.Action && KeyEquals(row.Action.Id, slot.IfActionId));

    private static MacroMoveTarget EndOf(MacroDefinition macro, MacroActionSlot slot, string key, string label, string movedActionId)
    {
        IReadOnlyList<MacroAction> list = ListOf(macro, slot);
        int count = IndexIn(list, movedActionId) >= 0 ? list.Count - 1 : list.Count;
        return new MacroMoveTarget(key, label, new MacroEditorTarget(slot, count));
    }

    private static MacroEditorTarget RowTarget(MacroEditorRow row) =>
        row.Kind == MacroEditorRowKind.BranchHeader ? new MacroEditorTarget(row.Slot, 0) : new MacroEditorTarget(row.Slot, row.Index);

    private static bool InsideMoved(MacroDefinition macro, MacroActionSlot slot, string movedActionId)
    {
        if (slot.IfActionId is null)
            return false;

        MacroAction? moved = MacroActionTree.Find(macro.Actions, movedActionId);
        return moved is not null && MacroActionTree.IdList([moved]).Contains(slot.IfActionId, StringComparer.OrdinalIgnoreCase);
    }

    private static MacroEditorTarget AfterRemoval(MacroDefinition macro, MacroEditorTarget target, string movedActionId)
    {
        IReadOnlyList<MacroAction> list = ListOf(macro, target.Slot);
        int at = IndexIn(list, movedActionId);
        return at >= 0 && at < target.Index ? target with { Index = target.Index - 1 } : target;
    }

    private static int IndexIn(IReadOnlyList<MacroAction> list, string id)
    {
        for (int index = 0; index < list.Count; index++)
        {
            if (KeyEquals(list[index].Id, id))
                return index;
        }

        return -1;
    }

    private static IReadOnlyList<MacroAction> ListOf(MacroDefinition macro, MacroActionSlot slot)
    {
        if (slot.IfActionId is null)
            return macro.Actions;

        return MacroActionTree.Find(macro.Actions, slot.IfActionId) is IfAction branch
            ? slot.Branch == MacroIfBranch.Then ? branch.Then : branch.Else ?? []
            : [];
    }

    private static bool KeyEquals(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // One walk down a validator path: an action id in the current list, or then/else right after an If action.
    private sealed class PathWalk(IReadOnlyList<MacroAction> root)
    {
        private IReadOnlyList<MacroAction>? _list = root;
        private IfAction? _branch;

        public string? Found { get; private set; }

        public bool Advance(string segment)
        {
            MacroAction? action = _list?.FirstOrDefault(candidate => KeyEquals(candidate.Id, segment));
            if (action is null)
                return EnterBranch(segment);

            Found = action.Id;
            _branch = action as IfAction;
            _list = null;
            return true;
        }

        private bool EnterBranch(string segment)
        {
            IfAction? branch = _branch;
            _branch = null;
            _list = (branch, segment) switch
            {
                ({ } owner, "then") => owner.Then,
                ({ } owner, "else") => owner.Else ?? [],
                _ => null,
            };
            return _list is not null;
        }
    }
}
