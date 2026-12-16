using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros.Handlers;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Show.Take;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Take;

/// <summary>Application slide take contract (C803). Enforces I10, I17, I126, I153.</summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class PresentationTakeServiceTests
{
    private const string Path = "Presentations/Song";

    private static readonly LiveCommandSource Source = new() { Kind = LiveCommandSourceKind.Macro, Id = "m" };

    [TestMethod]
    public async Task TakeReference_Relative_Next_on_the_last_slide_returns_SlideNotFound_and_dispatches_nothing()
    {
        var rig = new TakeRig { Live = new LiveSessionQuerySnapshot { LivePresentationPath = Path, LiveSlideId = "s3" } };

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);

        Assert.AreEqual(SlideTakeError.SlideNotFound, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls, "the arrangement does not wrap");
    }

    [TestMethod]
    public async Task A_rejected_destination_dispatches_nothing()
    {
        var rig = new TakeRig();

        SlideTakeResult result = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, new LayerId("no-such-layer"), Source));

        Assert.AreEqual(SlideTakeError.Rejected, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
        Assert.IsEmpty(rig.Dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task Stage_only_destination_moves_only_the_stage_cursor()
    {
        var rig = new TakeRig(destinationLayerId: PresentationDestinationResolver.StageOnlyLayerId);

        SlideTakeResult result = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, "corr-1"));

        Assert.IsTrue(result.Succeeded);
        SlideTakeBatchRequest batch = Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request;
        Assert.IsTrue(batch.StageOnly, "I17: no audience layer slot changes");
        Assert.IsEmpty(batch.CompanionCommands);
        Assert.AreEqual("corr-1", batch.CorrelationId);
        Assert.AreEqual(Source, batch.Source);
        Assert.IsEmpty(rig.Dispatcher.ExecuteMacroAsyncCalls);
        Assert.IsEmpty(rig.Dispatcher.DispatchAsyncCalls);
    }

    [TestMethod]
    public async Task RunSlideActions_runs_in_the_same_async_flow_so_the_ambient_macro_context_is_visible()
    {
        var rig = new TakeRig();
        MacroRunContext? seen = null;
        rig.Actions.ExecuteForSlideHandler = _ => seen = MacroRunContext.Ambient;
        var outer = new MacroRunContext(
            Guid.NewGuid(), "corr", new MacroRunRequest("m", MacroTriggerKind.ShowControls), ["m"], CancellationToken.None);

        using (outer.EnterAmbient())
            await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.AreEqual(1, rig.Actions.ExecuteForSlideCalls.Count);
        Assert.AreSame(outer, seen, "slide actions that start a macro must see the run chain (I126)");
    }

    [TestMethod]
    public async Task The_live_destination_override_is_used_only_when_neither_the_take_nor_the_presentation_names_a_layer()
    {
        LayerId overrideLayer = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Announcements);
        LayerId slideLayer = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Slide);
        var rig = new TakeRig();
        rig.Override.Current = overrideLayer;
        var stored = new TakeRig(destinationLayerId: slideLayer.Value);
        stored.Override.Current = overrideLayer;

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));
        await stored.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.AreEqual(overrideLayer, Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request.TargetLayer, "I153 order: override after the stored destination");
        Assert.AreEqual(slideLayer, Assert.ContainsSingle(stored.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request.TargetLayer, "a stored destination wins over the override");
    }

    [TestMethod]
    public async Task Slide_actions_get_the_take_source_and_correlation_id()
    {
        var rig = new TakeRig();
        (LiveCommandSource Source, string? CorrelationId)? seen = null;
        rig.Actions.ExecuteForSlideWithSourceHandler = (_, source, correlationId) =>
        {
            seen = (source, correlationId);
            return [];
        };

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, "corr-7"));

        Assert.AreEqual((Source, (string?)"corr-7"), seen, "I162: slide-action dispatches of a macro take carry the run ids");
    }

    [TestMethod]
    public async Task An_explicit_target_wins_over_the_stored_destination_and_the_override()
    {
        LayerId announcements = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Announcements);
        LayerId slideLayer = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Slide);
        var rig = new TakeRig(destinationLayerId: announcements.Value);
        rig.Override.Current = announcements;

        SlideTakeResult result = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, slideLayer, Source));

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(slideLayer, Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request.TargetLayer);
    }

    [TestMethod]
    public async Task With_no_target_no_stored_destination_and_no_override_the_take_uses_the_default_layer()
    {
        var rig = new TakeRig();

        SlideTakeResult result = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.IsTrue(result.Succeeded);
        SlideTakeBatchRequest batch = Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request;
        Assert.IsNull(batch.TargetLayer, "the default slide layer is not an explicit target");
        Assert.IsFalse(batch.StageOnly);
    }

    [TestMethod]
    public async Task A_stored_id_that_is_not_a_layer_id_is_rejected_and_does_not_fall_through_to_the_override()
    {
        var rig = new TakeRig(destinationLayerId: "Not A Layer!");
        rig.Override.Current = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Announcements);

        SlideTakeResult result = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.AreEqual(SlideTakeError.Rejected, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
    }

    [TestMethod]
    public async Task A_missing_presentation_returns_PresentationNotFound_and_dispatches_nothing()
    {
        var rig = new TakeRig();

        SlideTakeResult result = await rig.Service.TakeSlideAsync(new SlideTakeRequest("Presentations/Missing", "s1", null, null, Source));

        Assert.AreEqual(SlideTakeError.PresentationNotFound, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
    }

    [TestMethod]
    public async Task The_go_to_next_timer_starts_only_after_a_successful_receipt()
    {
        var rig = new TakeRig(project: Project(new PresentationSlide { Id = "s1", GoToNextTimerId = "t1" }));
        rig.Dispatcher.DispatchSlideTakeBatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "no" });

        SlideTakeResult failed = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, RunSlideActions: false));

        Assert.AreEqual(SlideTakeError.Rejected, failed.Error);
        Assert.IsNotNull(failed.Receipt);
        Assert.IsEmpty(rig.Timers.ActivateTimerCalls);

        rig.Dispatcher.DispatchSlideTakeBatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = true });
        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, RunSlideActions: false));

        CollectionAssert.AreEqual(new[] { "t1" }, rig.Timers.ActivateTimerCalls);
    }

    [TestMethod]
    public async Task A_new_take_on_the_same_layer_cancels_the_previous_go_to_next_timer()
    {
        var rig = new TakeRig(project: Project(new PresentationSlide { Id = "s1", GoToNextTimerId = "t1" }, new PresentationSlide { Id = "s2" }));
        rig.Timers.ActivateTimerHandler = id => rig.Timers.CurrentTimerId = id;

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, RunSlideActions: false));
        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s2", null, null, Source, RunSlideActions: false));

        CollectionAssert.AreEqual(new[] { "t1", null }, rig.Timers.ActivateTimerCalls);
    }

    [TestMethod]
    public async Task A_take_on_another_layer_does_not_cancel_the_go_to_next_timer()
    {
        LayerId announcements = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Announcements);
        var rig = new TakeRig(project: Project(new PresentationSlide { Id = "s1", GoToNextTimerId = "t1" }, new PresentationSlide { Id = "s2" }));
        rig.Timers.ActivateTimerHandler = id => rig.Timers.CurrentTimerId = id;

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, RunSlideActions: false));
        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s2", null, announcements, Source, RunSlideActions: false));

        CollectionAssert.AreEqual(new[] { "t1" }, rig.Timers.ActivateTimerCalls);
    }

    [TestMethod]
    public async Task Slide_actions_inside_a_macro_run_are_awaited_and_returned()
    {
        var rig = new TakeRig();
        var run = new MacroRunResult(Guid.NewGuid(), "child", "corr", MacroRunOutcome.Completed, []);
        rig.Actions.ExecuteForSlideWithSourceHandler = (_, _, _) => [new MacroRunHandle(run.RunId, "corr", Task.FromResult(run))];
        var outer = new MacroRunContext(
            Guid.NewGuid(), "corr", new MacroRunRequest("m", MacroTriggerKind.ShowControls), ["m"], CancellationToken.None);

        SlideTakeResult outside = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));
        SlideTakeResult inside;
        using (outer.EnterAmbient())
            inside = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.IsEmpty(outside.SlideActionRuns ?? []);
        Assert.AreSame(run, Assert.ContainsSingle(inside.SlideActionRuns ?? []));
    }

    [TestMethod]
    public async Task RunSlideActions_false_runs_no_slide_action()
    {
        var rig = new TakeRig();

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, RunSlideActions: false));

        Assert.IsEmpty(rig.Actions.ExecuteForSlideCalls);
    }

    [TestMethod]
    public async Task TakeReference_Live_with_nothing_live_returns_NotLive()
    {
        var rig = new TakeRig();

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.Live(), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);

        Assert.AreEqual(SlideTakeError.NotLive, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
    }

    [TestMethod]
    public async Task TakeReference_Live_Next_takes_the_slide_after_the_live_one()
    {
        var rig = new TakeRig { Live = new LiveSessionQuerySnapshot { LivePresentationPath = Path, LiveSlideId = "s1" } };

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.Live(), new SlideRef.Relative(SlideStep.Next), null, Source, "corr", runSlideActions: false);

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("s2", result.SlideId);
        Assert.AreEqual("s2", Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request.PreparedSlideCue.SlideId);
    }

    [TestMethod]
    public async Task TakeReference_ByPath_Relative_Previous_on_the_first_slide_returns_SlideNotFound()
    {
        var rig = new TakeRig { Live = new LiveSessionQuerySnapshot { LivePresentationPath = Path, LiveSlideId = "s1" } };

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.Relative(SlideStep.Previous), null, Source, null, runSlideActions: false);

        Assert.AreEqual(SlideTakeError.SlideNotFound, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
    }

    [TestMethod]
    public async Task TakeReference_ByPath_Relative_Next_when_another_presentation_is_live_returns_NotLive()
    {
        var rig = new TakeRig { Live = new LiveSessionQuerySnapshot { LivePresentationPath = "Presentations/Other", LiveSlideId = "s1" } };

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);

        Assert.AreEqual(SlideTakeError.NotLive, result.Error);
    }

    [TestMethod]
    public async Task TakeReference_Relative_skips_disabled_slides_and_First_and_Last_need_no_live_slide()
    {
        var rig = new TakeRig(project: Project(
            new PresentationSlide { Id = "s1", Disabled = true },
            new PresentationSlide { Id = "s2" },
            new PresentationSlide { Id = "s3", Disabled = true }));

        SlideTakeResult first = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.Relative(SlideStep.First), null, Source, null, runSlideActions: false);
        SlideTakeResult last = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.Relative(SlideStep.Last), null, Source, null, runSlideActions: false);

        Assert.AreEqual("s2", first.SlideId);
        Assert.AreEqual("s2", last.SlideId);
    }

    [TestMethod]
    public async Task TakeReference_ByPosition_counts_enabled_slides_only()
    {
        var rig = new TakeRig(project: Project(
            new PresentationSlide { Id = "s1", Disabled = true },
            new PresentationSlide { Id = "s2" },
            new PresentationSlide { Id = "s3" }));

        SlideTakeResult second = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.ByPosition(2), null, Source, null, runSlideActions: false);
        SlideTakeResult third = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.ByPosition(3), null, Source, null, runSlideActions: false);

        Assert.AreEqual("s3", second.SlideId);
        Assert.AreEqual(SlideTakeError.SlideNotFound, third.Error);
    }

    [TestMethod]
    public async Task TakeReference_a_disabled_slide_by_id_returns_SlideDisabled_and_dispatches_nothing()
    {
        var rig = new TakeRig(project: Project(new PresentationSlide { Id = "s1" }, new PresentationSlide { Id = "s2", Disabled = true }));

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.ById("s2"), null, Source, null, runSlideActions: false);

        Assert.AreEqual(SlideTakeError.SlideDisabled, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
    }

    [TestMethod]
    public async Task TakeReference_ByGroup_takes_the_first_slide_of_the_named_group_occurrence()
    {
        var rig = new TakeRig(project: Project(
            new PresentationSlide { Id = "v1", Section = "verse", SectionLabel = "Verse" },
            new PresentationSlide { Id = "c1", Section = "chorus", SectionLabel = "Chorus" },
            new PresentationSlide { Id = "c2", Section = "chorus", SectionLabel = "Chorus" }));

        SlideTakeResult chorus = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.ByGroup("chorus"), null, Source, null, runSlideActions: false);
        SlideTakeResult secondChorus = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.ByGroup("Chorus", 2), null, Source, null, runSlideActions: false);

        Assert.AreEqual("c1", chorus.SlideId);
        Assert.AreEqual(SlideTakeError.SlideNotFound, secondChorus.Error);
    }

    [TestMethod]
    public async Task TakeReference_a_live_slide_not_in_the_arrangement_returns_NotInArrangement()
    {
        var rig = new TakeRig { Live = new LiveSessionQuerySnapshot { LivePresentationPath = Path, LiveSlideId = "gone" } };

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.Live(), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);

        Assert.AreEqual(SlideTakeError.NotInArrangement, result.Error);
        Assert.IsEmpty(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
    }

    [TestMethod]
    public async Task TakeReference_reads_the_current_document_from_the_session_cache()
    {
        var rig = new TakeRig(project: Project(new PresentationSlide { Id = "s1" }, new PresentationSlide { Id = "new" }));

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.ById("new"), null, Source, null, runSlideActions: false);

        Assert.IsTrue(result.Succeeded, "a slide added since the last take is taken as edited (I10)");
        Assert.IsNotEmpty(rig.Cache.TryGetCalls);
    }

    [TestMethod]
    public async Task TakeReference_reads_the_live_slide_of_a_layer_from_its_slot()
    {
        var rig = new TakeRig { Live = SlotsShowing(("slide", "s1"), ("announcements", "s2")) };

        SlideTakeResult fromAnnouncements = await rig.Service.TakeReferenceAsync(
            new PresentationRef.Live("announcements"), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);
        SlideTakeResult byPath = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);

        Assert.AreEqual("s3", fromAnnouncements.SlideId);
        Assert.AreEqual("s2", byPath.SlideId, "ByPath starts from the first layer in stack order that shows the presentation (the slide layer)");
    }

    [TestMethod]
    public async Task TakeReference_Live_stage_only_starts_from_the_stage_cursor()
    {
        var rig = new TakeRig
        {
            Live = new LiveSessionQuerySnapshot { StageCursor = new ChurchPresenter.Backend.Stage.StageCursor(Path, "s1", null, 0, true, []) },
        };

        SlideTakeResult result = await rig.Service.TakeReferenceAsync(
            new PresentationRef.Live(PresentationDestinationResolver.StageOnlyLayerId), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);

        Assert.AreEqual("s2", result.SlideId);
    }

    [TestMethod]
    public async Task TakeReference_uses_instance_keys_in_a_named_arrangement_with_a_repeated_group()
    {
        PresentationProject project = RepeatedChorusProject();
        var rig = new TakeRig(project: project)
        {
            Live = new LiveSessionQuerySnapshot
            {
                LivePresentationPath = Path,
                LiveSlideId = "v1",
                StageCursor = new ChurchPresenter.Backend.Stage.StageCursor(Path, "v1", "gv_1_v1", 2, false, []),
            },
        };

        SlideTakeResult secondChorus = await rig.Service.TakeReferenceAsync(
            new PresentationRef.ByPath(Path), new SlideRef.ByGroup("Chorus", 2), null, Source, null, runSlideActions: false);
        SlideTakeResult next = await rig.Service.TakeReferenceAsync(
            new PresentationRef.Live(), new SlideRef.Relative(SlideStep.Next), null, Source, null, runSlideActions: false);

        Assert.AreEqual("gc_1_c1", secondChorus.InstanceKey);
        Assert.AreEqual("gc_1_c1", next.InstanceKey, "Next from the second verse goes to the second chorus, not the first");
    }

    [TestMethod]
    public async Task The_stored_destination_comes_from_the_catalog_reference_when_the_manifest_names_none()
    {
        LayerId announcements = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Announcements);
        var rig = new TakeRig(destinationLayerId: announcements.Value);

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.AreEqual(announcements, Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request.TargetLayer);
    }

    [TestMethod]
    public async Task A_named_playlist_row_destination_wins_over_the_library_reference()
    {
        LayerId announcements = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Announcements);
        var rig = new TakeRig();
        rig.Catalog.Catalog.Playlists = [new PlaylistDto { Id = "pl", Items = [new PresentationRefDto { ItemId = "r", Path = Path, DestinationLayerId = announcements.Value }] }];

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, PlaylistId: "pl"));
        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.AreEqual(announcements, rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls[0].Request.TargetLayer);
        Assert.IsNull(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls[1].Request.TargetLayer, "with no playlist, the library reference (no destination) applies");
    }

    [TestMethod]
    public async Task A_white_space_stored_id_counts_as_none_and_the_override_applies()
    {
        LayerId announcements = BuiltInLayerIds.For(ChurchPresenter.Backend.Rendering.OutputLayerKind.Announcements);
        var rig = new TakeRig(destinationLayerId: "   ");
        rig.Override.Current = announcements;

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        Assert.AreEqual(announcements, Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request.TargetLayer);
    }

    [TestMethod]
    public async Task An_explicit_stage_only_target_moves_only_the_stage_cursor()
    {
        var rig = new TakeRig();

        SlideTakeResult result = await rig.Service.TakeSlideAsync(
            new SlideTakeRequest(Path, "s1", null, new LayerId(PresentationDestinationResolver.StageOnlyLayerId), Source));

        Assert.IsTrue(result.Succeeded);
        Assert.IsTrue(Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls).Request.StageOnly);
        Assert.AreEqual(1, rig.Actions.ExecuteForSlideCalls.Count, "a Stage only take still runs the slide actions (B6 decision; they are separate commands, I17)");
    }

    [TestMethod]
    public async Task An_operator_take_outside_a_macro_run_runs_slide_actions_as_SlideAction_with_the_slide_id_and_no_correlation_id()
    {
        var rig = new TakeRig();
        (LiveCommandSource Source, string? CorrelationId)? seen = null;
        rig.Actions.ExecuteForSlideWithSourceHandler = (_, source, correlationId) =>
        {
            seen = (source, correlationId);
            return [];
        };
        var operatorSource = new LiveCommandSource { Kind = LiveCommandSourceKind.Operator };

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, operatorSource, "corr-op"));

        Assert.IsNotNull(seen);
        Assert.AreEqual(LiveCommandSourceKind.SlideAction, seen.Value.Source.Kind);
        Assert.AreEqual("s1", seen.Value.Source.Id);
        Assert.IsNull(seen.Value.CorrelationId);
    }

    [TestMethod]
    public async Task A_missing_presentation_says_why_in_the_message()
    {
        var rig = new TakeRig();

        SlideTakeResult result = await rig.Service.TakeSlideAsync(new SlideTakeRequest("Presentations/Missing", "s1", null, null, Source));

        Assert.AreEqual(SlideTakeError.PresentationNotFound, result.Error);
        Assert.Contains("could not be opened", result.Message ?? string.Empty);
        Assert.Contains("missing or unreadable", result.Message ?? string.Empty);
    }

    [TestMethod]
    public async Task A_go_to_next_timer_that_another_source_replaced_is_not_cancelled()
    {
        var rig = new TakeRig(project: Project(new PresentationSlide { Id = "s1", GoToNextTimerId = "t1" }, new PresentationSlide { Id = "s2" }));
        rig.Timers.ActivateTimerHandler = id => rig.Timers.CurrentTimerId = id;

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, RunSlideActions: false));
        rig.Timers.CurrentTimerId = "operator-timer";
        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s2", null, null, Source, RunSlideActions: false));

        CollectionAssert.AreEqual(new[] { "t1" }, rig.Timers.ActivateTimerCalls);
    }

    [TestMethod]
    public async Task Concurrent_takes_on_one_layer_leave_the_recorded_go_to_next_timer_equal_to_the_current_one()
    {
        var rig = new TakeRig(project: Project(
            new PresentationSlide { Id = "s1", GoToNextTimerId = "t1" },
            new PresentationSlide { Id = "s2", GoToNextTimerId = "t2" },
            new PresentationSlide { Id = "s3" }));
        rig.Timers.ActivateTimerHandler = id =>
        {
            Thread.Yield();
            rig.Timers.CurrentTimerId = id;
        };

        await Task.WhenAll(Enumerable.Range(0, 64).Select(index => Task.Run(() =>
            rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, index % 2 == 0 ? "s1" : "s2", null, null, Source, RunSlideActions: false)))));
        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s3", null, null, Source, RunSlideActions: false));

        Assert.IsNull(rig.Timers.CurrentTimerId, "the last take cancels the go-to-next timer that the port recorded, which must be the current one");
    }

    [TestMethod]
    public async Task An_audience_take_with_slide_actions_activates_the_go_to_next_timer_once()
    {
        var rig = new TakeRig(
            project: Project(new PresentationSlide { Id = "s1", GoToNextTimerId = "t1" }),
            slideActions: rig => new SlideActionExecutionService(
                rig.Dispatcher, new FakeMacroLibrary(MacroCatalog.Empty), new FakeMacroAutomationService(), rig.Timers, NullLogger<SlideActionExecutionService>.Instance));

        await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source));

        CollectionAssert.AreEqual(new[] { "t1" }, rig.Timers.ActivateTimerCalls);
    }

    [TestMethod]
    public async Task Inside_a_macro_run_a_failed_slide_action_dispatch_is_reported()
    {
        var rig = new TakeRig(
            project: Project(new PresentationSlide { Id = "s1", Actions = [new SlideActionDefinition { Type = "clearProps" }] }),
            slideActions: rig => new SlideActionExecutionService(
                rig.Dispatcher, new FakeMacroLibrary(MacroCatalog.Empty), new FakeMacroAutomationService(), rig.Timers, NullLogger<SlideActionExecutionService>.Instance));
        rig.Dispatcher.DispatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "layer off" });

        SlideTakeResult result;
        using (Outer().EnterAmbient())
            result = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source, "corr"));

        Assert.IsTrue(result.Succeeded, "the slide is live");
        Assert.IsFalse(Assert.ContainsSingle(result.SlideActionReceipts ?? []).Succeeded);
        Assert.Contains("layer off", result.Message ?? string.Empty);
    }

    [TestMethod]
    public async Task A_cancel_while_waiting_for_slide_action_runs_returns_success_with_the_runs_that_ended()
    {
        var rig = new TakeRig();
        var ended = new MacroRunResult(Guid.NewGuid(), "done", "corr", MacroRunOutcome.Completed, []);
        var pending = new TaskCompletionSource<MacroRunResult>();
        rig.Actions.ExecuteForSlideWithSourceHandler = (_, _, _) =>
            [new MacroRunHandle(ended.RunId, "corr", Task.FromResult(ended)), new MacroRunHandle(Guid.NewGuid(), "corr", pending.Task)];
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        SlideTakeResult result;
        using (Outer().EnterAmbient())
            result = await rig.Service.TakeSlideAsync(new SlideTakeRequest(Path, "s1", null, null, Source), cancel.Token);

        Assert.IsTrue(result.Succeeded);
        Assert.AreSame(ended, Assert.ContainsSingle(result.SlideActionRuns ?? []));
        Assert.Contains("cancelled", result.Message ?? string.Empty);
    }

    [TestMethod]
    public async Task A_slide_action_that_restarts_the_running_macro_is_refused_and_the_take_step_fails_with_CycleAtRuntime()
    {
        MacroDefinition macroA = new() { Id = "A", Actions = [new TakeSlideAction(new PresentationRef.ByPath(Path), new SlideRef.ById("s1")) { Id = "take" }] };
        var rig = new TakeRig(
            project: Project(new PresentationSlide { Id = "s1", Actions = [new SlideActionDefinition { Id = "x", Type = "macro", Value = "A" }] }),
            slideActions: rig => rig.RealSlideActions(MacroTestRig.Catalog(macroA)));

        MacroRunResult run = await rig.Engine!.RunAsync(new MacroRunRequest("A", MacroTriggerKind.ShowControls)).WaitAsync(TimeSpan.FromSeconds(10));

        MacroStepResult step = Assert.ContainsSingle(run.Steps.Where(s => s.ActionId == "take"));
        Assert.AreEqual(MacroStepError.CycleAtRuntime, step.Error);
        Assert.ContainsSingle(rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls);
    }

    [TestMethod]
    public async Task A_slide_action_macro_that_takes_another_slide_runs_inside_the_take_and_is_awaited()
    {
        MacroDefinition macroA = new() { Id = "A", Actions = [new TakeSlideAction(new PresentationRef.ByPath(Path), new SlideRef.ById("s1")) { Id = "take" }] };
        MacroDefinition macroB = new() { Id = "B", Actions = [new TakeSlideAction(new PresentationRef.ByPath(Path), new SlideRef.ById("s2")) { Id = "take2" }] };
        var rig = new TakeRig(
            project: Project(new PresentationSlide { Id = "s1", Actions = [new SlideActionDefinition { Id = "x", Type = "macro", Value = "B" }] }, new PresentationSlide { Id = "s2" }),
            slideActions: rig => rig.RealSlideActions(MacroTestRig.Catalog(macroA, macroB)));

        MacroRunResult run = await rig.Engine!.RunAsync(new MacroRunRequest("A", MacroTriggerKind.ShowControls)).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.AreEqual(MacroRunOutcome.Completed, run.Outcome);
        CollectionAssert.AreEqual(
            new[] { "s1", "s2" },
            rig.Dispatcher.DispatchSlideTakeBatchAsyncCalls.Select(call => call.Request.PreparedSlideCue.SlideId).ToArray(),
            "B's take ends before A's take step ends");
    }

    private static MacroRunContext Outer() =>
        new(Guid.NewGuid(), "corr", new MacroRunRequest("m", MacroTriggerKind.ShowControls), ["m"], CancellationToken.None);

    private static LiveSessionQuerySnapshot SlotsShowing(params (string Layer, string SlideId)[] slots) => new()
    {
        LayerSlots = slots.ToDictionary(
            slot => new LayerId(slot.Layer),
            slot => new LiveLayerSlotQuery { Layer = new LayerId(slot.Layer), PresentationPath = Path, SlideId = slot.SlideId }),
    };

    private static PresentationProject RepeatedChorusProject() => new()
    {
        Slides = [new PresentationSlide { Id = "v1" }, new PresentationSlide { Id = "c1" }],
        Arrangement = new PresentationArrangement
        {
            Sections =
            [
                new SectionGroup { Id = "gv", Label = "Verse", SlideIds = ["v1"] },
                new SectionGroup { Id = "gc", Label = "Chorus", SlideIds = ["c1"] },
            ],
            Arrangements =
            [
                new NamedArrangement
                {
                    Id = "a",
                    Groups = [new ArrangementGroupRef { SectionGroupId = "gv" }, new ArrangementGroupRef { SectionGroupId = "gc" }, new ArrangementGroupRef { SectionGroupId = "gv" }, new ArrangementGroupRef { SectionGroupId = "gc" }],
                },
            ],
            ActiveArrangementId = "a",
        },
    };

    private static PresentationProject Project(params PresentationSlide[] slides) => new() { Slides = [.. slides] };

    /// <summary>A working in-test <see cref="ISlideDestinationOverride"/>.</summary>
    private sealed class TestDestinationOverride : ISlideDestinationOverride
    {
        public event EventHandler? Changed;

        public LayerId? Current { get; set; }

        public void Set(LayerId layer)
        {
            Current = layer;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Clear()
        {
            Current = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Arranges a three-slide presentation in the session cache and the doubles the take path touches.</summary>
    private sealed class TakeRig
    {
        public TakeRig(string? destinationLayerId = null, PresentationProject? project = null, Func<TakeRig, ISlideActionExecutionService>? slideActions = null)
        {
            var document = new PresentationDocument
            {
                SourcePath = Path,
                Manifest = new PresentationManifestDto { PresentationId = "p1", Title = "Song" },
                Slides = [new SlideDto { Id = "s1" }, new SlideDto { Id = "s2" }, new SlideDto { Id = "s3" }],
                Project = project,
            };
            Cache = new FakeShowSessionCache { TryGetHandler = path => string.Equals(path, Path, StringComparison.OrdinalIgnoreCase) ? document : null };
            // Prepares every slide of the document; the slide model comes from the typed project when there is one.
            Cues = new FakeCuePreparationService
            {
                PrepareSlideCueAsyncHandler = (path, slideId, instanceKey, _, _) => Task.FromResult<PreparedSlideCue?>(new PreparedSlideCue
                {
                    Presentation = document,
                    PresentationPath = path ?? Path,
                    SlideId = slideId,
                    InstanceKey = instanceKey,
                    Slide = project?.Slides.FirstOrDefault(slide => slide.Id == slideId),
                }),
            };
            Dispatcher = new LooseFakeCueDispatcher
            {
                DispatchSlideTakeBatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = true, CommandId = Guid.NewGuid() }),
            };
            Actions = new FakeSlideActionExecutionService();
            // The stored destination lives on the catalog reference, as the product writes it (PresentationItemActionService).
            Catalog = new FakeCatalogService { Catalog = new CatalogDto { Libraries = [new LibraryDto { Id = "lib", Presentations = [new PresentationRefDto { Path = Path, DestinationLayerId = destinationLayerId }] }] } };
            SlideActions = slideActions?.Invoke(this) ?? Actions;
            Service = CreateService();
            WireEngine();
        }

        public FakeShowSessionCache Cache { get; }

        public FakeCuePreparationService Cues { get; }

        public LooseFakeCueDispatcher Dispatcher { get; }

        public FakeSlideActionExecutionService Actions { get; }

        public ISlideActionExecutionService SlideActions { get; }

        public FakeCatalogService Catalog { get; }

        public FakeShowTimerService Timers { get; } = new();

        public TestDestinationOverride Override { get; } = new();

        public FakeLiveSessionQueryService LiveQuery { get; } = new() { Current = LiveSessionQuerySnapshot.Empty };

        public LiveSessionQuerySnapshot Live { get => LiveQuery.Current; init => LiveQuery.Current = value; }

        public IPresentationTakeService Service { get; }

        /// <summary>The real macro engine, when <see cref="RealSlideActions"/> built the slide actions.</summary>
        public IMacroAutomationService? Engine { get; private set; }

        private DeferredMacroAutomation? _deferredEngine;
        private MacroCatalog? _engineCatalog;

        /// <summary>
        /// Real slide actions over a real macro engine whose TakeSlide handler calls this rig's port. The engine needs the port and the
        /// port needs the slide actions, so the engine is wired after the port exists.
        /// </summary>
        public ISlideActionExecutionService RealSlideActions(MacroCatalog catalog)
        {
            _engineCatalog = catalog;
            _deferredEngine = new DeferredMacroAutomation();
            return new SlideActionExecutionService(Dispatcher, new FakeMacroLibrary(catalog), _deferredEngine, Timers, NullLogger<SlideActionExecutionService>.Instance);
        }

        private void WireEngine()
        {
            if (_deferredEngine is null || _engineCatalog is null)
                return;

            Engine = MacroTestRig.CreateEngine(_engineCatalog, [new TakeSlideMacroHandler(new FakeMacroReferenceCatalog(), Service)], Dispatcher);
            _deferredEngine.Inner = Engine;
        }

        private IPresentationTakeService CreateService()
        {
            return new PresentationTakeService(Cache, Cues, Dispatcher, Timers, SlideActions, LiveQuery, Override, Catalog);
        }
    }

    /// <summary>Forwards to an engine that is set after construction.</summary>
    private sealed class DeferredMacroAutomation : IMacroAutomationService
    {
        public IMacroAutomationService? Inner { get; set; }

        public IReadOnlyList<MacroRunStatus> ActiveRuns => Engine.ActiveRuns;

        public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged
        {
            add => Engine.RunStatusChanged += value;
            remove => Engine.RunStatusChanged -= value;
        }

        private IMacroAutomationService Engine => Inner ?? throw new InvalidOperationException("The engine is not wired yet.");

        public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) => Engine.RunAsync(request, cancellationToken);

        public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default) => Engine.Start(request, cancellationToken);

        public bool Cancel(Guid runId) => Engine.Cancel(runId);

        public int CancelAll(string? macroId = null) => Engine.CancelAll(macroId);
    }
}
