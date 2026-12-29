using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// One step of a macro. Steps are data, not code, so the editor can show and change them, the card can summarize them,
/// the dry run can play them on a copy of the output, and a whole run can be undone. Changing a field raises Summary.
/// </summary>
// The names below are stored in the library, so they never change.
[JsonDerivedType(typeof(CueStep), "cue"), JsonDerivedType(typeof(ClearStep), "clear"), JsonDerivedType(typeof(MessageStep), "message"), JsonDerivedType(typeof(TimerStep), "timer")]
[JsonDerivedType(typeof(PropStep), "prop"), JsonDerivedType(typeof(StageMessageStep), "stage"), JsonDerivedType(typeof(LookStep), "look"), JsonDerivedType(typeof(LockStep), "lock")]
[JsonDerivedType(typeof(GoToStep), "goto"), JsonDerivedType(typeof(WaitStep), "wait"), JsonDerivedType(typeof(WaitMediaStep), "waitMedia"), JsonDerivedType(typeof(LayerStep), "layer")]
[JsonDerivedType(typeof(OutputStep), "output"), JsonDerivedType(typeof(IfStep), "if"), JsonDerivedType(typeof(ElseStep), "else"), JsonDerivedType(typeof(EndStep), "end")]
[JsonDerivedType(typeof(RepeatStep), "repeat"), JsonDerivedType(typeof(SetVariableStep), "set"), JsonDerivedType(typeof(ScriptStep), "script"), JsonDerivedType(typeof(RunMacroStep), "macro")]
[JsonDerivedType(typeof(ClearGroupStep), "clearGroup"), JsonDerivedType(typeof(AudioInputStep), "input"), JsonDerivedType(typeof(CaptureStep), "capture")]
public abstract class MacroStep : Observable
{
    public abstract string Kind { get; }
    public abstract string Glyph { get; }
    public abstract string Summary { get; }
    int _depth;
    /// <summary>How deep the step sits inside If and Repeat blocks. The editor indents by it.</summary>
    [JsonIgnore] public int Depth { get => _depth; set { if (Set(ref _depth, value)) Raise(nameof(Indent)); } }
    public Microsoft.UI.Xaml.Thickness Indent => new(Depth * 24, 0, 0, 0);
    /// <summary>A syntax error in the step's expression or script, or empty. Set by the editor and the dry run.</summary>
    string _error = "";
    [JsonIgnore] public string Error { get => _error; set => Set(ref _error, value); }
    /// <summary>Sets a field and raises the summary, so the step list redraws.</summary>
    protected void Edit<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name)) Raise(nameof(Summary));
    }
    /// <summary>
    /// A copy for a duplicated macro. Fields are values, or arrays that edits replace and never change in place, so a
    /// shallow copy is independent of the original.
    /// </summary>
    public MacroStep Copy()
    {
        var copy = (MacroStep)MemberwiseClone();
        copy.DetachHandlers();
        copy.Error = "";
        return copy;
    }
    /// <summary>Else and End only close blocks, so the action strip leaves them out.</summary>
    public bool IsStructural => this is ElseStep or EndStep;
    public static string LayerName(string key) => key switch
    {
        "msg" => "Messages", "props" => "Props", "ann" => "Announcements", "slide" => "Slide", "media" => "Media", "audio" => "Audio", _ => key,
    };
}

/// <summary>Plays a media or audio file on its layer, replacing what played there.</summary>
public sealed class CueStep : MacroStep, ISlideAction
{
    string _source = "";
    public string Source { get => _source; set => Edit(ref _source, value); }
    public override string Kind => "Play media or audio";
    public override string Glyph => "\uE768";
    public override string Summary => Source.Length == 0 ? "Play: choose a file" : $"Play {Source}";
}

/// <summary>Clears layers. Locked layers stay; the run log says so.</summary>
public sealed class ClearStep : MacroStep, ISlideAction
{
    string[] _layers = [];
    public string[] Layers { get => _layers; set => Edit(ref _layers, value); }
    public override string Kind => "Clear layers";
    public override string Glyph => "\uE894";
    public override string Summary => Layers.Length == 0 ? "Clear: choose layers" : Layers.Length >= 6 ? "Clear all layers" : "Clear " + string.Join(", ", Layers.Select(LayerName));
}

/// <summary>Clears the layers of a clear group, as its button does. The group can change later, and the step follows it.</summary>
public sealed class ClearGroupStep : MacroStep, ISlideAction
{
    string _group = "";
    public string Group { get => _group; set => Edit(ref _group, value); }
    public override string Kind => "Clear a group";
    public override string Glyph => "\uE894";
    public override string Summary => Group.Length == 0 ? "Clear: choose a group" : $"Clear group {Group}";
}

/// <summary>Turns an audio input on or off.</summary>
public sealed class AudioInputStep : MacroStep, ISlideAction
{
    string _input = "";
    bool _on = true;
    public string Input { get => _input; set => Edit(ref _input, value); }
    public bool On { get => _on; set => Edit(ref _on, value); }
    public override string Kind => "Audio input";
    public override string Glyph => On ? "\uE720" : "\uF781";
    public override string Summary => Input.Length == 0 ? "Audio input: choose one" : $"Audio input {Input} {(On ? "on" : "off")}";
}

/// <summary>Starts or stops a recording or a stream.</summary>
public sealed class CaptureStep : MacroStep, ISlideAction
{
    string _capture = "";
    bool _on = true;
    public string Capture { get => _capture; set => Edit(ref _capture, value); }
    public bool On { get => _on; set => Edit(ref _on, value); }
    public override string Kind => "Record or stream";
    public override string Glyph => On ? "\uE7C8" : "\uE71A";
    public override string Summary => Capture.Length == 0 ? "Record or stream: choose one" : $"{(On ? "Start" : "Stop")} {Capture}";
}

public sealed class MessageStep : MacroStep, ISlideAction
{
    string _message = "";
    bool _show = true;
    public string Message { get => _message; set => Edit(ref _message, value); }
    public bool Show { get => _show; set => Edit(ref _show, value); }
    public override string Kind => "Show or hide a message";
    public override string Glyph => "\uE8BD";
    public override string Summary => Show ? $"Show message {Message}" : "Hide the message";
}

public enum TimerOp { Start, Stop, Reset, Restart }

public sealed class TimerStep : MacroStep, ISlideAction
{
    string _timer = "";
    TimerOp _op = TimerOp.Restart;
    public string Timer { get => _timer; set => Edit(ref _timer, value); }
    public TimerOp Op { get => _op; set => Edit(ref _op, value); }
    double _length;
    TimeSpan? _until;
    /// <summary>Seconds. The timer becomes a countdown of this length before the step starts it; 0 keeps what the timer has.</summary>
    [SkipUsual(0.0)] public double Length { get => _length; set => Edit(ref _length, value); }
    /// <summary>The timer becomes a countdown to this time of day; null keeps what the timer has.</summary>
    public TimeSpan? Until { get => _until; set => Edit(ref _until, value); }
    public override string Kind => "Control a timer";
    public override string Glyph => "\uE916";
    public override string Summary => $"{Op} timer {Timer}{(Length > 0 ? $" at {ShowTimer.Format(Length)}" : Until is { } t ? $" to {DateTime.Today.Add(t):h:mm tt}" : "")}";
}

/// <summary>Only shows the prop in place of the others. Show adds it to them. Clear takes it off.</summary>
public enum PropMode { Only, Show, Clear }

public sealed class PropStep : MacroStep, ISlideAction
{
    string _prop = "";
    PropMode _mode;
    /// <summary>The name of the prop. Empty takes all props off.</summary>
    public string Prop { get => _prop; set => Edit(ref _prop, value); }
    [SkipUsual(PropMode.Only)] public PropMode Mode { get => _mode; set => Edit(ref _mode, value); }
    public override string Kind => "Show or clear a prop";
    public override string Glyph => "\uECA5";
    public override string Summary => Prop.Length == 0 ? "Clear the props" : Mode switch { PropMode.Only => $"Show only prop {Prop}", PropMode.Show => $"Show prop {Prop}", _ => $"Clear prop {Prop}" };
}

public sealed class StageMessageStep : MacroStep, ISlideAction
{
    string _text = "";
    public string Text { get => _text; set => Edit(ref _text, value); }
    public override string Kind => "Stage message";
    public override string Glyph => "\uE7F8";
    public override string Summary => Text.Length == 0 ? "Clear the stage message" : $"Stage: \u201C{Text}\u201D";
}

/// <summary>With no screen, switches a whole look, as ProPresenter macros do. With a screen, sets only that screen's layers.</summary>
public sealed class LookStep : MacroStep, ISlideAction
{
    string _screen = "";
    string _look = "Full";
    /// <summary>The key of one screen, which stays when the screen gets another name; a name works too. Empty: the look of all of them.</summary>
    public string Screen { get => _screen; set => Edit(ref _screen, value); }
    public string Look { get => _look; set => Edit(ref _look, value); }
    public override string Kind => Screen.Length == 0 ? "Switch the look" : "Set a screen's layers";
    public override string Glyph => Screen.Length == 0 ? "\uE890" : "\uE7F4";
    public override string Summary => Screen.Length == 0 ? $"Look {Look}" : $"Layers {Look} on {LiveState.Current.FindScreen(Screen)?.Name ?? Screen}";
}

/// <summary>Locks or unlocks a layer, so slide actions and other macros cannot replace it.</summary>
public sealed class LockStep : MacroStep
{
    string _layer = "media";
    bool _lock = true;
    public string Layer { get => _layer; set => Edit(ref _layer, value); }
    public bool Lock { get => _lock; set => Edit(ref _lock, value); }
    public override string Kind => "Lock or unlock a layer";
    public override string Glyph => "\uE72E";
    public override string Summary => $"{(Lock ? "Lock" : "Unlock")} {LayerName(Layer)}";
}

/// <summary>Takes the first slide of a service item live.</summary>
public sealed class GoToStep : MacroStep
{
    string _item = "";
    public string Item { get => _item; set => Edit(ref _item, value); }
    public override string Kind => "Go to an item";
    public override string Glyph => "\uE72A";
    public override string Summary => $"Go to {Item}";
}

public sealed class WaitStep : MacroStep
{
    double _seconds = 2;
    public double Seconds { get => _seconds; set => Edit(ref _seconds, value); }
    public override string Kind => "Wait";
    public override string Glyph => "\uE823";
    public override string Summary => $"Wait {Seconds:0.#} s";
}

/// <summary>Waits until what plays on a layer ends, or the layer is cleared. Lets a macro chain a video into a loop.</summary>
public sealed class WaitMediaStep : MacroStep
{
    string _layer = "media";
    public string Layer { get => _layer; set => Edit(ref _layer, value); }
    public override string Kind => "Wait for media to end";
    public override string Glyph => "\uE9F5";
    public override string Summary => $"Wait until {LayerName(Layer)} ends";
}

/// <summary>Sets what a custom layer shows, and or its opacity with a fade. Opacity is in percent.</summary>
public sealed class LayerStep : MacroStep, ISlideAction
{
    string _layer = "";
    string _content = "";
    bool _setOpacity;
    double _opacity = 100, _fade;
    public string Layer { get => _layer; set => Edit(ref _layer, value); }
    public string Content { get => _content; set => Edit(ref _content, value); }
    public bool SetOpacity { get => _setOpacity; set => Edit(ref _setOpacity, value); }
    public double Opacity { get => _opacity; set => Edit(ref _opacity, value); }
    public double Fade { get => _fade; set => Edit(ref _fade, value); }
    public override string Kind => "Set a layer";
    public override string Glyph => "\uE81E";
    public override string Summary => $"Layer {Layer}" + (Content.Length > 0 ? $": {Content}" : "") + (SetOpacity ? $" at {Opacity:0}%" + (Fade > 0 ? $" over {Fade:0.#} s" : "") : "");
}

public sealed class OutputStep : MacroStep
{
    ScreenGroup _group;
    bool _on = true;
    public ScreenGroup Group { get => _group; set => Edit(ref _group, value); }
    public bool On { get => _on; set => Edit(ref _on, value); }
    public override string Kind => "Turn an output on or off";
    public override string Glyph => "\uE7E8";
    public override string Summary => $"{Group} output {(On ? "on" : "off")}";
}

// ---- Logic steps: what ProPresenter macros cannot do ----

/// <summary>Runs the steps up to the matching Else or End only when the condition is true.</summary>
public sealed class IfStep : MacroStep
{
    string _condition = "on(\"media\")";
    public string Condition { get => _condition; set => Edit(ref _condition, value); }
    public override string Kind => "If";
    public override string Glyph => "\uE8AB";
    public override string Summary => $"If {Condition}";
}

/// <summary>Starts the steps that run when the If above it was false.</summary>
public sealed class ElseStep : MacroStep
{
    public override string Kind => "Else";
    public override string Glyph => "\uE7A7";
    public override string Summary => "Else";
}

/// <summary>Closes the nearest open If or Repeat.</summary>
public sealed class EndStep : MacroStep
{
    public override string Kind => "End";
    public override string Glyph => "\uE738";
    public override string Summary => "End";
}

/// <summary>Repeats the steps up to the matching End. Times is an expression; waits inside let a loop run over minutes.</summary>
public sealed class RepeatStep : MacroStep
{
    string _times = "3";
    public string Times { get => _times; set => Edit(ref _times, value); }
    public override string Kind => "Repeat";
    public override string Glyph => "\uE8EE";
    public override string Summary => $"Repeat {Times} times";
}

/// <summary>Sets a variable to the value of an expression. Variables last for the session and show in messages as {var:name}.</summary>
public sealed class SetVariableStep : MacroStep
{
    string _name = "count";
    string _value = "count + 1";
    public string Name { get => _name; set => Edit(ref _name, value); }
    public string Value { get => _value; set => Edit(ref _value, value); }
    public override string Kind => "Set a variable";
    public override string Glyph => "\uE8EF";
    public override string Summary => $"{Name} = {Value}";
}

/// <summary>Runs script lines: assignments and commands such as play(), clear(), show() and log().</summary>
public sealed class ScriptStep : MacroStep
{
    string _code = "// One command or assignment per line\nlog(\"Hello from \" + item())";
    public string Code { get => _code; set => Edit(ref _code, value); }
    public override string Kind => "Script";
    public override string Glyph => "\uE943";
    public override string Summary
    {
        get
        {
            var lines = Code.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("//")).ToList();
            return lines.Count == 0 ? "Script: empty" : lines.Count == 1 ? $"Script: {lines[0]}" : $"Script: {lines.Count} lines";
        }
    }
}

/// <summary>Runs another macro, so shared step lists live in one place.</summary>
public sealed class RunMacroStep : MacroStep, ISlideAction
{
    string _macro = "";
    public string Macro { get => _macro; set => Edit(ref _macro, value); }
    public override string Kind => "Run a macro";
    public override string Glyph => "\uEA86";
    public override string Summary => $"Run macro {Macro}";
}

/// <summary>A macro variable, listed in Settings › Macros so the operator can see and reset the show's state.</summary>
public sealed class MacroVariable : Observable
{
    public string Name { get; init; } = "";
    object _value = 0.0;
    public object Value { get => _value; set { if (Set(ref _value, value)) Raise(nameof(Text)); } }
    public string Text => Script.Text(Value);
}

public enum TriggerKind { ClockTime, TimerEnds, MediaEnds, ItemLive, GroupLive, ShowOpens }

/// <summary>
/// Something that starts a macro by itself. ProPresenter starts macros by hand, from a slide, from its calendar or at
/// startup. Here a macro can also start when a service opens (at load and when the operator opens a service), at a clock time, when a timer ends, when media ends, or
/// when an item or group goes live.
/// </summary>
public sealed class MacroTrigger : Observable
{
    TriggerKind _kind;
    string _value = "";
    bool _enabled = true;
    public TriggerKind Kind { get => _kind; set { if (Set(ref _kind, value)) Raise(nameof(Summary)); } }
    public string Value { get => _value; set { if (Set(ref _value, value)) Raise(nameof(Summary)); } }
    public bool IsEnabled { get => _enabled; set => Set(ref _enabled, value); }
    IReadOnlyList<DayOfWeek> _days = [];
    /// <summary>The days on which a clock time counts; none for every day. A weekly event of a calendar is a time with one day.</summary>
    [SkipEmpty] public IReadOnlyList<DayOfWeek> Days { get => _days; set { if (Set(ref _days, value)) { Raise(nameof(Summary)); Raise(nameof(DaysText)); } } }
    public bool IsOnDay(DayOfWeek day) => Kind != TriggerKind.ClockTime || Days.Count == 0 || Days.Contains(day);
    bool IsEveryDay => Days.Distinct().Count() is 0 or 7;
    /// <summary>The days in words, in the order of a week.</summary>
    public string DaysText => IsEveryDay ? "Every day"
        : string.Join(", ", Days.Distinct().Order().Select(d => System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(d)));
    /// <summary>When a service opens takes no value, so its row shows no value editor.</summary>
    public bool HasValue => Kind != TriggerKind.ShowOpens;
    public string Glyph => Kind switch { TriggerKind.ShowOpens => "\uE7E8", TriggerKind.ClockTime => "\uE823", TriggerKind.TimerEnds => "\uE916", TriggerKind.MediaEnds => "\uE714", TriggerKind.ItemLive => "\uE8A5", _ => "\uE8FD" };
    public string Summary => Kind switch
    {
        TriggerKind.ClockTime => IsEveryDay ? $"At {Value}" : $"At {Value}, {DaysText}",
        TriggerKind.TimerEnds => $"When timer {Value} ends",
        TriggerKind.MediaEnds => $"When {MacroStep.LayerName(Value)} ends",
        TriggerKind.ItemLive => $"When {Value} goes live",
        TriggerKind.ShowOpens => "When a service opens",
        _ => $"When a {Value} slide goes live",
    };
    public static string KindName(TriggerKind k) => k switch
    {
        TriggerKind.ClockTime => "At a time of day", TriggerKind.TimerEnds => "When a timer ends", TriggerKind.MediaEnds => "When media ends",
        TriggerKind.ItemLive => "When an item goes live", TriggerKind.ShowOpens => "When a service opens", _ => "When a group goes live",
    };
}

public sealed class Macro : Observable, ISelectable, IContent
{
    // Not init: the generated XAML type info sets each property.
    [JsonInclude] public Guid Id { get; internal set; } = Guid.CreateVersion7();
    bool _selected;
    [JsonIgnore] public bool IsSelected { get => _selected; set => Set(ref _selected, value); }

    string _name = "";
    public string Name { get => _name; set { if (Set(ref _name, value)) { Raise(nameof(StateName)); Raise(nameof(Tip)); } } }
    string _glyph = "\uE945";
    public string Glyph { get => _glyph; set => Set(ref _glyph, value); }
    Color _color = GroupPalette.Slate;
    /// <summary>The icon on it is white, so a macro with no color gets one.</summary>
    public Color Color { get => _color; set { if (Set(ref _color, value.A == 0 ? GroupPalette.Slate : value)) Raise(nameof(Brush)); } }
    /// <summary>The tile fill. A property, so a card tile follows a color change from the panel's menu.</summary>
    public Microsoft.UI.Xaml.Media.SolidColorBrush Brush => new(Color);
    string _shortcut = "";
    public string Shortcut { get => _shortcut; set { if (Set(ref _shortcut, value)) Raise(nameof(Tip)); } }
    [Stored] public ObservableCollection<MacroStep> Steps { get; } = [];
    [Stored] public ObservableCollection<MacroTrigger> Triggers { get; } = [];
    /// <summary>
    /// The collections the macro is in. As in ProPresenter, a macro can be in several collections or in none; the panel
    /// shows one collection or all macros. The names match <see cref="LiveState.MacroCollections"/>.
    /// </summary>
    [Stored] public ObservableCollection<string> Collections { get; } = [];

    public Macro()
    {
        Steps.CollectionChanged += (_, _) => RaiseSteps();
        Triggers.CollectionChanged += (_, _) => RaiseTriggers();
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StateName)) Raise(nameof(RowName)); };
    }

    /// <summary>How many step icons the action strip shows before "+N".</summary>
    public const int StripLength = 6;
    /// <summary>The steps the action strip shows: every step but Else and End, in order.</summary>
    public List<MacroStep> ActionSteps => Steps.Where(s => !s.IsStructural).Take(StripLength).ToList();
    /// <summary>"+3" when the strip leaves steps out, else empty.</summary>
    public string MoreActions { get { int n = Steps.Count(s => !s.IsStructural) - StripLength; return n > 0 ? $"+{n}" : ""; } }
    /// <summary>A card shows this glyph when something starts the macro by itself, as ProPresenter marks startup and calendar macros.</summary>
    public string TriggerGlyph => Triggers.FirstOrDefault(t => t.IsEnabled)?.Glyph ?? "";
    /// <summary>Turns the "When a service opens" trigger on or off, as ProPresenter's Trigger on Startup does.</summary>
    public bool RunsWhenShowOpens
    {
        get => Triggers.Any(t => t.Kind == TriggerKind.ShowOpens && t.IsEnabled);
        set
        {
            if (value == RunsWhenShowOpens) return;
            var existing = Triggers.FirstOrDefault(t => t.Kind == TriggerKind.ShowOpens);
            if (value && existing is not null) existing.IsEnabled = true;
            else if (value) Triggers.Add(new MacroTrigger { Kind = TriggerKind.ShowOpens });
            else foreach (var t in Triggers.Where(t => t.Kind == TriggerKind.ShowOpens).ToList()) Triggers.Remove(t);
            RaiseTriggers();
        }
    }
    /// <summary>A card's tooltip: the name, its key, what starts it, and its first steps.</summary>
    public string Tip => string.Join("\n", new[] { Name, Shortcut, TriggerSummary, Summary }.Where(t => t.Length > 0));
    /// <summary>A row reads its steps to screen readers, since the strip shows only icons.</summary>
    public string RowName => IsRunning ? StateName : $"{Name}. {Summary}";

    /// <summary>False for a macro with no steps, or only Else and End; its row says "No steps" in place of the strip.</summary>
    public bool HasActions => Steps.Any(s => !s.IsStructural);

    void RaiseSteps() { Raise(nameof(Summary)); Raise(nameof(HasActions)); Raise(nameof(ActionSteps)); Raise(nameof(MoreActions)); Raise(nameof(Tip)); Raise(nameof(RowName)); }
    void RaiseTriggers() { Raise(nameof(TriggerSummary)); Raise(nameof(TriggerGlyph)); Raise(nameof(RunsWhenShowOpens)); Raise(nameof(StatusText)); Raise(nameof(Tip)); }

    /// <summary>A copy with its own steps, triggers and collections, and no key: a key belongs to one macro.</summary>
    public Macro Duplicate(string name)
    {
        var copy = new Macro { Name = name, Glyph = Glyph, Color = Color };
        foreach (var s in Steps) copy.Steps.Add(s.Copy());
        foreach (var t in Triggers) copy.Triggers.Add(new MacroTrigger { Kind = t.Kind, Value = t.Value, IsEnabled = t.IsEnabled, Days = t.Days });
        foreach (var c in Collections) copy.Collections.Add(c);
        copy.Reindent();
        return copy;
    }
    /// <summary>What the last run did, step by step, including steps it skipped and why.</summary>
    public ObservableCollection<string> Log { get; } = [];

    public string Summary => Steps.Count == 0 ? "No steps" : string.Join(" · ", Steps.Take(3).Select(s => s.Summary)) + (Steps.Count > 3 ? $" · {Steps.Count - 3} more" : "");
    public string TriggerSummary => Triggers.Count(t => t.IsEnabled) switch { 0 => "", 1 => Triggers.First(t => t.IsEnabled).Summary, var n => $"{n} triggers" };

    bool _running;
    [JsonIgnore] public bool IsRunning { get => _running; set { if (Set(ref _running, value)) { Raise(nameof(StateName)); Raise(nameof(StatusText)); } } }
    int _step = -1;
    [JsonIgnore] public int CurrentStep { get => _step; set { if (Set(ref _step, value)) { Raise(nameof(Progress)); Raise(nameof(StatusText)); Raise(nameof(StateName)); } } }
    public double Progress => Steps.Count == 0 ? 0 : 100.0 * Math.Max(0, CurrentStep) / Steps.Count;
    string _waitText = "";
    [JsonIgnore] public string WaitText { get => _waitText; set { if (Set(ref _waitText, value)) { Raise(nameof(StatusText)); Raise(nameof(StateName)); } } }
    DateTime? _lastRun;
    [JsonIgnore] public DateTime? LastRun { get => _lastRun; set { if (Set(ref _lastRun, value)) Raise(nameof(StatusText)); } }
    string _lastReason = "";
    [JsonIgnore] public string LastReason { get => _lastReason; set => Set(ref _lastReason, value); }
    public string StatusText => IsRunning
        ? $"Step {CurrentStep + 1} of {Steps.Count}{(WaitText.Length > 0 ? " · " + WaitText : "")}"
        : LastRun is { } t ? $"Ran {t:h:mm:ss}{(LastReason.Length > 0 ? " · " + LastReason : "")}" : TriggerSummary;
    public string StateName => IsRunning ? $"{Name}, running, {StatusText}" : Name;

    /// <summary>Called after an edit inside a step or trigger, which the collections do not report.</summary>
    public void Touch() { Reindent(); RaiseSteps(); RaiseTriggers(); }

    /// <summary>Sets each step's depth from the If, Repeat, Else and End steps. Returns a structure problem, or null.</summary>
    public string? Reindent()
    {
        int depth = 0;
        string? problem = null;
        foreach (var s in Steps)
        {
            if (s is EndStep or ElseStep) depth--;
            if (depth < 0) { problem ??= $"{s.Kind} has no If or Repeat above it"; depth = 0; }
            s.Depth = depth;
            if (s is IfStep or RepeatStep or ElseStep) depth++;
        }
        if (depth > 0) problem ??= "An If or Repeat has no End";
        return problem;
    }
}

/// <summary>Named sources a macro can play: the media bin and the audio bin. <see cref="MediaBin"/> fills it.</summary>
public static class SourceCatalog
{
    /// <summary>A bin item. Folder and Detail ("Loop · 4K", an artist) let the library list it as the bin does.</summary>
    public sealed record Entry(string Name, string Layer, LayerCue Cue, bool Missing, string Folder = "", string Detail = "", string Length = "");
    public static IReadOnlyList<Entry> All { get; private set; } = [];
    static Dictionary<string, Entry> _byName = [];
    public static Entry? Find(string name) => _byName.GetValueOrDefault(name);
    /// <summary>Raised after the bins change, so views that name a file look it up again.</summary>
    public static event Action? Changed;
    public static void Set(IReadOnlyList<Entry> entries)
    {
        All = entries;
        _byName = entries.DistinctBy(e => e.Name).ToDictionary(e => e.Name);
        Changed?.Invoke();
    }
}
