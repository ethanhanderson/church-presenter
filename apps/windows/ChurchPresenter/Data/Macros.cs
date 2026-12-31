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
[JsonDerivedType(typeof(WaitUntilStep), "waitUntil"), JsonDerivedType(typeof(StopMacroStep), "stopMacro"), JsonDerivedType(typeof(MidiStep), "midi")]
public abstract class MacroStep : Observable
{
    public abstract string Kind { get; }
    public abstract string Glyph { get; }
    public abstract string Summary { get; }
    bool _on = true;
    /// <summary>A step that is off stays in the macro and does nothing. With an If or a Repeat, all steps in its block are off too.</summary>
    [SkipUsual(true)] public bool IsEnabled { get => _on; set => Edit(ref _on, value); }
    string _note = "";
    /// <summary>What the operator wrote about the step. The engine does not read it.</summary>
    [SkipEmpty] public string Note { get => _note; set => Set(ref _note, value); }
    bool _rests;
    /// <summary>True when the step does not run, because it is off or its block is. <see cref="Macro.Reindent"/> sets it.</summary>
    public bool Rests { get => _rests; internal set => Set(ref _rests, value); }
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
        "msg" => "Messages", "props" => "Props", "ann" => "Announcements", "slide" => "Slide", "media" => "Media", "audio" => "Audio", _ => LiveState.Current.Layers.FirstOrDefault(l => l.Key == key)?.Name ?? key,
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

/// <summary>What a Send MIDI step sends. Press is a key that goes down and comes up again. The numbers are stored.</summary>
public enum MidiSend { Press = 0, NoteOn = 1, NoteOff = 2, Control = 3, Program = 4, Bytes = 5 }

/// <summary>Sends one MIDI message, for example to a light desk, to one output or to all that are on.</summary>
public sealed class MidiStep : MacroStep, ISlideAction
{
    MidiSend _message;
    int _number = 60, _value = 127, _channel = 1;
    string _output = "", _data = "";
    public MidiSend Message { get => _message; set => Edit(ref _message, value); }
    /// <summary>The key, the controller or the program, from 0.</summary>
    public int Number { get => _number; set => Edit(ref _number, value); }
    public int Value { get => _value; set => Edit(ref _value, value); }
    /// <summary>1 to 16.</summary>
    public int Channel { get => _channel; set => Edit(ref _channel, value); }
    /// <summary>The name of the device; empty for all that are on in Settings.</summary>
    [SkipEmpty] public string Output { get => _output; set => Edit(ref _output, value); }
    /// <summary>One whole message of any kind in hexadecimal, such as "F0 7F 7F 06 02 F7". Only for <see cref="MidiSend.Bytes"/>.</summary>
    [SkipEmpty] public string Data { get => _data; set => Edit(ref _data, value); }
    public override string Kind => "Send MIDI";
    public override string Glyph => "\uE9E9";
    public bool HasValue => Message is MidiSend.Press or MidiSend.NoteOn or MidiSend.Control;
    public override string Summary => Message == MidiSend.Bytes ? Data.Length == 0 ? "Send MIDI: write the bytes" : $"Send MIDI {Data}{To}"
        : $"Send {Message switch { MidiSend.NoteOn => "note on", MidiSend.NoteOff => "note off", MidiSend.Control => "control", MidiSend.Program => "program", _ => "note" }} {Number}{(HasValue ? $", value {Value}" : "")}, channel {Channel}{To}";
    string To => Output.Length > 0 ? $" to {Output}" : "";

    /// <summary>What is wrong with the message; null when it can go out.</summary>
    [JsonIgnore] public string? Problem =>
        Message == MidiSend.Bytes ? Read(Data) is null ? "write one whole message as hexadecimal bytes, such as 90 3C 7F or F0 7F 7F 06 02 F7" : null
        : Number is < 0 or > 127 ? "Number goes from 0 to 127" : Value is < 0 or > 127 ? "Value goes from 0 to 127" : Channel is < 1 or > 16 ? "Channel goes from 1 to 16" : null;

    /// <summary>What goes out first; null when it has a problem.</summary>
    public byte[]? ToBytes() => Problem is not null ? null : Message switch
    {
        MidiSend.Bytes => Read(Data),
        MidiSend.NoteOff => [Status(0x80), (byte)Number, 0],
        MidiSend.Control => [Status(0xB0), (byte)Number, (byte)Value],
        MidiSend.Program => [Status(0xC0), (byte)Number],
        _ => [Status(0x90), (byte)Number, (byte)Value],
    };
    byte Status(int kind) => (byte)(kind | Channel - 1);

    static byte[]? Read(string text)
    {
        byte[] raw;
        try { raw = Convert.FromHexString(string.Concat(text.Where(c => !char.IsWhiteSpace(c)))); } catch (FormatException) { return null; }
        if (raw.Length == 0 || raw[0] < 0x80) return null;
        if (raw[0] == 0xF0) return raw.Length > 2 && raw[^1] == 0xF7 && raw[1..^1].All(b => b < 0x80) ? raw : null;
        int length = raw[0] switch { >= 0xC0 and < 0xE0 or 0xF1 or 0xF3 => 2, < 0xF0 or 0xF2 => 3, 0xF4 or 0xF5 or 0xF7 or 0xF9 or 0xFD => 0, _ => 1 };
        return raw.Length == length && raw.Skip(1).All(b => b < 0x80) ? raw : null;
    }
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

/// <summary>Which slide a Take a slide step takes. The numbers are stored.</summary>
public enum SlidePick { First = 0, Number = 1, Group = 2, Label = 3, Next = 4, Previous = 5 }

/// <summary>Takes a slide live: one of a service item, or the next or the previous one, as the arrow keys do.</summary>
public sealed class GoToStep : MacroStep
{
    string _item = "", _name = "";
    SlidePick _pick;
    int _number = 1;
    /// <summary>The title of the item. Empty: the item of the slide that was taken last, whatever it is. Next and Previous do not use it.</summary>
    public string Item { get => _item; set => Edit(ref _item, value); }
    [SkipUsual(SlidePick.First)] public SlidePick Pick { get => _pick; set => Edit(ref _pick, value); }
    /// <summary>For <see cref="SlidePick.Number"/>: the place of the slide in its item, from 1.</summary>
    [SkipUsual(1)] public int Number { get => _number; set => Edit(ref _number, Math.Max(1, value)); }
    /// <summary>The name of the group or the label.</summary>
    [SkipEmpty] public string Name { get => _name; set => Edit(ref _name, value); }
    public override string Kind => "Take a slide";
    public override string Glyph => "\uE72A";
    public override string Summary => Pick switch
    {
        SlidePick.Next => "Take the next slide",
        SlidePick.Previous => "Take the slide before",
        SlidePick.Number => $"Take slide {Number}{Of}",
        SlidePick.Group or SlidePick.Label => Name.Length == 0 ? $"Take a slide: choose a {Pick.ToString().ToLowerInvariant()}" : $"Take {Name}{Of}",
        _ => Item.Length == 0 ? "Take the first slide again" : $"Go to {Item}",
    };
    string Of => Item.Length == 0 ? "" : $" of {Item}";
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

/// <summary>What a wait does when its time is over. The numbers are stored.</summary>
public enum WaitEnd { GoOn = 0, StopMacro = 1 }

/// <summary>
/// Waits until a condition is true. The engine looks when the show or a variable changes, and each second for what goes on by itself,
/// such as a timer.
/// </summary>
public sealed class WaitUntilStep : MacroStep
{
    string _condition = "remaining(\"media\") <= 10";
    double _limit = 60;
    WaitEnd _end;
    public string Condition { get => _condition; set => Edit(ref _condition, value); }
    /// <summary>The longest wait in seconds; 0 for no limit.</summary>
    public double Limit { get => _limit; set => Edit(ref _limit, Math.Max(0, value)); }
    /// <summary>What comes when the condition is still false after the longest wait.</summary>
    [SkipUsual(WaitEnd.GoOn)] public WaitEnd AtLimit { get => _end; set => Edit(ref _end, value); }
    public override string Kind => "Wait until";
    public override string Glyph => "\uE73E";
    public override string Summary => $"Wait until {Condition}" + (Limit <= 0 ? "" : $", at most {Limit:0.#} s{(AtLimit == WaitEnd.StopMacro ? ", then stop" : "")}");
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
    bool _wait;
    public string Macro { get => _macro; set => Edit(ref _macro, value); }
    /// <summary>The next step waits until the other macro ends. A slide action has no next step that could wait, so it does not use this.</summary>
    [SkipUsual(false)] public bool Wait { get => _wait; set => Edit(ref _wait, value); }
    public override string Kind => "Run a macro";
    public override string Glyph => "\uEA86";
    public override string Summary => $"Run macro {Macro}{(Wait ? " and wait for its end" : "")}";
}

/// <summary>Stops a macro that runs. What it did already stays.</summary>
public sealed class StopMacroStep : MacroStep, ISlideAction
{
    string _macro = "";
    /// <summary>The name of the macro. It can be the macro of this step, which then ends here. Empty: every macro but this one.</summary>
    public string Macro { get => _macro; set => Edit(ref _macro, value); }
    public override string Kind => "Stop a macro";
    public override string Glyph => "\uE71A";
    public override string Summary => Macro.Length == 0 ? "Stop all other macros" : $"Stop macro {Macro}";
}

/// <summary>A macro variable, listed in Settings › Macros so the operator can see and reset the show's state.</summary>
public sealed class MacroVariable : Observable
{
    public string Name { get; init; } = "";
    object _value = 0.0;
    public object Value { get => _value; set { if (Set(ref _value, value)) Raise(nameof(Text)); } }
    public string Text => Script.Text(Value);
}

public enum TriggerKind { ClockTime, TimerEnds, MediaEnds, ItemLive, GroupLive, ShowOpens, LookLive, VariableChanges, Midi }

/// <summary>What a macro does when something starts it while it runs. The numbers are stored.</summary>
public enum RunAgain { Restart = 0, Ignore = 1, Both = 2 }

/// <summary>
/// Something that starts a macro by itself. ProPresenter starts macros by hand, from a slide, from its calendar or at
/// startup. Here a macro can also start when a service opens (at load and when the operator opens a service), at a clock time, when a timer ends, when media ends,
/// when an item or group goes live, when a look goes live, when a variable changes, or when a MIDI message comes in.
/// </summary>
public sealed class MacroTrigger : Observable
{
    TriggerKind _kind;
    string _value = "";
    bool _enabled = true;
    public TriggerKind Kind { get => _kind; set { if (Set(ref _kind, value)) Raise(nameof(Summary)); } }
    /// <summary>The time, or the name of what the trigger watches. Empty with <see cref="TriggerKind.LookLive"/>: every look. For MIDI see <see cref="MidiSignal"/>.</summary>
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
    public string Glyph => Kind switch { TriggerKind.Midi => "\uE9E9", TriggerKind.ShowOpens => "\uE7E8", TriggerKind.ClockTime => "\uE823", TriggerKind.TimerEnds => "\uE916", TriggerKind.MediaEnds => "\uE714", TriggerKind.ItemLive => "\uE8A5", TriggerKind.LookLive => "\uE890", TriggerKind.VariableChanges => "\uE8EF", _ => "\uE8FD" };
    public string Summary => Kind switch
    {
        TriggerKind.ClockTime => IsEveryDay ? $"At {Value}" : $"At {Value}, {DaysText}",
        TriggerKind.TimerEnds => $"When timer {Value} ends",
        TriggerKind.MediaEnds => $"When {MacroStep.LayerName(Value)} ends",
        TriggerKind.ItemLive => $"When {Value} goes live",
        TriggerKind.ShowOpens => "When a service opens",
        TriggerKind.LookLive => Value.Length == 0 ? "When the look changes" : $"When look {Value} goes live",
        TriggerKind.VariableChanges => $"When variable {Value} changes",
        TriggerKind.Midi => Value.Length == 0 ? "When a MIDI signal comes: choose it" : $"When MIDI {Value} comes",
        _ => $"When {(Value.Length > 0 && "AEIOUaeiou".Contains(Value[0]) ? "an" : "a")} {Value} slide goes live",
    };
    public static string KindName(TriggerKind k) => k switch
    {
        TriggerKind.ClockTime => "At a time of day", TriggerKind.TimerEnds => "When a timer ends", TriggerKind.MediaEnds => "When media ends",
        TriggerKind.ItemLive => "When an item goes live", TriggerKind.ShowOpens => "When a service opens", TriggerKind.LookLive => "When a look goes live",
        TriggerKind.VariableChanges => "When a variable changes", TriggerKind.Midi => "When a MIDI signal comes", _ => "When a group goes live",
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
    RunAgain _again;
    /// <summary>What happens when something starts this macro while it runs: it starts over, nothing happens, or it runs twice at one time.</summary>
    [SkipUsual(RunAgain.Restart)] public RunAgain WhenRunning { get => _again; set => Set(ref _again, value); }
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
    /// <summary>The steps that do something: every step that is not off, but for Else and End.</summary>
    IEnumerable<MacroStep> Working => Steps.Where(s => !s.IsStructural && !s.Rests && s.IsEnabled);
    /// <summary>The steps the action strip shows, in order.</summary>
    public List<MacroStep> ActionSteps => Working.Take(StripLength).ToList();
    /// <summary>"+3" when the strip leaves steps out, else empty.</summary>
    public string MoreActions { get { int n = Working.Count() - StripLength; return n > 0 ? $"+{n}" : ""; } }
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

    /// <summary>False for a macro in which no step does something; its row says "No steps" in place of the strip.</summary>
    public bool HasActions => Working.Any();

    void RaiseSteps() { Raise(nameof(Summary)); Raise(nameof(HasActions)); Raise(nameof(ActionSteps)); Raise(nameof(MoreActions)); Raise(nameof(Tip)); Raise(nameof(RowName)); }
    void RaiseTriggers() { Raise(nameof(TriggerSummary)); Raise(nameof(TriggerGlyph)); Raise(nameof(RunsWhenShowOpens)); Raise(nameof(StatusText)); Raise(nameof(Tip)); }

    /// <summary>A copy with its own steps, triggers and collections, and no key: a key belongs to one macro.</summary>
    public Macro Duplicate(string name)
    {
        var copy = new Macro { Name = name, Glyph = Glyph, Color = Color, WhenRunning = WhenRunning };
        foreach (var s in Steps) copy.Steps.Add(s.Copy());
        foreach (var t in Triggers) copy.Triggers.Add(new MacroTrigger { Kind = t.Kind, Value = t.Value, IsEnabled = t.IsEnabled, Days = t.Days });
        foreach (var c in Collections) copy.Collections.Add(c);
        copy.Reindent();
        return copy;
    }
    /// <summary>What the last run did, step by step, including steps it skipped and why.</summary>
    public ObservableCollection<string> Log { get; } = [];

    public string Summary => Steps.Where(s => !s.Rests && s.IsEnabled).ToList() is { Count: > 0 } on ? string.Join(" · ", on.Take(3).Select(s => s.Summary)) + (on.Count > 3 ? $" · {on.Count - 3} more" : "") : "No steps";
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

    /// <summary>
    /// The steps from an If or a Repeat to its End, by their places. Requires: open is the place of an If or a Repeat. Else is the place of
    /// the If's own Else, or null. Without an End, the block goes to the last step and is not closed.
    /// </summary>
    public (int? Else, int End, bool IsClosed) BlockAt(int open) => BlockAt(Steps, open);

    internal static (int? Else, int End, bool IsClosed) BlockAt(IReadOnlyList<MacroStep> steps, int open)
    {
        int depth = 0;
        int? other = null;
        for (int j = open + 1; j < steps.Count; j++)
        {
            switch (steps[j])
            {
                case IfStep or RepeatStep: depth++; break;
                case ElseStep when depth == 0: other ??= j; break;
                case EndStep when depth == 0: return (other, j, true);
                case EndStep: depth--; break;
            }
        }
        return (other, steps.Count - 1, false);
    }

    /// <summary>Sets each step's depth from the If, Repeat, Else and End steps, and which steps are off. Returns a structure problem, or null.</summary>
    public string? Reindent()
    {
        for (int i = 0, off = -1; i < Steps.Count; i++)
        {
            var s = Steps[i];
            if (i > off && !s.IsEnabled && s is IfStep or RepeatStep) off = BlockAt(i).End;
            s.Rests = i <= off || !s.IsEnabled && !s.IsStructural;
        }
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
    static Dictionary<string, Entry> _byName = [], _lent = [];
    public static Entry? Find(string name) => _byName.GetValueOrDefault(name) ?? _lent.GetValueOrDefault(name);
    /// <summary>Files that are not in the library yet, for a preview of an import. Only Find knows them. Each call replaces those of the one before.</summary>
    internal static void Lend(IEnumerable<Entry> entries) => _lent = entries.ToDictionary(e => e.Name);
    /// <summary>Raised after the bins change, so views that name a file look it up again.</summary>
    public static event Action? Changed;
    public static void Set(IReadOnlyList<Entry> entries)
    {
        All = entries;
        _byName = entries.DistinctBy(e => e.Name).ToDictionary(e => e.Name);
        Changed?.Invoke();
    }
}
