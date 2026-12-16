using System.Collections.ObjectModel;
using System.Globalization;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Sidebar;

namespace ChurchPresenter.ViewModels;

/// <summary>One action row in the editor (C808). A copy of <see cref="MacroActionRowInfo"/> for binding.</summary>
/// <param name="Action">The draft action; for a branch header, the If action that owns the branch.</param>
/// <param name="Depth">0 at top level; 1 or more inside If branches.</param>
/// <param name="IsActive">True while a run is on this action (<see cref="MacroRunHighlight"/>).</param>
/// <param name="Issue">The validation message for this action, or null.</param>
public sealed record MacroActionRowViewModel(MacroAction Action, int Depth, bool IsActive, string? Issue)
{
    /// <summary>The row key (<see cref="MacroEditorRow.Key"/>).</summary>
    public string Key { get; init; } = Action.Id;

    /// <summary>True for a Then or Else header.</summary>
    public bool IsHeader { get; init; }

    /// <summary>True for an action this build does not know (read-only, kept as it is, I164).</summary>
    public bool IsUnsupported { get; init; }

    /// <summary>The kind name, or Then and Else for a header.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>A one-line summary of the parameters.</summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>The Segoe Fluent Icons glyph.</summary>
    public string Glyph { get; init; } = string.Empty;

    /// <summary>"Off", "Running", both, or empty: the state in words, not in color only.</summary>
    public string StateText { get; init; } = string.Empty;

    /// <summary>The screen reader name of the row.</summary>
    public string AutomationName { get; init; } = string.Empty;

    /// <summary>The UI Automation id of the row.</summary>
    public string AutomationId => MacroEditorRowText.AutomationId("MacroEditorAction", Key);

    /// <summary>The left indent in pixels.</summary>
    public double Indent => Depth * 20;

    /// <summary>True when the action is turned off.</summary>
    public bool IsDisabled => !IsHeader && !Action.Enabled;

    /// <summary>True when the row has a validation message.</summary>
    public bool HasIssue => Issue is not null;

    /// <summary>True when <see cref="StateText"/> is not empty.</summary>
    public bool HasState => StateText.Length > 0;
}

/// <summary>One event trigger row in the editor (C806, C808). A copy of <see cref="MacroTriggerRowInfo"/> for binding.</summary>
/// <param name="Index">The trigger index in the macro (the fire-log key, I168).</param>
/// <param name="Trigger">The draft trigger.</param>
/// <param name="Issue">The validation message for this trigger, or null.</param>
public sealed record MacroTriggerRowViewModel(int Index, MacroEventTrigger Trigger, string? Issue)
{
    /// <summary>The kind name.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>A one-line summary of the parameters.</summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>The screen reader name of the row.</summary>
    public string AutomationName { get; init; } = string.Empty;

    /// <summary>The UI Automation id of the row.</summary>
    public string AutomationId => MacroEditorRowText.AutomationId("MacroEditorTrigger", Index.ToString(CultureInfo.InvariantCulture));

    /// <summary>True when the row has a validation message.</summary>
    public bool HasIssue => Issue is not null;
}

/// <summary>Copies the Application row texts (<see cref="MacroEditorRowText"/>) into bindable rows and syncs the lists in place.</summary>
internal static class MacroEditorRows
{
    public static IReadOnlyList<MacroActionRowViewModel> Build(MacroDefinition draft, IMacroEditorSession session, IActionPalette palette) =>
        MacroEditorRowText.Actions(draft, session.Validation, session.ActiveActionIds, palette).Select(Row).ToArray();

    public static IReadOnlyList<MacroTriggerRowViewModel> BuildTriggers(MacroDefinition draft, IMacroEditorSession session) =>
        MacroEditorRowText.Triggers(draft, session.Validation).Select(info =>
            new MacroTriggerRowViewModel(info.Index, info.Trigger, info.Issue) { Title = info.Title, Summary = info.Summary, AutomationName = info.AutomationName }).ToArray();

    /// <summary>Makes the list match by key; a changed row is replaced (rows are immutable records).</summary>
    public static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> source)
        where T : class
    {
        SidebarListSync.Sync(
            target,
            source,
            KeyOf,
            KeyOf,
            (item, _) => item,
            (view, item, index) =>
            {
                if (!Equals(view, item))
                    target[index] = item;
            },
            target.Move);
    }

    private static string KeyOf<T>(T row) => row switch
    {
        MacroActionRowViewModel action => action.Key,
        MacroTriggerRowViewModel trigger => trigger.Index.ToString(CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    private static MacroActionRowViewModel Row(MacroActionRowInfo info) =>
        new(info.Row.Action, info.Row.Depth, info.IsActive, info.Issue)
        {
            Key = info.Row.Key,
            IsHeader = info.IsHeader,
            IsUnsupported = info.IsUnsupported,
            Title = info.Title,
            Summary = info.Summary,
            Glyph = info.Glyph,
            StateText = info.StateText,
            AutomationName = info.AutomationName,
        };
}
