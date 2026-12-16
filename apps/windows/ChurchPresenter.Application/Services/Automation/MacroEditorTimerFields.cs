using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// The one-run timer override fields of a <see cref="TimerAction"/> (C808, I166): kind, duration, target time, and overrun. An empty value keeps the
/// stored timer's setting. The rules are the handler's (<c>TimerMacroHandler.ValidateShape</c>, <see cref="ShowTimerOverrideRules"/>); the editor only
/// shows them, so a bad pair shows as a validation error, never as a parse error. Pure.
/// Ensures: an override with every value empty is stored as no override (<see cref="TimerAction.Override"/> null).
/// </summary>
public static class MacroTimerOverrideFields
{
    private const string Countdown = "countdown";
    private const string Elapsed = "elapsed";

    private static readonly MacroTimerOverride Empty = new();

    /// <summary>The timer kinds an override may set, with the stored key (<c>ShowTimerDefinition.Kind</c>).</summary>
    public static IReadOnlyList<MacroChoice> KindChoices { get; } =
    [
        new(Countdown, "Countdown"),
        new(ShowTimerOverrideRules.CountdownToTime, "Countdown to a time of day"),
        new(Elapsed, "Elapsed (counts up)"),
    ];

    /// <summary>The overrun choices: keep counting past zero, or stop at zero.</summary>
    public static IReadOnlyList<MacroChoice> OverrunChoices { get; } = [new("true", "Keep counting past zero"), new("false", "Stop at zero")];

    /// <summary>The override fields, after the timer and verb fields.</summary>
    public static IReadOnlyList<MacroFieldSpec<MacroAction>> Fields { get; } =
    [
        Field("overrideKind", "Override kind for this run", MacroFieldKind.Choice, o => o.Kind ?? string.Empty, (o, v) => o with { Kind = MacroFieldText.OrNull(v) }, ShowsOverride)
            with { Choices = KindChoices, EmptyLabel = "Keep the timer's kind" },
        Field("overrideDuration", "Override duration (whole seconds, empty keeps the timer's)", MacroFieldKind.Number, o => MacroFieldText.OptionalNumber(o.DurationSeconds), (o, v) => o with { DurationSeconds = MacroFieldText.ParseOptionalCount(v) }, ShowsDuration),
        Field("overrideTargetTime", "Count down to (HH:mm or HH:mm:ss)", MacroFieldKind.Time, o => MacroFieldText.TimeWithSeconds(o.TargetTime), (o, v) => o with { TargetTime = MacroFieldText.ParseOptionalTime(v) }, ShowsTargetTime),
        Field("overrideAllowOverrun", "Past zero", MacroFieldKind.Choice, o => MacroFieldText.OptionalFlag(o.AllowOverrun), (o, v) => o with { AllowOverrun = MacroFieldText.ParseOptionalFlag(v) }, ShowsOverride)
            with { Choices = OverrunChoices, EmptyLabel = "Keep the timer's setting" },
    ];

    /// <summary>Null for an override with no value set; else the override.</summary>
    public static MacroTimerOverride? Normalize(MacroTimerOverride over) => over == Empty ? null : over;

    /// <summary>Ensures: the override fields show for Reset and Reset and Start (the verbs that take one), and for any stored override, so it can be cleared.</summary>
    public static bool ShowsOverride(TimerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action.Verb is MacroTimerVerb.Reset or MacroTimerVerb.ResetAndStart || action.Override is not null;
    }

    /// <summary>Ensures: the duration shows unless the override kind counts to a time or up; a stored duration always shows.</summary>
    public static bool ShowsDuration(TimerAction action) =>
        ShowsOverride(action) && (action.Override?.DurationSeconds is not null || action.Override?.Kind is not (ShowTimerOverrideRules.CountdownToTime or Elapsed));

    /// <summary>Ensures: the target time shows for kind countdownToTime; a stored target time always shows.</summary>
    public static bool ShowsTargetTime(TimerAction action) =>
        ShowsOverride(action) && (action.Override?.TargetTime is not null || action.Override?.Kind == ShowTimerOverrideRules.CountdownToTime);

    private static MacroFieldSpec<MacroAction> Field(string key, string label, MacroFieldKind kind, Func<MacroTimerOverride, string> read, Func<MacroTimerOverride, string, MacroTimerOverride> write, Func<TimerAction, bool> visible) =>
        new(key, label, kind, a => read(((TimerAction)a).Override ?? Empty), (a, v) => (TimerAction)a with { Override = Normalize(write(((TimerAction)a).Override ?? Empty, v)) })
        {
            Visible = a => a is TimerAction timer && visible(timer),
        };
}
