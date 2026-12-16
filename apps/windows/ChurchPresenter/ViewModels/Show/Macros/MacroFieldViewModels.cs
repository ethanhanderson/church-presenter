using System.Collections.ObjectModel;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// One field of a macro property editor (C808): a <see cref="MacroFieldSpec{T}"/> bound to a getter of the current record and a writer back to the draft.
/// Holds no rule of its own: parsing, choices, and the typed-text rule are <see cref="MacroFieldEditing"/>. Values set from code (<see cref="Load"/>)
/// never write back; text the operator typed stays when it already matches the draft (<see cref="MacroFieldEditing.KeepTyped"/>).
/// </summary>
public sealed partial class MacroFieldViewModel : ObservableObject
{
    private readonly Func<string, string?> _commit;
    private readonly Func<string, bool> _keepTyped;
    private readonly Func<string?, IReadOnlyList<MacroReferenceOption>> _options;
    private Func<bool> _visible = () => true;
    private Func<string?> _hint = () => null;
    private Func<string?, Task<bool>> _prepare = _ => Task.FromResult(false);
    private Action _reload = () => { };
    private bool _loading;
    private bool _typed;
    private string? _context;

    private MacroFieldViewModel(string key, string label, MacroFieldKind kind, string automationId, Func<string, string?> commit, Func<string, bool> keepTyped, Func<string?, IReadOnlyList<MacroReferenceOption>> options)
    {
        Key = key;
        Label = label;
        Kind = kind;
        AutomationId = automationId;
        _commit = commit;
        _keepTyped = keepTyped;
        _options = options;
    }

    /// <summary>The field key from the table.</summary>
    public string Key { get; }

    /// <summary>The label.</summary>
    public string Label { get; }

    /// <summary>The field kind.</summary>
    public MacroFieldKind Kind { get; }

    /// <summary>The UI Automation id of the field's control: the owner prefix and the key, unique in the panel.</summary>
    public string AutomationId { get; }

    /// <summary>True for free text, numbers, seconds, and times.</summary>
    public bool IsText => MacroFieldEditing.IsText(Kind);

    /// <summary>True for a toggle.</summary>
    public bool IsToggle => Kind == MacroFieldKind.Toggle;

    /// <summary>True for a single choice or reference picker.</summary>
    public bool IsPicker => MacroFieldEditing.IsPicker(Kind);

    /// <summary>True for a multi-select list.</summary>
    public bool IsList => Kind == MacroFieldKind.ReferenceList;

    /// <summary>True for a read-only value.</summary>
    public bool IsReadOnly => Kind == MacroFieldKind.ReadOnly;

    /// <summary>True for name and value pairs (a multi-line text box).</summary>
    public bool IsPairs => Kind == MacroFieldKind.Pairs;

    /// <summary>Whether the field shows for the current record (<see cref="MacroFieldEditing.IsVisible"/>). A hidden field keeps its value.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    /// <summary>The hint under the field (<see cref="MacroFieldEditing.Hint"/>), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHint))]
    public partial string? Hint { get; set; }

    /// <summary>True while <see cref="Hint"/> is set (x:Bind does not call a function on a null path).</summary>
    public bool HasHint => !string.IsNullOrEmpty(Hint);

    /// <summary>True while <see cref="Error"/> is set.</summary>
    public bool HasError => !string.IsNullOrEmpty(Error);

    /// <summary>The picker choices.</summary>
    public ObservableCollection<MacroReferenceOption> Options { get; } = [];

    /// <summary>The multi-select items.</summary>
    public ObservableCollection<MacroListOptionViewModel> ListOptions { get; } = [];

    /// <summary>The text of a text-like field. A set from the view writes the draft (each keystroke, so Save and the close prompt see it).</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>The value of a toggle. A set from the view writes the draft.</summary>
    [ObservableProperty]
    public partial bool IsOn { get; set; }

    /// <summary>The chosen picker option. A set from the view writes the draft; a null set (the list was replaced) is ignored.</summary>
    [ObservableProperty]
    public partial MacroReferenceOption? SelectedOption { get; set; }

    /// <summary>The last parse error of this field, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }

    /// <summary>Creates a field over a record source.</summary>
    /// <typeparam name="T">The record type.</typeparam>
    /// <param name="spec">The field table entry.</param>
    /// <param name="current">Returns the record as the draft holds it now.</param>
    /// <param name="apply">Writes the new record into the draft.</param>
    /// <param name="references">The reference lists.</param>
    /// <param name="idPrefix">The UI Automation id prefix of the owner (a panel, or a condition row with its index).</param>
    public static MacroFieldViewModel Create<T>(MacroFieldSpec<T> spec, Func<T?> current, Action<T> apply, IMacroReferenceOptions references, string idPrefix)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(references);
        var field = new MacroFieldViewModel(
            spec.Key,
            spec.Label,
            spec.Kind,
            MacroEditorRowText.AutomationId(idPrefix, spec.Key),
            value => MacroFieldEditing.Commit(spec, current(), apply, value),
            typed => MacroFieldEditing.KeepTyped(spec, current(), typed),
            context => MacroFieldEditing.Choices(spec, references, context))
        {
            _visible = () => MacroFieldEditing.IsVisible(spec, current()),
            _hint = () => MacroFieldEditing.Hint(spec, references, current()),
            _prepare = context => spec.Reference is { } kind ? references.LoadAsync(kind, context) : Task.FromResult(false),
        };
        field._reload = () =>
        {
            if (current() is { } now)
                field.Load(spec.Read(now), spec.Context?.Invoke(now));
        };
        T? record = current();
        field.Load(record is null ? string.Empty : spec.Read(record), record is null ? null : spec.Context?.Invoke(record));
        return field;
    }

    /// <summary>Shows a value from the draft without writing it back. Rebuilds the choices only when the context or the list changed.</summary>
    public void Load(string value, string? context = null)
    {
        _loading = true;
        try
        {
            LoadChoices(value, context);
            LoadText(value);
            IsOn = MacroFieldText.ParseFlag(value);
            SelectedOption = Options.FirstOrDefault(option => string.Equals(option.Id, value, StringComparison.OrdinalIgnoreCase));
            LoadList(value);
            IsVisible = _visible();
            Hint = _hint();
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnTextChanged(string value)
    {
        if (_loading || !MacroFieldEditing.IsTyped(Kind))
            return;

        _typed = true;
        Write(value);
    }

    partial void OnIsOnChanged(bool value)
    {
        if (!_loading && IsToggle)
            Write(MacroFieldText.Flag(value));
    }

    partial void OnSelectedOptionChanged(MacroReferenceOption? value)
    {
        if (!_loading && IsPicker && value is not null)
            Write(value.Id);
    }

    internal void WriteList()
    {
        if (!_loading)
            Write(MacroFieldText.Join(ListOptions.Where(option => option.IsChecked).Select(option => option.Id)));
    }

    private void Write(string value) => Error = _commit(value);

    // Typed text that still matches the draft (or does not parse yet) stays, so the caret does not jump.
    private void LoadText(string value)
    {
        if (_typed && Text != value && _keepTyped(Text))
            return;

        _typed = false;
        Text = value;
        Error = null;
    }

    private void LoadChoices(string value, string? context)
    {
        if (!IsPicker && !IsList)
            return;

        if (_context != context)
            _ = PrepareAsync(context);

        IReadOnlyList<MacroReferenceOption> wanted = MacroFieldEditing.WithMissing(_options(context), value, IsList);
        if (_context == context && wanted.SequenceEqual(Options))
            return;

        _context = context;
        Options.Clear();
        foreach (MacroReferenceOption option in wanted)
            Options.Add(option);
    }

    // A list that needs a file read (the slides of a presentation) loads off the UI thread; the field reloads when it arrives and the context still holds.
    private async Task PrepareAsync(string? context)
    {
        if (await _prepare(context).ConfigureAwait(true) && _context == context)
            _reload();
    }

    private void LoadList(string value)
    {
        if (!IsList)
            return;

        HashSet<string> chosen = MacroFieldText.Split(value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ListOptions.Select(option => option.Id).SequenceEqual(Options.Select(option => option.Id)))
        {
            foreach (MacroListOptionViewModel option in ListOptions)
                option.Load(chosen.Contains(option.Id));
            return;
        }

        ListOptions.Clear();
        foreach (MacroReferenceOption option in Options)
            ListOptions.Add(new MacroListOptionViewModel(this, option.Id, option.Name, chosen.Contains(option.Id)));
    }
}

/// <summary>One item of a multi-select field.</summary>
public sealed partial class MacroListOptionViewModel : ObservableObject
{
    private readonly MacroFieldViewModel _owner;
    private bool _loading;

    internal MacroListOptionViewModel(MacroFieldViewModel owner, string id, string name, bool isChecked)
    {
        _owner = owner;
        Id = id;
        Name = name;
        AutomationId = MacroEditorRowText.AutomationId(owner.AutomationId, id);
        _loading = true;
        IsChecked = isChecked;
        _loading = false;
    }

    /// <summary>The id.</summary>
    public string Id { get; }

    /// <summary>The name.</summary>
    public string Name { get; }

    /// <summary>The UI Automation id of the check box.</summary>
    public string AutomationId { get; }
    /// <summary>Whether the id is in the list. A set from the view writes the draft.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    internal void Load(bool value)
    {
        _loading = true;
        IsChecked = value;
        _loading = false;
    }

    partial void OnIsCheckedChanged(bool value)
    {
        if (!_loading)
            _owner.WriteList();
    }
}
