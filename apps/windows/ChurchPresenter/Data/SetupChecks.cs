using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>The settings page where a problem can be put right.</summary>
public enum SetupArea { Library, Screens, Captures, Audio, Inputs, Macros, Shortcuts, Midi, Remote, Service }

/// <summary>Something that would go wrong in a service. Text is one short line, and Detail says what it means. Item is what the page shows, if it has a page of its own, and Step is the step of a macro.</summary>
public sealed record SetupProblem(SetupArea Area, string Text, string Detail, object? Item = null, int Step = -1);

/// <summary>
/// Looks for problems that a person sees only when it is too late: a file, a display or a camera that is gone, a stream without its key, a
/// macro that cannot run. It changes nothing, and it turns no device on. Everything here runs on the UI thread, but for the list of devices.
/// </summary>
public static class SetupChecks
{
    /// <summary>What the last look found. The Settings page and the badge on its icon show this.</summary>
    public static IReadOnlyList<SetupProblem> Found { get; private set; } = [];
    public static event Action? Changed;

    // Null until Windows has listed the devices: no camera is called missing before that.
    static IReadOnlyList<VideoDevice>? _cameras;
    static IReadOnlyList<SoundInputDevice>? _sounds;

    /// <summary>Lists the devices and looks for problems. Ensures: <see cref="Changed"/> follows when there are others than before.</summary>
    public static async Task LookAsync()
    {
        // Windows needs a moment for the list, so the app asks only when an input depends on it.
        if (VideoInputs.All.Any(i => i.Source == VideoSource.Device)) _cameras = await Listed(VideoDevices.ListAsync) ?? _cameras;
        if (AudioInputs.All.Any(i => i.Source == SoundSource.Device)) _sounds = await Listed(SoundInputDevices.ListAsync) ?? _sounds;
        var now = Find(_cameras, _sounds);
        if (now.SequenceEqual(Found)) return;
        Found = now;
        Changed?.Invoke();
    }

    static async Task<IReadOnlyList<T>?> Listed<T>(Func<Task<IReadOnlyList<T>>> list)
    {
        try { return await list(); }
        catch (Exception x) when (x is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return null; }
    }

    public static List<SetupProblem> Find() => Find(_cameras, _sounds);

    /// <summary>The problems of the open library, the most urgent area first. A design sample has none.</summary>
    internal static List<SetupProblem> Find(IReadOnlyList<VideoDevice>? cameras, IReadOnlyList<SoundInputDevice>? sounds)
    {
        if (AppLibrary.Store is null) return AppLibrary.Problem.Length > 0 ? [new(SetupArea.Library, "Your library did not open", AppLibrary.Problem)] : [];
        if (!AppLibrary.IsOpen) return [];
        return [.. OfLibrary(), .. OfScreens(), .. OfCaptures(), .. OfSound(sounds), .. OfCameras(cameras), .. OfMidi(), .. OfRemote(), .. OfMacros(), .. OfActions(), .. OfKeys()];
    }

    static IEnumerable<SetupProblem> OfLibrary()
    {
        if (AppLibrary.SaveError.Length > 0) yield return new(SetupArea.Library, "Your changes are not saved", AppLibrary.SaveError);
        if (AppLibrary.BackupError.Length > 0) yield return new(SetupArea.Library, AppLibrary.BackupErrorTitle, AppLibrary.BackupError);
        if (AppLibrary.Unreadable.Count is > 0 and var bad) yield return new(SetupArea.Library, bad == 1 ? "1 item of the library cannot be read" : $"{bad} items of the library cannot be read", "The app does not show them.");
        if (LibraryFonts.Gone.Select(f => f.Family).ToList() is { Count: > 0 } fonts) yield return new(SetupArea.Library, fonts.Count == 1 ? $"The font {fonts[0]} is not on this PC" : $"{fonts.Count} fonts are not on this PC", $"{(fonts.Count == 1 ? "Its words" : $"{Shortcuts.Some(fonts)}. Their words")} show in another font.");
        if (LibraryFonts.Waiting.Select(f => f.Family).ToList() is { Count: > 0 } waits) yield return new(SetupArea.Library, "New fonts need a restart", $"ChurchPresenter shows {Shortcuts.Some(waits)} after its next start.");
        var gone = MediaBin.Items.Where(i => i.IsMissing).Select(i => i.Name).ToList();
        if (gone.Count == 0) yield break;
        // The open service matters most: a file that it plays is worth a look before Sunday.
        var live = LiveState.Current;
        var played = live.Items.SelectMany(i => i.Slides.SelectMany(s => s.Actions.Steps).OfType<CueStep>().Select(s => s.Source).Concat(i.Slides.Select(s => s.Media?.Name ?? ""))).ToHashSet();
        var needed = gone.Where(played.Contains).ToList();
        yield return new(SetupArea.Library, gone.Count == 1 ? $"The file of {gone[0]} is missing" : $"{gone.Count} media files are missing",
            needed.Count > 0 ? $"{live.ServiceName} plays {Shortcuts.Some(needed)}." : gone.Count == 1 ? "The open service does not play it." : $"{Shortcuts.Some(gone)}. The open service plays none of them.");
    }

    static IEnumerable<SetupProblem> OfScreens() =>
        LiveState.Current.Screens.Where(s => s.IsEnabled && s.MissingDisplays.Length > 0)
            .Select(s => new SetupProblem(SetupArea.Screens, $"{s.MissingDisplays} {(s.Outputs.Count(o => o.IsMissing) == 1 ? "is" : "are")} not connected", $"{s.Name} shows on it. The picture comes back when the display does.", s));

    static IEnumerable<SetupProblem> OfCaptures() =>
        Captures.All.Select(c => (Preset: c, Why: c.Missing())).Where(x => x.Why.Length > 0).Select(x => new SetupProblem(SetupArea.Captures, $"{x.Preset.Name} cannot start", $"It {x.Why}.", x.Preset));

    static IEnumerable<SetupProblem> OfSound(IReadOnlyList<SoundInputDevice>? devices) =>
        AudioSetup.Current.Outputs.Where(o => o.IsOn && !o.Device.IsConnected).Select(o => new SetupProblem(SetupArea.Audio, $"{o.Device.Name} is not connected", o.IsMain ? "Main plays on the Windows default until it is back." : $"{o.Title} is silent until it is back.", o))
            .Concat(AudioSetup.Current.Outputs.Where(o => o.IsOn && o.HasDevice && (o.AnyMuted || o.AnySolo)).Select(o => new SetupProblem(SetupArea.Audio, $"Some channels of {o.Title} are muted", "A mute or a solo under Channel routing is on.", o)))
            .Concat(AudioInputs.All.Where(i => i.Source == SoundSource.Device && devices is not null && SoundInputDevices.Match(devices, i) is null).Select(i => Unplugged(SetupArea.Audio, i.Name, i.DeviceName, "audio", i)));

    static IEnumerable<SetupProblem> OfCameras(IReadOnlyList<VideoDevice>? devices) =>
        VideoInputs.All.Where(i => i.Source == VideoSource.Device && devices is not null && VideoDevices.Match(devices, i) is null).Select(i => Unplugged(SetupArea.Inputs, i.Name, i.DeviceName, "video", i));

    static IEnumerable<SetupProblem> OfMidi() =>
        Midi.Missing.GroupBy(d => d.Name).Select(d => new SetupProblem(SetupArea.Midi, $"{d.Key} is not connected", d.Any(x => x.IsInput) ? "Its MIDI controls do nothing until it is back." : "The MIDI messages to it do not go out."));

    static IEnumerable<SetupProblem> OfRemote() => Remote.Problem.Length > 0 ? new[] { new SetupProblem(SetupArea.Remote, "The remote control cannot start", Remote.Problem) } : Array.Empty<SetupProblem>();

    static SetupProblem Unplugged(SetupArea area, string input, string device, string kind, object item) =>
        device.Length == 0 ? new(area, $"{input} has no device", $"Choose the device of this {kind} input.", item) : new(area, $"{device} is not connected", $"The {kind} input {input} needs it.", item);

    static IEnumerable<SetupProblem> OfMacros()
    {
        foreach (var m in LiveState.Current.Macros)
        {
            if (m.Reindent() is { } structure) { yield return new(SetupArea.Macros, $"{m.Name} cannot run as a whole", $"{structure}.", m); continue; }
            for (int i = 0; i < m.Steps.Count; i++)
            {
                if (m.Steps[i].Rests || (ProblemOf(m.Steps[i]) ?? Gone(m.Steps[i])) is not { } why || why.EndsWith("Division by zero", StringComparison.Ordinal)) continue;
                yield return new(SetupArea.Macros, $"{m.Name} has a step that cannot run", $"Step {i + 1}: {why.TrimEnd('.')}.", m, i);
                break;
            }
        }
    }

    /// <summary>The actions on the slides of the open service, one line for each presentation.</summary>
    static IEnumerable<SetupProblem> OfActions()
    {
        foreach (var item in LiveState.Current.Items.Where(i => i.IsToDo)) yield return new(SetupArea.Service, $"{item.Title} is still to do", $"It is under {item.Section} in {LiveState.Current.ServiceName}. “Replace with…” in its menu puts the real item there.", item);
        foreach (var item in LiveState.Current.Items.DistinctBy(i => i.Id))
        {
            var bad = item.Slides.SelectMany(s => s.Actions.Steps.Select(a => (Slide: s, Why: ProblemOf(a) ?? Gone(a, files: false)))).FirstOrDefault(x => x.Why is not null);
            if (bad.Why is not null) yield return new(SetupArea.Service, $"{item.Title} has an action that does nothing", $"{(item.Kind == ItemKind.Cue ? "" : $"Slide {bad.Slide.Number}: ")}{bad.Why.TrimEnd('.')}.", item);
        }
    }

    /// <summary>What is wrong with a step as it is written; null when it is good.</summary>
    public static string? ProblemOf(MacroStep step)
    {
        static string? Layer(string key) => LiveState.Current.Layers.All(l => l.Key != key) ? $"no layer has the key \"{key}\"" : null;
        return step switch
        {
            MidiStep s => s.Problem,
            ScriptStep s => Script.Check(s.Code, script: true),
            IfStep s => Script.Check(s.Condition, script: false),
            RepeatStep s => Script.Check(s.Times, script: false),
            SetVariableStep s => Script.Check(s.Value, script: false) ?? Script.Check($"{s.Name} = 1", script: true),
            ClearStep s => s.Layers.Select(Layer).FirstOrDefault(x => x is not null),
            LockStep s => Layer(s.Layer),
            WaitMediaStep s => Layer(s.Layer),
            WaitStep s when s.Seconds < 0 => "Seconds is 0 or more",
            WaitUntilStep s => Script.Check(s.Condition, script: false),
            GoToStep { Pick: SlidePick.Group or SlidePick.Label, Name: "" } => "Name is the group or the label",
            _ => null,
        };
    }

    /// <summary>What a step uses that is not there now.</summary>
    /// <param name="files">Also a media item whose file is missing. The page of the library lists those already.</param>
    internal static string? Gone(MacroStep step, bool files = true)
    {
        switch (step)
        {
            case CueStep { Source.Length: > 0 } s when files && SourceCatalog.Find(s.Source) is not { Missing: false }: return $"{s.Source} has no file";
            case MidiStep s: return Midi.WhyNot(s.Output);
            case LookStep { Screen.Length: > 0 } s when LiveState.Current.FindScreen(s.Screen) is null: return "its screen is deleted";
            case LayerStep: return null; // Its content can be words or a color.
        }
        var gone = new List<(ContentKind Kind, string Name)>();
        var here = new HashSet<string>();
        ContentLinks.Visit(step, (kind, name) =>
        {
            // The content of a layer in a script can be words or a color too.
            if (kind == ContentKind.MediaCue && step is not CueStep) here.Add(name);
            else if (ContentNames.Find(kind, name) is { } t && ContentNames.NameOf(kind, t.Id, t.Part) is not null || Same(kind, name)) here.Add(name); else gone.Add((kind, name));
            return name;
        });
        // A script does not say if a name is a group or a label, so one of the two is enough.
        return gone.FirstOrDefault(g => !here.Contains(g.Name)) is { Name: not null } first ? $"there is no {Word(first.Kind)} {first.Name}" : null;

        // Macros and media find each other without a look at small and capital letters.
        static bool Same(ContentKind kind, string name) => kind switch
        {
            ContentKind.Macro => LiveState.Current.Macros.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)),
            ContentKind.MediaCue => SourceCatalog.Find(name) is not null,
            _ => false,
        };
        static string Word(ContentKind kind) => kind switch
        {
            ContentKind.ClearGroup => "clear group", ContentKind.AudioInput => "audio input", ContentKind.Capture => "recording or stream", ContentKind.LayerSet => "layer set", ContentKind.StageLayout => "stage layout",
            ContentKind.MediaCue => "media with the name", _ => kind.ToString().ToLowerInvariant(),
        };
    }

    static IEnumerable<SetupProblem> OfKeys()
    {
        var all = Shortcuts.Commands.Where(c => !c.IsFixed).Select(c => ((object)c, c.Name)).Concat(LiveState.Current.Macros.Select(m => ((object)m, m.Name))).Concat(GroupCatalog.All.Select(g => ((object)g, g.Name)));
        var twice = new HashSet<string>();
        foreach (var (source, name) in all)
        {
            var key = Shortcuts.KeyOf(source);
            var others = Shortcuts.Users(key, source).Select(u => u.Name).ToList();
            if (others.Count > 0 && twice.Add(key)) yield return new(SetupArea.Shortcuts, $"{key} has {(others.Count == 1 ? "two uses" : "more than one use")}", $"{string.Join(" and ", others.Prepend(name))}. Only one of them can work.");
        }
    }
}
