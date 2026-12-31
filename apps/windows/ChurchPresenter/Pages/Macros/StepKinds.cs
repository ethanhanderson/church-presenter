using ChurchPresenter.Data;

namespace ChurchPresenter.Pages.Macros;

/// <summary>One kind of step in the list that Add step opens. Words are what else someone could type to find it.</summary>
public sealed class StepKind(string key, string group, string name, string glyph, string help, string words = "")
{
    public string Key { get; } = key;
    public string Group { get; } = group;
    public string Name { get; } = name;
    public string Glyph { get; } = glyph;
    public string Help { get; } = help;

    public override string ToString() => Name;

    /// <summary>Each word that was typed is somewhere in the name, the help or the other words.</summary>
    public bool Matches(string typed)
    {
        var all = $"{Name} {Group} {Help} {words}";
        return typed.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => all.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    const string Slides = "Slides, props and messages", Layers = "Media and layers", Screens = "Screens", Control = "Timers, sound and recording", Waits = "Waits", Logic = "Logic", Others = "Other macros";

    public static IReadOnlyList<StepKind> All { get; } = new StepKind[]
    {
        new("goto", Slides, "Take a slide", "\uE72A", "One of an item, or the next or the previous one", "go to item song group chorus label live"),
        new("prop", Slides, "Show a prop", "\uECA5", "Show it, or clear it"),
        new("message", Slides, "Show or hide a message", "\uE8BD", "A message of the Show page"),
        new("stage", Slides, "Stage message", "\uE7F8", "Words that only the stage screens show"),
        new("cue", Layers, "Play media or audio", "\uE768", "A file of the media or the audio bin", "video song music image picture"),
        new("layer", Layers, "Set a layer", "\uE81E", "What a layer of your own shows, and the opacity of a layer", "text color shader fade"),
        new("clear", Layers, "Clear layers", "\uE894", "The layers that you choose"),
        new("cleargroup", Layers, "Clear a group", "\uE894", "The layers of a clear group"),
        new("lock", Layers, "Lock or unlock a layer", "\uE72E", "A locked layer does not change"),
        new("wholelook", Screens, "Switch the look", "\uE890", "The layers of all audience screens at once"),
        new("look", Screens, "Set one screen", "\uE7F4", "Its layers, or the layout of a stage screen", "look stage layout layers"),
        new("output", Screens, "Turn an output on or off", "\uE7E8", "The audience screens or the stage screens"),
        new("timer", Control, "Control a timer", "\uE916", "Start, stop, reset, or give it a length", "countdown clock"),
        new("input", Control, "Turn an audio input on or off", "\uE720", "A microphone or a line", "sound mute"),
        new("capture", Control, "Record or stream", "\uE7C8", "Start or stop a recording or a stream", "live video file"),
        new("midi", Control, "Send MIDI", "\uE9E9", "A note, a control or a program, for example to a light desk", "lights cue message sysex note"),
        new("wait", Waits, "Wait", "\uE823", "Some seconds", "pause delay time"),
        new("waituntil", Waits, "Wait until", "\uE73E", "Something is true, such as a timer that ends", "condition pause"),
        new("waitmedia", Waits, "Wait for media to end", "\uE9F5", "The video or the song that plays", "pause"),
        new("if", Logic, "If", "\uE8AB", "Steps that run only when something is true", "condition"),
        new("else", Logic, "Else", "\uE7A7", "What runs when the If above is false", "otherwise"),
        new("repeat", Logic, "Repeat", "\uE8EE", "The same steps more than once", "loop"),
        new("end", Logic, "End", "\uE738", "Closes the If or the Repeat above"),
        new("setvar", Logic, "Set a variable", "\uE943", "A value that other steps and macros can read"),
        new("script", Logic, "Script", "\uE943", "Lines of code that can do all of this", "function"),
        new("runmacro", Others, "Run a macro", "\uEA86", "Another one, and wait for its end if you want"),
        new("stopmacro", Others, "Stop a macro", "\uE71A", "One that runs, or all others", "end cancel"),
    };

    static LiveState Live => LiveState.Current;

    /// <summary>A new step starts complete where it can, so it does something useful in the dry run at once.</summary>
    /// <param name="owner">The macro that gets the step.</param>
    public MacroStep Make(Macro owner) => Key switch
    {
        "cue" => new CueStep { Source = SourceCatalog.All.FirstOrDefault(s => !s.Missing)?.Name ?? "" },
        "clear" => new ClearStep { Layers = ["slide"] },
        "cleargroup" => new ClearGroupStep { Group = Live.ClearGroups.FirstOrDefault()?.Name ?? "" },
        "input" => new AudioInputStep { Input = AudioInputs.All.FirstOrDefault()?.Name ?? "" },
        "capture" => new CaptureStep { Capture = Captures.All.FirstOrDefault()?.Name ?? "" },
        "prop" => new PropStep { Prop = PropCatalog.All.FirstOrDefault()?.Name ?? "", Mode = PropMode.Show },
        "message" => new MessageStep { Message = Live.Messages.FirstOrDefault()?.Name ?? "" },
        "stage" => new StageMessageStep(),
        "midi" => new MidiStep(),
        "wholelook" => new LookStep { Look = LookPresets.All.FirstOrDefault()?.Name ?? "" },
        "look" => new LookStep { Screen = Live.Screens.FirstOrDefault(s => s.Group == ScreenGroup.Audience)?.Key ?? "", Look = LookCatalog.All.FirstOrDefault()?.Name ?? "" },
        "output" => new OutputStep { Group = ScreenGroup.Audience, On = true },
        "lock" => new LockStep { Layer = "media", Lock = true },
        "timer" => new TimerStep { Timer = Live.Timers.FirstOrDefault()?.Name ?? "", Op = TimerOp.Restart },
        "goto" => new GoToStep { Item = Live.Items.FirstOrDefault()?.Title ?? "" },
        "wait" => new WaitStep { Seconds = 2 },
        "waituntil" => new WaitUntilStep(),
        "layer" => Layer(),
        "if" => new IfStep(),
        "else" => new ElseStep(),
        "end" => new EndStep(),
        "repeat" => new RepeatStep(),
        "setvar" => new SetVariableStep(),
        "script" => new ScriptStep(),
        "runmacro" => new RunMacroStep { Macro = Live.Macros.FirstOrDefault(x => x != owner)?.Name ?? "" },
        "stopmacro" => new StopMacroStep(),
        _ => new WaitMediaStep { Layer = "media" },
    };

    /// <summary>A custom layer is the usual target, because only custom layers take content; a built-in layer gets an opacity change.</summary>
    static LayerStep Layer()
    {
        var layer = Live.Layers.FirstOrDefault(l => l.TakesContent) ?? Live.Layers.FirstOrDefault(l => l.IsVisual);
        return new LayerStep
        {
            Layer = layer?.Name ?? "",
            Content = MacroChoices.DefaultContent(layer),
            SetOpacity = layer is { TakesContent: false },
            Opacity = 100,
            Fade = layer is { TakesContent: false } ? 1 : 0,
        };
    }
}

/// <summary>The kinds of one group, for the headers of the list.</summary>
public sealed class StepKindGroup(string name, IEnumerable<StepKind> kinds) : List<StepKind>(kinds)
{
    public string Name { get; } = name;
    public override string ToString() => Name;
}
