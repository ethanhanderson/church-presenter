using System.Globalization;
using ChurchPresenter.Data;

namespace ChurchPresenter.Pages.Macros;

/// <summary>
/// One entry of an editor ComboBox: the value the step stores and the label the operator reads.
/// The label can say more than the value, for example "(missing)", so the stored name stays plain.
/// </summary>
public sealed record Choice(object Value, string Label)
{
    // ComboBox and UI Automation read ToString, so it must be the label.
    public override string ToString() => Label;
}

/// <summary>
/// The choice lists of the macro editor. The getters compute a new list each time, because the Show page fills the
/// bins and a scenario load replaces screens, items and timers. A row keeps the list it got, so selection matches by reference.
/// </summary>
public static class MacroChoices
{
    static LiveState Live => LiveState.Current;

    public static List<Choice> Sources =>
        SourceCatalog.All.Select(e => new Choice(e.Name, e.Missing ? $"{e.Name} (missing)" : $"{e.Name} · {MacroStep.LayerName(e.Layer)}")).ToList();

    public static List<Choice> Layers => Live.Layers.Select(l => new Choice(l.Key, l.Name)).ToList();

    /// <summary>The slide layer cannot lock, so the lock step does not offer it.</summary>
    public static List<Choice> LockableLayers => Live.Layers.Where(l => l.CanLock).Select(l => new Choice(l.Key, l.Name)).ToList();

    /// <summary>Only media and audio play to an end, so only they can be waited for.</summary>
    public static List<Choice> MediaLayers => Live.Layers.Where(l => l.Key is "media" or "audio").Select(l => new Choice(l.Key, l.Name)).ToList();

    public static List<Choice> Messages => Live.Messages.Select(m => new Choice(m.Name, m.Name)).ToList();

    public static List<Choice> Timers => Live.Timers.Select(t => new Choice(t.Name, t.Name)).ToList();

    public static List<Choice> ClearGroups => Live.ClearGroups.Select(g => new Choice(g.Name, g.Name)).ToList();

    public static List<Choice> Inputs => AudioInputs.All.Select(i => new Choice(i.Name, i.Name)).ToList();

    public static List<Choice> Captures => Data.Captures.All.Select(c => new Choice(c.Name, c.Name)).ToList();

    public static List<Choice> TimerOps =>
    [
        new(TimerOp.Start, "Start"), new(TimerOp.Stop, "Stop"), new(TimerOp.Reset, "Reset"), new(TimerOp.Restart, "Restart (reset, then start)"),
    ];

    public static List<Choice> PropModes => [new(PropMode.Show, "Show"), new(PropMode.Only, "Show only"), new(PropMode.Clear, "Clear")];

    /// <summary>An empty prop name clears the props layer, so it has its own choice.</summary>
    public static List<Choice> Props => [new("", "(all props, clears)"), .. PropCatalog.All.Select(p => new Choice(p.Name, p.Name))];

    /// <summary>The audience screens, then the stage screens.</summary>
    public static List<Choice> Screens => Live.Screens.OrderBy(s => s.Group).Select(s => new Choice(s.Key, s.Group == ScreenGroup.Stage ? $"{s.Name} · Stage" : s.Name)).ToList();
    public static List<Choice> StageLayouts => StageLayout.All.Select(l => new Choice(l.Name, l.Name)).ToList();

    /// <summary>The saved looks that switch every audience screen at once.</summary>
    public static List<Choice> WholeLooks => LookPresets.All.Select(l => new Choice(l.Name, l.Name)).ToList();
    public static List<Choice> Looks => LookCatalog.All.Select(l => new Choice(l.Name, l.Name)).ToList();

    public static List<Choice> Items => Live.Items.Select(i => new Choice(i.Title, i.Title)).ToList();

    /// <summary>A step without an item takes a slide of the live one, so one macro can serve every song.</summary>
    public static List<Choice> ItemsOrLive => [new("", "the live item"), .. Items];

    public static List<Choice> SlidePicks =>
    [
        new(SlidePick.First, "The first slide of"), new(SlidePick.Number, "Slide number"), new(SlidePick.Group, "The group"), new(SlidePick.Label, "The label"),
        new(SlidePick.Next, "The next slide"), new(SlidePick.Previous, "The slide before"),
    ];

    /// <summary>The groups of one item in their order. For the live item it is every group, because that can be each song.</summary>
    public static List<Choice> GroupsOf(string item) => Of(item, s => s.Group) is { Count: > 0 } mine ? mine : Groups;
    public static List<Choice> LabelsOf(string item) =>
        Of(item, s => s.SlideLabel) is { Count: > 0 } mine ? mine : LabelCatalog.All.Select(l => new Choice(l.Name, l.Name)).ToList();

    static List<Choice> Of(string item, Func<Slide, string> name) =>
        item.Length == 0 ? [] : Live.Slides.Where(s => s.Item.Title == item).Select(name).Where(n => n.Length > 0).Distinct().Select(n => new Choice(n, n)).ToList();

    public static List<Choice> WaitEnds => [new(WaitEnd.GoOn, "go on"), new(WaitEnd.StopMacro, "stop this macro")];

    public static List<Choice> RunAgains => [new(RunAgain.Restart, "Start again from the first step"), new(RunAgain.Ignore, "Do not start again"), new(RunAgain.Both, "Run both at the same time")];

    public static List<Choice> LooksOrAny => [new("", "Any look"), .. WholeLooks];

    /// <summary>The variables that have a value now, and those that a step or a script of a macro sets.</summary>
    public static List<Choice> Variables
    {
        get
        {
            var steps = Live.Macros.SelectMany(m => m.Steps).ToList();
            return Live.Variables.Select(v => v.Name)
                .Concat(steps.OfType<SetVariableStep>().Select(s => s.Name))
                .Concat(steps.OfType<ScriptStep>().SelectMany(s => StepChecks.Assigned(s.Code)))
                .Where(StepChecks.IsVariableName).Distinct(StringComparer.OrdinalIgnoreCase).Order().Select(n => new Choice(n, n)).ToList();
        }
    }

    public static List<Choice> Groups => Live.Slides.Select(s => s.Group).Where(g => g.Length > 0).Union(GroupCatalog.All.Select(g => g.Name)).Select(g => new Choice(g, g)).ToList();

    public static List<Choice> ScreenGroups => [new(ScreenGroup.Audience, "Audience"), new(ScreenGroup.Stage, "Stage")];

    public static List<Choice> TriggerKinds => Enum.GetValues<TriggerKind>().Select(k => new Choice(k, MacroTrigger.KindName(k))).ToList();

    /// <summary>Audio draws nothing, so a Set layer step offers only the layers that show on a screen. The step stores the name the operator reads.</summary>
    public static List<Choice> VisualLayers => Live.Layers.Where(l => l.IsVisual).Select(l => new Choice(l.Name, l.Name)).ToList();

    /// <summary>The engine finds a layer by key or by name, so the editor does the same.</summary>
    public static Layer? FindLayer(string nameOrKey) => Live.Layers.FirstOrDefault(l => l.Name == nameOrKey || l.Key == nameOrKey);

    public static List<Choice> Shaders => ShaderCatalog.Backgrounds.Select(s => new Choice(s.Name, s.Name)).ToList();

    /// <summary>A video layer plays only files it can find, so missing files are not offered.</summary>
    public static List<Choice> VideoFiles => SourceCatalog.All.Where(e => e.Layer == "media" && !e.Missing).Select(e => new Choice(e.Name, e.Name)).ToList();

    public static List<Choice> MidiMessages => [new(MidiSend.Press, "Note, on and off"), new(MidiSend.NoteOn, "Note on"), new(MidiSend.NoteOff, "Note off"), new(MidiSend.Control, "Control change"), new(MidiSend.Program, "Program change"), new(MidiSend.Bytes, "Other: bytes")];
    public static List<Choice> MidiChannels => Enumerable.Range(1, 16).Select(c => new Choice(c, $"Channel {c}")).ToList();
    public static List<Choice> MidiOutputs => [new("", "All that are on"), .. Midi.Outputs.Union((Midi.Devices ?? []).Where(d => !d.IsInput).Select(d => d.Name)).Select(n => new Choice(n, Midi.IsChosen(n, false) ? n : $"{n} (off)"))];

    public static List<Choice> MacrosExcept(Macro? owner) => Live.Macros.Where(m => m != owner).Select(m => new Choice(m.Name, m.Name)).ToList();

    public static List<Choice> MacrosToStop(Macro? owner) =>
        [new("", owner is null ? "All macros" : "All other macros"), .. owner is null ? new List<Choice>() : [new Choice(owner.Name, "This macro")], .. MacrosExcept(owner)];

    /// <summary>What a Set layer step shows on a layer of this kind when the operator has not chosen yet. Built-in layers take no content.</summary>
    public static string DefaultContent(Layer? layer) => layer?.Kind switch
    {
        LayerKind.Text => "Text",
        LayerKind.Shader => ShaderCatalog.Backgrounds.FirstOrDefault()?.Name ?? "",
        LayerKind.Color => "#000000",
        LayerKind.Video => VideoFiles.FirstOrDefault()?.Value as string ?? "",
        _ => "",
    };

    /// <summary>The engine matches clock triggers with DateTime.TryParse against "h:mm tt", so store that form.</summary>
    public static string ClockText(TimeSpan t) => DateTime.Today.Add(t).ToString("h:mm tt", CultureInfo.InvariantCulture);

    public static TimeSpan? ParseClock(string text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.TimeOfDay : null;

    /// <summary>The value a new trigger of this kind starts with, so a fresh trigger is complete and its summary reads well.</summary>
    public static string DefaultValue(TriggerKind kind) => kind switch
    {
        TriggerKind.ClockTime => "9:00 AM",
        TriggerKind.TimerEnds => Live.Timers.FirstOrDefault()?.Name ?? "",
        TriggerKind.MediaEnds => "media",
        TriggerKind.ItemLive => Live.Items.FirstOrDefault()?.Title ?? "",
        TriggerKind.ShowOpens or TriggerKind.LookLive or TriggerKind.Midi => "",
        TriggerKind.VariableChanges => Variables.FirstOrDefault()?.Value as string ?? "",
        _ => Groups.FirstOrDefault()?.Value as string ?? "",
    };
}

/// <summary>
/// Connects one ComboBox to one step field. The ComboBox can push null when its list changes or its container recycles;
/// the slot ignores that, so a step never gets a null name or an unboxed null enum.
/// </summary>
public sealed class ChoiceSlot
{
    readonly Func<object> _get;
    readonly Action<object> _set;

    public ChoiceSlot(List<Choice> items, Func<object> get, Action<object> set)
    {
        _get = get;
        _set = set;
        // A stored value that is no longer in the list still shows, so the operator sees what the step refers to.
        var now = get();
        if (now is string s && s.Length > 0 && !items.Any(c => Equals(c.Value, now))) items.Insert(0, new Choice(s, $"{s} (not found)"));
        Items = items;
    }

    public List<Choice> Items { get; }

    public Choice? Selected
    {
        get { var v = _get(); return Items.FirstOrDefault(c => Equals(c.Value, v)); }
        set { if (value is not null && !Equals(value.Value, _get())) _set(value.Value); }
    }
}

/// <summary>A macro tile color. The colors are data: they mark a macro, like a slide group color.</summary>
public sealed record MacroSwatch(string Name, Windows.UI.Color Color)
{
    public Microsoft.UI.Xaml.Media.SolidColorBrush Brush { get; } = new(Color);
    public override string ToString() => Name;

    static Windows.UI.Color Rgb(uint v) => Windows.UI.Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);

    public static List<MacroSwatch> All { get; } =
    [
        new("Blue", Rgb(0x2563eb)), new("Amber", Rgb(0xd97706)), new("Green", Rgb(0x059669)), new("Purple", Rgb(0x9333ea)),
        new("Red", Rgb(0xdc2626)), new("Slate", Rgb(0x64748b)), new("Teal", Rgb(0x0d9488)), new("Pink", Rgb(0xdb2777)),
        new("Orange", Rgb(0xea580c)), new("Indigo", Rgb(0x4f46e5)), new("Lime", Rgb(0x65a30d)), new("Black", Rgb(0x111827)),
    ];
}

/// <summary>A Segoe Fluent glyph a macro tile can show, with a name for screen readers.</summary>
public sealed record GlyphOption(string Name, string Glyph)
{
    public override string ToString() => Name;

    public static List<GlyphOption> All { get; } =
    [
        new("Lightning", "\uE945"), new("Stopwatch", "\uE916"), new("Music", "\uEC4F"), new("Reading", "\uE736"),
        new("Video", "\uE714"), new("Light", "\uE706"), new("Clear", "\uE894"), new("Message", "\uE8BD"),
        new("Screen", "\uE7F4"), new("Play", "\uE768"), new("Slide", "\uE8A5"), new("Heart", "\uEB51"),
        new("Microphone", "\uE720"), new("Camera", "\uE722"), new("Volume", "\uE767"), new("Mute", "\uE74F"),
        new("People", "\uE716"), new("Calendar", "\uE787"), new("Clock", "\uE823"), new("Flag", "\uE7C1"),
        new("Star", "\uE734"), new("Lock", "\uE72E"), new("Power", "\uE7E8"), new("Repeat", "\uE8EE"),
        new("Idea", "\uEA80"), new("Globe", "\uE774"), new("Home", "\uE80F"), new("Contrast", "\uE793"),
    ];
}

/// <summary>
/// One script function for the editor's reference list. ScriptFunctions.All holds tuples, and x:Bind cannot read tuple fields,
/// so the page shows these objects.
/// </summary>
public sealed class ScriptFunctionInfo(string name, string usage, string help)
{
    // Get-only properties: the XAML type info writes setters for init properties, and those do not compile.
    public string Name { get; } = name;
    public string Usage { get; } = usage;
    public string Help { get; } = help;

    public override string ToString() => $"{Usage}: {Help}";

    /// <summary>Reads only look at the show. Conditions, Repeat counts and Set values may use only these.</summary>
    public static List<ScriptFunctionInfo> Reads { get; } = ScriptFunctions.All.Where(f => !f.Command).Select(f => new ScriptFunctionInfo(f.Name, f.Usage, f.Help)).ToList();

    /// <summary>Commands change the show, so only Script steps may use them.</summary>
    public static List<ScriptFunctionInfo> Commands { get; } = ScriptFunctions.All.Where(f => f.Command).Select(f => new ScriptFunctionInfo(f.Name, f.Usage, f.Help)).ToList();
}
