using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Media;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Pipeline-backed implementation of <see cref="ICueDispatcher"/>.
/// </summary>
public sealed class CueDispatcher(CuePipelineRuntime runtime) : ICueDispatcher
{
    private readonly CuePipelineRuntime _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));

    /// <inheritdoc />
    public Task<DispatchReceipt> DispatchAsync(LiveCommand command, CancellationToken cancellationToken = default) =>
        _runtime.DispatchAsync(command, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> DispatchSlideCueAsync(
        PreparedSlideCue cue,
        LiveCommandSource? source = null,
        LayerId? targetLayer = null,
        CancellationToken cancellationToken = default) =>
        _runtime.DispatchSlideCueAsync(cue, source, targetLayer, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> DispatchMediaCueAsync(
        PreparedMediaCue cue,
        LayerId? targetLayer = null,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default) =>
        _runtime.DispatchMediaCueAsync(cue, targetLayer, source, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> DispatchLiveInputCueAsync(
        string inputId,
        LayerId? targetLayer = null,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default) =>
        _runtime.DispatchLiveInputCueAsync(inputId, targetLayer, source, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> ClearLayersAsync(IEnumerable<LayerId> layers, CancellationToken cancellationToken = default) =>
        _runtime.ClearLayersAsync(layers, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> ClearGroupAsync(string clearGroupId, CancellationToken cancellationToken = default) =>
        _runtime.ClearGroupAsync(clearGroupId, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> ReleaseClearedLayersAsync(IEnumerable<LayerId> layers, CancellationToken cancellationToken = default) =>
        _runtime.ReleaseClearedLayersAsync(layers, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> SetLookAsync(string lookId, CancellationToken cancellationToken = default) =>
        _runtime.SetLookAsync(lookId, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> SetOverlayAsync(OverlayContentState overlay, CancellationToken cancellationToken = default) =>
        _runtime.SetOverlayAsync(overlay, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> SetTimerAsync(TimerSnapshot timer, CancellationToken cancellationToken = default) =>
        _runtime.SetTimerAsync(timer, cancellationToken);

    public Task<DispatchReceipt> NextBuildAsync(
        LayerId? layer = null,
        int delta = 1,
        CancellationToken cancellationToken = default) =>
        _runtime.NextBuildAsync(layer, delta, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> SetCaptureSessionAsync(CaptureSessionState captureSession, CancellationToken cancellationToken = default) =>
        _runtime.SetCaptureSessionAsync(captureSession, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> SetStageLayoutAsync(
        string screenId,
        string stageLayoutId,
        StageAudienceCommandMode deliveryMode = StageAudienceCommandMode.StageAndAudience,
        CancellationToken cancellationToken = default) =>
        _runtime.SetStageLayoutAsync(screenId, stageLayoutId, deliveryMode, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> ExecuteMacroAsync(LiveMacroDefinition macro, LiveCommandSource? source = null, CancellationToken cancellationToken = default) =>
        _runtime.ExecuteMacroAsync(macro, source, cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> EndLiveAsync(CancellationToken cancellationToken = default) =>
        _runtime.EndLiveAsync(cancellationToken);

    /// <inheritdoc />
    public Task<DispatchReceipt> InvalidateTransitionDefaultsAsync(CancellationToken cancellationToken = default) =>
        _runtime.InvalidateTransitionDefaultsAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<DispatchReceipt> DispatchSlideTakeBatchAsync(
        SlideTakeBatchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A Stage only take moves the stage cursor and writes no audience layer (I17). It releases no clear and runs no companion.
        if (request.StageOnly)
            return await _runtime.DispatchStageOnlySlideCueAsync(request.PreparedSlideCue, request.Source, cancellationToken).ConfigureAwait(false);

        // A take that resolves its layer releases that layer's clear override in the same gate section (I153, I28), so the release
        // is implied by a successful take. A rejected take keeps the clearing frame and never un-clears a layer. Hosts that ask for
        // ReleaseClearOverride get the same result, and the flag has no separate step.
        DispatchReceipt receipt = await _runtime
            .DispatchSlideCueAsync(request.PreparedSlideCue, request.Source, request.TargetLayer, cancellationToken)
            .ConfigureAwait(false);

        // A rejected take (I153, I155) runs no companion command.
        if (!receipt.Succeeded)
            return receipt;

        foreach (LiveCommand command in request.CompanionCommands)
            await _runtime.DispatchAsync(command, cancellationToken).ConfigureAwait(false);

        return receipt;
    }
}
