using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Media;

namespace ChurchPresenter.Backend.Pipeline.Commands;

/// <summary>
/// Public dispatch surface for live commands entering the unified output pipeline.
/// The only way a host, view model, or remote source changes live state. See I11.
/// Ensures: every member returns a receipt; no member changes documents or selection.
/// Ensures (target): a validate-only/preview path returns the expanded batch without changing the snapshot. Gap: C108.
/// </summary>
public interface ICueDispatcher
{
    /// <summary>Dispatches a normalized live command.</summary>
    /// <remarks>
    /// Requires: <paramref name="command"/> is not null.
    /// Ensures: applies atomically against one snapshot; composes frames exactly once (I24); the receipt carries
    /// <c>command.Id</c> and <c>command.CorrelationId</c> (I13).
    /// </remarks>
    Task<DispatchReceipt> DispatchAsync(LiveCommand command, CancellationToken cancellationToken = default);

    /// <summary>Dispatches a prepared slide cue to a slide-accepting layer.</summary>
    /// <remarks>
    /// Ensures (I153): the target is <paramref name="targetLayer"/>; else, for a cue prepared for the Slide layer, the
    /// <c>destinationLayerId</c> of the presentation manifest; else the built-in layer of the cue kind (Slide or Announcements).
    /// <c>LayerTargetResolver.Resolve</c> checks it against the current stack. A rejection (unknown, disabled, or non-accepting
    /// layer) gives a failed receipt that names the code, changes no slot, and never moves the take to another layer (I155).
    /// Ensures: preparation runs off the UI thread; on failure the snapshot is unchanged and the receipt is failed.
    /// Ensures: only the cue's layer slot changes (I16); the slot freezes the prepared payload (I10).
    /// Ensures (target): the slot and receipt carry <paramref name="source"/> and a correlation id. Gap: C105.
    /// </remarks>
    Task<DispatchReceipt> DispatchSlideCueAsync(
        PreparedSlideCue cue,
        LiveCommandSource? source = null,
        LayerId? targetLayer = null,
        CancellationToken cancellationToken = default);

    /// <summary>Dispatches a prepared media cue to the requested target layer.</summary>
    /// <remarks>
    /// Ensures (I153): a null <paramref name="targetLayer"/> gives the built-in media layer, or the audio layer for an audio cue.
    /// A rejection gives a failed receipt and changes no slot.
    /// </remarks>
    Task<DispatchReceipt> DispatchMediaCueAsync(
        PreparedMediaCue cue,
        LayerId? targetLayer = null,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default);

    /// <summary>Takes a live input (camera or capture source) live on a layer that accepts LiveVideo.</summary>
    /// <remarks>
    /// Requires: <paramref name="inputId"/> is not null.
    /// Ensures (I153): the target is <paramref name="targetLayer"/>, else the default LiveVideo layer; the layer must exist, be enabled, and accept LiveVideo.
    /// A rejection gives a failed receipt and changes no slot.
    /// Ensures: an unknown input gives a failed receipt "Live input not found." and changes nothing.
    /// Ensures (I13): the receipt carries a command id. Gap: C105 (source and correlation id are not carried yet).
    /// </remarks>
    Task<DispatchReceipt> DispatchLiveInputCueAsync(
        string inputId,
        LayerId? targetLayer = null,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default);

    /// <summary>Clears the specified output layers.</summary>
    /// <remarks>
    /// Ensures: target slots keep <c>PriorPayload</c> for recovery; other slots and selection are unchanged; Mask is ignored.
    /// Ensures: a media player bound to a cleared slot pauses and hides; the host releases its player after the clear (a retake opens a new player, I159).
    /// </remarks>
    Task<DispatchReceipt> ClearLayersAsync(
        IEnumerable<LayerId> layers,
        CancellationToken cancellationToken = default);

    /// <summary>Clears a configured clear group.</summary>
    /// <remarks>
    /// Ensures (I158): clears exactly the layers <c>ClearGroupResolver.Resolve</c> gives for the group against the current stack;
    /// an unknown group id changes no slot.
    /// </remarks>
    Task<DispatchReceipt> ClearGroupAsync(string clearGroupId, CancellationToken cancellationToken = default);

    /// <summary>Releases runtime clear overrides for the specified layers.</summary>
    Task<DispatchReceipt> ReleaseClearedLayersAsync(
        IEnumerable<LayerId> layers,
        CancellationToken cancellationToken = default);

    /// <summary>Activates a Look preset.</summary>
    /// <remarks>
    /// Ensures: only routing changes; every <c>LayerSlot.PreparedCue</c>, document, and selection is unchanged (I15).
    /// Gap: C113 (Look activation is a settings write, not a <c>SetLook</c> LiveCommand; no Look cross-dissolve).
    /// </remarks>
    Task<DispatchReceipt> SetLookAsync(string lookId, CancellationToken cancellationToken = default);

    /// <summary>Updates generated overlay state.</summary>
    Task<DispatchReceipt> SetOverlayAsync(OverlayContentState overlay, CancellationToken cancellationToken = default);

    /// <summary>Updates timer state.</summary>
    Task<DispatchReceipt> SetTimerAsync(TimerSnapshot timer, CancellationToken cancellationToken = default);

    /// <summary>Advances the build index of a live slide layer. A null <paramref name="layer"/> means the built-in slide layer.</summary>
    Task<DispatchReceipt> NextBuildAsync(
        LayerId? layer = null,
        int delta = 1,
        CancellationToken cancellationToken = default);

    /// <summary>Updates capture-session state.</summary>
    Task<DispatchReceipt> SetCaptureSessionAsync(CaptureSessionState captureSession, CancellationToken cancellationToken = default);

    /// <summary>Assigns a stage layout to a stage screen.</summary>
    Task<DispatchReceipt> SetStageLayoutAsync(
        string screenId,
        string stageLayoutId,
        StageAudienceCommandMode deliveryMode = StageAudienceCommandMode.StageAndAudience,
        CancellationToken cancellationToken = default);

    /// <summary>Executes a macro expansion through the pipeline.</summary>
    /// <remarks>
    /// Ensures: every command is checked against the pre-batch state (one rejection rejects the batch and applies nothing); then each command applies in order
    /// through the same path as <c>DispatchAsync</c>, and the batch composes once. Each command keeps its own <c>Source</c>; <paramref name="source"/> only names the batch ids.
    /// <c>SessionState.Version</c> rises once per applied command.
    /// </remarks>
    Task<DispatchReceipt> ExecuteMacroAsync(
        LiveMacroDefinition macro,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default);

    /// <summary>Clears all primary live output layers and ends the current live session.</summary>
    /// <remarks>Ensures (I158): clears <c>ClearGroupResolver.ClearAll</c> of the current stack, so custom layers clear too.</remarks>
    Task<DispatchReceipt> EndLiveAsync(CancellationToken cancellationToken = default);

    /// <summary>Re-composes the current live snapshot after global transition defaults change.</summary>
    Task<DispatchReceipt> InvalidateTransitionDefaultsAsync(CancellationToken cancellationToken = default);

    /// <summary>Takes a prepared slide live with optional clear-release and companion commands.</summary>
    /// <remarks>
    /// Requires: <c>request.PreparedSlideCue</c> is set.
    /// Ensures: releases the clear override first when asked, takes the slide, then dispatches companions in order.
    /// A failed take (a rejected target, I153 and I155) returns its failed receipt and dispatches no companion.
    /// Ensures (target): the take and every companion carry <c>request.Source</c> and <c>request.CorrelationId</c>. Gap: C105.
    /// Ensures (I17): with <c>request.StageOnly</c> the take moves the stage cursor only (<c>CuePipelineRuntime.DispatchStageOnlySlideCueAsync</c>):
    /// no audience layer slot or state changes, no clear override is released, <c>TargetLayer</c> is ignored, and no companion command is dispatched.
    /// Ensures (I10): every take of a Slide-role cue also sets the stage cursor, and the stage text freezes at the take.
    /// </remarks>
    Task<DispatchReceipt> DispatchSlideTakeBatchAsync(
        SlideTakeBatchRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Batch take-live request for a prepared slide cue.</summary>
public sealed class SlideTakeBatchRequest
{
    public required PreparedSlideCue PreparedSlideCue { get; init; }

    /// <summary>Kept for callers. A take that resolves its layer always releases that layer's clear override in the same gate section, so the flag adds no step; a rejected take keeps the clearing frame (I153).</summary>
    public bool ReleaseClearOverride { get; init; }

    public IReadOnlyList<LiveCommand> CompanionCommands { get; init; } = Array.Empty<LiveCommand>();

    public string? CorrelationId { get; init; }

    public LiveCommandSource? Source { get; init; }

    /// <summary>Explicit target layer of the take (the operator's destination for the item). Null means the presentation manifest destination, then the cue kind. A layer that is unknown or does not accept Slide fails the take with a receipt (I153).</summary>
    public LayerId? TargetLayer { get; init; }

    /// <summary>True for a Stage only take (destination <c>SlideDestinationKind.StageOnly</c>): the stage cursor moves and no audience layer is written (I17). <see cref="TargetLayer"/>, <see cref="ReleaseClearOverride"/>, and <see cref="CompanionCommands"/> have no effect.</summary>
    public bool StageOnly { get; init; }
}
