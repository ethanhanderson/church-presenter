using System.Text.RegularExpressions;
using ChurchPresenter.Data;

namespace ChurchPresenter.Pages.Macros;

/// <summary>
/// One row of the step list. The row holds what only the page knows (the number and the running mark)
/// and the editor slots, so the step classes stay plain data. The editor template is chosen by the row type.
/// </summary>
public abstract class StepRow : Observable
{
    protected StepRow(MacroStep step) => Step = step;

    public MacroStep Step { get; }

    int _number;
    public int Number { get => _number; set { if (Set(ref _number, value)) Raise(nameof(RowName)); } }

    bool _current;
    /// <summary>True while the macro runs and this step is the one it is on or waits in.</summary>
    public bool IsCurrent { get => _current; set => Set(ref _current, value); }

    string _warning = "";
    /// <summary>What this step uses that is not there now, so a run skips it. Empty when it has all that it needs, and while the step is off or has an error.</summary>
    public string Warning { get => _warning; private set { if (Set(ref _warning, value)) Raise(nameof(RowName)); } }

    public void Warn() => Warning = Step.Rests || Step.Error.Length > 0 || SetupChecks.Gone(Step) is not { } why ? "" : $"This step does nothing: {why.TrimEnd('.')}.";

    public string RowName => $"Step {Number}, {Step.Kind}{(Step.Rests ? ", off" : "")}{(Warning.Length > 0 ? ", does nothing" : "")}";

    // ---- For x:Bind ----
    /// <summary>The kind, and why the step does not run. A step in a block that is off is not off itself.</summary>
    public static string MoreName(string row) => $"More options, {row}";
    public static string Title(string kind, bool on, bool rests) => !on ? $"{kind} · Off" : rests ? $"{kind} · Off with its block" : kind;
    /// <summary>A step that does not run is paler. Its fields work all the same.</summary>
    public static double Strength(bool rests) => rests ? 0.5 : 1;

    /// <param name="owner">The macro that holds the step. A Run step does not offer it, because a macro cannot run itself.</param>
    /// <param name="stale">Called when the row must be built again, for example when a Set layer step gets a layer of another kind.</param>
    public static StepRow For(MacroStep step, Macro? owner = null, Action<StepRow>? stale = null) => step switch
    {
        CueStep s => new CueRow(s),
        ClearStep s => new ClearRow(s),
        ClearGroupStep s => new ClearGroupRow(s),
        AudioInputStep s => new AudioInputRow(s),
        CaptureStep s => new CaptureStepRow(s),
        MidiStep s => new MidiRow(s),
        MessageStep s => new MessageRow(s),
        TimerStep s => new TimerRow(s),
        PropStep s => new PropRow(s),
        StageMessageStep s => new StageRow(s),
        LookStep { Screen: "" } s => new WholeLookRow(s),
        LookStep s => new LookRow(s, stale),
        LockStep s => new LockRow(s),
        GoToStep s => new GoToRow(s, stale),
        WaitStep s => new WaitRow(s),
        WaitMediaStep s => new WaitMediaRow(s),
        WaitUntilStep s => new WaitUntilRow(s),
        StopMacroStep s => new StopMacroRow(s, owner),
        OutputStep s => new OutputRow(s),
        IfStep s => new IfRow(s),
        ElseStep s => new ElseRow(s),
        EndStep s => new EndRow(s),
        RepeatStep s => new RepeatRow(s),
        SetVariableStep s => new SetVariableRow(s),
        ScriptStep s => new ScriptRow(s),
        RunMacroStep s => new RunMacroRow(s, owner),
        LayerStep s => new LayerRow(s, stale),
        _ => throw new ArgumentOutOfRangeException(nameof(step), step.GetType().Name, "No editor for this step type"),
    };
}

public sealed class CueRow(CueStep s) : StepRow(s)
{
    public ChoiceSlot Source { get; } = new(MacroChoices.Sources, () => s.Source, v => s.Source = (string)v);
}

/// <summary>One toggle per layer. A toggle rebuilds the whole array in layer order, so the summary reads in a fixed order.</summary>
public sealed class ClearRow : StepRow
{
    public ClearRow(ClearStep s) : base(s)
    {
        Toggles = LiveState.Current.Layers.Select(l => new LayerToggle(l.Key, l.Name, s, this)).ToList();
    }

    public List<LayerToggle> Toggles { get; }

    internal void Rebuild(ClearStep s) => s.Layers = Toggles.Where(t => t.IsChecked == true).Select(t => t.Key).ToArray();
}

public sealed class LayerToggle(string key, string name, ClearStep step, ClearRow row) : Observable
{
    public string Key { get; } = key;
    public string Name { get; } = name;
    public string AccessName => $"Clear {Name}";

    bool _on = step.Layers.Contains(key);
    public bool? IsChecked
    {
        get => _on;
        set { if (value is { } v && Set(ref _on, v)) row.Rebuild(step); }
    }
}

public sealed class MessageRow(MessageStep s) : StepRow(s)
{
    public MessageStep S { get; } = s;
    public ChoiceSlot Message { get; } = new(MacroChoices.Messages, () => s.Message, v => s.Message = (string)v);
}

/// <summary>One MIDI message. Bytes have no number, value or channel of their own, so those fields go away for them.</summary>
public sealed class MidiRow : StepRow
{
    public MidiRow(MidiStep s) : base(s)
    {
        S = s;
        Message = new(MacroChoices.MidiMessages, () => s.Message, v => { s.Message = (MidiSend)v; foreach (var name in new[] { nameof(PartsVisibility), nameof(ValueVisibility), nameof(DataVisibility), nameof(Wrong) }) Raise(name); });
        Channel = new(MacroChoices.MidiChannels, () => s.Channel, v => s.Channel = (int)v);
        Output = new(MacroChoices.MidiOutputs, () => s.Output, v => s.Output = (string)v);
    }

    public MidiStep S { get; }
    public ChoiceSlot Message { get; }
    public ChoiceSlot Channel { get; }
    public ChoiceSlot Output { get; }
    // An empty box is not a number: the step keeps the last one.
    public double Note { get => S.Number; set { if (value is >= 0 and <= 127) S.Number = (int)value; Raise(nameof(Note)); } }
    public double Value { get => S.Value; set { if (value is >= 0 and <= 127) S.Value = (int)value; Raise(nameof(Value)); } }
    public string Data { get => S.Data; set { S.Data = value.Trim(); Raise(nameof(Wrong)); } }

    /// <summary>What is wrong with bytes that somebody wrote; empty when they are good, or when there are none yet.</summary>
    public string Wrong => S.Data.Length > 0 && S.Problem is { } problem ? $"{Controls.Ui.Sentence(problem)}." : "";
    public Microsoft.UI.Xaml.Visibility PartsVisibility => Controls.Ui.Vis(S.Message != MidiSend.Bytes);
    public Microsoft.UI.Xaml.Visibility ValueVisibility => Controls.Ui.Vis(S.HasValue);
    public Microsoft.UI.Xaml.Visibility DataVisibility => Controls.Ui.Vis(S.Message == MidiSend.Bytes);

    /// <summary>What the last "Send now" did.</summary>
    public string Answer { get; private set; } = "";

    /// <summary>Sends the message once, so that a person can set up the device that gets it.</summary>
    public void Try()
    {
        Answer = Midi.Send(S) is { } why ? $"{Controls.Ui.Sentence(why)}." : $"{S.Summary.Replace("Send", "Sent")}.";
        Raise(nameof(Answer));
    }
}

public sealed class TimerRow : StepRow
{
    enum Spans { Own, Length, Until }

    readonly TimerStep _s;
    public TimerRow(TimerStep s) : base(s)
    {
        _s = s;
        Timer = new(MacroChoices.Timers, () => s.Timer, v => s.Timer = (string)v);
        Op = new(MacroChoices.TimerOps, () => s.Op, v => s.Op = (TimerOp)v);
        Span = new([new(Spans.Own, "Time as the timer has it"), new(Spans.Length, "Count down from"), new(Spans.Until, "Count down to")], () => Now, v =>
        {
            (s.Length, s.Until) = (Spans)v switch
            {
                Spans.Length => (LiveState.Current.Timers.FirstOrDefault(t => t.Name == s.Timer) is { Kind: TimerKind.Countdown, Duration: > 0 } t ? t.Duration : 300, null),
                Spans.Until => (0, new TimeSpan(10, 0, 0)),
                _ => (0.0, (TimeSpan?)null),
            };
            Raise(nameof(Length)); Raise(nameof(Until)); Raise(nameof(LengthVisibility)); Raise(nameof(UntilVisibility));
        });
    }

    public ChoiceSlot Timer { get; }
    public ChoiceSlot Op { get; }
    public ChoiceSlot Span { get; }
    Spans Now => _s.Length > 0 ? Spans.Length : _s.Until is not null ? Spans.Until : Spans.Own;

    public Microsoft.UI.Xaml.Visibility LengthVisibility => Controls.Ui.Vis(Now == Spans.Length);
    public Microsoft.UI.Xaml.Visibility UntilVisibility => Controls.Ui.Vis(Now == Spans.Until);

    /// <summary>Minutes and seconds. Text that is no time goes back to the last good one.</summary>
    public string Length
    {
        get => _s.Length > 0 ? ShowTimer.Format(_s.Length) : "";
        set { if (Now == Spans.Length && Controls.BinMenu.Seconds(value) is > 0 and <= 86400 and var seconds) _s.Length = seconds; Raise(nameof(Length)); }
    }

    public TimeSpan? Until
    {
        get => _s.Until;
        set { if (Now == Spans.Until && value is not null) _s.Until = value; }
    }
}

public sealed class ClearGroupRow(ClearGroupStep s) : StepRow(s)
{
    public ChoiceSlot Group { get; } = new(MacroChoices.ClearGroups, () => s.Group, v => s.Group = (string)v);
}

public sealed class AudioInputRow(AudioInputStep s) : StepRow(s)
{
    public AudioInputStep S { get; } = s;
    public ChoiceSlot Input { get; } = new(MacroChoices.Inputs, () => s.Input, v => s.Input = (string)v);
}

public sealed class CaptureStepRow(CaptureStep s) : StepRow(s)
{
    public CaptureStep S { get; } = s;
    public ChoiceSlot Capture { get; } = new(MacroChoices.Captures, () => s.Capture, v => s.Capture = (string)v);
}

public sealed class PropRow(PropStep s) : StepRow(s)
{
    public ChoiceSlot Mode { get; } = new(MacroChoices.PropModes, () => s.Mode, v => s.Mode = (PropMode)v);
    public ChoiceSlot Prop { get; } = new(MacroChoices.Props, () => s.Prop, v => s.Prop = (string)v);
}

public sealed class StageRow(StageMessageStep s) : StepRow(s)
{
    public StageMessageStep S { get; } = s;
}

/// <summary>What one screen shows: a layer set for an audience screen, a layout for a stage screen. Another kind of screen needs another list, so the page builds the row again.</summary>
public sealed class LookRow : StepRow
{
    public LookRow(LookStep s, Action<StepRow>? stale) : base(s)
    {
        IsStage = OnStage(s);
        Look = new(IsStage ? MacroChoices.StageLayouts : MacroChoices.Looks, () => s.Look, v => s.Look = (string)v);
        Screen = new(MacroChoices.Screens, () => LiveState.Current.FindScreen(s.Screen)?.Key ?? s.Screen, v =>
        {
            s.Screen = (string)v;
            if (OnStage(s) == IsStage) return;
            s.Look = (OnStage(s) ? MacroChoices.StageLayouts : MacroChoices.Looks).FirstOrDefault()?.Value as string ?? "";
            stale?.Invoke(this);
        });
    }

    bool IsStage { get; }
    public ChoiceSlot Screen { get; }
    public ChoiceSlot Look { get; }
    public string LookName => IsStage ? "Stage layout" : "Layers";

    static bool OnStage(LookStep s) => LiveState.Current.FindScreen(s.Screen) is { Group: ScreenGroup.Stage };
}

/// <summary>A step that switches a whole look; it names no screen.</summary>
public sealed class WholeLookRow(LookStep s) : StepRow(s)
{
    public ChoiceSlot Look { get; } = new(MacroChoices.WholeLooks, () => s.Look, v => s.Look = (string)v);
}

public sealed class LockRow(LockStep s) : StepRow(s)
{
    public LockStep S { get; } = s;
    public ChoiceSlot Layer { get; } = new(MacroChoices.LockableLayers, () => s.Layer, v => s.Layer = (string)v);
}

/// <summary>Which slide, then of which item. The names in the second box depend on both, so the page builds the row again when one changes.</summary>
public sealed class GoToRow : StepRow
{
    readonly GoToStep _s;

    public GoToRow(GoToStep s, Action<StepRow>? stale) : base(s)
    {
        _s = s;
        Pick = new(MacroChoices.SlidePicks, () => s.Pick, v =>
        {
            s.Pick = (SlidePick)v;
            s.Name = IsNamed ? Names().FirstOrDefault()?.Value as string ?? "" : "";
            stale?.Invoke(this);
        });
        Item = new(MacroChoices.ItemsOrLive, () => s.Item, v => { s.Item = (string)v; if (IsNamed) stale?.Invoke(this); });
        Name = new(IsNamed ? Names() : [], () => s.Name, v => s.Name = (string)v);
    }

    List<Choice> Names() => _s.Pick == SlidePick.Group ? MacroChoices.GroupsOf(_s.Item) : MacroChoices.LabelsOf(_s.Item);
    bool IsNamed => _s.Pick is SlidePick.Group or SlidePick.Label;

    public ChoiceSlot Pick { get; }
    public ChoiceSlot Item { get; }
    public ChoiceSlot Name { get; }
    public Microsoft.UI.Xaml.Visibility NumberVisibility => Controls.Ui.Vis(_s.Pick == SlidePick.Number);
    public Microsoft.UI.Xaml.Visibility NameVisibility => Controls.Ui.Vis(IsNamed);
    public Microsoft.UI.Xaml.Visibility ItemVisibility => Controls.Ui.Vis(_s.Pick is not (SlidePick.Next or SlidePick.Previous));

    /// <summary>A cleared NumberBox gives NaN; the row keeps the last good value instead.</summary>
    public double SlideNumber
    {
        get => _s.Number;
        set { if (!double.IsNaN(value)) _s.Number = (int)Math.Clamp(value, 1, 9999); Raise(nameof(SlideNumber)); }
    }
}

/// <summary>A cleared NumberBox gives NaN; the row keeps the last good value instead.</summary>
public sealed class WaitRow(WaitStep s) : StepRow(s)
{
    public double Seconds
    {
        get => s.Seconds;
        set { if (!double.IsNaN(value)) s.Seconds = Math.Clamp(value, 0.5, 3600); else Raise(nameof(Seconds)); }
    }
}

public sealed class WaitMediaRow(WaitMediaStep s) : StepRow(s)
{
    public ChoiceSlot Layer { get; } = new(MacroChoices.MediaLayers, () => s.Layer, v => s.Layer = (string)v);
}

public sealed class WaitUntilRow : StepRow, IConditionRow
{
    readonly WaitUntilStep _s;
    public WaitUntilRow(WaitUntilStep s) : base(s)
    {
        _s = s;
        AtLimit = new(MacroChoices.WaitEnds, () => s.AtLimit, v => s.AtLimit = (WaitEnd)v);
        s.Error = StepChecks.Expression(s.Condition);
    }

    public string Condition
    {
        get => _s.Condition;
        set { _s.Condition = value; _s.Error = StepChecks.Expression(value); }
    }

    public void Use(string condition) { Condition = condition; Raise(nameof(Condition)); }

    /// <summary>An empty box is no limit.</summary>
    public double Limit
    {
        get => _s.Limit > 0 ? _s.Limit : double.NaN;
        set { _s.Limit = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 86400); Raise(nameof(LimitVisibility)); }
    }

    public ChoiceSlot AtLimit { get; }
    public Microsoft.UI.Xaml.Visibility LimitVisibility => Controls.Ui.Vis(_s.Limit > 0);
}

public sealed class OutputRow(OutputStep s) : StepRow(s)
{
    public OutputStep S { get; } = s;
    public ChoiceSlot Group { get; } = new(MacroChoices.ScreenGroups, () => s.Group, v => s.Group = (ScreenGroup)v);
}

// ---- Logic steps ----

/// <summary>
/// Syntax checks for the logic editors. A row sets Step.Error when it is built and on each edit,
/// so a loaded macro shows its errors at once and the operator sees an error while typing.
/// </summary>
public static partial class StepChecks
{
    static readonly HashSet<string> Commands = ScriptFunctions.All.Where(f => f.Command).Select(f => f.Name).ToHashSet();

    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex QuotedText();

    [GeneratedRegex(@"([A-Za-z_]\w*)\s*\(")]
    private static partial Regex Call();

    [GeneratedRegex(@"^[A-Za-z_]\w*$")]
    private static partial Regex VariableName();

    [GeneratedRegex(@"^\s*([A-Za-z_]\w*)\s*=[^=]", RegexOptions.Multiline)]
    private static partial Regex Assignment();

    /// <summary>The variables that a script gives a value.</summary>
    public static IEnumerable<string> Assigned(string code) => Assignment().Matches(Lines(code)).Select(m => m.Groups[1].Value);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();

    /// <summary>
    /// Script.Check accepts commands in an expression, but the engine refuses them when the macro runs.
    /// The editor reports them here, so a condition does not fail only when the macro runs.
    /// </summary>
    public static string Expression(string text)
    {
        if (Real(Script.Check(text, script: false)) is { } error) return error;
        var bare = QuotedText().Replace(text, "\"\"");
        foreach (Match m in Call().Matches(bare))
        {
            var name = m.Groups[1].Value;
            if (Commands.Contains(name.ToLowerInvariant())) return $"{name}() changes the show. Use it in a Script step, not in an expression.";
        }
        return "";
    }

    public static string Code(string text) => Real(Script.Check(text, script: true)) ?? "";

    // The check gives every variable the value 0, so "x / count" reports a division by zero that a run may never hit.
    static string? Real(string? error) => error is not null && error.EndsWith("Division by zero", StringComparison.Ordinal) ? null : error;

    public static bool IsVariableName(string text) => VariableName().IsMatch(text);

    public static bool IsColor(string text) => HexColor().IsMatch(text);

    /// <summary>A multi-line TextBox gives \r line breaks, but the script runs line by line on \n.</summary>
    public static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}

public sealed class IfRow : StepRow, IConditionRow
{
    public void Use(string condition) { Condition = condition; Raise(nameof(Condition)); }

    readonly IfStep _s;
    public IfRow(IfStep s) : base(s) { _s = s; s.Error = StepChecks.Expression(s.Condition); }

    public string Condition
    {
        get => _s.Condition;
        set { _s.Condition = value; _s.Error = StepChecks.Expression(value); }
    }
}

/// <summary>Else and End have no fields. Their rows exist so the list can show them and indent them.</summary>
public sealed class ElseRow(ElseStep s) : StepRow(s);

public sealed class EndRow(EndStep s) : StepRow(s);

public sealed class RepeatRow : StepRow
{
    readonly RepeatStep _s;
    public RepeatRow(RepeatStep s) : base(s) { _s = s; s.Error = StepChecks.Expression(s.Times); }

    public string Times
    {
        get => _s.Times;
        set { _s.Times = value; _s.Error = StepChecks.Expression(value); }
    }
}

public sealed class SetVariableRow : StepRow
{
    readonly SetVariableStep _s;
    public SetVariableRow(SetVariableStep s) : base(s) { _s = s; Check(); }

    public string Name
    {
        get => _s.Name;
        set { _s.Name = value.Trim(); Check(); }
    }

    public string Value
    {
        get => _s.Value;
        set { _s.Value = value; Check(); }
    }

    // The name is checked first: a variable with a bad name can never be read back.
    void Check() => _s.Error = !StepChecks.IsVariableName(_s.Name)
        ? "Start the name with a letter. Use only letters, digits and _."
        : StepChecks.Expression(_s.Value);
}

public sealed class ScriptRow : StepRow
{
    readonly ScriptStep _s;
    public ScriptRow(ScriptStep s) : base(s) { _s = s; s.Error = StepChecks.Code(s.Code); }

    // The row raises no change for Code, so the TextBox keeps its caret while the operator types.
    public string Code
    {
        get => _s.Code;
        set { _s.Code = StepChecks.Lines(value); _s.Error = StepChecks.Code(_s.Code); }
    }
}

public sealed class RunMacroRow(RunMacroStep s, Macro? owner) : StepRow(s)
{
    public ChoiceSlot Macro { get; } = new(MacroChoices.MacrosExcept(owner), () => s.Macro, v => s.Macro = (string)v);
    /// <summary>Only a macro has a next step that can wait; a cue has not.</summary>
    public Microsoft.UI.Xaml.Visibility WaitVisibility => Controls.Ui.Vis(owner is not null);
    public bool? Wait { get => s.Wait; set { if (value is { } v) s.Wait = v; } }
}

public sealed class StopMacroRow(StopMacroStep s, Macro? owner) : StepRow(s)
{
    public ChoiceSlot Macro { get; } = new(MacroChoices.MacrosToStop(owner), () => s.Macro, v => s.Macro = (string)v);
}

/// <summary>
/// The content editor depends on the layer kind. When the layer changes, the row resets the content for the new kind
/// and asks the page to build the row again, so the content list always fits the layer (TriggerRow does the same for kinds).
/// </summary>
public sealed class LayerRow : StepRow
{
    readonly LayerStep _s;

    public LayerRow(LayerStep s, Action<StepRow>? stale) : base(s)
    {
        _s = s;
        S = s;
        Target = MacroChoices.FindLayer(s.Layer);
        // The engine also accepts a layer key, so a step that stores a key still selects its layer by name.
        Layer = new ChoiceSlot(MacroChoices.VisualLayers, () => Target?.Name ?? s.Layer, v =>
        {
            s.Layer = (string)v;
            s.Content = MacroChoices.DefaultContent(MacroChoices.FindLayer(s.Layer));
            stale?.Invoke(this);
        });
        Shader = new ChoiceSlot(Target?.IsShader == true ? MacroChoices.Shaders : [], () => s.Content, v => s.Content = (string)v);
        Video = new ChoiceSlot(Target?.IsVideo == true ? MacroChoices.VideoFiles : [], () => s.Content, v => s.Content = (string)v);
        Check();
    }

    public LayerStep S { get; }
    public Layer? Target { get; }
    public ChoiceSlot Layer { get; }
    public ChoiceSlot Shader { get; }
    public ChoiceSlot Video { get; }

    public Microsoft.UI.Xaml.Visibility TextVisibility => Shown(Target?.IsText == true);
    public Microsoft.UI.Xaml.Visibility ColorVisibility => Shown(Target?.IsColor == true);
    public Microsoft.UI.Xaml.Visibility ShaderVisibility => Shown(Target?.IsShader == true);
    public Microsoft.UI.Xaml.Visibility VideoVisibility => Shown(Target?.IsVideo == true);

    static Microsoft.UI.Xaml.Visibility Shown(bool on) => on ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>For the text and color boxes. The shader and video lists use their slots.</summary>
    public string Content
    {
        get => _s.Content;
        set { _s.Content = value; Check(); }
    }

    public bool? UseOpacity
    {
        get => _s.SetOpacity;
        set { if (value is { } v) _s.SetOpacity = v; }
    }

    /// <summary>A cleared NumberBox gives NaN; the row keeps the last good value instead.</summary>
    public double Opacity
    {
        get => _s.Opacity;
        set { if (!double.IsNaN(value)) _s.Opacity = Math.Clamp(value, 0, 100); else Raise(nameof(Opacity)); }
    }

    public double Fade
    {
        get => _s.Fade;
        set { if (!double.IsNaN(value)) _s.Fade = Math.Clamp(value, 0, 30); else Raise(nameof(Fade)); }
    }

    // The engine gives a color wash any text, so the editor checks the form before the screen shows a wrong color.
    // Empty content keeps what the layer shows, so only a typed color is checked.
    void Check() => _s.Error = Target?.IsColor == true && _s.Content.Length > 0 && !StepChecks.IsColor(_s.Content) ? "Type a color as #RRGGBB, for example #000000." : "";
}
