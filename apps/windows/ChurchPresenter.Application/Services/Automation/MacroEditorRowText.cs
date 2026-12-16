using System.Globalization;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

// What each row of the macro editor's action and trigger lists shows, testable without WinUI (C808). The host row records copy these.

/// <summary>One row of the editor's action list, ready to show.</summary>
/// <param name="Row">The layout row (<see cref="MacroEditorLayout.Flatten"/>).</param>
/// <param name="IsUnsupported">True for an action this build does not know (read-only, kept as it is, I164).</param>
/// <param name="Title">The kind name, or Then and Else for a branch header.</param>
/// <param name="Summary">A one-line summary of the parameters.</param>
/// <param name="Glyph">The Segoe Fluent Icons glyph.</param>
/// <param name="IsActive">True while a run is on this action (<see cref="MacroRunHighlight"/>).</param>
/// <param name="Issue">The validation message for this action, or null.</param>
/// <param name="StateText">"Off", "Running", "Off, Running", or empty: the state in words, not in color only.</param>
/// <param name="AutomationName">The screen reader name: title, summary, state, and issue.</param>
public sealed record MacroActionRowInfo(
    MacroEditorRow Row, bool IsUnsupported, string Title, string Summary, string Glyph, bool IsActive, string? Issue, string StateText, string AutomationName)
{
    /// <summary>True for a Then or Else header.</summary>
    public bool IsHeader => Row.Kind == MacroEditorRowKind.BranchHeader;
}

/// <summary>One row of the editor's event trigger list, ready to show.</summary>
/// <param name="Index">The trigger index (the fire-log key, I168).</param>
/// <param name="Trigger">The draft trigger.</param>
/// <param name="Title">The kind name.</param>
/// <param name="Summary">A one-line summary of the parameters.</param>
/// <param name="Issue">The validation message for this trigger, or null.</param>
/// <param name="AutomationName">The screen reader name.</param>
public sealed record MacroTriggerRowInfo(int Index, MacroEventTrigger Trigger, string Title, string Summary, string? Issue, string AutomationName);

/// <summary>Builds the editor's row texts from the draft, the validation, and the run highlight. Pure.</summary>
public static class MacroEditorRowText
{
    /// <summary>The glyph of a branch header.</summary>
    public const string BranchGlyph = "";

    /// <summary>The glyph of an action with no palette entry.</summary>
    public const string UnknownGlyph = "";

    // Each action has its own glyph that names what it does (layers, eraser), not a generic command icon (trash, X, play) from the toolbars.
    // An action that drives a Show tab (Timers, Messages, Props, Stage Screens, Macros) uses that tab's glyph.
    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.Ordinal)
    {
        ["clear-layers"] = "", ["clear-group"] = "", ["clear-all"] = "", ["release-clear"] = "",
        ["look"] = "", ["stage-layout"] = "", ["stage-message"] = "", ["slide"] = "",
        ["playlist"] = "", ["build"] = "", ["destination"] = "", ["media"] = "",
        ["audio"] = "", ["video-input"] = "", ["timer"] = "", ["message"] = "",
        ["prop"] = "", ["wait"] = "", ["wait-until"] = "", ["if"] = "",
        ["variable"] = "", ["stop"] = "", ["run-macro"] = "", ["midi"] = "", ["capture"] = "",
    };

    /// <summary>Ensures: one row per <see cref="MacroEditorLayout.Flatten"/> row, in the same order; issues come from the validator paths.</summary>
    public static IReadOnlyList<MacroActionRowInfo> Actions(MacroDefinition draft, MacroValidationResult validation, IReadOnlySet<string> active, IActionPalette palette)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(palette);
        IReadOnlyDictionary<string, string> issues = Issues(validation, path => MacroEditorLayout.ActionIdForPath(draft, path));
        return MacroEditorLayout.Flatten(draft).Select(row => Action(row, palette, active, issues)).ToArray();
    }

    /// <summary>Ensures: one row per event trigger, by index.</summary>
    public static IReadOnlyList<MacroTriggerRowInfo> Triggers(MacroDefinition draft, MacroValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(draft);
        IReadOnlyDictionary<string, string> issues = Issues(validation, path => MacroEditorLayout.TriggerIndexForPath(draft, path)?.ToString(CultureInfo.InvariantCulture));
        return draft.EventTriggers.Select((trigger, index) => Trigger(index, trigger, issues.GetValueOrDefault(index.ToString(CultureInfo.InvariantCulture)))).ToArray();
    }

    /// <summary>The glyph of a palette glyph key; <see cref="UnknownGlyph"/> for an unknown key.</summary>
    public static string Glyph(string? key) => key is not null && Glyphs.TryGetValue(key, out string? glyph) ? glyph : UnknownGlyph;

    /// <summary>The summary of an action: up to three field values and the note. An unknown kind says it is kept read-only.</summary>
    public static string Summary(MacroAction action, MacroActionDescriptor? descriptor, IActionPalette palette)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(palette);
        if (descriptor is null)
            return "Unsupported action (kept as it is, read-only)";

        string values = string.Join(" · ", MacroActionFields.For(action).Select(field => MacroFieldDisplay.Text(field, action)).Where(value => value.Length > 0).Take(3));
        string notAvailable = palette.Available.Contains(descriptor) ? string.Empty : "Not available in this build. ";
        return $"{notAvailable}{values}{(action.Note is { Length: > 0 } note ? $" — {note}" : string.Empty)}";
    }

    /// <summary>
    /// Ensures: maps the error (when invalid) and each warning to the key <paramref name="keyOf"/> gives its path; the first message per key wins
    /// (the error comes first). A path with no key is left out.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Issues(MacroValidationResult validation, Func<string?, string?> keyOf)
    {
        ArgumentNullException.ThrowIfNull(validation);
        ArgumentNullException.ThrowIfNull(keyOf);
        Dictionary<string, string> issues = new(StringComparer.OrdinalIgnoreCase);
        IEnumerable<MacroValidationResult> all = validation.IsValid ? validation.Warnings : validation.Warnings.Prepend(validation);
        foreach (MacroValidationResult result in all)
        {
            if (keyOf(result.Path) is { } key && !issues.ContainsKey(key))
                issues[key] = result.Message ?? result.Error.ToString();
        }

        return issues;
    }

    /// <summary>The state in words: "Off", "Running", both, or empty.</summary>
    public static string StateText(bool enabled, bool active) => (enabled, active) switch
    {
        (false, true) => "Off, Running",
        (false, false) => "Off",
        (true, true) => "Running",
        _ => string.Empty,
    };

    /// <summary>The screen reader name: the parts that are not empty, joined by commas.</summary>
    public static string AccessibleName(string title, string summary, string state, string? issue) =>
        string.Join(", ", new[] { title, summary, state, issue is null ? string.Empty : $"1 issue: {issue}" }.Where(part => part.Length > 0));

    /// <summary>A UI Automation id: the prefix, the ASCII letters and digits of the key, and an FNV-1a hash of the whole key. Ensures: different keys give different ids (barring a 32-bit hash collision); the same key gives the same id in every run.</summary>
    public static string AutomationId(string prefix, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        string safe = new(key.Where(char.IsAsciiLetterOrDigit).ToArray());
        return $"{prefix}_{safe}_{StableHash(key):x8}";
    }

    // FNV-1a over the UTF-16 code units: the same key gives the same id in every run, unlike string.GetHashCode.
    private static uint StableHash(string key)
    {
        uint hash = 2166136261;
        foreach (char c in key)
            hash = (hash ^ c) * 16777619;

        return hash;
    }

    private static MacroActionRowInfo Action(MacroEditorRow row, IActionPalette palette, IReadOnlySet<string> active, IReadOnlyDictionary<string, string> issues)
    {
        if (row.Kind == MacroEditorRowKind.BranchHeader)
        {
            string branch = row.Slot.Branch == MacroIfBranch.Then ? "Then" : "Else";
            return new MacroActionRowInfo(row, false, branch, string.Empty, BranchGlyph, false, null, string.Empty, $"{branch} branch");
        }

        MacroActionDescriptor? descriptor = palette.Describe(row.Action.Kind);
        string title = descriptor?.DisplayName ?? row.Action.Kind;
        string summary = Summary(row.Action, descriptor, palette);
        bool isActive = active.Contains(row.Action.Id);
        string? issue = issues.GetValueOrDefault(row.Action.Id);
        string state = StateText(row.Action.Enabled, isActive);
        return new MacroActionRowInfo(row, descriptor is null, title, summary, descriptor is null ? UnknownGlyph : Glyph(descriptor.Glyph), isActive, issue, state, AccessibleName(title, summary, state, issue));
    }

    private static MacroTriggerRowInfo Trigger(int index, MacroEventTrigger trigger, string? issue)
    {
        string title = MacroTriggerFields.LabelOf(trigger);
        string summary = string.Join(" · ", MacroTriggerFields.FieldsOf(trigger).Select(spec => MacroFieldDisplay.Text(spec, trigger)).Where(value => value.Length > 0));
        return new MacroTriggerRowInfo(index, trigger, title, summary, issue, AccessibleName(title, summary, string.Empty, issue));
    }
}
