using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros.Handlers;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros.Handlers;

/// <summary>Contract tests for the Phase 2 handlers (C802): stamping, reference failures, port failures, cancellation. Ports are test doubles; the handlers are real.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroPhase2HandlerTests
{
    private readonly ConfigurableReferenceCatalog _catalog = new();
    private readonly FakeMacroMediaSource _media = new();
    private readonly FakeSlideDestinationOverride _destination = new();
    private readonly FakePresentationTakeService _slides = new();
    private readonly FakePlaylistItemTakeService _playlists = new();
    private readonly MacroVariableStore _variables = new();
    private readonly LooseFakeCueDispatcher _dispatcher = new()
    {
        DispatchMediaCueAsyncHandler = (_, _, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = true }),
        DispatchLiveInputCueAsyncHandler = (_, _, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = true }),
        ReleaseClearedLayersAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = true }),
    };

    private static Task<MacroStepResult> Run(IMacroEffectHandler handler, MacroAction action, MacroRunContext? context = null) =>
        handler.ExecuteAsync(action, context ?? HandlerRun.Context(), new NullRunScope());

    private static CancellationToken Cancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        return source.Token;
    }

    // ---- nextBuild (command)

    [TestMethod]
    public void NextBuild_stamps_source_and_correlation_and_uses_the_catalog_role()
    {
        MacroRunContext context = HandlerRun.Context();
        MacroStepResult result = new NextBuildMacroHandler(_catalog).Build(new NextBuildAction(null, -1) { Id = "a1" }, context, out LiveCommand? command);

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.AreEqual(LiveCommandKind.NextBuild, command!.Kind);
        Assert.AreEqual(-1, command.Delta);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Slide), command.Target.Layer);
        Assert.AreEqual(ChurchPresenter.Backend.Rendering.OutputLayerKind.Slide, command.Target.Role);
        Assert.AreEqual("corr-1", command.CorrelationId);
        Assert.AreEqual(LiveCommandSourceKind.Macro, command.Source.Kind);
    }

    [TestMethod]
    public void NextBuild_fails_on_unknown_and_disabled_layers_and_blank_shape()
    {
        _catalog.Missing.Add("custom-gone");
        _catalog.DisabledLayers.Add("custom-off");
        var handler = new NextBuildMacroHandler(_catalog);

        MacroStepResult unknown = handler.Build(new NextBuildAction("custom-gone") { Id = "a1" }, HandlerRun.Context(), out LiveCommand? none1);
        MacroStepResult disabled = handler.Build(new NextBuildAction("custom-off") { Id = "a2" }, HandlerRun.Context(), out LiveCommand? none2);

        Assert.AreEqual(MacroStepError.UnknownReference, unknown.Error);
        Assert.AreEqual(MacroStepError.DisabledReference, disabled.Error);
        Assert.IsNull(none1);
        Assert.IsNull(none2);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new NextBuildAction(" ")).Error);
    }

    // ---- releaseClear

    [TestMethod]
    public async Task ReleaseClear_releases_the_layers_and_fails_on_unknown_without_dispatching()
    {
        var handler = new ReleaseClearMacroHandler(_catalog, _dispatcher);
        _catalog.Missing.Add("custom-gone");

        MacroStepResult ok = await Run(handler, new ReleaseClearAction(["slide", "SLIDE", "media"]) { Id = "a1" });
        MacroStepResult unknown = await Run(handler, new ReleaseClearAction(["custom-gone"]) { Id = "a2" });

        Assert.AreEqual(MacroStepOutcome.Succeeded, ok.Outcome);
        Assert.HasCount(1, _dispatcher.ReleaseClearedLayersAsyncCalls);
        Assert.HasCount(2, _dispatcher.ReleaseClearedLayersAsyncCalls[0].Layers.ToList());
        Assert.AreEqual(MacroStepError.UnknownReference, unknown.Error);
    }

    [TestMethod]
    public async Task ReleaseClear_maps_a_failed_receipt_and_an_exception_to_DispatchFailed()
    {
        var handler = new ReleaseClearMacroHandler(_catalog, _dispatcher);
        _dispatcher.ReleaseClearedLayersAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "nope" });
        MacroStepResult failed = await Run(handler, new ReleaseClearAction(["slide"]) { Id = "a1" });

        _dispatcher.ReleaseClearedLayersAsyncHandler = (_, _) => throw new InvalidOperationException("boom");
        MacroStepResult thrown = await Run(handler, new ReleaseClearAction(["slide"]) { Id = "a2" });

        Assert.AreEqual(MacroStepError.DispatchFailed, failed.Error);
        Assert.AreEqual("nope", failed.Detail);
        Assert.AreEqual(MacroStepError.DispatchFailed, thrown.Error);
        Assert.AreEqual("boom", thrown.Detail);
    }

    [TestMethod]
    public async Task ReleaseClear_returns_Cancelled_for_a_cancelled_token_and_dispatches_nothing()
    {
        MacroStepResult result = await Run(new ReleaseClearMacroHandler(_catalog, _dispatcher), new ReleaseClearAction(["slide"]) { Id = "a1" }, HandlerRun.Context(Cancelled()));

        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Outcome);
        Assert.AreEqual(MacroStepError.Cancelled, result.Error);
        Assert.IsEmpty(_dispatcher.ReleaseClearedLayersAsyncCalls);
    }

    // ---- setVariable

    [TestMethod]
    public async Task SetVariable_applies_the_operation_and_rejects_a_blank_name()
    {
        var handler = new SetVariableMacroHandler(_variables);

        MacroStepResult set = await Run(handler, new SetVariableAction("who", MacroVariableOperation.Set, MacroValue.Of("Jo")) { Id = "a1" });
        MacroStepResult add = await Run(handler, new SetVariableAction("n", MacroVariableOperation.Add, MacroValue.Of(2)) { Id = "a2" });
        MacroStepResult blank = await Run(handler, new SetVariableAction(" ", MacroVariableOperation.Clear) { Id = "a3" });

        Assert.AreEqual(MacroStepOutcome.Succeeded, set.Outcome);
        Assert.AreEqual("Jo", _variables.Get("who").Text);
        Assert.AreEqual(2, _variables.Get("n").Number);
        Assert.AreEqual(MacroStepError.InvalidParameter, blank.Error);
    }

    [TestMethod]
    public async Task SetVariable_honours_cancellation()
    {
        MacroStepResult result = await Run(new SetVariableMacroHandler(_variables), new SetVariableAction("x", MacroVariableOperation.Toggle) { Id = "a1" }, HandlerRun.Context(Cancelled()));

        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Outcome);
        Assert.AreEqual(MacroValue.None, _variables.Get("x"));
    }

    // ---- setSlideDestination

    [TestMethod]
    public async Task SetSlideDestination_sets_the_override_and_fails_on_unknown_and_disabled_layers()
    {
        var handler = new SetSlideDestinationMacroHandler(_catalog, _destination);
        _catalog.Missing.Add("custom-gone");
        _catalog.DisabledLayers.Add("custom-off");

        MacroStepResult unknown = await Run(handler, new SetSlideDestinationAction("custom-gone") { Id = "a1" });
        MacroStepResult disabled = await Run(handler, new SetSlideDestinationAction("custom-off") { Id = "a2" });
        Assert.IsNull(_destination.Current, "a failed step leaves the override as it was");

        MacroStepResult ok = await Run(handler, new SetSlideDestinationAction("announcements") { Id = "a3" });

        Assert.AreEqual(MacroStepError.UnknownReference, unknown.Error);
        Assert.AreEqual(MacroStepError.DisabledReference, disabled.Error);
        Assert.AreEqual(MacroStepOutcome.Succeeded, ok.Outcome);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Announcements), _destination.Current);
    }

    [TestMethod]
    public async Task SetSlideDestination_a_port_exception_fails_with_DispatchFailed()
    {
        var handler = new SetSlideDestinationMacroHandler(_catalog, new ThrowingDestination());

        MacroStepResult result = await Run(handler, new SetSlideDestinationAction("slide") { Id = "a1" });

        Assert.AreEqual(MacroStepError.DispatchFailed, result.Error);
    }

    // ---- videoInput

    [TestMethod]
    public async Task VideoInput_dispatches_to_the_live_video_layer_with_the_run_source()
    {
        MacroStepResult result = await Run(new VideoInputMacroHandler(_catalog, _dispatcher), new VideoInputAction("camera:default") { Id = "a1" });

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.HasCount(1, _dispatcher.DispatchLiveInputCueAsyncCalls);
        var call = _dispatcher.DispatchLiveInputCueAsyncCalls[0];
        Assert.AreEqual("camera:default", call.InputId);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.LiveVideo), call.Target);
        Assert.AreEqual(LiveCommandSourceKind.Macro, call.Source!.Kind);
        Assert.AreEqual("m1", call.Source.Id);
    }

    [TestMethod]
    public async Task VideoInput_fails_on_unknown_input_unknown_layer_and_rejected_receipt()
    {
        var handler = new VideoInputMacroHandler(_catalog, _dispatcher);
        _catalog.Missing.Add("cam-gone");
        _catalog.Missing.Add("custom-gone");

        MacroStepResult input = await Run(handler, new VideoInputAction("cam-gone") { Id = "a1" });
        MacroStepResult layer = await Run(handler, new VideoInputAction("cam", "custom-gone") { Id = "a2" });
        Assert.IsEmpty(_dispatcher.DispatchLiveInputCueAsyncCalls);

        _dispatcher.DispatchLiveInputCueAsyncHandler = (_, _, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "layer does not accept live video" });
        MacroStepResult rejected = await Run(handler, new VideoInputAction("cam", "media") { Id = "a3" });

        Assert.AreEqual(MacroStepError.UnknownReference, input.Error);
        Assert.AreEqual(MacroStepError.UnknownReference, layer.Error);
        Assert.AreEqual(MacroStepError.DispatchFailed, rejected.Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new VideoInputAction("")).Error);
    }

    [TestMethod]
    public async Task VideoInput_cancellation_is_Cancelled_only_when_the_run_token_is_cancelled()
    {
        var handler = new VideoInputMacroHandler(_catalog, _dispatcher);
        _dispatcher.DispatchLiveInputCueAsyncHandler = (_, _, _, _) => throw new OperationCanceledException();

        MacroStepResult stray = await Run(handler, new VideoInputAction("cam") { Id = "a1" });
        using var source = new CancellationTokenSource();
        _dispatcher.DispatchLiveInputCueAsyncHandler = (_, _, _, _) =>
        {
            source.Cancel();
            throw new OperationCanceledException(source.Token);
        };
        MacroStepResult real = await Run(handler, new VideoInputAction("cam") { Id = "a2" }, HandlerRun.Context(source.Token));

        Assert.AreEqual(MacroStepError.DispatchFailed, stray.Error);
        Assert.AreEqual(MacroStepOutcome.Cancelled, real.Outcome);
    }

    // ---- takeSlide

    [TestMethod]
    public async Task TakeSlide_passes_reference_layer_source_and_correlation_to_the_port()
    {
        _catalog.Missing.Add("never");
        var handler = new TakeSlideMacroHandler(_catalog, _slides);
        var receipt = new DispatchReceipt { Succeeded = true };
        _slides.Result = new SlideTakeResult(SlideTakeError.None, Receipt: receipt);
        var presentation = new PresentationRef.ByPath("Presentations/Amazing Grace");
        var slide = new SlideRef.ById("s1");

        MacroStepResult result = await Run(handler, new TakeSlideAction(presentation, slide, "announcements", false) { Id = "a1" });

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.AreSame(receipt, result.Receipt);
        Assert.AreSame(presentation, _slides.Last!.Value.Presentation);
        Assert.AreSame(slide, _slides.Last.Value.Slide);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Announcements), _slides.Last.Value.Layer);
        Assert.AreEqual("corr-1", _slides.Last.Value.CorrelationId);
        Assert.AreEqual(LiveCommandSourceKind.Macro, _slides.Last.Value.Source.Kind);
        Assert.IsFalse(_slides.Last.Value.RunActions);
    }

    [TestMethod]
    public async Task TakeSlide_maps_take_errors_unknown_layer_and_slide_action_cycles()
    {
        var handler = new TakeSlideMacroHandler(_catalog, _slides);
        var action = new TakeSlideAction(new PresentationRef.Live(), new SlideRef.Relative(SlideStep.Next)) { Id = "a1" };

        _slides.Result = new SlideTakeResult(SlideTakeError.NotLive, "no live slide");
        MacroStepResult notLive = await Run(handler, action);
        _slides.Result = new SlideTakeResult(SlideTakeError.SlideDisabled);
        MacroStepResult disabled = await Run(handler, action);
        _slides.Result = new SlideTakeResult(SlideTakeError.Rejected, "layer rejected");
        MacroStepResult rejected = await Run(handler, action);

        var cycle = new MacroRunResult(Guid.NewGuid(), "m2", "c", MacroRunOutcome.Rejected, [], new MacroValidationResult(MacroValidationError.MacroCycle));
        _slides.Result = new SlideTakeResult(SlideTakeError.None, SlideActionRuns: [cycle]);
        MacroStepResult cyclic = await Run(handler, action);

        _catalog.Missing.Add("custom-gone");
        int callsBefore = _slides.Calls;
        MacroStepResult layer = await Run(handler, action with { LayerId = "custom-gone" });

        Assert.AreEqual(MacroStepError.UnknownReference, notLive.Error);
        Assert.AreEqual("no live slide", notLive.Detail);
        Assert.AreEqual(MacroStepError.DisabledReference, disabled.Error);
        Assert.AreEqual(MacroStepError.DispatchFailed, rejected.Error);
        Assert.AreEqual(MacroStepError.CycleAtRuntime, cyclic.Error);
        Assert.AreEqual(MacroStepError.UnknownReference, layer.Error);
        Assert.AreEqual(callsBefore, _slides.Calls, "an unknown layer never reaches the port");
    }

    [TestMethod]
    public async Task TakeSlide_shape_exception_and_cancellation()
    {
        var handler = new TakeSlideMacroHandler(_catalog, _slides);
        var live = new PresentationRef.Live();

        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new TakeSlideAction(live, new SlideRef.ByPosition(0))).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new TakeSlideAction(new PresentationRef.ByPath(" "), new SlideRef.Relative(SlideStep.First))).Error);
        Assert.IsTrue(handler.ValidateShape(new TakeSlideAction(live, new SlideRef.ByGroup("Chorus", 2))).IsValid);

        _slides.Throw = new InvalidOperationException("boom");
        MacroStepResult thrown = await Run(handler, new TakeSlideAction(live, new SlideRef.ByPosition(1)) { Id = "a1" });
        MacroStepResult cancelled = await Run(handler, new TakeSlideAction(live, new SlideRef.ByPosition(1)) { Id = "a2" }, HandlerRun.Context(Cancelled()));

        Assert.AreEqual(MacroStepError.DispatchFailed, thrown.Error);
        Assert.AreEqual(MacroStepOutcome.Cancelled, cancelled.Outcome);
    }

    // ---- takePlaylistItem

    [TestMethod]
    public async Task TakePlaylistItem_stamps_source_and_correlation_and_maps_errors()
    {
        var handler = new TakePlaylistItemMacroHandler(_playlists);

        MacroStepResult ok = await Run(handler, new TakePlaylistItemAction("p1", "i1") { Id = "a1" });
        Assert.AreEqual(MacroStepOutcome.Succeeded, ok.Outcome);
        Assert.AreEqual("p1", _playlists.Last!.PlaylistId);
        Assert.AreEqual("corr-1", _playlists.Last.CorrelationId);
        Assert.AreEqual(LiveCommandSourceKind.Macro, _playlists.Last.Source.Kind);

        MacroStepResult step = await Run(handler, new TakePlaylistItemAction("p1", null, SlideStep.Next) { Id = "a2" });
        Assert.AreEqual(SlideStep.Next, _playlists.Last.Step);
        Assert.AreEqual(MacroStepOutcome.Succeeded, step.Outcome);

        _playlists.Result = new PlaylistItemTakeResult(PlaylistItemTakeError.NoLiveRow, "no live row");
        MacroStepResult noRow = await Run(handler, new TakePlaylistItemAction("p1", null, SlideStep.Next) { Id = "a3" });
        _playlists.Result = new PlaylistItemTakeResult(PlaylistItemTakeError.ActivationFailed, "failed");
        MacroStepResult activation = await Run(handler, new TakePlaylistItemAction("p1", "i1") { Id = "a4" });
        _playlists.Result = new PlaylistItemTakeResult(PlaylistItemTakeError.InvalidRequest);
        MacroStepResult invalid = await Run(handler, new TakePlaylistItemAction("p1", "i1") { Id = "a5" });

        Assert.AreEqual(MacroStepError.UnknownReference, noRow.Error);
        Assert.AreEqual(MacroStepError.DispatchFailed, activation.Error);
        Assert.AreEqual(MacroStepError.InvalidParameter, invalid.Error);
    }

    [TestMethod]
    public async Task TakePlaylistItem_requires_exactly_one_of_item_and_step_and_survives_exceptions_and_cancel()
    {
        var handler = new TakePlaylistItemMacroHandler(_playlists);

        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new TakePlaylistItemAction("p1", null)).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new TakePlaylistItemAction("p1", "i1", SlideStep.Next)).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new TakePlaylistItemAction("", "i1")).Error);

        _playlists.Throw = new InvalidOperationException("boom");
        MacroStepResult thrown = await Run(handler, new TakePlaylistItemAction("p1", "i1") { Id = "a1" });
        MacroStepResult cancelled = await Run(handler, new TakePlaylistItemAction("p1", "i1") { Id = "a2" }, HandlerRun.Context(Cancelled()));

        Assert.AreEqual(MacroStepError.DispatchFailed, thrown.Error);
        Assert.AreEqual(MacroStepOutcome.Cancelled, cancelled.Outcome);
    }

    // ---- audioCue

    [TestMethod]
    public async Task AudioCue_dispatches_to_the_audio_lane_with_the_run_source_then_releases_the_lane()
    {
        _media.AudioCues.Add("a-1");

        MacroStepResult result = await Run(new AudioCueMacroHandler(_media, _dispatcher), new AudioCueAction("a-1", true) { Id = "a1" });

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.IsTrue(_media.LastFadeIn);
        var call = _dispatcher.DispatchMediaCueAsyncCalls[0];
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Audio), call.Target);
        Assert.AreEqual(LiveCommandSourceKind.Macro, call.Source!.Kind);
        Assert.AreEqual("m1", call.Source.Id);
        Assert.HasCount(1, _dispatcher.ReleaseClearedLayersAsyncCalls);
    }

    [TestMethod]
    public async Task AudioCue_unknown_cue_or_failed_receipt_fails_and_releases_nothing()
    {
        _media.AudioCues.Add("a-1");
        var handler = new AudioCueMacroHandler(_media, _dispatcher);

        MacroStepResult unknown = await Run(handler, new AudioCueAction("a-2") { Id = "a1" });
        _dispatcher.DispatchMediaCueAsyncHandler = (_, _, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "nope" });
        MacroStepResult failed = await Run(handler, new AudioCueAction("a-1") { Id = "a2" });

        Assert.AreEqual(MacroStepError.UnknownReference, unknown.Error);
        Assert.AreEqual(MacroStepError.DispatchFailed, failed.Error);
        Assert.IsEmpty(_dispatcher.ReleaseClearedLayersAsyncCalls);
    }

    [TestMethod]
    public async Task AudioCue_media_source_exception_fails_and_a_cancelled_token_is_Cancelled()
    {
        var handler = new AudioCueMacroHandler(_media, _dispatcher);
        _media.Throw = new InvalidOperationException("boom");

        MacroStepResult thrown = await Run(handler, new AudioCueAction("a-1") { Id = "a1" });
        MacroStepResult cancelled = await Run(handler, new AudioCueAction("a-1") { Id = "a2" }, HandlerRun.Context(Cancelled()));

        Assert.AreEqual(MacroStepError.DispatchFailed, thrown.Error);
        Assert.AreEqual(MacroStepOutcome.Cancelled, cancelled.Outcome);
        Assert.IsEmpty(_dispatcher.DispatchMediaCueAsyncCalls);
    }

    // ---- mediaItem

    [TestMethod]
    public async Task MediaItem_uses_the_action_layer_then_the_stored_destination_then_the_default()
    {
        _media.MediaItems["m-1"] = "announcements";
        _media.MediaItems["m-2"] = null;
        var handler = new MediaItemMacroHandler(_catalog, _media, _dispatcher);

        await Run(handler, new MediaItemAction("m-1", "media") { Id = "a1" });
        await Run(handler, new MediaItemAction("m-1") { Id = "a2" });
        MacroStepResult plain = await Run(handler, new MediaItemAction("m-2") { Id = "a3" });

        Assert.AreEqual(MacroStepOutcome.Succeeded, plain.Outcome);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Media), _dispatcher.DispatchMediaCueAsyncCalls[0].Target);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Announcements), _dispatcher.DispatchMediaCueAsyncCalls[1].Target);
        Assert.IsNull(_dispatcher.DispatchMediaCueAsyncCalls[2].Target);
        Assert.AreEqual("m1", _dispatcher.DispatchMediaCueAsyncCalls[2].Source!.Id);
    }

    [TestMethod]
    public async Task MediaItem_unknown_item_rejected_layer_and_exception_fail_without_throwing()
    {
        _media.MediaItems["m-1"] = null;
        var handler = new MediaItemMacroHandler(_catalog, _media, _dispatcher);

        MacroStepResult unknown = await Run(handler, new MediaItemAction("m-9") { Id = "a1" });
        _dispatcher.DispatchMediaCueAsyncHandler = (_, _, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "layer rejected" });
        MacroStepResult rejected = await Run(handler, new MediaItemAction("m-1", "slide") { Id = "a2" });
        _dispatcher.DispatchMediaCueAsyncHandler = (_, _, _, _) => throw new InvalidOperationException("boom");
        MacroStepResult thrown = await Run(handler, new MediaItemAction("m-1") { Id = "a3" });
        MacroStepResult cancelled = await Run(handler, new MediaItemAction("m-1") { Id = "a4" }, HandlerRun.Context(Cancelled()));

        Assert.AreEqual(MacroStepError.UnknownReference, unknown.Error);
        Assert.AreEqual(MacroStepError.DispatchFailed, rejected.Error);
        Assert.AreEqual(MacroStepError.DispatchFailed, thrown.Error);
        Assert.AreEqual(MacroStepOutcome.Cancelled, cancelled.Outcome);
    }

    private sealed class ThrowingDestination : ISlideDestinationOverride
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public LayerId? Current => null;

        public void Set(LayerId layer) => throw new InvalidOperationException("boom");

        public void Clear()
        {
        }
    }

    [TestMethod]
    public async Task MediaItem_checks_explicit_and_stored_layers_through_the_catalog()
    {
        _media.MediaItems["m-1"] = "custom-off";
        _media.MediaItems["m-2"] = "custom-gone";
        _catalog.DisabledLayers.Add("custom-off");
        _catalog.Missing.Add("custom-gone");
        var handler = new MediaItemMacroHandler(_catalog, _media, _dispatcher);

        MacroStepResult storedDisabled = await Run(handler, new MediaItemAction("m-1") { Id = "a1" });
        MacroStepResult storedUnknown = await Run(handler, new MediaItemAction("m-2") { Id = "a2" });
        MacroStepResult explicitUnknown = await Run(handler, new MediaItemAction("m-1", "custom-gone") { Id = "a3" });

        Assert.AreEqual(MacroStepError.DisabledReference, storedDisabled.Error);
        Assert.AreEqual(MacroStepError.UnknownReference, storedUnknown.Error);
        Assert.AreEqual(MacroStepError.UnknownReference, explicitUnknown.Error);
        Assert.IsEmpty(_dispatcher.DispatchMediaCueAsyncCalls);
    }

    [TestMethod]
    public async Task AudioCue_release_still_runs_when_the_run_is_cancelled_after_dispatch_and_a_failed_release_is_ignored()
    {
        _media.AudioCues.Add("a-1");
        var handler = new AudioCueMacroHandler(_media, _dispatcher);
        using var source = new CancellationTokenSource();
        _dispatcher.DispatchMediaCueAsyncHandler = (_, _, _, _) =>
        {
            source.Cancel();
            return Task.FromResult(new DispatchReceipt { Succeeded = true });
        };
        _dispatcher.ReleaseClearedLayersAsyncHandler = (_, token) =>
        {
            Assert.IsFalse(token.IsCancellationRequested);
            return Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "release failed" });
        };

        MacroStepResult result = await Run(handler, new AudioCueAction("a-1") { Id = "a1" }, HandlerRun.Context(source.Token));

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.HasCount(1, _dispatcher.ReleaseClearedLayersAsyncCalls);
    }
}
