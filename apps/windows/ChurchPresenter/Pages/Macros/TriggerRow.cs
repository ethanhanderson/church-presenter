using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Macros;

/// <summary>
/// One trigger in the "Starts by itself" list. The row is built for one kind: when the kind changes,
/// the page replaces the row, so the value editor always fits the kind and no stale list stays bound.
/// </summary>
public sealed class TriggerRow : Observable
{
    public TriggerRow(MacroTrigger t, Action<TriggerRow> kindChanged)
    {
        Trigger = t;
        Kind = new ChoiceSlot(MacroChoices.TriggerKinds, () => t.Kind, v =>
        {
            t.Kind = (TriggerKind)v;
            t.Value = MacroChoices.DefaultValue(t.Kind);
            kindChanged(this);
        });
        var list = t.Kind switch
        {
            TriggerKind.TimerEnds => MacroChoices.Timers,
            TriggerKind.MediaEnds => MacroChoices.MediaLayers,
            TriggerKind.ItemLive => MacroChoices.Items,
            TriggerKind.GroupLive => MacroChoices.Groups,
            TriggerKind.LookLive => MacroChoices.LooksOrAny,
            TriggerKind.VariableChanges => MacroChoices.Variables,
            _ => [],
        };
        Value = new ChoiceSlot(list, () => t.Value, v => t.Value = (string)v);
    }

    public MacroTrigger Trigger { get; }
    public ChoiceSlot Kind { get; }
    public ChoiceSlot Value { get; }

    public bool IsClock => Trigger.Kind == TriggerKind.ClockTime;
    public Visibility ClockVisibility => IsClock ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MidiVisibility => Trigger.Kind == TriggerKind.Midi ? Visibility.Visible : Visibility.Collapsed;
    public static string OnName(string summary) => $"Trigger on: {summary}";
    public static string RemoveName(string summary) => $"Remove trigger: {summary}";
    public static string SignalText(string signal) => signal.Length == 0 ? "Choose a signal…" : signal;
    public Visibility ListVisibility => IsClock || !Trigger.HasValue || Trigger.Kind == TriggerKind.Midi ? Visibility.Collapsed : Visibility.Visible;
    public string Glyph => Trigger.Glyph;

    public string ValueName => Trigger.Kind switch
    {
        TriggerKind.TimerEnds => "Timer", TriggerKind.MediaEnds => "Layer", TriggerKind.ItemLive => "Service item", TriggerKind.GroupLive => "Slide group", TriggerKind.LookLive => "Look", TriggerKind.VariableChanges => "Variable", _ => "Time",
    };

    /// <summary>Stored as text like "8:50 AM", because the engine compares clock triggers as text it parses.</summary>
    public TimeSpan? Time
    {
        get => MacroChoices.ParseClock(Trigger.Value);
        set { if (value is { } t) Trigger.Value = MacroChoices.ClockText(t); }
    }
}

/// <summary>Picks the inline editor for a step row by its type. Unknown rows get an empty template, never null.</summary>
public sealed partial class StepEditorSelector : DataTemplateSelector
{
    public DataTemplate? Cue { get; set; }
    public DataTemplate? Clear { get; set; }
    public DataTemplate? ClearGroup { get; set; }
    public DataTemplate? AudioInput { get; set; }
    public DataTemplate? Capture { get; set; }
    public DataTemplate? Midi { get; set; }
    public DataTemplate? Message { get; set; }
    public DataTemplate? Timer { get; set; }
    public DataTemplate? Prop { get; set; }
    public DataTemplate? Stage { get; set; }
    public DataTemplate? Look { get; set; }
    public DataTemplate? WholeLook { get; set; }
    public DataTemplate? Lock { get; set; }
    public DataTemplate? GoTo { get; set; }
    public DataTemplate? Wait { get; set; }
    public DataTemplate? WaitMedia { get; set; }
    public DataTemplate? WaitUntil { get; set; }
    public DataTemplate? StopMacro { get; set; }
    public DataTemplate? Output { get; set; }
    public DataTemplate? If { get; set; }
    public DataTemplate? Else { get; set; }
    public DataTemplate? End { get; set; }
    public DataTemplate? Repeat { get; set; }
    public DataTemplate? SetVariable { get; set; }
    public DataTemplate? Script { get; set; }
    public DataTemplate? RunMacro { get; set; }
    public DataTemplate? Layer { get; set; }
    public DataTemplate Empty { get; set; } = new();

    protected override DataTemplate SelectTemplateCore(object item) => (item switch
    {
        CueRow => Cue, ClearRow => Clear, ClearGroupRow => ClearGroup, AudioInputRow => AudioInput, CaptureStepRow => Capture, MidiRow => Midi, MessageRow => Message, TimerRow => Timer, PropRow => Prop, StageRow => Stage,
        WholeLookRow => WholeLook, LookRow => Look, LockRow => Lock, GoToRow => GoTo, WaitRow => Wait, WaitMediaRow => WaitMedia, OutputRow => Output,
        IfRow => If, ElseRow => Else, EndRow => End, RepeatRow => Repeat, SetVariableRow => SetVariable, ScriptRow => Script,
        RunMacroRow => RunMacro, StopMacroRow => StopMacro, WaitUntilRow => WaitUntil, LayerRow => Layer,
        _ => null,
    }) ?? Empty;

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
