using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

/// <summary>What a row of a flattened condition tree is.</summary>
public enum MacroConditionNodeKind
{
    /// <summary>An All or Any group.</summary>
    Group,

    /// <summary>A leaf condition (layer, look, timer, variable, time).</summary>
    Leaf,
}

/// <summary>One row of a flattened condition tree.</summary>
/// <param name="Path">The child indexes from the root group; empty for the root.</param>
/// <param name="Kind">Group or leaf.</param>
/// <param name="Match">All or Any for a group; All for a leaf.</param>
/// <param name="Negated">True when the stored node is wrapped in an odd number of <see cref="MacroCondition.Not"/>.</param>
/// <param name="Body">The node without its Not wrappers: the leaf, or the All or Any group.</param>
public sealed record MacroConditionNode(IReadOnlyList<int> Path, MacroConditionNodeKind Kind, MacroConditionMatch Match, bool Negated, MacroCondition Body)
{
    /// <summary>The depth: 0 for the root group.</summary>
    public int Depth => Path.Count;

    /// <summary>A stable key of the place in the tree (<c>0.2.1</c>; <c>root</c> for the root).</summary>
    public string Key => Path.Count == 0 ? "root" : string.Join('.', Path);

    /// <summary>True for an All or Any group.</summary>
    public bool IsGroup => Kind == MacroConditionNodeKind.Group;

    /// <summary>True for the root group.</summary>
    public bool IsRoot => Path.Count == 0;
}

/// <summary>
/// The condition tree editor of If, Wait Until, and a Variable Changed When filter, as data (C808): any nesting of All, Any, and Not over leaves.
/// The root is always a group: a stored leaf (or Not of a leaf) reads as an All group with that one child, and the first edit stores it that way.
/// Not is a flag on a node; a double Not reads as no Not. Every edit returns a new condition and keeps every node it does not touch. Pure.
/// Requires (edits): <c>path</c> names an existing node (else <see cref="ArgumentOutOfRangeException"/>); a group path names a group (else <see cref="ArgumentException"/>).
/// </summary>
public static class MacroConditionTree
{
    /// <summary>The root as a group: a group stays; any other condition becomes <c>All[condition]</c>.</summary>
    public static MacroCondition Root(MacroCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return IsGroupBody(Unwrap(condition).Body) ? condition : new MacroCondition.All([condition]);
    }

    /// <summary>The rows of the tree, depth first: each group is followed by its children.</summary>
    public static IReadOnlyList<MacroConditionNode> Flatten(MacroCondition condition)
    {
        List<MacroConditionNode> rows = [];
        AddRows(rows, Root(condition), []);
        return rows;
    }

    /// <summary>The operator-facing title of a row: "All of these are true", "Any of these is true", or the leaf kind label.</summary>
    public static string Title(MacroConditionNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.IsGroup)
            return node.Match == MacroConditionMatch.Any ? "Any of these is true" : "All of these are true";

        string kind = MacroConditionList.KindOf(node.Body);
        return MacroConditionList.KindChoices.FirstOrDefault(choice => choice.Key == kind)?.Label ?? kind;
    }

    /// <summary>Appends a child (a leaf, or a new group) to the group at <paramref name="groupPath"/>.</summary>
    public static MacroCondition Add(MacroCondition condition, IReadOnlyList<int> groupPath, MacroCondition child) =>
        ChangeChildren(condition, groupPath, children => [.. children, child]);

    /// <summary>Removes the node at <paramref name="path"/>. Requires: not the root.</summary>
    public static MacroCondition Remove(MacroCondition condition, IReadOnlyList<int> path) =>
        ChangeChildren(condition, Parent(path), children => path[^1] < children.Count
            ? [.. children.Where((_, index) => index != path[^1])]
            : throw new ArgumentOutOfRangeException(nameof(path)));

    /// <summary>Sets the Not flag of the node; the node itself is kept.</summary>
    public static MacroCondition SetNegated(MacroCondition condition, IReadOnlyList<int> path, bool negated) =>
        Change(condition, path, node => Wrap(Unwrap(node).Body, negated));

    /// <summary>Makes the group at <paramref name="path"/> an All or an Any; its children and its Not flag are kept.</summary>
    public static MacroCondition SetMatch(MacroCondition condition, IReadOnlyList<int> path, MacroConditionMatch match) =>
        Change(condition, path, node =>
        {
            (MacroCondition body, bool negated) = Unwrap(node);
            return Wrap(Group(match, ChildrenOf(body)), negated);
        });

    /// <summary>Replaces the body of the node (a leaf edit); its Not flag is kept.</summary>
    public static MacroCondition ReplaceBody(MacroCondition condition, IReadOnlyList<int> path, MacroCondition body) =>
        Change(condition, path, node => Wrap(body, Unwrap(node).Negated));

    /// <summary>True when the node can move one level in: any node but the root.</summary>
    public static bool CanIndent(MacroConditionNode node) => node is { IsRoot: false };

    /// <summary>True when the node can move one level out: a node inside a group that is not the root.</summary>
    public static bool CanOutdent(MacroConditionNode node) => node is { Depth: >= 2 };

    /// <summary>
    /// Moves the node one level in: to the end of the group just before it, when that sibling is a group; else into a new All group in its place.
    /// Requires: not the root.
    /// </summary>
    public static MacroCondition Indent(MacroCondition condition, IReadOnlyList<int> path) =>
        ChangeChildren(condition, Parent(path), children => IndentIn(children, path[^1]));

    /// <summary>Moves the node out of its group, to the place just after that group. Requires: <see cref="CanOutdent"/>.</summary>
    public static MacroCondition Outdent(MacroCondition condition, IReadOnlyList<int> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(path.Count, 2);
        return ChangeChildren(condition, path.Take(path.Count - 2).ToArray(), children => OutdentFrom(children, path[^2], path[^1]));
    }

    private static void AddRows(List<MacroConditionNode> rows, MacroCondition node, IReadOnlyList<int> path)
    {
        (MacroCondition body, bool negated) = Unwrap(node);
        bool group = IsGroupBody(body);
        MacroConditionMatch match = body is MacroCondition.Any ? MacroConditionMatch.Any : MacroConditionMatch.All;
        rows.Add(new MacroConditionNode(path, group ? MacroConditionNodeKind.Group : MacroConditionNodeKind.Leaf, match, negated, body));
        IReadOnlyList<MacroCondition> children = group ? ChildrenOf(body) : [];
        for (int index = 0; index < children.Count; index++)
            AddRows(rows, children[index], [.. path, index]);
    }

    private static IReadOnlyList<MacroCondition> IndentIn(IReadOnlyList<MacroCondition> children, int index)
    {
        List<MacroCondition> list = [.. children];
        MacroCondition moved = list[index];
        if (index > 0 && Unwrap(list[index - 1]) is { Body: var previous, Negated: var negated } && IsGroupBody(previous))
        {
            list[index - 1] = Wrap(Group(MatchOf(previous), [.. ChildrenOf(previous), moved]), negated);
            list.RemoveAt(index);
        }
        else
        {
            list[index] = new MacroCondition.All([moved]);
        }

        return list;
    }

    private static IReadOnlyList<MacroCondition> OutdentFrom(IReadOnlyList<MacroCondition> children, int groupIndex, int childIndex)
    {
        List<MacroCondition> list = [.. children];
        (MacroCondition group, bool negated) = Unwrap(list[groupIndex]);
        IReadOnlyList<MacroCondition> inner = ChildrenOf(group);
        MacroCondition moved = inner[childIndex];
        list[groupIndex] = Wrap(Group(MatchOf(group), [.. inner.Where((_, index) => index != childIndex)]), negated);
        list.Insert(groupIndex + 1, moved);
        return list;
    }

    private static MacroCondition ChangeChildren(MacroCondition condition, IReadOnlyList<int> groupPath, Func<IReadOnlyList<MacroCondition>, IReadOnlyList<MacroCondition>> change) =>
        Change(condition, groupPath, node =>
        {
            (MacroCondition body, bool negated) = Unwrap(node);
            return IsGroupBody(body)
                ? Wrap(Group(MatchOf(body), change(ChildrenOf(body))), negated)
                : throw new ArgumentException("The path does not name a group.", nameof(groupPath));
        });

    // Rebuilds the path from the root down, so every node off the path is kept as the same instance.
    private static MacroCondition Change(MacroCondition condition, IReadOnlyList<int> path, Func<MacroCondition, MacroCondition> change)
    {
        ArgumentNullException.ThrowIfNull(path);
        return ChangeAt(Root(condition), path, 0, change);
    }

    private static MacroCondition ChangeAt(MacroCondition node, IReadOnlyList<int> path, int depth, Func<MacroCondition, MacroCondition> change)
    {
        if (depth == path.Count)
            return change(node);

        (MacroCondition body, bool negated) = Unwrap(node);
        List<MacroCondition> children = [.. ChildrenOf(body)];
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(path[depth], children.Count, nameof(path));
        children[path[depth]] = ChangeAt(children[path[depth]], path, depth + 1, change);
        return Wrap(Group(MatchOf(body), children), negated);
    }

    private static IReadOnlyList<int> Parent(IReadOnlyList<int> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfZero(path.Count, nameof(path));
        return path.Take(path.Count - 1).ToArray();
    }

    private static (MacroCondition Body, bool Negated) Unwrap(MacroCondition condition)
    {
        bool negated = false;
        while (condition is MacroCondition.Not not)
        {
            negated = !negated;
            condition = not.Condition;
        }

        return (condition, negated);
    }

    private static MacroCondition Wrap(MacroCondition body, bool negated) => negated ? new MacroCondition.Not(body) : body;

    private static bool IsGroupBody(MacroCondition body) => body is MacroCondition.All or MacroCondition.Any;

    private static MacroConditionMatch MatchOf(MacroCondition body) => body is MacroCondition.Any ? MacroConditionMatch.Any : MacroConditionMatch.All;

    private static IReadOnlyList<MacroCondition> ChildrenOf(MacroCondition body) => body switch
    {
        MacroCondition.All all => all.Conditions,
        MacroCondition.Any any => any.Conditions,
        _ => [],
    };

    private static MacroCondition Group(MacroConditionMatch match, IReadOnlyList<MacroCondition> children) =>
        match == MacroConditionMatch.Any ? new MacroCondition.Any(children) : new MacroCondition.All(children);
}
