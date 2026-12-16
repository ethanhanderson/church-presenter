using System.Text.Json;

using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Runtime;
using ChurchPresenter.Services.Show.Workspace;

namespace ChurchPresenter.Services.Show.Take;

/// <summary>A request to take one slide live.</summary>
/// <param name="PresentationPath">
/// The canonical presentation path: the document's own source path, as the host Show page and the cue cache use it. A content-relative path also
/// opens, but then the prepared-cue cache may not match the host's entry.
/// </param>
/// <param name="SlideId">Slide id.</param>
/// <param name="InstanceKey">Arrangement instance key of the slide (the host passes the deck row's key). Null: the first occurrence of the slide.</param>
/// <param name="TargetLayer">
/// Explicit target layer, or <c>new LayerId(PresentationDestinationResolver.StageOnlyLayerId)</c> for Stage only. The host passes the destination
/// stored on the catalog reference it shows (it is authoritative for operator takes). Null uses the stored destination of the
/// catalog reference (<see cref="PlaylistId"/>), then the live slide-destination override, then the default slide layer (I153).
/// </param>
/// <param name="Source">Who asked. Copied onto the take and every companion (I13).</param>
/// <param name="CorrelationId">Correlation id. Null: a new one.</param>
/// <param name="RunSlideActions">Whether the slide's actions run after a successful take (audience or Stage only).</param>
/// <param name="PlaylistId">
/// The playlist whose row holds the stored destination when <see cref="TargetLayer"/> is null. Null: the first library reference of the
/// presentation in catalog order (macro takes name no playlist).
/// </param>
public sealed record SlideTakeRequest(
    string PresentationPath,
    string SlideId,
    string? InstanceKey,
    LayerId? TargetLayer,
    LiveCommandSource Source,
    string? CorrelationId = null,
    bool RunSlideActions = true,
    string? PlaylistId = null);

/// <summary>Why a take did not go live.</summary>
public enum SlideTakeError
{
    /// <summary>Taken.</summary>
    None,

    /// <summary>The presentation could not be opened; <see cref="SlideTakeResult.Message"/> holds the load failure.</summary>
    PresentationNotFound,

    /// <summary>The slide reference matched no slide, or a relative step passed an end of the arrangement (no wrap).</summary>
    SlideNotFound,

    /// <summary>The reference needs a live slide (<see cref="PresentationRef.Live"/>, or <see cref="SlideRef.Relative"/> Next or Previous) and none is live.</summary>
    NotLive,

    /// <summary>The live slide is not in the presentation's current active arrangement, so a relative step has no start.</summary>
    NotInArrangement,

    /// <summary>The referenced slide is disabled (by id or by group). A disabled slide is never taken by reference.</summary>
    SlideDisabled,

    /// <summary>The cue could not be prepared.</summary>
    PreparationFailed,

    /// <summary>The destination or target layer was rejected (I153, I155); see the receipt.</summary>
    Rejected,
}

/// <summary>Result of a take.</summary>
/// <param name="Error">None on success.</param>
/// <param name="Message">Plain words for the operator.</param>
/// <param name="Receipt">The take receipt when the pipeline was reached.</param>
/// <param name="PresentationPath">The resolved presentation path.</param>
/// <param name="SlideId">The resolved slide id.</param>
/// <param name="InstanceKey">The resolved instance key.</param>
/// <param name="SlideActionRuns">
/// The results of the macro runs that the slide actions started, awaited, when the take ran inside a macro run
/// (<c>MacroRunContext.Ambient</c> not null); else empty. After a cancel, only the runs that had ended. A run that faulted is not listed; <see cref="Message"/> names it.
/// </param>
/// <param name="SlideActionReceipts">
/// The receipts of the slide-action dispatches (commands and legacy inline macro batches), awaited, when the take ran inside a macro run;
/// else empty. A dispatch that threw is listed as a failed receipt. After a cancel, only the dispatches that had ended.
/// </param>
public sealed record SlideTakeResult(
    SlideTakeError Error,
    string? Message = null,
    DispatchReceipt? Receipt = null,
    string? PresentationPath = null,
    string? SlideId = null,
    string? InstanceKey = null,
    IReadOnlyList<MacroRunResult>? SlideActionRuns = null,
    IReadOnlyList<DispatchReceipt>? SlideActionReceipts = null)
{
    /// <summary>Whether the slide went live (or, for a Stage only destination, the stage cursor moved).</summary>
    public bool Succeeded => Error == SlideTakeError.None;
}

/// <summary>
/// The one Application path that takes a presentation slide live. The host Show page and macros both call it, so a take
/// from a macro and a take from the operator do the same thing (host callers: <c>ShowViewModel.TakeSlideLiveAsync</c> and
/// <c>ShowContentBrowseService.TakeSlideLiveAsync</c>, C803).
/// </summary>
public interface IPresentationTakeService
{
    /// <summary>
    /// Takes a slide live.
    /// Ensures: resolves the destination with <c>PresentationDestinationResolver</c> (I153); a rejected destination dispatches nothing.
    /// Ensures: the layer is chosen in this order: the explicit <see cref="SlideTakeRequest.TargetLayer"/>; then the <c>DestinationLayerId</c>
    /// stored on the catalog reference of the presentation (the row of <see cref="SlideTakeRequest.PlaylistId"/>, else the first library reference);
    /// then the live slide-destination override set by <c>SetSlideDestinationAction</c>; then the default slide layer. A stored id that is empty or
    /// white space counts as none. A stored id that is not a layer id is Rejected and never falls through to the override. The override is read once,
    /// from <see cref="ISlideDestinationOverride.Current"/>, when the take starts. The manifest <c>destinationLayerId</c> is not read here; with no
    /// target layer, the pipeline still applies it (<c>SlideTakeBatchRequest.TargetLayer</c>).
    /// Ensures: dispatches one <c>SlideTakeBatchRequest</c> with the request source and correlation id; a Stage only destination
    /// moves the stage cursor only (I17).
    /// Ensures: starts the slide's go-to-next timer through <c>IShowTimerService</c> (I166) only after a successful receipt; a new
    /// take on the same layer through this port cancels the previous go-to-next timer this port started on that layer, unless another
    /// timer has replaced it since (operator-visible since B6: an operator take on a layer stops the previous slide's go-to-next timer).
    /// The swap, the cancel, and the start are one critical section.
    /// Ensures: on a successful take with <c>RunSlideActions</c> (audience or Stage only; the actions are separate commands, not the take, I17),
    /// runs the slide actions after the take in the same async flow,
    /// so the ambient macro run context (<c>MacroRunContext.Ambient</c>) reaches any macro they start (I126).
    /// Ensures: runs the slide actions through <c>ISlideActionExecutionService.ExecuteForSlideWithDispatches(slide, source, correlationId)</c> with the
    /// request source and correlation id, so their dispatches carry the run's ids (I162); an Operator take outside a macro run uses a
    /// <c>SlideAction</c> source with the slide id and no correlation id, as the host did. Inside a macro run, awaits the runs and the dispatches they
    /// start and returns them in <see cref="SlideTakeResult.SlideActionRuns"/> and <see cref="SlideTakeResult.SlideActionReceipts"/>. Outside a macro run
    /// (the operator), awaits neither, so the operator take keeps its timing.
    /// Ensures: a cancel after the slide is live does not throw: the result is a success with the runs and receipts that had ended.
    /// A cancel before the take dispatches throws <see cref="OperationCanceledException"/> and nothing is live.
    /// Ensures: never changes operator selection or documents (I14).
    /// </summary>
    Task<SlideTakeResult> TakeSlideAsync(SlideTakeRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a macro presentation and slide reference to a concrete slide, then takes it with <see cref="TakeSlideAsync"/>.
    /// Ensures: <see cref="PresentationRef.Live"/> uses the presentation whose slide is live on that layer (stage cursor when Stage only),
    /// else NotLive; with <see cref="PresentationRef.ByPath"/>, a relative step starts from the first layer in layer stack order that shows it, else NotLive.
    /// Ensures: <see cref="SlideRef.Relative"/> and <see cref="SlideRef.ByPosition"/> use the ENABLED slides of the active arrangement;
    /// Relative stops at the ends (no wrap): Next on the last slide returns SlideNotFound and dispatches nothing; a live slide
    /// not in the arrangement returns NotInArrangement. A disabled slide named by id or group returns SlideDisabled.
    /// Every error dispatches nothing.
    /// Ensures: the take uses the document's source path as the canonical path and the instance key of the arrangement position that resolved
    /// (null for a slide of the document that is not in the arrangement). The stored destination comes from the first library reference (no playlist).
    /// Ensures: resolution reads the current document from the session cache, not the live payload, so a slide edited since
    /// the last take is taken as edited (a new take, not a change of the frozen live payload, I10).
    /// </summary>
    Task<SlideTakeResult> TakeReferenceAsync(
        PresentationRef presentation,
        SlideRef slide,
        LayerId? targetLayer,
        LiveCommandSource source,
        string? correlationId,
        bool runSlideActions,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The Application slide take, ported from the host (<c>ShowViewModel.TakeSlideLiveAsync</c> and <c>TakePreparedSlideAsync</c>):
/// document from the session cache, cue preparation, destination resolve, one take batch, go-to-next timer, slide actions.
/// One instance per process (singleton), so the go-to-next timer of each layer is shared by every caller.
/// </summary>
public sealed class PresentationTakeService(
    IShowSessionCache sessionCache,
    ICuePreparationService cuePreparation,
    ICueDispatcher dispatcher,
    IShowTimerService timers,
    ISlideActionExecutionService slideActions,
    ILiveSessionQueryService liveSession,
    ISlideDestinationOverride destinationOverride,
    ICatalogService catalog) : IPresentationTakeService
{
    private const string StageOnlyTimerKey = PresentationDestinationResolver.StageOnlyLayerId;

    private readonly IShowSessionCache _sessionCache = sessionCache ?? throw new ArgumentNullException(nameof(sessionCache));
    private readonly ICuePreparationService _cuePreparation = cuePreparation ?? throw new ArgumentNullException(nameof(cuePreparation));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    private readonly IShowTimerService _timers = timers ?? throw new ArgumentNullException(nameof(timers));
    private readonly ISlideActionExecutionService _slideActions = slideActions ?? throw new ArgumentNullException(nameof(slideActions));
    private readonly ILiveSessionQueryService _liveSession = liveSession ?? throw new ArgumentNullException(nameof(liveSession));
    private readonly ISlideDestinationOverride _destinationOverride = destinationOverride ?? throw new ArgumentNullException(nameof(destinationOverride));
    private readonly ICatalogService _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly Lock _gate = new();

    // The go-to-next timer that the last take on each layer started (key: layer id, or the stage-only id). Guarded by _gate.
    private readonly Dictionary<string, string> _goToNextTimers = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task<SlideTakeResult> TakeSlideAsync(SlideTakeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        LayerId? overrideLayer = _destinationOverride.Current;
        DocumentLoad loaded = LoadDocument(request.PresentationPath);
        if (loaded.Document is not { } document)
            return Failed(request, SlideTakeError.PresentationNotFound, $"The presentation '{request.PresentationPath}' could not be opened. {loaded.Error}");

        SlideDestination destination = ResolveDestination(request, document, overrideLayer);
        if (destination.Kind == SlideDestinationKind.Rejected)
            return Failed(request, SlideTakeError.Rejected, $"Take rejected. {destination.Reason}");

        PreparedSlideCue? cue = await PrepareAsync(request, document, cancellationToken).ConfigureAwait(false);
        if (cue is null)
            return Failed(request, SlideTakeError.PreparationFailed, $"The slide '{request.SlideId}' could not be prepared.");

        var take = new TakeState(request, destination, cue.Slide ?? FindSlide(document, request.SlideId), request.CorrelationId ?? Guid.NewGuid().ToString("N"));
        DispatchReceipt receipt = await DispatchAsync(take, cue, cancellationToken).ConfigureAwait(false);
        if (!receipt.Succeeded)
            return Failed(request, SlideTakeError.Rejected, $"Take rejected. {receipt.Error}") with { Receipt = receipt };

        RestartGoToNextTimer(take);
        SlideTakeResult taken = new(SlideTakeError.None, null, receipt, request.PresentationPath, request.SlideId, cue.InstanceKey ?? request.InstanceKey, [], []);
        return await RunSlideActionsAsync(take, taken, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SlideTakeResult> TakeReferenceAsync(
        PresentationRef presentation,
        SlideRef slide,
        LayerId? targetLayer,
        LiveCommandSource source,
        string? correlationId,
        bool runSlideActions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        SlideTarget target = new SlideReferenceResolver(LoadDocument, _liveSession.Current).Resolve(presentation, slide);
        if (target.Error != SlideTakeError.None)
            return new SlideTakeResult(target.Error, target.Message, PresentationPath: target.PresentationPath);

        var request = new SlideTakeRequest(target.PresentationPath!, target.SlideId!, target.InstanceKey, targetLayer, source, correlationId, runSlideActions);
        return await TakeSlideAsync(request, cancellationToken).ConfigureAwait(false);
    }

    // The session cache first, then a load through it, as the host does. Never the live payload (I10).
    private DocumentLoad LoadDocument(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new DocumentLoad(null, "The path is empty.");

        try
        {
            PresentationDocument? document = _sessionCache.TryGet(path) ?? _sessionCache.GetOrLoad(path);
            return new DocumentLoad(document, document is null ? "It is not in the content root, or its files are missing or unreadable." : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return new DocumentLoad(null, ex.Message);
        }
    }

    // I153 order: the explicit target, the stored destination of the catalog reference, the live override (I169), the default slide layer.
    // A stored id that is rejected never falls through to the override.
    private SlideDestination ResolveDestination(SlideTakeRequest request, PresentationDocument document, LayerId? overrideLayer)
    {
        string? stored = request.TargetLayer is null ? FindReference(request, document)?.DestinationLayerId : null;
        string? chosen = request.TargetLayer?.Value
            ?? (string.IsNullOrWhiteSpace(stored) ? overrideLayer?.Value : stored);
        return PresentationDestinationResolver.Resolve(chosen, _liveSession.Current.LayerStack);
    }

    // The row of the named playlist when there is one, else the first library reference in catalog order (the host's fallback with no selection).
    private PresentationRefDto? FindReference(SlideTakeRequest request, PresentationDocument document)
    {
        if (_catalog.Catalog is not { } catalog)
            return null;

        PresentationRefDto? row = request.PlaylistId is null
            ? null
            : catalog.Playlists.FirstOrDefault(playlist => SameId(playlist.Id, request.PlaylistId))?.Items
                .FirstOrDefault(item => RefersTo(item, request.PresentationPath, document));
        return row ?? catalog.Libraries
            .SelectMany(library => library.Presentations)
            .FirstOrDefault(item => RefersTo(item, request.PresentationPath, document));
    }

    // A catalog path is content-relative; the request path may be the document's absolute source path.
    private bool RefersTo(PresentationRefDto item, string path, PresentationDocument document) =>
        SlideReferenceResolver.SamePath(item.Path, path)
        || SlideReferenceResolver.SamePath(item.Path, document.SourcePath)
        || SlideReferenceResolver.PathEndsWith(document.SourcePath, item.Path)
        || (!string.IsNullOrWhiteSpace(item.Path) && ReferenceEquals(_sessionCache.TryGet(item.Path), document));

    private async Task<PreparedSlideCue?> PrepareAsync(SlideTakeRequest request, PresentationDocument document, CancellationToken cancellationToken) =>
        _cuePreparation.GetPreparedSlideCue(request.PresentationPath, request.SlideId, request.InstanceKey)
        ?? await _cuePreparation.PrepareSlideCueAsync(request.PresentationPath, request.SlideId, request.InstanceKey, document, cancellationToken).ConfigureAwait(false);

    // A Stage only take moves the stage cursor and nothing else: no audience layer, no clear release, no companion command (I17).
    private Task<DispatchReceipt> DispatchAsync(TakeState take, PreparedSlideCue cue, CancellationToken cancellationToken)
    {
        bool stageOnly = take.StageOnly;
        return _dispatcher.DispatchSlideTakeBatchAsync(
            new SlideTakeBatchRequest
            {
                PreparedSlideCue = stageOnly ? cue : cue with { LayerKind = PresentationDestinationResolver.PayloadRole(take.Destination) },
                StageOnly = stageOnly,
                ReleaseClearOverride = !stageOnly,
                TargetLayer = take.Destination.IsExplicit ? take.Destination.Layer : null,
                CompanionCommands = stageOnly ? [] : _slideActions.ExpandCommandsForSlide(take.Slide),
                CorrelationId = take.CorrelationId,
                Source = take.Request.Source,
            },
            cancellationToken);
    }

    // Starts the slide's go-to-next timer after the take, and cancels the one that the previous take on the same layer started (I166).
    // The cancel clears the current timer the way the stopTimer slide action does (a Stopped snapshot). A timer that another source has
    // since made current is not touched. One critical section, so two takes on a layer cannot interleave the swap and the timer calls.
    // The timer service publishes its snapshot inside this lock; its subscribers must not take a slide through this port synchronously.
    private void RestartGoToNextTimer(TakeState take)
    {
        string key = take.StageOnly ? StageOnlyTimerKey : take.Destination.Layer!.Value.Value;
        string? next = string.IsNullOrWhiteSpace(take.Slide?.GoToNextTimerId) ? null : take.Slide.GoToNextTimerId;
        lock (_gate)
        {
            _ = _goToNextTimers.Remove(key, out string? previous);
            if (next is not null)
                _goToNextTimers[key] = next;

            if (previous is not null && !SameId(previous, next) && SameId(_timers.CurrentTimerId, previous))
                _timers.ActivateTimer(null);

            if (next is not null)
                _timers.ActivateTimer(next);
        }
    }

    // Slide actions run on every take, Stage only included (B6 checker decision; they are separate commands, not the take, I17).
    // They run in this async flow, so the ambient macro run context reaches the runs they start (I126). Only inside a macro run are
    // the runs and dispatches awaited.
    private async Task<SlideTakeResult> RunSlideActionsAsync(TakeState take, SlideTakeResult taken, CancellationToken cancellationToken)
    {
        if (!take.Request.RunSlideActions)
            return taken;

        (LiveCommandSource source, string? correlationId) = SlideActionIds(take);
        SlideActionExecution started = _slideActions.ExecuteForSlideWithDispatches(take.Slide, source, correlationId);
        if (MacroRunContext.Ambient is null)
            return taken;

        // A faulted dispatch is reported below as a failed receipt, and a cancel keeps what had ended; neither throws once the slide is live.
        Task all = Task.WhenAll(started.Dispatches.Cast<Task>().Concat(started.Runs.Select(run => run.Completion)));
        _ = all.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        try
        {
            await all.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException || all.IsFaulted)
        {
            // Reported per dispatch and per run by WithSlideActions.
        }

        return WithSlideActions(taken, started, cancellationToken.IsCancellationRequested && !all.IsCompleted);
    }

    // An operator take outside a macro run keeps the slide-action ids it always had: a SlideAction source named by the slide, no
    // correlation id. Inside a macro run, or for any other source, the actions carry the take's source and correlation id (I162).
    private static (LiveCommandSource Source, string? CorrelationId) SlideActionIds(TakeState take) =>
        MacroRunContext.Ambient is null && take.Request.Source.Kind == LiveCommandSourceKind.Operator
            ? (new LiveCommandSource { Kind = LiveCommandSourceKind.SlideAction, Id = take.Slide?.Id ?? take.Request.SlideId }, null)
            : (take.Request.Source, take.CorrelationId);

    private static SlideTakeResult WithSlideActions(SlideTakeResult taken, SlideActionExecution started, bool cancelled)
    {
        List<MacroRunResult> runs = [.. started.Runs.Where(run => run.Completion.IsCompletedSuccessfully).Select(run => run.Completion.Result)];
        List<DispatchReceipt> receipts = [.. started.Dispatches.Where(task => task.IsCompleted).Select(ReceiptOf)];
        string? message = cancelled ? "The slide is live; the wait for its slide actions was cancelled." : FailureOf(started, receipts);
        return taken with { Message = message, SlideActionRuns = runs, SlideActionReceipts = receipts };
    }

    // A run that faulted has no result to list, so the message names it.
    private static string? FailureOf(SlideActionExecution started, List<DispatchReceipt> receipts)
    {
        if (receipts.FirstOrDefault(receipt => !receipt.Succeeded) is { } failed)
            return $"A slide action dispatch failed: {failed.Error}";

        return started.Runs.FirstOrDefault(run => run.Completion.IsFaulted || run.Completion.IsCanceled) is { } broken
            ? $"A slide action macro run did not finish: {broken.Completion.Exception?.GetBaseException().Message ?? "cancelled"}"
            : null;
    }

    private static DispatchReceipt ReceiptOf(Task<DispatchReceipt> task) =>
        task.IsCompletedSuccessfully
            ? task.Result
            : new DispatchReceipt { Succeeded = false, Error = task.Exception?.GetBaseException().Message ?? "The dispatch was cancelled." };

    private static PresentationSlide? FindSlide(PresentationDocument document, string slideId) =>
        document.Project?.Slides.FirstOrDefault(slide => SameId(slide.Id, slideId));

    private static SlideTakeResult Failed(SlideTakeRequest request, SlideTakeError error, string message) =>
        new(error, message, PresentationPath: request.PresentationPath, SlideId: request.SlideId, InstanceKey: request.InstanceKey);

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>One take in progress.</summary>
    private sealed record TakeState(SlideTakeRequest Request, SlideDestination Destination, PresentationSlide? Slide, string CorrelationId)
    {
        public bool StageOnly => Destination.Kind == SlideDestinationKind.StageOnly;
    }
}
