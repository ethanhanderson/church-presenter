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

    public string RowName => $"Step {Number}, {Step.Kind}";

    /// <param name="owner">The macro that holds the step. A Run step does not offer it, because a macro cannot run itself.</param>
    /// <param name="stale">Called when the row must be built again, for example when a Set layer step gets a layer of another kind.</param>
    public static StepRow For(MacroStep step, Macro? owner = null, Action<StepRow>? stale = null) => step switch
    {
        CueStep s => new CueRow(s),
        ClearStep s => new ClearRow(s),
        ClearGroupStep s => new ClearGroupRow(s),
        AudioInputStep s => new AudioInputRow(s),
        CaptureStep s => new CaptureStepRow(s),
        MessageStep s => new MessageRow(s),
        TimerStep s => new TimerRow(s),
        PropStep s => new PropRow(s),
        StageMessageStep s => new StageRow(s),
        LookStep { Screen: "" } s => new WholeLookRow(s),
        LookStep s => new LookRow(s),
        LockStep s => new LockRow(s),
        GoToStep s => new GoToRow(s),
        WaitStep s => new WaitRow(s),
        WaitMediaStep s => new WaitMediaRow(s),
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

public sealed class LookRow(LookStep s) : StepRow(s)
{
    public ChoiceSlot Screen { get; } = new(MacroChoices.AudienceScreens, () => LiveState.Current.FindScreen(s.Screen)?.Key ?? s.Screen, v => s.Screen = (string)v);
    public ChoiceSlot Look { get; } = new(MacroChoices.Looks, () => s.Look, v => s.Look = (string)v);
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

public sealed class GoToRow(GoToStep s) : StepRow(s)
{
    public ChoiceSlot Item { get; } = new(MacroChoices.Items, () => s.Item, v => s.Item = (string)v);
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

public sealed class IfRow : StepRow
{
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
