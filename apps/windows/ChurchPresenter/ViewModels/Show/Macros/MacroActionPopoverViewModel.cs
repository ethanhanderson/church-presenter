using System.Collections.ObjectModel;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// The action popover beside a macro row (ProPresenter's edit-in-place popover). Wraps one <see cref="IMacroActionPopoverSession"/> (I173).
/// Fields reuse <see cref="MacroFieldViewModel"/> and the editor's field template. A field commit applies the draft, then commits it;
/// an Invalid result shows <see cref="Issue"/> and keeps the draft. <see cref="Dispose"/> discards an unsaved draft and never saves.
/// Requires: created on the UI thread; session events are marshalled to it. Gap: C825.
/// </summary>
public sealed partial class MacroActionPopoverViewModel : ObservableObject, IDisposable
{
    private const string FieldIdPrefix = "MacrosPanelPopoverField";

    private readonly IMacroActionPopoverSession _session;
    private readonly IMacroReferenceOptions _references;
    private readonly SynchronizationContext _ui;
    private bool _committing;
    private bool _commitAgain;
    private bool _disposed;

    /// <summary>Creates the popover over an open session. The popover owns the session and disposes it.</summary>
    public MacroActionPopoverViewModel(IMacroActionPopoverSession session, IMacroReferenceOptions references, IActionPalette palette)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _references = references ?? throw new ArgumentNullException(nameof(references));
        ArgumentNullException.ThrowIfNull(palette);
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create the popover on the UI thread.");
        Title = palette.Describe(session.Action?.Kind ?? string.Empty)?.DisplayName ?? "Action";
        _session.Changed += OnSessionChanged;
        Reload();
    }

    /// <summary>The macro id of the session.</summary>
    public string MacroId => _session.MacroId;

    /// <summary>The action id of the session.</summary>
    public string ActionId => _session.ActionId;

    /// <summary>The popover title: the action name.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    /// <summary>The validation message, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIssue))]
    public partial string? Issue { get; private set; }

    /// <summary>True while <see cref="Issue"/> is set (the InfoBar shows).</summary>
    public bool HasIssue => !string.IsNullOrEmpty(Issue);

    /// <summary>The fields of the action.</summary>
    public ObservableCollection<MacroFieldViewModel> Fields { get; } = [];

    /// <summary>The last status text (save failed, conflict), or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>True while <see cref="StatusMessage"/> is set.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(StatusMessage);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _session.Changed -= OnSessionChanged;
        _session.Dispose();
    }

    // The session may raise Changed on a library thread; the fields are bound, so they change on the UI thread only.
    private void OnSessionChanged(object? sender, EventArgs e)
    {
        if (SynchronizationContext.Current == _ui)
            Reload();
        else
            _ui.Post(_ => Reload(), null);
    }

    private void Reload()
    {
        if (_disposed)
            return;

        Issue = _session.Issue;
        MacroAction? action = _session.Action;
        if (action is null)
        {
            Fields.Clear();
            StatusMessage = "This action was removed. Close the popover.";
            return;
        }

        if (_session.HasConflict)
            StatusMessage = "This macro changed somewhere else. Close the popover and open the action again.";

        LoadFields(action);
    }

    // Load values in place when the field list is the same, so the focused text box keeps its caret while the operator types.
    private void LoadFields(MacroAction action)
    {
        IReadOnlyList<MacroFieldSpec<MacroAction>> specs = _session.Fields;
        if (!specs.Select(spec => spec.Key).SequenceEqual(Fields.Select(field => field.Key)))
        {
            Fields.Clear();
            foreach (MacroFieldSpec<MacroAction> spec in specs)
                Fields.Add(MacroFieldViewModel.Create(spec, () => _session.Action, Write, _references, FieldIdPrefix));
            return;
        }

        for (int index = 0; index < specs.Count; index++)
            Fields[index].Load(specs[index].Read(action), specs[index].Context?.Invoke(action));
    }

    private void Write(MacroAction action)
    {
        if (_disposed)
            return;

        _session.Apply(action);
        _ = CommitAsync();
    }

    // A text field writes on each keystroke. Commits run one at a time; keystrokes that arrive during a save fold into one more save.
    private async Task CommitAsync()
    {
        if (_committing)
        {
            _commitAgain = true;
            return;
        }

        _committing = true;
        try
        {
            do
            {
                _commitAgain = false;
                await CommitOnceAsync().ConfigureAwait(true);
            }
            while (_commitAgain && !_disposed);
        }
        finally
        {
            _committing = false;
        }
    }

    private async Task CommitOnceAsync()
    {
        try
        {
            MacroPanelEditResult result = await _session.CommitAsync().ConfigureAwait(true);
            if (result.Outcome == MacroPanelEditOutcome.Invalid)
                Issue = _session.Issue ?? result.Message;

            StatusMessage = result.Outcome is MacroPanelEditOutcome.Saved or MacroPanelEditOutcome.Unchanged or MacroPanelEditOutcome.Invalid
                ? string.Empty
                : result.Message ?? $"The change did not save ({result.Outcome}).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"The change did not save: {ex.Message}";
        }
    }
}
