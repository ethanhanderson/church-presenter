using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>
/// Marks a macro step that a slide can carry as a slide action. A slide action fires once, in order, when its slide
/// goes live. Logic, waits and Go to stay in macros: a slide that needs them runs a macro with <see cref="RunMacroStep"/>.
/// Go to is left out because it takes another slide live, which would fire that slide's actions from inside this one.
/// </summary>
public interface ISlideAction;

/// <summary>
/// The actions of one slide, in firing order. Only <see cref="ISlideAction"/> steps can go in, so the type system keeps
/// logic and waits out of slides. The slide's media action stays in <see cref="Slide.Media"/>, because it also gives the
/// thumbnail its picture; these actions come after it.
/// </summary>
public sealed class SlideActionList
{
    readonly ObservableCollection<MacroStep> _steps = [];

    /// <summary>The actions, read-only, for binding. Change them with Insert, Remove and Move.</summary>
    public ReadOnlyObservableCollection<MacroStep> Steps { get; }

    public SlideActionList() => Steps = new(_steps);

    public int Count => _steps.Count;

    /// <summary>
    /// Requires: 0 &lt;= index &lt;= Count; step is not already in this list.
    /// Ensures: step is at index; the later actions move one place down.
    /// </summary>
    public void Insert<T>(int index, T step) where T : MacroStep, ISlideAction
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        if (_steps.Contains(step)) throw new ArgumentException("The action is already on this slide.", nameof(step));
        _steps.Insert(index, step);
    }

    /// <summary>Ensures: step is at the end.</summary>
    public void Add<T>(T step) where T : MacroStep, ISlideAction => Insert(Count, step);

    /// <summary>Ensures: step is not in the list. Returns its old index, or -1 when it was not there.</summary>
    public int Remove(MacroStep step)
    {
        int at = _steps.IndexOf(step);
        if (at >= 0) _steps.RemoveAt(at);
        return at;
    }

    /// <summary>
    /// Requires: step is in the list; 0 &lt;= index &lt; Count.
    /// Ensures: step is at index, and the other actions keep their order.
    /// </summary>
    public void Move(MacroStep step, int index)
    {
        int from = _steps.IndexOf(step);
        if (from < 0) throw new ArgumentException("The action is not on this slide.", nameof(step));
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        if (from != index) _steps.Move(from, index);
    }

    /// <summary>
    /// Requires: old is in the list. Ensures: replacement takes old's place; old is not in the list.
    /// Used by "Change" in the action menus, which build a new step instead of editing one in place.
    /// </summary>
    public void Replace<T>(MacroStep old, T replacement) where T : MacroStep, ISlideAction
    {
        int at = _steps.IndexOf(old);
        if (at < 0) throw new ArgumentException("The action is not on this slide.", nameof(old));
        if (!ReferenceEquals(old, replacement) && _steps.Contains(replacement)) throw new ArgumentException("The action is already on this slide.", nameof(replacement));
        _steps[at] = replacement;
    }

    /// <summary>
    /// Puts back a step that a menu or an undo holds as a plain MacroStep. Requires: step is an ISlideAction (it came
    /// out of this list, or out of <see cref="SlideActions.Choices"/>). The check runs here, at the one place a
    /// MacroStep without the compile-time type comes in.
    /// </summary>
    public void InsertExisting(int index, MacroStep step)
    {
        if (step is not ISlideAction) throw new ArgumentException($"{step.Kind} cannot be a slide action.", nameof(step));
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        if (_steps.Contains(step)) throw new ArgumentException("The action is already on this slide.", nameof(step));
        _steps.Insert(index, step);
    }

    /// <summary>Replace for a step that a menu holds as a plain MacroStep. Requires: replacement is an ISlideAction.</summary>
    public void ReplaceExisting(MacroStep old, MacroStep replacement)
    {
        if (replacement is not ISlideAction) throw new ArgumentException($"{replacement.Kind} cannot be a slide action.", nameof(replacement));
        int at = _steps.IndexOf(old);
        if (at < 0) throw new ArgumentException("The action is not on this slide.", nameof(old));
        if (!ReferenceEquals(old, replacement) && _steps.Contains(replacement)) throw new ArgumentException("The action is already on this slide.", nameof(replacement));
        _steps[at] = replacement;
    }
}

/// <summary>A group of the add menu, as ProPresenter's Action Palette groups them.</summary>
public enum SlideActionGroup { Clear, Media, Show }

/// <summary>
/// One entry of the add menu: a ready step with its choices filled in, so one click adds an action that works.
/// Path is the submenu trail under the group, for example ["Timer", "Countdown"] with Name "Restart".
/// </summary>
public sealed record SlideActionChoice(SlideActionGroup Group, IReadOnlyList<string> Path, string Name, string Glyph, Func<MacroStep> Make);

public static class SlideActions
{
    public static string MoreName(string action) => $"More options, {action}";

    /// <summary>
    /// The add menu, built from what the show has now: layers to clear, media and audio files, timers, props, looks,
    /// stage layouts, messages and macros.
    /// Ensures: each Make returns a new step that is an <see cref="ISlideAction"/>; each call to Make returns a new object.
    /// A stage message needs words, so its choice makes an empty step that the editor fills.
    /// </summary>
    /// <param name="props">The prop names, from the Show page's prop catalog. Data code does not reach into Pages.</param>
    public static IReadOnlyList<SlideActionChoice> Choices(LiveState live, IEnumerable<string> props)
    {
        var list = new List<SlideActionChoice>();
        void Add(SlideActionGroup g, string[] path, string name, string glyph, Func<MacroStep> make) => list.Add(new(g, path, name, glyph, make));

        // Clear: every layer at once, or one layer.
        var keys = live.Layers.Select(l => l.Key).ToArray();
        if (keys.Length > 0) Add(SlideActionGroup.Clear, [], "All layers", "\uE894", () => new ClearStep { Layers = [.. keys] });
        foreach (var l in live.Layers.ToList())
            Add(SlideActionGroup.Clear, [], l.Name, l.Glyph, () => new ClearStep { Layers = [l.Key] });

        foreach (var group in live.ClearGroups.ToList())
            Add(SlideActionGroup.Clear, ["Clear group"], group.Name, "\uE894", () => new ClearGroupStep { Group = group.Name });

        // Media: files from the bins that can play. A missing file is left out, as the video layer choices leave it out.
        foreach (var e in SourceCatalog.All.Where(e => !e.Missing).ToList())
        {
            bool audio = e.Layer == "audio";
            Add(SlideActionGroup.Media, [audio ? "Audio" : "Video and images"], e.Name, audio ? "\uE8D6" : "\uE714", () => new CueStep { Source = e.Name });
        }

        // An input or a file on a video layer of its own, so that it stays up while the media layer changes.
        foreach (var layer in live.Layers.Where(l => l.IsCustom && l.IsVideo).ToList())
            foreach (var e in SourceCatalog.All.Where(e => e is { Missing: false, Layer: "media", Cue.Kind: MediaKind.Input or MediaKind.Video }).ToList())
                Add(SlideActionGroup.Media, [layer.Name], e.Name, e.Cue.Kind == MediaKind.Input ? "\uE722" : "\uE714", () => new LayerStep { Layer = layer.Name, Content = e.Name });
        foreach (var input in AudioInputs.All.ToList())
            foreach (var on in new[] { true, false })
                Add(SlideActionGroup.Media, ["Audio input", input.Name], on ? "On" : "Off", on ? "\uE720" : "\uF781", () => new AudioInputStep { Input = input.Name, On = on });
        foreach (var capture in Captures.All.ToList())
            foreach (var on in new[] { true, false })
                Add(SlideActionGroup.Show, ["Record or stream", capture.Name], on ? "Start" : "Stop", on ? capture.Glyph : "\uE71A", () => new CaptureStep { Capture = capture.Name, On = on });

        // Show: timers, props, looks, stage layouts, messages, the stage message and macros.
        foreach (var t in live.Timers.ToList())
            foreach (var op in Enum.GetValues<TimerOp>())
                Add(SlideActionGroup.Show, ["Timer", t.Name], op.ToString(), "\uE916", () => new TimerStep { Timer = t.Name, Op = op });
        foreach (var p in props.ToList())
            Add(SlideActionGroup.Show, ["Prop"], p, "\uECA5", () => new PropStep { Prop = p, Mode = PropMode.Show });
        foreach (var p in props.ToList())
            Add(SlideActionGroup.Show, ["Clear a prop"], p, "\uE894", () => new PropStep { Prop = p, Mode = PropMode.Clear });
        Add(SlideActionGroup.Show, ["Clear a prop"], "All props", "\uE894", () => new PropStep { Prop = "" });
        foreach (var look in LookPresets.All.ToList())
            Add(SlideActionGroup.Show, ["Look"], look.Name, "\uE890", () => new LookStep { Look = look.Name });
        foreach (var screen in live.ScreensIn(ScreenGroup.Stage).ToList())
            foreach (var layout in StageLayout.All.ToList())
                Add(SlideActionGroup.Show, ["Stage layout", screen.Name], layout.Name, "\uE7F4", () => new LookStep { Screen = screen.Key, Look = layout.Name });
        foreach (var m in live.Messages.ToList())
            Add(SlideActionGroup.Show, ["Message"], m.Name, "\uE8BD", () => new MessageStep { Message = m.Name, Show = true });
        Add(SlideActionGroup.Show, ["Message"], "Hide the message", "\uE8BD", () => new MessageStep { Show = false });
        Add(SlideActionGroup.Show, [], "Stage message", "\uE7F8", () => new StageMessageStep());
        Add(SlideActionGroup.Show, [], "Send MIDI…", "\uE9E9", () => new MidiStep());
        foreach (var macro in live.Macros.ToList())
            Add(SlideActionGroup.Show, ["Macro"], macro.Name, "\uEA86", () => new RunMacroStep { Macro = macro.Name });
        if (live.Macros.Count > 0) Add(SlideActionGroup.Show, ["Stop a macro"], "All macros", "\uE71A", () => new StopMacroStep());
        foreach (var macro in live.Macros.ToList())
            Add(SlideActionGroup.Show, ["Stop a macro"], macro.Name, "\uE71A", () => new StopMacroStep { Macro = macro.Name });
        return list;
    }

    /// <summary>One line for a tooltip or the table view: the summaries joined, for example "Restart timer Countdown · Show prop Logo".</summary>
    public static string Describe(SlideActionList actions) => string.Join(" \u00B7 ", actions.Steps.Select(TextOf));

    /// <summary>The summary of an action; one that is off says so.</summary>
    public static string TextOf(MacroStep step) => Label(step.Summary, step.IsEnabled);
    public static string Label(string summary, bool on) => on ? summary : $"{summary} (off)";
}
