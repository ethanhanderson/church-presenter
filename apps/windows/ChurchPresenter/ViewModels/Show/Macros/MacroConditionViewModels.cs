using System.Collections.ObjectModel;
using System.Globalization;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// The condition tree editor of an If or Wait Until action, or of a Variable Changed When filter (C808): one row per node of
/// <see cref="MacroConditionTree.Flatten"/>, at any depth. Every edit is one <see cref="MacroConditionTree"/> operation written through the owner's setter.
/// </summary>
public sealed partial class MacroConditionEditorViewModel : ObservableObject
{
    private readonly Func<MacroCondition?> _current;
    private readonly Action<MacroCondition> _apply;
    private readonly IMacroReferenceOptions _references;

    internal MacroConditionEditorViewModel(Func<MacroCondition?> current, Action<MacroCondition> apply, IMacroReferenceOptions references, string idPrefix)
    {
        _current = current;
        _apply = apply;
        _references = references;
        IdPrefix = idPrefix;
        Reload();
    }

    /// <summary>The UI Automation id prefix of this editor's controls (<c>MacroEditorCondition</c> or <c>MacroEditorWhen</c>).</summary>
    public string IdPrefix { get; }

    /// <summary>The leaf kinds for Add.</summary>
    public IReadOnlyList<MacroChoice> KindChoices => MacroConditionList.KindChoices;

    /// <summary>The rows: the root group first, then every node depth first.</summary>
    public ObservableCollection<MacroConditionRowViewModel> Rows { get; } = [];

    /// <summary>True when the root group has no child (the condition is always true).</summary>
    public bool IsEmpty => Rows.Count <= 1;

    /// <summary>Re-reads the tree. Keeps the row view models (and so the focus) while the shape of the tree did not change.</summary>
    public void Reload()
    {
        if (_current() is not { } condition)
            return;

        IReadOnlyList<MacroConditionNode> nodes = MacroConditionTree.Flatten(condition);
        if (nodes.Select(Shape).SequenceEqual(Rows.Select(row => Shape(row.Node))))
        {
            for (int index = 0; index < nodes.Count; index++)
                Rows[index].Load(nodes[index]);
        }
        else
        {
            Rows.Clear();
            foreach (MacroConditionNode node in nodes)
                Rows.Add(new MacroConditionRowViewModel(this, node, _references));
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>The body of the node at <paramref name="path"/> as the draft holds it now, or null when the tree no longer has it.</summary>
    internal MacroCondition? BodyAt(IReadOnlyList<int> path) =>
        _current() is { } condition ? MacroConditionTree.Flatten(condition).FirstOrDefault(node => node.Path.SequenceEqual(path))?.Body : null;

    /// <summary>Writes one tree edit. An edit on a node that a reload already removed changes nothing.</summary>
    internal void Edit(Func<MacroCondition, MacroCondition> change)
    {
        if (_current() is not { } condition)
            return;

        try
        {
            _apply(change(condition));
        }
        catch (ArgumentException)
        {
            // A stale row (the tree changed under it) has no node to edit.
        }
    }

    private static string Shape(MacroConditionNode node) => $"{node.Key}|{(node.IsGroup ? "group" : MacroConditionList.KindOf(node.Body))}";
}

/// <summary>One node of a condition tree: a group (All or Any) or a leaf with its fields. Every node can be negated (Not).</summary>
public sealed partial class MacroConditionRowViewModel : ObservableObject
{
    private const double IndentStep = 16;

    private readonly MacroConditionEditorViewModel _owner;
    private bool _loading;

    internal MacroConditionRowViewModel(MacroConditionEditorViewModel owner, MacroConditionNode node, IMacroReferenceOptions references)
    {
        _owner = owner;
        Node = node;
        string prefix = owner.IdPrefix;
        RemoveAutomationId = MacroEditorRowText.AutomationId(prefix + "Remove", node.Key);
        NotAutomationId = MacroEditorRowText.AutomationId(prefix + "Not", node.Key);
        MatchAutomationId = MacroEditorRowText.AutomationId(prefix + "Match", node.Key);
        IndentAutomationId = MacroEditorRowText.AutomationId(prefix + "Indent", node.Key);
        OutdentAutomationId = MacroEditorRowText.AutomationId(prefix + "Outdent", node.Key);
        AddAutomationId = MacroEditorRowText.AutomationId(prefix + "Add", node.Key);
        AddGroupAutomationId = MacroEditorRowText.AutomationId(prefix + "AddGroup", node.Key);
        string fieldPrefix = MacroEditorRowText.AutomationId(prefix + "Field", node.Key);
        Fields = node.IsGroup
            ? Array.Empty<MacroFieldViewModel>()
            : MacroConditionList.FieldsOf(node.Body).Select(spec =>
                MacroFieldViewModel.Create(spec, () => _owner.BodyAt(Node.Path), body => _owner.Edit(c => MacroConditionTree.ReplaceBody(c, Node.Path, body)), references, fieldPrefix)).ToArray();
        Load(node);
    }

    /// <summary>The node as the draft holds it.</summary>
    public MacroConditionNode Node { get; private set; }

    /// <summary>True for an All or Any group.</summary>
    public bool IsGroup => Node.IsGroup;

    /// <summary>True for a leaf.</summary>
    public bool IsLeaf => !Node.IsGroup;

    /// <summary>True for a node other than the root group (it can be removed and indented).</summary>
    public bool CanRemove => !Node.IsRoot;

    /// <summary>True when the node can move one level out.</summary>
    public bool CanOutdent => MacroConditionTree.CanOutdent(Node);

    /// <summary>The left margin of the row: one step per level.</summary>
    public double Indent => Node.Depth * IndentStep;

    /// <summary>The match choices of a group.</summary>
    public IReadOnlyList<MacroReferenceOption> MatchOptions { get; } =
        (MacroReferenceOption[])[new(nameof(MacroConditionMatch.All), "All of these are true"), new(nameof(MacroConditionMatch.Any), "Any of these is true")];

    /// <summary>The leaf fields; empty for a group.</summary>
    public IReadOnlyList<MacroFieldViewModel> Fields { get; }

    /// <summary>The UI Automation ids of the row's controls (prefix, control, and the node key).</summary>
    public string RemoveAutomationId { get; }

    /// <inheritdoc cref="RemoveAutomationId"/>
    public string NotAutomationId { get; }

    /// <inheritdoc cref="RemoveAutomationId"/>
    public string MatchAutomationId { get; }

    /// <inheritdoc cref="RemoveAutomationId"/>
    public string IndentAutomationId { get; }

    /// <inheritdoc cref="RemoveAutomationId"/>
    public string OutdentAutomationId { get; }

    /// <inheritdoc cref="RemoveAutomationId"/>
    public string AddAutomationId { get; }

    /// <inheritdoc cref="RemoveAutomationId"/>
    public string AddGroupAutomationId { get; }

    /// <summary>The row title: the group rule or the leaf kind.</summary>
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>True for a Not node. A set from the view writes the draft.</summary>
    [ObservableProperty]
    public partial bool Negated { get; set; }

    /// <summary>The All or Any choice of a group. A set from the view writes the draft.</summary>
    [ObservableProperty]
    public partial MacroReferenceOption? SelectedMatch { get; set; }

    /// <summary>The leaf kinds for Add (a group only).</summary>
    public IReadOnlyList<MacroChoice> KindChoices => MacroConditionList.KindChoices;

    /// <summary>Removes the node.</summary>
    [RelayCommand]
    public void Remove() => _owner.Edit(c => MacroConditionTree.Remove(c, Node.Path));

    /// <summary>Moves the node one level in (<see cref="MacroConditionTree.Indent"/>).</summary>
    [RelayCommand]
    public void IndentNode() => _owner.Edit(c => MacroConditionTree.Indent(c, Node.Path));

    /// <summary>Moves the node one level out (<see cref="MacroConditionTree.Outdent"/>).</summary>
    [RelayCommand]
    public void OutdentNode() => _owner.Edit(c => MacroConditionTree.Outdent(c, Node.Path));

    /// <summary>Appends a new empty All group to this group.</summary>
    [RelayCommand]
    public void AddGroup() => _owner.Edit(c => MacroConditionTree.Add(c, Node.Path, new MacroCondition.All([])));

    /// <summary>Appends a leaf of the kind to this group.</summary>
    [RelayCommand]
    public void AddLeaf(string kind)
    {
        if (MacroConditionList.CreateDefault(kind) is { } leaf)
            _owner.Edit(c => MacroConditionTree.Add(c, Node.Path, leaf));
    }

    internal void Load(MacroConditionNode node)
    {
        Node = node;
        _loading = true;
        Negated = node.Negated;
        Title = MacroConditionTree.Title(node);
        SelectedMatch = node.IsGroup ? MatchOptions.First(option => option.Id == node.Match.ToString()) : null;
        _loading = false;
        if (!node.IsGroup)
            LoadFields(node.Body);
    }

    partial void OnNegatedChanged(bool value)
    {
        if (!_loading)
            _owner.Edit(c => MacroConditionTree.SetNegated(c, Node.Path, value));
    }

    partial void OnSelectedMatchChanged(MacroReferenceOption? value)
    {
        if (!_loading && value is not null && Enum.TryParse(value.Id, out MacroConditionMatch match))
            _owner.Edit(c => MacroConditionTree.SetMatch(c, Node.Path, match));
    }

    private void LoadFields(MacroCondition body)
    {
        IReadOnlyList<MacroFieldSpec<MacroCondition>> specs = MacroConditionList.FieldsOf(body);
        for (int index = 0; index < specs.Count && index < Fields.Count; index++)
            Fields[index].Load(specs[index].Read(body), specs[index].Context?.Invoke(body));
    }
}

/// <summary>
/// The editor of the selected event trigger (C806, C808): its kind, its fields, and for Variable Changed its optional When filter (a condition tree).
/// Writes through the macro editor's trigger setter.
/// </summary>
public sealed partial class MacroTriggerEditorViewModel : ObservableObject
{
    private readonly Func<MacroEventTrigger?> _current;
    private readonly Action<MacroEventTrigger> _apply;
    private readonly IMacroReferenceOptions _references;
    private bool _loading;

    internal MacroTriggerEditorViewModel(int index, Func<MacroEventTrigger?> current, Action<MacroEventTrigger> apply, IMacroReferenceOptions references)
    {
        Index = index;
        _current = current;
        _apply = apply;
        _references = references;
        Reload();
    }

    /// <summary>The trigger index (the fire-log key, I168).</summary>
    public int Index { get; }

    /// <summary>The kind choices.</summary>
    public IReadOnlyList<MacroReferenceOption> KindOptions { get; } = MacroTriggerFields.KindChoices.Select(choice => new MacroReferenceOption(choice.Key, choice.Label)).ToArray();

    /// <summary>The fields of the current kind.</summary>
    public ObservableCollection<MacroFieldViewModel> Fields { get; } = [];

    /// <summary>The chosen kind. A set from the view replaces the trigger with a default of that kind (the minimum interval is kept).</summary>
    [ObservableProperty]
    public partial MacroReferenceOption? SelectedKind { get; set; }

    /// <summary>True for a kind that takes a When filter.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAddWhen))]
    public partial bool TakesWhen { get; set; }

    /// <summary>The When filter editor, or null when the trigger has no filter.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWhen), nameof(CanAddWhen))]
    public partial MacroConditionEditorViewModel? WhenEditor { get; set; }

    /// <summary>True while the trigger has a When filter.</summary>
    public bool HasWhen => WhenEditor is not null;

    /// <summary>True when the kind takes a When filter and has none yet.</summary>
    public bool CanAddWhen => TakesWhen && WhenEditor is null;

    /// <summary>Adds an empty When filter (always true until a condition is added).</summary>
    [RelayCommand]
    public void AddWhen() => WriteWhen(new MacroCondition.All([]));

    /// <summary>Removes the When filter: the trigger fires on every change.</summary>
    [RelayCommand]
    public void RemoveWhen() => WriteWhen(null);

    /// <summary>Re-reads the trigger from the draft.</summary>
    public void Reload()
    {
        if (_current() is not { } trigger)
            return;

        _loading = true;
        string kind = MacroTriggerFields.KindOf(trigger);
        bool rebuild = SelectedKind?.Id != kind;
        SelectedKind = KindOptions.FirstOrDefault(option => option.Id == kind);
        TakesWhen = MacroTriggerFields.HasWhen(trigger);
        LoadFields(trigger, rebuild);
        _loading = false;
        LoadWhen(trigger);
    }

    partial void OnSelectedKindChanged(MacroReferenceOption? value)
    {
        if (_loading || value is null || _current() is not { } trigger || MacroTriggerFields.KindOf(trigger) == value.Id)
            return;

        if (MacroTriggerFields.CreateDefault(value.Id, trigger.MinInterval) is { } next)
            _apply(next);
    }

    private void WriteWhen(MacroCondition? when)
    {
        if (_current() is { } trigger)
            _apply(MacroTriggerFields.WithWhen(trigger, when));
    }

    private void LoadWhen(MacroEventTrigger trigger)
    {
        if (MacroTriggerFields.WhenOf(trigger) is null)
            WhenEditor = null;
        else if (WhenEditor is { } editor)
            editor.Reload();
        else
            WhenEditor = new MacroConditionEditorViewModel(() => _current() is { } t ? MacroTriggerFields.WhenOf(t) : null, WriteWhen, _references, "MacroEditorWhen" + Index.ToString(CultureInfo.InvariantCulture));
    }

    private void LoadFields(MacroEventTrigger trigger, bool rebuild)
    {
        IReadOnlyList<MacroFieldSpec<MacroEventTrigger>> specs = MacroTriggerFields.FieldsOf(trigger);
        if (!rebuild && specs.Select(spec => spec.Key).SequenceEqual(Fields.Select(field => field.Key)))
        {
            for (int index = 0; index < specs.Count; index++)
                Fields[index].Load(specs[index].Read(trigger), specs[index].Context?.Invoke(trigger));
            return;
        }

        Fields.Clear();
        foreach (MacroFieldSpec<MacroEventTrigger> spec in specs)
            Fields.Add(MacroFieldViewModel.Create(spec, _current, _apply, _references, "MacroEditorTriggerField"));
    }
}
