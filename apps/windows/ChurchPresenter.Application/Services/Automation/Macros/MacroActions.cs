using System.Text.Json.Serialization;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// One stored macro action. A closed hierarchy: every concrete kind is a sealed record in this file and has exactly one
/// handler (<see cref="IMacroActionHandlerRegistry"/>). Actions store stable ids and parameters, never a resolved
/// <c>LiveCommand</c>: the handler resolves the ids through <see cref="IMacroReferenceCatalog"/> when the step runs (See I161).
/// The JSON discriminator is <c>kind</c>; <see cref="MacroActionJsonConverter"/> reads it.
/// Reference ids may be empty (the "not chosen yet" placeholder of <c>IActionPalette.CreateDefault</c>); such a step fails
/// with InvalidParameter. A non-empty id holds a non-white-space character (schema <c>refId</c>).
/// </summary>
[JsonConverter(typeof(MacroActionJsonConverter))]
public abstract record MacroAction
{
    /// <summary>Stable action id. Requires: holds a non-white-space character; unique (case-insensitive) across the whole macro, If branches included (DuplicateActionId).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>A disabled action is kept in the file and skipped at run time with outcome Skipped. It is not shape-checked but still counts for cycles.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Optional operator note shown in the editor. Never read at run time.</summary>
    public string? Note { get; init; }

    /// <summary>The JSON discriminator of this kind (for example <c>clearLayers</c>). Equal to a <see cref="MacroActionKinds"/> constant.</summary>
    [JsonIgnore]
    public abstract string Kind { get; }
}

/// <summary>JSON discriminator values. One constant per concrete <see cref="MacroAction"/> kind.</summary>
public static class MacroActionKinds
{
    // Parity with ProPresenter (phase 1).
    public const string ClearLayers = "clearLayers";
    public const string ClearGroup = "clearGroup";
    public const string ClearAll = "clearAll";
    public const string SetLook = "setLook";
    public const string SetStageLayout = "setStageLayout";
    public const string StageMessage = "stageMessage";
    public const string Timer = "timer";
    public const string Message = "message";
    public const string Prop = "prop";
    public const string AudioCue = "audioCue";
    public const string MediaItem = "mediaItem";
    public const string RunMacro = "runMacro";

    // Presentation, playlist, and layer control (phase 2).
    public const string TakeSlide = "takeSlide";
    public const string TakePlaylistItem = "takePlaylistItem";
    public const string NextBuild = "nextBuild";
    public const string ReleaseClear = "releaseClear";

    // Logic (phase 2).
    public const string Wait = "wait";
    public const string WaitUntil = "waitUntil";
    public const string If = "if";
    public const string SetVariable = "setVariable";
    public const string StopMacro = "stopMacro";

    // External devices (phase 3).
    public const string MidiOut = "midiOut";

    // Added after the ProPresenter parity pass.
    public const string SetSlideDestination = "setSlideDestination";
    public const string Capture = "capture";
    public const string VideoInput = "videoInput";

    // Known, not supported. No record type exists for this kind. A stored action of this kind reads as
    // UnsupportedMacroAction, keeps its raw JSON on save, and runs as Skipped (I164).

    /// <summary>ProPresenter "Audio Input" action. Church Presenter has no audio input, so this kind never runs.</summary>
    public const string AudioInput = "audioInput";
}

/// <summary>
/// Kept for a <c>kind</c> this build does not know. Round-trips unchanged; runs as Skipped with a diagnostic (See I164).
/// The reader fills <see cref="MacroAction.Id"/>, <see cref="MacroAction.Enabled"/>, and <see cref="MacroAction.Note"/> from <paramref name="RawJson"/> when present;
/// when the stored object has no usable <c>id</c>, <c>MacroDefinitionJsonConverter</c> assigns <c>unsupported-{index}</c> (the 0-based index in the macro's
/// action list, If branches in depth-first order) so an unsupported action never fails validation with an empty or duplicate id. The written JSON stays <paramref name="RawJson"/>.
/// Unknown extra fields on a KNOWN kind are not kept: they are dropped on save (an accepted limit, C801; the schema forbids them).
/// </summary>
/// <param name="UnknownKind">The stored <c>kind</c> value.</param>
/// <param name="RawJson">The whole stored action object, written back unchanged on save.</param>
public sealed record UnsupportedMacroAction(string UnknownKind, string RawJson) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => UnknownKind;
}

// ---------------------------------------------------------------- Parity (phase 1)

/// <summary>
/// Clears the named output layers (built-in slug or <c>custom-*</c> id). Requires: at least one id. An unknown layer fails this
/// step with UnknownReference, a disabled one with DisabledReference; the step fails only itself.
/// </summary>
public sealed record ClearLayersAction(IReadOnlyList<string> LayerIds) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.ClearLayers;
}

/// <summary>Clears a configured clear group (I158).</summary>
public sealed record ClearGroupAction(string ClearGroupId) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.ClearGroup;
}

/// <summary>Clears every layer except Mask (<c>ClearCommand.ClearAll</c>, <c>ClearGroupResolver.ClearAll</c>). Cancels no macro run and no deferred effect; only the operator's Clear All and end live do (I163).</summary>
public sealed record ClearAllAction : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.ClearAll;
}

/// <summary>Makes an audience Look live.</summary>
public sealed record SetLookAction(string LookId) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.SetLook;
}

/// <summary>Assigns a stage layout to a stage screen.</summary>
public sealed record SetStageLayoutAction(
    string ScreenId,
    string LayoutId,
    StageAudienceCommandMode Delivery = StageAudienceCommandMode.StageAndAudience) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.SetStageLayout;
}

/// <summary>
/// Shows or hides the stage message. <see cref="Text"/> may hold <c>{variable}</c> tokens (See <see cref="IMacroVariableStore"/>).
/// Ensures: the handler expands the tokens with <c>IMacroVariableStore.Expand</c> when the step runs.
/// A hide (<see cref="Show"/> false) or a show with null or empty text sends an empty text.
/// </summary>
public sealed record StageMessageAction(string? Text, bool Show) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.StageMessage;
}

/// <summary>What a timer action does.</summary>
public enum MacroTimerVerb
{
    /// <summary>Start (resume) the timer.</summary>
    Start,

    /// <summary>Stop (pause) the timer.</summary>
    Stop,

    /// <summary>Reset to the configured start value without starting.</summary>
    Reset,

    /// <summary>Reset, then start.</summary>
    ResetAndStart,
}

/// <summary>
/// Optional one-run override of a timer's configuration (ProPresenter "override" on timer actions). Null fields keep the stored value.
/// The override lasts for one run of the action and is never written to configuration (I166, I167).
/// </summary>
/// <param name="Kind">Timer kind name as stored in <c>ShowTimerDefinition.Kind</c>. Requires: null or one of <c>countdown</c>, <c>countdownToTime</c>, <c>elapsed</c> (else InvalidParameter).</param>
/// <param name="DurationSeconds">Countdown duration in seconds. Requires: null or 0 or more.</param>
/// <param name="AllowOverrun">Whether the timer keeps counting past zero.</param>
/// <param name="TargetTime">
/// Local time of day the timer counts down to. JSON <c>targetTime</c>, <c>HH:mm[:ss]</c>.
/// Requires: set when <paramref name="Kind"/> is <c>countdownToTime</c>, and null for every other kind including a null kind (else InvalidParameter; the schema says the same).
/// Ensures: the run counts down to the next occurrence of this time: today when it is not past, else tomorrow (see <c>IShowTimerControl</c>).
/// </param>
public sealed record MacroTimerOverride(string? Kind = null, int? DurationSeconds = null, bool? AllowOverrun = null, TimeOnly? TargetTime = null);

/// <summary>
/// Starts, stops, or resets a configured timer (See I166).
/// Phase 1 handler is an EFFECT handler (it does not join the command batch). Without an <see cref="Override"/>, Start, Stop, and Reset call
/// <c>IShowTimerService</c>; ResetAndStart is Reset then Start. With an <see cref="Override"/> (Reset or ResetAndStart only) the handler calls
/// <c>IShowTimerControl.ApplyAsync</c> with the run's source and correlation id, so the one timer snapshot carries them (I162).
/// Ensures: an override never changes the stored timer (I166, I167). An override with Start or Stop, an invalid override, or an override when no <c>IShowTimerControl</c> is available fails the step with InvalidParameter and changes nothing.
/// Gap: C807 (a timer action without an override still goes through <c>IShowTimerService</c>, which takes no source or correlation id).
/// </summary>
public sealed record TimerAction(string TimerId, MacroTimerVerb Verb, MacroTimerOverride? Override = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.Timer;
}

/// <summary>
/// Shows or hides a configured message. Token values may hold <c>{variable}</c> references.
/// Ensures: the handler expands each token value with <c>IMacroVariableStore.Expand</c> when the step runs.
/// </summary>
public sealed record MessageAction(
    string MessageId,
    bool Show,
    IReadOnlyDictionary<string, string>? Tokens = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.Message;
}

/// <summary>
/// Shows or hides a configured prop. With <see cref="AutoClearAfter"/> on a show, the handler schedules the hide through
/// <see cref="IMacroDeferredEffects"/> (key <c>prop:{PropId}</c>): the run does not wait for it, and it survives the normal end
/// of the run. A later show or hide of the same prop from any source replaces it; <c>IMacroAutomationService.CancelAll(null)</c>
/// (operator Clear All, end live, shutdown) cancels it (I163).
/// Ensures: <see cref="AutoClearAfter"/> null or zero schedules nothing; a negative value is a validation warning (InvalidParameter, a shape error) and fails the step with InvalidParameter;
/// a hide cancels any pending hide of that prop and ignores <see cref="AutoClearAfter"/>. The operator toggle (<c>ShowControlsService.TogglePropAsync</c>) cancels <c>prop:{PropId}</c> too.
/// This is an EFFECT handler (it awaits the show, then schedules).
/// </summary>
public sealed record PropAction(string PropId, bool Show, TimeSpan? AutoClearAfter = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.Prop;
}

/// <summary>
/// Plays an Audio Bin cue (an audio playlist item) on the audio lane.
/// Ensures (Phase 2 effect handler): resolves the cue with <c>IMacroMediaSource.ResolveAudioCueAsync(id, FadeIn)</c> (null: UnknownReference), dispatches it with
/// <c>ICueDispatcher.DispatchMediaCueAsync(cue, audio layer, context.Source)</c>, then releases the audio layer clear override (<c>ReleaseClearedLayersAsync</c>), as the
/// operator Audio Bin trigger does. Gap: C105 (the dispatches carry no correlation id).
/// </summary>
public sealed record AudioCueAction(string AudioCueId, bool FadeIn = false) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.AudioCue;
}

/// <summary>
/// Takes a Media Bin item live. A null <see cref="LayerId"/> uses the item's stored destination, then the default layer (I153).
/// Ensures (Phase 2 effect handler): resolves the item with <c>IMacroMediaSource.ResolveMediaItemAsync</c> (null: UnknownReference) and dispatches
/// <c>ICueDispatcher.DispatchMediaCueAsync(cue, LayerId ?? DestinationLayerId ?? null, context.Source)</c>; a rejected layer fails the step and moves nothing.
/// Gap: C105 (the dispatch carries no correlation id).
/// </summary>
public sealed record MediaItemAction(string MediaItemId, string? LayerId = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.MediaItem;
}

/// <summary>
/// Takes a live video input (camera or capture card) to a layer through the live-video cue path (<c>CueKind.LiveVideo</c>).
/// A null <see cref="LayerId"/> uses the built-in live-video layer <c>live-video</c> (<c>BuiltInLayerIds.LiveVideo</c>). An explicit layer must accept
/// live video (I153); a layer that does not fails the step and moves nothing.
/// Requires: <see cref="InputId"/> is a reference id (empty is the "not chosen yet" placeholder; the step fails with InvalidParameter).
/// Ensures: an input id that the live input catalog does not know fails this step with UnknownReference.
/// Ensures (Phase 2 effect handler): dispatches <c>ICueDispatcher.DispatchLiveInputCueAsync(InputId, layer, context.Source)</c>, which prepares
/// the input and applies it like a media take, so the target layer is checked the same way (I153). The dispatch carries no correlation id (C105).
/// </summary>
/// <param name="InputId">Live input source id (<c>LiveInputSource.Id</c>, for example <c>camera:default</c>).</param>
/// <param name="LayerId">Target layer override. Null uses the live-video layer.</param>
public sealed record VideoInputAction(string InputId, string? LayerId = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.VideoInput;
}

/// <summary>
/// Runs another macro inline, inside the same run (same correlation id, same cancellation). The nested actions are read
/// from the catalog when this step starts (the latest version), not at validation time. Cycles fail validation (I126).
/// An id not in the catalog is not a validation error: the step fails with UnknownReference. The nested macro's retrigger
/// policy and run-on-startup flag do not apply; it is not a run of its own.
/// Engine-native (<see cref="MacroEngineNativeKinds"/>): no handler exists for it. The engine reads the nested macro from the catalog snapshot it holds for the run,
/// taken when this step starts, checks the cycle, and the nested command actions JOIN the current batch segment (I162).
/// </summary>
public sealed record RunMacroAction(string MacroId) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.RunMacro;
}

// ---------------------------------------------------------------- Presentation, playlist, layers (phase 2)

/// <summary>
/// Takes a slide live through <c>IPresentationTakeService.TakeReferenceAsync</c>. The slide is resolved when the step runs, against the current documents.
/// Ensures: when <see cref="RunSlideActions"/> starts macro runs, the step awaits them (<c>SlideTakeResult.SlideActionRuns</c>);
/// a nested run Rejected with MacroCycle makes this step Failed with CycleAtRuntime, any other Rejected run makes it Failed with
/// DispatchFailed. Gap: C803 (a macro take names no playlist, so the stored destination comes from the first library reference).
/// Default (<c>IActionPalette.CreateDefault</c>): <c>PresentationRef.Live(null)</c> with <c>SlideRef.Relative(SlideStep.Next)</c>.
/// </summary>
/// <param name="Presentation">Which presentation.</param>
/// <param name="Slide">Which slide in that presentation's arrangement.</param>
/// <param name="LayerId">Target layer override. Null uses the presentation destination (I153).</param>
/// <param name="RunSlideActions">Whether the slide's own actions run after the take (they can start macros; the run chain guard applies, I126).</param>
public sealed record TakeSlideAction(
    PresentationRef Presentation,
    SlideRef Slide,
    string? LayerId = null,
    bool RunSlideActions = true) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.TakeSlide;
}

/// <summary>
/// Takes a playlist row live (a cue, header, or media row) through <c>IPlaylistItemTakeService</c>, which activates it as the operator does (<c>IPlaylistItemActivationService</c>).
/// Requires: exactly one of <see cref="ItemId"/> and <see cref="Step"/> is set (else InvalidParameter). Steps do not wrap:
/// Next on the last row and Previous on the first fail with UnknownReference.
/// Ensures (Phase 2 effect handler): calls <c>IPlaylistItemTakeService.TakeAsync</c> with <c>context.Source</c> and <c>context.CorrelationId</c>;
/// PlaylistNotFound, ItemNotFound, and NoLiveRow fail with UnknownReference, InvalidRequest with InvalidParameter, ActivationFailed with DispatchFailed.
/// Gap: C816 (b) (the row activation takes no source or correlation id, so the row dispatches do not carry the run ids).
/// </summary>
/// <param name="PlaylistId">Playlist id.</param>
/// <param name="ItemId">Row id, or null when <see cref="Step"/> is set.</param>
/// <param name="Step">Relative move from the live row of the playlist, or null when <see cref="ItemId"/> is set.</param>
public sealed record TakePlaylistItemAction(string PlaylistId, string? ItemId, SlideStep? Step = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.TakePlaylistItem;
}

/// <summary>
/// Sets the live slide destination: the layer that later slide takes use when nothing more specific names one. Live state only:
/// it never writes a presentation, Show.json, or any configuration (I167). It does not move a slide that is already live.
/// Ensures: a take picks its layer in this order: an explicit <see cref="TakeSlideAction.LayerId"/> (or <c>SlideTakeRequest.TargetLayer</c>); then the
/// presentation's stored <c>DestinationLayerId</c>; then this live override; then the default slide layer (I153).
/// An unknown layer fails this step with UnknownReference and a disabled one with DisabledReference; the override stays as it was.
/// Ensures (Phase 2 effect handler): checks the layer through <c>IMacroReferenceCatalog</c>, then calls <c>ISlideDestinationOverride.Set</c>; no <c>LiveCommand</c> exists for it.
///
/// </summary>
/// <param name="LayerId">Requires: a reference id (empty is the placeholder; the step fails with InvalidParameter). A built-in slug or a <c>custom-*</c> id.</param>
public sealed record SetSlideDestinationAction(string LayerId) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.SetSlideDestination;
}

/// <summary>
/// Advances (or reverses) the build of the live slide on a layer. A null <see cref="LayerId"/> uses the built-in slide layer.
/// Ensures (Phase 2 COMMAND handler, joins the batch): builds <c>LiveCommandExecutor.NextBuild(layer, role, Delta, context.Source)</c> with the run correlation id;
/// the role comes from <c>IMacroReferenceCatalog.LayerRole</c> (unknown layer: UnknownReference; disabled: DisabledReference).
/// </summary>
public sealed record NextBuildAction(string? LayerId = null, int Delta = 1) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.NextBuild;
}

/// <summary>
/// Releases the runtime clear override of the named layers so their prior payload shows again.
/// Ensures (Phase 2 effect handler): checks each layer through <c>IMacroReferenceCatalog</c>, then calls <c>ICueDispatcher.ReleaseClearedLayersAsync</c>; no
/// <c>LiveCommand</c> kind exists for a release. Gap: C105 (<c>ReleaseClearedLayersAsync</c> takes no source or correlation id).
/// </summary>
public sealed record ReleaseClearAction(IReadOnlyList<string> LayerIds) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.ReleaseClear;
}

// ---------------------------------------------------------------- Logic (phase 2)

/// <summary>
/// Waits a fixed time. Default duration 1 second. Engine-native (no handler). Ends the current command batch. Holds no pipeline gate; a cancel ends it at once with step outcome Cancelled (See I163).
/// Ensures: the engine flushes the pending batch, then waits <see cref="Duration"/> on the engine <see cref="TimeProvider"/> (<c>Task.Delay(duration, time, token)</c>)
/// with the run token; the step is Succeeded when the delay ends. A duration outside 0 to <see cref="MacroLimits.MaxWait"/> (4 hours) is a validation
/// error, so the engine never waits longer.
/// </summary>
/// <param name="Duration">Requires: 0 to <see cref="MacroLimits.MaxWait"/>.</param>
public sealed record WaitAction(TimeSpan Duration) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.Wait;
}

/// <summary>What a run does when a <see cref="WaitUntilAction"/> times out.</summary>
public enum MacroTimeoutBehavior
{
    /// <summary>The step is Succeeded with Detail "timed out"; the run goes on.</summary>
    Continue,

    /// <summary>End the whole top-level run: the step is Succeeded with Detail "timed out" and the run outcome is Stopped. JSON <c>stopMacro</c>.</summary>
    StopMacro,

    /// <summary>The step is Failed with error TimedOut and Detail "timed out"; the run goes on as after any failed step (outcome CompletedWithErrors). JSON <c>fail</c>.</summary>
    Fail,
}

/// <summary>
/// Waits until a condition is true, re-checked on every live-state, timer, or variable change, up to a timeout. A cancel ends
/// the wait at once with step outcome Cancelled (I163). Default condition: <c>MacroCondition.All([])</c> (true).
/// Engine-native (no handler). Ensures: the engine flushes the pending batch, then awaits <c>IMacroConditionEvaluator.WaitUntilAsync(Condition, Timeout, run token)</c>
/// (re-checked on live-session and variable changes and every <see cref="MacroLimits.ConditionPollInterval"/>). True: Succeeded. False (timeout):
/// <see cref="OnTimeout"/> decides, as <see cref="MacroTimeoutBehavior"/> says. With no evaluator in the engine (C805), the step is Skipped with Detail
/// "no condition evaluator (C805)".
/// </summary>
/// <param name="Condition">The condition.</param>
/// <param name="Timeout">Requires: greater than zero and at most <see cref="MacroLimits.MaxWait"/>.</param>
/// <param name="OnTimeout">What happens on timeout.</param>
public sealed record WaitUntilAction(MacroCondition Condition, TimeSpan Timeout, MacroTimeoutBehavior OnTimeout = MacroTimeoutBehavior.Continue) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.WaitUntil;
}

/// <summary>
/// Runs <see cref="Then"/> or <see cref="Else"/>. The condition is evaluated once, when the step runs; the actions of the
/// branch not taken are listed as Skipped. Default condition: <c>MacroCondition.All([])</c> (true).
/// Engine-native (no handler). Ensures: the engine first flushes the pending batch (so the condition sees the effect of the commands before it),
/// then calls <c>IMacroConditionEvaluator.Evaluate</c> once, lists the If step as Succeeded with Detail "then" or "else", and runs the chosen
/// branch inline in the same run (same correlation id, chain, and cancellation) like <see cref="RunMacroAction"/>: adjacent command actions
/// inside the branch batch together and start a new segment (I162). With no evaluator in the engine (C805), the step and both branches are
/// Skipped.
/// </summary>
public sealed record IfAction(
    MacroCondition Condition,
    IReadOnlyList<MacroAction> Then,
    IReadOnlyList<MacroAction>? Else = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.If;
}

/// <summary>How <see cref="SetVariableAction"/> changes the variable.</summary>
public enum MacroVariableOperation
{
    /// <summary>Set to <see cref="SetVariableAction.Value"/>.</summary>
    Set,

    /// <summary>Add the number in <see cref="SetVariableAction.Value"/>. A missing or non-number variable counts as 0; a non-number value adds 0.</summary>
    Add,

    /// <summary>Flip a flag. A missing or non-flag variable counts as false, so it becomes true.</summary>
    Toggle,

    /// <summary>Remove the variable. <see cref="SetVariableAction.Value"/> is ignored.</summary>
    Clear,
}

/// <summary>
/// Changes a session variable in <see cref="IMacroVariableStore"/>.
/// Ensures (Phase 2 effect handler): calls <c>IMacroVariableStore.Apply(Name, Operation, Value ?? None)</c>; dispatches nothing. A white-space name is InvalidParameter.
/// </summary>
public sealed record SetVariableAction(string Name, MacroVariableOperation Operation, MacroValue? Value = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.SetVariable;
}

/// <summary>
/// Stops a run. A null <see cref="MacroId"/>, or the id of this run's top-level macro, ends the whole top-level run after this
/// step (outcome Stopped), also from inside a nested macro. Another id cancels the active runs of that macro (outcome Cancelled);
/// an id not in the catalog is not a validation error, and the step fails with UnknownReference.
/// </summary>
// Engine-native (MacroEngineNativeKinds): the engine ends the run (null or own id) or cancels the active runs of the named macro; no handler exists.
public sealed record StopMacroAction(string? MacroId = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.StopMacro;
}

// ---------------------------------------------------------------- External devices (phase 3)

/// <summary>Sends one MIDI message to an output device named in machine-local settings, through <c>IMidiPortService</c>. An absent device fails this step with DeviceAbsent.</summary>
/// <param name="DeviceId">
/// Machine-local MIDI output id, or null to use the default output (<c>ControlSettings.MidiOutDefaultDeviceId</c>); null with no default set, or an
/// absent device, fails this step only (DeviceAbsent). An empty or white-space id is invalid (InvalidParameter); the JSON omits a null id.
/// </param>
/// <param name="Message">Message type.</param>
/// <param name="Channel">1 to 16.</param>
/// <param name="Data1">Note or controller number, 0 to 127.</param>
/// <param name="Data2">Velocity or value, 0 to 127. Ignored for ProgramChange (the schema makes it optional there; it reads as 0).</param>
public sealed record MidiOutAction(string? DeviceId, MidiMessageType Message, int Channel, int Data1, int Data2) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.MidiOut;
}

/// <summary>MIDI message types a macro can send.</summary>
public enum MidiMessageType
{
    /// <summary>Note on.</summary>
    NoteOn,

    /// <summary>Note off.</summary>
    NoteOff,

    /// <summary>Control change.</summary>
    ControlChange,

    /// <summary>Program change (<c>Data2</c> is ignored).</summary>
    ProgramChange,
}

/// <summary>What a capture action does.</summary>
public enum MacroCaptureVerb
{
    /// <summary>Start the capture session.</summary>
    Start,

    /// <summary>Stop the capture session. A no-op when idle.</summary>
    Stop,
}

/// <summary>
/// Starts or stops the one capture session (<c>ICaptureSessionService</c>). The service reaches live state with the <c>SetCaptureSessionState</c> LiveCommand;
/// the macro handler calls the service, so it is an effect handler.
/// Start uses the capture request already configured in machine-local capture settings (destination, profile, path or RTMP url, stream key
/// secret id); <see cref="ScreenId"/> replaces only the screen of that request. The action stores no destination, path, or key, so a portable macro
/// never carries a secret. Stop ignores <see cref="ScreenId"/>.
/// Ensures: Start while a session is active fails this step with DispatchFailed (<c>OutputCommandError.CaptureAlreadyRunning</c>) and changes nothing.
/// An unknown screen fails with UnknownReference. No configured request fails with InvalidParameter.
/// Phase 3: the handler is an EFFECT handler over <c>ICaptureSessionService.StartAsync</c> and <c>StopAsync</c> (the service dispatches the state command) and a
/// read port for the configured capture request, which does not exist. Until both exist there is no handler: the validator warns NoHandler and the step runs Skipped. Gap: C128 (<c>ICaptureSessionService</c> has no implementation), C149 (no capture settings to read), C823.
/// </summary>
/// <param name="Verb">Start or stop.</param>
/// <param name="ScreenId">Source logical screen for Start. Null uses the screen of the configured request.</param>
public sealed record CaptureAction(MacroCaptureVerb Verb, string? ScreenId = null) : MacroAction
{
    /// <inheritdoc />
    public override string Kind => MacroActionKinds.Capture;
}

/// <summary>Limits that validation enforces.</summary>
public static class MacroLimits
{
    /// <summary>Maximum nesting depth of <see cref="RunMacroAction"/> chains and <see cref="IfAction"/> blocks together.</summary>
    public const int MaxNestingDepth = 8;

    /// <summary>Maximum actions in one macro after nested macros expand.</summary>
    public const int MaxExpandedActions = 500;

    /// <summary>Longest single wait or wait-until timeout.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromHours(4);

    /// <summary>Most runs active at once. A Start or RunAsync past it returns Rejected with TooManyRuns (I168).</summary>
    public const int MaxConcurrentRuns = 16;

    /// <summary>Floor of <see cref="MacroEventTrigger.MinInterval"/>. A lower stored value is clamped up to this (I168).</summary>
    public static readonly TimeSpan MinTriggerInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>How often <c>IMacroConditionEvaluator.WaitUntilAsync</c> re-checks a condition with no event (timer expiry, time of day).</summary>
    public static readonly TimeSpan ConditionPollInterval = TimeSpan.FromSeconds(1);

    /// <summary>How often <c>IMacroTriggerStateSource</c> raises <c>Changed</c> with no other event, so <see cref="MacroEventTrigger.AtTime"/> can fire (C806).</summary>
    public static readonly TimeSpan TriggerClockTick = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The latest an <see cref="MacroEventTrigger.AtTime"/> occurrence may be seen and still fire. An occurrence older than this at detection (the PC
    /// slept, or the app stalled) is skipped for that day (C806).
    /// </summary>
    public static readonly TimeSpan AtTimeGrace = TimeSpan.FromMinutes(1);
}

/// <summary>
/// Reads and writes <see cref="MacroAction"/> by its <c>kind</c> discriminator, including nested
/// <see cref="PresentationRef"/>, <see cref="SlideRef"/>, and <see cref="MacroCondition"/> values.
/// Ensures: an unknown <c>kind</c> reads as <see cref="UnsupportedMacroAction"/> and writes back byte-for-byte equal JSON (I164).
/// Ensures: a missing <c>kind</c> or a known kind with a missing required field throws <c>JsonException</c>, so the
/// library keeps the macro as unreadable (<see cref="MacroCatalog.Unreadable"/>) instead of losing it.
/// Ensures: unknown extra fields on a known kind are dropped (accepted limit, C801).
/// Ensures: <see cref="MacroActionKinds.AudioInput"/> is known but not supported: it reads as <see cref="UnsupportedMacroAction"/> like any unknown kind.
/// The new kinds read from <c>setSlideDestination</c>, <c>capture</c> (<c>verb</c> is <c>start</c> or <c>stop</c>), and <c>videoInput</c>.
/// </summary>
public sealed class MacroActionJsonConverter : JsonConverter<MacroAction>
{
    /// <inheritdoc />
    public override MacroAction? Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
        MacroActionJson.Read(System.Text.Json.JsonElement.ParseValue(ref reader));

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, MacroAction value, System.Text.Json.JsonSerializerOptions options) =>
        MacroActionJson.Write(writer, value);
}
