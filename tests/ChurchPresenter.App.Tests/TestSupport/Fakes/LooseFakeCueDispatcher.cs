using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Media;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written loose test double for <see cref="ICueDispatcher"/>. <see cref="FakeCueDispatcher"/> answers every call with
/// success; this double answers like a loose mock instead. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class LooseFakeCueDispatcher : ICueDispatcher
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<LiveCommand, CancellationToken, Task<DispatchReceipt>>? DispatchAsyncHandler { get; set; }

    public List<(LiveCommand Command, CancellationToken CancellationToken)> DispatchAsyncCalls { get; } = [];

    public Task<DispatchReceipt> DispatchAsync(LiveCommand command, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DispatchAsync));
            DispatchAsyncCalls.Add((command, cancellationToken));
        }

        return DispatchAsyncHandler is { } handler ? handler(command, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<PreparedSlideCue, LiveCommandSource?, CancellationToken, Task<DispatchReceipt>>? DispatchSlideCueAsyncHandler { get; set; }

    public List<(PreparedSlideCue Cue, LiveCommandSource? Source, CancellationToken CancellationToken)> DispatchSlideCueAsyncCalls { get; } = [];

    public Task<DispatchReceipt> DispatchSlideCueAsync(PreparedSlideCue cue, LiveCommandSource? source = null, LayerId? targetLayer = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DispatchSlideCueAsync));
            DispatchSlideCueAsyncCalls.Add((cue, source, cancellationToken));
        }

        return DispatchSlideCueAsyncHandler is { } handler ? handler(cue, source, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<PreparedMediaCue, LayerId?, LiveCommandSource?, CancellationToken, Task<DispatchReceipt>>? DispatchMediaCueAsyncHandler { get; set; }

    public List<(PreparedMediaCue Cue, LayerId? Target, LiveCommandSource? Source, CancellationToken CancellationToken)> DispatchMediaCueAsyncCalls { get; } = [];

    public Task<DispatchReceipt> DispatchMediaCueAsync(PreparedMediaCue cue, LayerId? target = null, LiveCommandSource? source = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DispatchMediaCueAsync));
            DispatchMediaCueAsyncCalls.Add((cue, target, source, cancellationToken));
        }

        return DispatchMediaCueAsyncHandler is { } handler ? handler(cue, target, source, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<string, LayerId?, LiveCommandSource?, CancellationToken, Task<DispatchReceipt>>? DispatchLiveInputCueAsyncHandler { get; set; }

    public List<(string InputId, LayerId? Target, LiveCommandSource? Source, CancellationToken CancellationToken)> DispatchLiveInputCueAsyncCalls { get; } = [];

    public Task<DispatchReceipt> DispatchLiveInputCueAsync(string inputId, LayerId? targetLayer = null, LiveCommandSource? source = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DispatchLiveInputCueAsync));
            DispatchLiveInputCueAsyncCalls.Add((inputId, targetLayer, source, cancellationToken));
        }

        return DispatchLiveInputCueAsyncHandler is { } handler ? handler(inputId, targetLayer, source, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<IEnumerable<LayerId>, CancellationToken, Task<DispatchReceipt>>? ClearLayersAsyncHandler { get; set; }

    public List<(IEnumerable<LayerId> Layers, CancellationToken CancellationToken)> ClearLayersAsyncCalls { get; } = [];

    public Task<DispatchReceipt> ClearLayersAsync(IEnumerable<LayerId> layers, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ClearLayersAsync));
            ClearLayersAsyncCalls.Add((layers, cancellationToken));
        }

        return ClearLayersAsyncHandler is { } handler ? handler(layers, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<string, CancellationToken, Task<DispatchReceipt>>? ClearGroupAsyncHandler { get; set; }

    public List<(string ClearGroupId, CancellationToken CancellationToken)> ClearGroupAsyncCalls { get; } = [];

    public Task<DispatchReceipt> ClearGroupAsync(string clearGroupId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ClearGroupAsync));
            ClearGroupAsyncCalls.Add((clearGroupId, cancellationToken));
        }

        return ClearGroupAsyncHandler is { } handler ? handler(clearGroupId, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<IEnumerable<LayerId>, CancellationToken, Task<DispatchReceipt>>? ReleaseClearedLayersAsyncHandler { get; set; }

    public List<(IEnumerable<LayerId> Layers, CancellationToken CancellationToken)> ReleaseClearedLayersAsyncCalls { get; } = [];

    public Task<DispatchReceipt> ReleaseClearedLayersAsync(IEnumerable<LayerId> layers, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ReleaseClearedLayersAsync));
            ReleaseClearedLayersAsyncCalls.Add((layers, cancellationToken));
        }

        return ReleaseClearedLayersAsyncHandler is { } handler ? handler(layers, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<string, CancellationToken, Task<DispatchReceipt>>? SetLookAsyncHandler { get; set; }

    public List<(string LookId, CancellationToken CancellationToken)> SetLookAsyncCalls { get; } = [];

    public Task<DispatchReceipt> SetLookAsync(string lookId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetLookAsync));
            SetLookAsyncCalls.Add((lookId, cancellationToken));
        }

        return SetLookAsyncHandler is { } handler ? handler(lookId, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<OverlayContentState, CancellationToken, Task<DispatchReceipt>>? SetOverlayAsyncHandler { get; set; }

    public List<(OverlayContentState Overlay, CancellationToken CancellationToken)> SetOverlayAsyncCalls { get; } = [];

    public Task<DispatchReceipt> SetOverlayAsync(OverlayContentState overlay, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetOverlayAsync));
            SetOverlayAsyncCalls.Add((overlay, cancellationToken));
        }

        return SetOverlayAsyncHandler is { } handler ? handler(overlay, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<TimerSnapshot, CancellationToken, Task<DispatchReceipt>>? SetTimerAsyncHandler { get; set; }

    public List<(TimerSnapshot Timer, CancellationToken CancellationToken)> SetTimerAsyncCalls { get; } = [];

    public Task<DispatchReceipt> SetTimerAsync(TimerSnapshot timer, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetTimerAsync));
            SetTimerAsyncCalls.Add((timer, cancellationToken));
        }

        return SetTimerAsyncHandler is { } handler ? handler(timer, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<LayerId?, int, CancellationToken, Task<DispatchReceipt>>? NextBuildAsyncHandler { get; set; }

    public List<(LayerId? Layer, int Delta, CancellationToken CancellationToken)> NextBuildAsyncCalls { get; } = [];

    public Task<DispatchReceipt> NextBuildAsync(LayerId? layerKind = null, int delta = 1, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(NextBuildAsync));
            NextBuildAsyncCalls.Add((layerKind, delta, cancellationToken));
        }

        return NextBuildAsyncHandler is { } handler ? handler(layerKind, delta, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<CaptureSessionState, CancellationToken, Task<DispatchReceipt>>? SetCaptureSessionAsyncHandler { get; set; }

    public List<(CaptureSessionState CaptureSession, CancellationToken CancellationToken)> SetCaptureSessionAsyncCalls { get; } = [];

    public Task<DispatchReceipt> SetCaptureSessionAsync(CaptureSessionState captureSession, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetCaptureSessionAsync));
            SetCaptureSessionAsyncCalls.Add((captureSession, cancellationToken));
        }

        return SetCaptureSessionAsyncHandler is { } handler ? handler(captureSession, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<string, string, StageAudienceCommandMode, CancellationToken, Task<DispatchReceipt>>? SetStageLayoutAsyncHandler { get; set; }

    public List<(string ScreenId, string StageLayoutId, StageAudienceCommandMode DeliveryMode, CancellationToken CancellationToken)> SetStageLayoutAsyncCalls { get; } = [];

    public Task<DispatchReceipt> SetStageLayoutAsync(string screenId, string stageLayoutId, StageAudienceCommandMode deliveryMode = (ChurchPresenter.Backend.Stage.StageAudienceCommandMode)1, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetStageLayoutAsync));
            SetStageLayoutAsyncCalls.Add((screenId, stageLayoutId, deliveryMode, cancellationToken));
        }

        return SetStageLayoutAsyncHandler is { } handler ? handler(screenId, stageLayoutId, deliveryMode, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<LiveMacroDefinition, LiveCommandSource?, CancellationToken, Task<DispatchReceipt>>? ExecuteMacroAsyncHandler { get; set; }

    public List<(LiveMacroDefinition Macro, LiveCommandSource? Source, CancellationToken CancellationToken)> ExecuteMacroAsyncCalls { get; } = [];

    public Task<DispatchReceipt> ExecuteMacroAsync(LiveMacroDefinition macro, LiveCommandSource? source = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ExecuteMacroAsync));
            ExecuteMacroAsyncCalls.Add((macro, source, cancellationToken));
        }

        return ExecuteMacroAsyncHandler is { } handler ? handler(macro, source, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<CancellationToken, Task<DispatchReceipt>>? EndLiveAsyncHandler { get; set; }

    public List<CancellationToken> EndLiveAsyncCalls { get; } = [];

    public Task<DispatchReceipt> EndLiveAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(EndLiveAsync));
            EndLiveAsyncCalls.Add(cancellationToken);
        }

        return EndLiveAsyncHandler is { } handler ? handler(cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<CancellationToken, Task<DispatchReceipt>>? InvalidateTransitionDefaultsAsyncHandler { get; set; }

    public List<CancellationToken> InvalidateTransitionDefaultsAsyncCalls { get; } = [];

    public Task<DispatchReceipt> InvalidateTransitionDefaultsAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(InvalidateTransitionDefaultsAsync));
            InvalidateTransitionDefaultsAsyncCalls.Add(cancellationToken);
        }

        return InvalidateTransitionDefaultsAsyncHandler is { } handler ? handler(cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    public Func<SlideTakeBatchRequest, CancellationToken, Task<DispatchReceipt>>? DispatchSlideTakeBatchAsyncHandler { get; set; }

    public List<(SlideTakeBatchRequest Request, CancellationToken CancellationToken)> DispatchSlideTakeBatchAsyncCalls { get; } = [];

    public Task<DispatchReceipt> DispatchSlideTakeBatchAsync(SlideTakeBatchRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DispatchSlideTakeBatchAsync));
            DispatchSlideTakeBatchAsyncCalls.Add((request, cancellationToken));
        }

        return DispatchSlideTakeBatchAsyncHandler is { } handler ? handler(request, cancellationToken) : Task.FromResult<DispatchReceipt>(default!);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            DispatchAsyncCalls.Clear();
            DispatchSlideCueAsyncCalls.Clear();
            DispatchMediaCueAsyncCalls.Clear();
            DispatchLiveInputCueAsyncCalls.Clear();
            ClearLayersAsyncCalls.Clear();
            ClearGroupAsyncCalls.Clear();
            ReleaseClearedLayersAsyncCalls.Clear();
            SetLookAsyncCalls.Clear();
            SetOverlayAsyncCalls.Clear();
            SetTimerAsyncCalls.Clear();
            NextBuildAsyncCalls.Clear();
            SetCaptureSessionAsyncCalls.Clear();
            SetStageLayoutAsyncCalls.Clear();
            ExecuteMacroAsyncCalls.Clear();
            EndLiveAsyncCalls.Clear();
            InvalidateTransitionDefaultsAsyncCalls.Clear();
            DispatchSlideTakeBatchAsyncCalls.Clear();
        }
    }
}
