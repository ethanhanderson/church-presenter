using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.Services.Automation;

// Macro types live in Services/Automation/Macros/ (MacroModels, MacroActions, MacroConditions, MacroEngine,
// MacroActionHandlers, MacroTriggers, MacroReferences). This file keeps the palette and the shortcut map.

/// <summary>
/// The Action Palette: one list of action kinds for the macro editor (C808), and the target list for slide actions and playlist cues (C631).
/// A singleton in DI (Hosting/MacroServiceRegistration.cs). The macro editor reads it through the host editor view model (C808).
/// </summary>
public interface IActionPalette
{
    /// <summary>
    /// Ensures: one entry per <see cref="MacroActionKinds"/> constant that has a registered handler (<see cref="IMacroActionHandlerRegistry.TryGet"/>)
    /// or is engine-native (<see cref="MacroEngineNativeKinds.Types"/>: runMacro, stopMacro, wait, waitUntil, if); never <c>AudioInput</c> (known, not supported)
    /// and never a kind with no handler yet (capture until C128 closes). Grouped by <see cref="MacroActionCategory"/> in enum order, then by
    /// <see cref="MacroActionDescriptor.DisplayName"/>. Drag from the palette and Add Action produce the same default action record (<see cref="CreateDefault"/>).
    /// </summary>
    IReadOnlyList<MacroActionDescriptor> Available { get; }

    /// <summary>
    /// The descriptor of any known kind, also one not in <see cref="Available"/> (a stored capture action still shows its name, glyph, and a "not
    /// available" state in the editor). Ensures: non-null for every <see cref="MacroActionKinds"/> constant except <c>AudioInput</c>; null for an
    /// unknown kind and for <c>AudioInput</c> (the editor shows an <see cref="UnsupportedMacroAction"/> as a read-only "unsupported" row, I164).
    /// Each descriptor has a non-empty display name and a glyph key from one fixed table (the host maps the key to a Segoe Fluent Icons glyph).
    /// </summary>
    MacroActionDescriptor? Describe(string kind);

    /// <summary>
    /// Creates an action of <paramref name="kind"/> with a new GUID string id. Returns null for an unknown kind.
    /// Ensures: the action saves (<c>IMacroLibraryService.SaveMacroAsync</c> refuses no default) and is schema-valid.
    /// Defaults: single reference ids are empty (the schema <c>refId</c> placeholder; the step fails with InvalidParameter until
    /// set); id lists (<c>ClearLayersAction</c>, <c>ReleaseClearAction</c>) hold the built-in slide layer <c>slide</c>
    /// (<c>LayerId.Slide</c>), because the schema requires at least one non-empty id in <c>ClearLayersAction</c>; <c>TakeSlideAction</c> is <c>PresentationRef.Live(null)</c> with
    /// <c>SlideRef.Relative(SlideStep.Next)</c>; <c>TakePlaylistItemAction</c> has a null item id and step Next; If and WaitUntil
    /// conditions are <c>MacroCondition.All([])</c> (true); Wait is 1 second; WaitUntil timeout is 30 seconds with Continue;
    /// <c>StopMacroAction</c> has a null id (stop this run); <c>MidiOutAction</c> is the default output (null device id), NoteOn, channel 1, data 60 and 100;
    /// <c>CaptureAction</c> is Start with a null screen; <c>VideoInputAction</c> has an empty input id and a null layer;
    /// <c>SetSlideDestinationAction</c> has an empty layer id; shows (message, prop, stage message) are true; the timer verb is Start; the variable operation is Set with no value.
    /// </summary>
    MacroAction? CreateDefault(string kind);
}

/// <summary>The Action Palette over the handler registry (C802, C808).</summary>
/// <param name="handlers">The handler registry that decides which kinds can run now.</param>
public sealed class ActionPalette(IMacroActionHandlerRegistry handlers) : IActionPalette
{
    private readonly IMacroActionHandlerRegistry _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));

    /// <inheritdoc />
    public IReadOnlyList<MacroActionDescriptor> Available =>
        [.. PaletteCatalog.Descriptors.Values
            .Where(descriptor => IsRunnable(descriptor.Kind))
            .OrderBy(descriptor => descriptor.Category)
            .ThenBy(descriptor => descriptor.DisplayName, StringComparer.Ordinal)];

    /// <inheritdoc />
    public MacroActionDescriptor? Describe(string kind) =>
        kind is not null && PaletteCatalog.Descriptors.TryGetValue(kind, out MacroActionDescriptor? descriptor) ? descriptor : null;

    /// <inheritdoc />
    public MacroAction? CreateDefault(string kind) =>
        kind is not null && PaletteCatalog.Defaults.TryGetValue(kind, out Func<MacroAction>? create)
            ? create() with { Id = Guid.NewGuid().ToString("N") }
            : null;

    private bool IsRunnable(string kind)
    {
        Type type = PaletteCatalog.Defaults[kind]().GetType();
        return MacroEngineNativeKinds.Types.Contains(type) || _handlers.TryGet(type, out _);
    }
}

/// <summary>The fixed tables behind <see cref="ActionPalette"/>: one descriptor and one default action per supported kind. <c>audioInput</c> has neither.</summary>
internal static class PaletteCatalog
{
    private static readonly IReadOnlyList<string> SlideLayer = [BuiltInLayerIds.Slide];

    public static IReadOnlyDictionary<string, MacroActionDescriptor> Descriptors { get; } = BuildDescriptors();

    public static IReadOnlyDictionary<string, Func<MacroAction>> Defaults { get; } = new Dictionary<string, Func<MacroAction>>(StringComparer.Ordinal)
    {
        [MacroActionKinds.ClearLayers] = () => new ClearLayersAction(SlideLayer),
        [MacroActionKinds.ClearGroup] = () => new ClearGroupAction(string.Empty),
        [MacroActionKinds.ClearAll] = () => new ClearAllAction(),
        [MacroActionKinds.SetLook] = () => new SetLookAction(string.Empty),
        [MacroActionKinds.SetStageLayout] = () => new SetStageLayoutAction(string.Empty, string.Empty),
        [MacroActionKinds.StageMessage] = () => new StageMessageAction(null, true),
        [MacroActionKinds.Timer] = () => new TimerAction(string.Empty, MacroTimerVerb.Start),
        [MacroActionKinds.Message] = () => new MessageAction(string.Empty, true),
        [MacroActionKinds.Prop] = () => new PropAction(string.Empty, true),
        [MacroActionKinds.AudioCue] = () => new AudioCueAction(string.Empty),
        [MacroActionKinds.MediaItem] = () => new MediaItemAction(string.Empty),
        [MacroActionKinds.RunMacro] = () => new RunMacroAction(string.Empty),
        [MacroActionKinds.TakeSlide] = () => new TakeSlideAction(new PresentationRef.Live(null), new SlideRef.Relative(SlideStep.Next)),
        [MacroActionKinds.TakePlaylistItem] = () => new TakePlaylistItemAction(string.Empty, null, SlideStep.Next),
        [MacroActionKinds.NextBuild] = () => new NextBuildAction(),
        [MacroActionKinds.ReleaseClear] = () => new ReleaseClearAction(SlideLayer),
        [MacroActionKinds.Wait] = () => new WaitAction(TimeSpan.FromSeconds(1)),
        [MacroActionKinds.WaitUntil] = () => new WaitUntilAction(new MacroCondition.All([]), TimeSpan.FromSeconds(30), MacroTimeoutBehavior.Continue),
        [MacroActionKinds.If] = () => new IfAction(new MacroCondition.All([]), []),
        [MacroActionKinds.SetVariable] = () => new SetVariableAction(string.Empty, MacroVariableOperation.Set),
        [MacroActionKinds.StopMacro] = () => new StopMacroAction(),
        [MacroActionKinds.MidiOut] = () => new MidiOutAction(null, MidiMessageType.NoteOn, 1, 60, 100),
        [MacroActionKinds.SetSlideDestination] = () => new SetSlideDestinationAction(string.Empty),
        [MacroActionKinds.Capture] = () => new CaptureAction(MacroCaptureVerb.Start),
        [MacroActionKinds.VideoInput] = () => new VideoInputAction(string.Empty),
    };

    private static Dictionary<string, MacroActionDescriptor> BuildDescriptors()
    {
        (string Kind, MacroActionCategory Category, string Name, string Glyph)[] rows =
        [
            (MacroActionKinds.ClearLayers, MacroActionCategory.Clear, "Clear Layers", "clear-layers"),
            (MacroActionKinds.ClearGroup, MacroActionCategory.Clear, "Clear Group", "clear-group"),
            (MacroActionKinds.ClearAll, MacroActionCategory.Clear, "Clear All", "clear-all"),
            (MacroActionKinds.ReleaseClear, MacroActionCategory.Clear, "Release Clear", "release-clear"),
            (MacroActionKinds.SetLook, MacroActionCategory.Screens, "Set Look", "look"),
            (MacroActionKinds.SetStageLayout, MacroActionCategory.Screens, "Set Stage Layout", "stage-layout"),
            (MacroActionKinds.StageMessage, MacroActionCategory.Screens, "Stage Message", "stage-message"),
            (MacroActionKinds.TakeSlide, MacroActionCategory.Content, "Take Slide", "slide"),
            (MacroActionKinds.TakePlaylistItem, MacroActionCategory.Content, "Take Playlist Item", "playlist"),
            (MacroActionKinds.NextBuild, MacroActionCategory.Content, "Next Build", "build"),
            (MacroActionKinds.SetSlideDestination, MacroActionCategory.Content, "Set Slide Destination", "destination"),
            (MacroActionKinds.MediaItem, MacroActionCategory.Media, "Media Item", "media"),
            (MacroActionKinds.AudioCue, MacroActionCategory.Media, "Audio Cue", "audio"),
            (MacroActionKinds.VideoInput, MacroActionCategory.Media, "Video Input", "video-input"),
            (MacroActionKinds.Timer, MacroActionCategory.Overlays, "Timer", "timer"),
            (MacroActionKinds.Message, MacroActionCategory.Overlays, "Message", "message"),
            (MacroActionKinds.Prop, MacroActionCategory.Overlays, "Prop", "prop"),
            (MacroActionKinds.Wait, MacroActionCategory.Logic, "Wait", "wait"),
            (MacroActionKinds.WaitUntil, MacroActionCategory.Logic, "Wait Until", "wait-until"),
            (MacroActionKinds.If, MacroActionCategory.Logic, "If", "if"),
            (MacroActionKinds.SetVariable, MacroActionCategory.Logic, "Set Variable", "variable"),
            (MacroActionKinds.StopMacro, MacroActionCategory.Logic, "Stop Macro", "stop"),
            (MacroActionKinds.RunMacro, MacroActionCategory.Logic, "Run Macro", "run-macro"),
            (MacroActionKinds.MidiOut, MacroActionCategory.Devices, "MIDI Out", "midi"),
            (MacroActionKinds.Capture, MacroActionCategory.Devices, "Capture", "capture"),
        ];
        return rows.ToDictionary(row => row.Kind, row => new MacroActionDescriptor(row.Kind, row.Category, row.Name, row.Glyph), StringComparer.Ordinal);
    }
}

/// <summary>
/// Maps keyboard shortcuts to live commands (REQ-AUT-061). Today accelerators call view models. Gap: C636.
/// Not in the macro scope of this change (keyboard triggers were not chosen).
/// </summary>
public interface IShortcutCommandMap
{
    /// <summary>
    /// Ensures: returns the command for a shortcut id with a Keyboard source and the shortcut id as detail; null for unknown ids.
    /// </summary>
    LiveCommand? Resolve(string shortcutId);
}
