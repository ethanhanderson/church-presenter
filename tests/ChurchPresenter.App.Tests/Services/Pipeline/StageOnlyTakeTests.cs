using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Pipeline;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

/// <summary>Stage cursor, stage presentation, and the Stage only take (I10, I17, C743).</summary>
[TestClass]
public sealed class StageOnlyTakeTests
{
    private const string Path = @"C:\shows\service.cpres";
    private static readonly LayerId SlideLayer = BuiltInLayerIds.For(BackendOutputLayerKind.Slide);

    [TestMethod]
    public async Task I17_a_stage_only_take_leaves_every_audience_slot_and_layer_state_unchanged()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        CueDispatcher dispatcher = new(runtime);
        await dispatcher.DispatchSlideCueAsync(Cue(Doc(), "s1"));
        await dispatcher.ClearLayersAsync([BuiltInLayerIds.For(BackendOutputLayerKind.Props)]);
        LiveSessionSnapshot before = runtime.Snapshot;

        DispatchReceipt receipt = await dispatcher.DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest
        {
            PreparedSlideCue = Cue(Doc(), "s2"),
            StageOnly = true,
            TargetLayer = SlideLayer,
            ReleaseClearOverride = true,
        });

        Assert.IsTrue(receipt.Succeeded, receipt.Error);
        LiveSessionSnapshot after = runtime.Snapshot;
        Assert.AreEqual(before.LayerSlots.Count, after.LayerSlots.Count);
        foreach ((LayerId layer, LayerSlot slot) in before.LayerSlots)
            Assert.AreEqual(slot, after.LayerSlots[layer], $"slot {layer} changed");
        foreach ((LayerId layer, LayerState state) in before.SessionState.Layers)
            Assert.AreEqual(state, after.SessionState.Layers[layer], $"layer state {layer} changed");
        Assert.IsTrue(after.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Props)].ClearOverride, "a Stage only take never releases an audience clear");
        Assert.AreEqual("s1", after.SessionState.Layers[SlideLayer].Payload!.Id);
    }

    [TestMethod]
    public async Task A_stage_only_take_moves_the_stage_cursor_and_projects_current_and_next()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        CueDispatcher dispatcher = new(runtime);
        await dispatcher.DispatchSlideCueAsync(Cue(Doc(), "s1"));

        await dispatcher.DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest { PreparedSlideCue = Cue(Doc(), "s2"), StageOnly = true });

        StageCursor cursor = runtime.Snapshot.StageCursor!;
        Assert.IsTrue(cursor.IsStageOnly);
        Assert.AreEqual("s2", cursor.SlideId);
        Assert.AreEqual(1, cursor.SlideIndex);
        StagePresentationSnapshot stage = runtime.Snapshot.SessionState.StagePresentation;
        Assert.AreEqual("Chorus", stage.CurrentSlideText);
        Assert.AreEqual("Verse 2", stage.NextSlideText, "the disabled slide s3 is skipped");
        Assert.AreEqual("sing out", stage.Notes);
    }

    [TestMethod]
    public async Task A_stage_only_take_changes_the_version_so_the_stage_frame_is_new()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        long before = runtime.Snapshot.Version;

        await new CueDispatcher(runtime).DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest { PreparedSlideCue = Cue(Doc(), "s1"), StageOnly = true });

        Assert.IsGreaterThan(before, runtime.Snapshot.Version);
        Assert.AreEqual(runtime.Snapshot.Version, runtime.Snapshot.SessionState.Version);
    }

    [TestMethod]
    public async Task A_stage_only_take_does_not_prepare_an_audience_payload_and_runs_no_companion()
    {
        FakeCuePreparationCoordinator preparation = Preparation();
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);

        await new CueDispatcher(runtime).DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest
        {
            PreparedSlideCue = Cue(Doc(), "s1"),
            StageOnly = true,
            CompanionCommands = [ChurchPresenter.Backend.Commands.LiveCommandExecutor.SetOverlay(new ChurchPresenter.Backend.Overlays.OverlayContentState { Id = "logo", Name = "logo", Kind = ChurchPresenter.Backend.Overlays.OverlayContentKind.Prop, IsVisible = true })],
        });

        Assert.IsEmpty(preparation.PrepareSlideAsyncCalls);
        Assert.IsNull(runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Props)].Payload);
    }

    [TestMethod]
    public async Task A_stage_only_take_of_a_slide_outside_its_arrangement_fails_and_changes_nothing()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        LiveSessionSnapshot before = runtime.Snapshot;

        DispatchReceipt receipt = await new CueDispatcher(runtime).DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest { PreparedSlideCue = Cue(Doc(), "gone"), StageOnly = true });

        Assert.IsFalse(receipt.Succeeded);
        Assert.AreSame(before, runtime.Snapshot);
    }

    [TestMethod]
    public async Task An_audience_take_after_a_stage_only_take_writes_the_layer_and_moves_the_cursor_to_audience()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        CueDispatcher dispatcher = new(runtime);
        await dispatcher.DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest { PreparedSlideCue = Cue(Doc(), "s1"), StageOnly = true });
        Assert.IsNull(runtime.Snapshot.SessionState.Layers[SlideLayer].Payload);

        await dispatcher.DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest { PreparedSlideCue = Cue(Doc(), "s2") });

        Assert.AreEqual("s2", runtime.Snapshot.SessionState.Layers[SlideLayer].Payload!.Id);
        Assert.IsFalse(runtime.Snapshot.StageCursor!.IsStageOnly);
        Assert.AreEqual("Chorus", runtime.Snapshot.SessionState.StagePresentation.CurrentSlideText);
    }

    [TestMethod]
    public async Task An_audience_take_sets_the_stage_cursor_and_text_frozen_at_take_time_I10()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        PresentationDocument doc = Doc();
        await new CueDispatcher(runtime).DispatchSlideCueAsync(Cue(doc, "s1"));

        doc.Project!.Slides[0].TextBlocks[0].Text = "edited after the take";
        await new CueDispatcher(runtime).SetLookAsync("default");

        Assert.AreEqual("Verse 1", runtime.Snapshot.SessionState.StagePresentation.CurrentSlideText);
        Assert.AreEqual("Verse", runtime.Snapshot.SessionState.StagePresentation.CurrentGroupName);
    }

    [TestMethod]
    public async Task A_take_without_a_presentation_project_clears_the_stage_cursor_and_never_throws()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        CueDispatcher dispatcher = new(runtime);
        await dispatcher.DispatchSlideCueAsync(Cue(Doc(), "s1"));

        await dispatcher.DispatchSlideCueAsync(new PreparedSlideCue { PresentationPath = Path, SlideId = "s1" });

        Assert.IsNull(runtime.Snapshot.StageCursor);
        Assert.AreEqual(new StagePresentationSnapshot(), runtime.Snapshot.SessionState.StagePresentation);
    }

    [TestMethod]
    public async Task EndLive_clears_the_stage_cursor_and_the_stage_presentation()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        CueDispatcher dispatcher = new(runtime);
        await dispatcher.DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest { PreparedSlideCue = Cue(Doc(), "s1"), StageOnly = true });

        await dispatcher.EndLiveAsync();

        Assert.IsNull(runtime.Snapshot.StageCursor);
        Assert.AreEqual(new StagePresentationSnapshot(), runtime.Snapshot.SessionState.StagePresentation);
    }

    [TestMethod]
    public async Task The_live_query_exposes_the_stage_only_cursor_without_a_live_audience_slide()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: Preparation());
        await new CueDispatcher(runtime).DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest { PreparedSlideCue = Cue(Doc(), "s2"), StageOnly = true });

        LiveSessionQuerySnapshot query = LiveSessionQueryService.BuildSnapshot(
            runtime.Snapshot,
            PipelineTestRuntime.CreateDefaultRouting(),
            runtime.LayerStack);

        Assert.AreEqual("s2", query.StageCursor!.SlideId);
        Assert.IsTrue(query.StageCursor.IsStageOnly);
        Assert.IsNull(query.LiveSlideId);
    }

    [TestMethod]
    public void The_cursor_follows_the_arrangement_order_with_repeats_and_flags_disabled_slides()
    {
        PresentationDocument doc = Doc();
        doc.Project!.Arrangement.Sections = [new SectionGroup { Id = "g1", Label = "Verse", SlideIds = ["s1"] }, new SectionGroup { Id = "g2", Label = "Chorus", SlideIds = ["s2"] }];
        doc.Project.Arrangement.Arrangements = [new NamedArrangement { Id = "a", IsNatural = true, Groups = [new() { SectionGroupId = "g1" }, new() { SectionGroupId = "g2" }, new() { SectionGroupId = "g2" }] }];
        doc.Project.Arrangement.ActiveArrangementId = "a";

        StageCursor cursor = StageCursorFactory.Create(Cue(doc, "s2", "g2_1_s2"), isStageOnly: true)!;

        Assert.AreEqual(2, cursor.SlideIndex);
        Assert.HasCount(3, cursor.Arrangement);
        Assert.AreEqual("Chorus", cursor.Arrangement[2].GroupName);
    }

    [TestMethod]
    public void A_rejection_text_names_the_layer_and_never_the_error_code()
    {
        LayerStackDefinition stack = LayerStackDefaults.CreateDefault();
        string text = LayerRejectionText.For(stack, SlideLayer, LayerContentKinds.Media, LayerTargetErrorCode.ContentNotAccepted);

        StringAssert.StartsWith(text, "Take rejected");
        StringAssert.Contains(text, "does not accept media");
        Assert.DoesNotContain(nameof(LayerTargetErrorCode.ContentNotAccepted), text);
        StringAssert.Contains(LayerRejectionText.For(stack, new LayerId("custom-gone"), LayerContentKinds.Slide, LayerTargetErrorCode.UnknownLayer), "was deleted");
        StringAssert.Contains(LayerRejectionText.For(stack, SlideLayer, LayerContentKinds.Slide, LayerTargetErrorCode.LayerDisabled), "Settings > Layers");
    }

    private static PresentationDocument Doc() => new()
    {
        SourcePath = Path,
        Project = new PresentationProject
        {
            Slides =
            [
                Slide("s1", "Verse 1", null, "Verse", disabled: false),
                Slide("s2", "Chorus", "sing out", "Chorus", disabled: false),
                Slide("s3", "Bridge", null, "Bridge", disabled: true),
                Slide("s4", "Verse 2", null, "Verse", disabled: false),
            ],
        },
    };

    private static PresentationSlide Slide(string id, string text, string? notes, string section, bool disabled) => new()
    {
        Id = id,
        Section = section.ToLowerInvariant(),
        SectionLabel = section,
        Notes = notes,
        Disabled = disabled,
        TextBlocks = [new SlideTextBlock { Id = id + "-t", Text = text }],
    };

    private static PreparedSlideCue Cue(PresentationDocument doc, string slideId, string? instanceKey = null) => new()
    {
        Presentation = doc,
        PresentationPath = Path,
        SlideId = slideId,
        InstanceKey = instanceKey ?? slideId,
    };

    private static FakeCuePreparationCoordinator Preparation()
    {
        FakeCuePreparationCoordinator preparation = new();
        preparation.PrepareSlideAsyncHandler = (cue, _) => Task.FromResult<PreparedCueRecord?>(new PreparedCueRecord
        {
            Target = SlideLayer,
            Role = BackendOutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = cue.SlideId },
            Payload = new RenderPayloadDescriptor
            {
                Id = cue.SlideId,
                Kind = RenderPayloadKind.Presentation,
                DisplayName = cue.SlideId,
                Detail = new PresentationRenderPayload { PresentationPath = Path, SlideId = cue.SlideId },
            },
        });
        return preparation;
    }
}
