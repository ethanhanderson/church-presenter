using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.App.Tests.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Runtime;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

/// <summary>
/// Phase 5 of the output-layer system: several layers of one kind live at once, the media end and the foreground rule (C737),
/// and the limits of the layer-id live path (C743). Runs the real <see cref="CuePipelineRuntime"/> with a capturing adapter.
/// </summary>
[TestClass]
public sealed class LayerRuntimePhase5Tests
{
    private const string Presentation = @"C:\shows\service.cpres";
    private static readonly LayerId Slide = new(BuiltInLayerIds.Slide);
    private static readonly LayerId Media = new(BuiltInLayerIds.Media);
    private static readonly LayerId CustomSlide = new("custom-second-slide");
    private static readonly LayerId CustomMedia = new("custom-lobby-media");
    private static readonly LayerId Both = new("custom-both");
    private static readonly LayerId Stills = new("custom-stills");

    // ── Role comes from the content (item 2) and the media type (item 3) ─────────────────────────

    [TestMethod]
    public async Task A_custom_layer_that_accepts_Slide_and_Media_plays_a_video_as_Media_with_a_player_and_a_slide_as_Slide()
    {
        LiveRig rig = new(stack: Stack(Both));

        DispatchReceipt video = await rig.Dispatcher.DispatchMediaCueAsync(Video("a.mp4"), Both);

        Assert.IsTrue(video.Succeeded, video.Error);
        Assert.AreEqual(OutputLayerKind.Media, rig.Runtime.Snapshot.SessionState.Layers[Both].Role);
        Assert.AreEqual(OutputLayerKind.Media, rig.Runtime.Snapshot.LayerSlots[Both].Role);
        Assert.AreEqual(OutputLayerKind.Media, rig.Runtime.Snapshot.LayerSlots[Both].PreparedCue!.Role);
        Assert.IsNotEmpty(rig.Runtime.GetActiveMediaBindings(Both), "a video on a Slide and Media layer binds a player");
        CollectionAssert.Contains(rig.Runtime.GetLiveMediaLayers().ToList(), Both);

        DispatchReceipt slide = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"), targetLayer: Both);

        Assert.IsTrue(slide.Succeeded, slide.Error);
        Assert.AreEqual(OutputLayerKind.Slide, rig.Runtime.Snapshot.SessionState.Layers[Both].Role);
        Assert.IsEmpty(rig.Runtime.GetActiveMediaBindings(Both), "the slide replaced the video, so the player is released");
        Assert.IsEmpty(rig.Runtime.GetLiveMediaLayers());
    }

    [TestMethod]
    public async Task An_image_only_layer_accepts_an_image_and_rejects_a_video()
    {
        LiveRig rig = new(stack: Stack(Stills));

        DispatchReceipt image = await rig.Dispatcher.DispatchMediaCueAsync(Image("logo.png"), Stills);
        DispatchReceipt video = await rig.Dispatcher.DispatchMediaCueAsync(Video("a.mp4"), Stills);

        Assert.IsTrue(image.Succeeded, image.Error);
        Assert.IsFalse(video.Succeeded);
        StringAssert.Contains(video.Error, "does not accept media");
        Assert.AreEqual(@"C:\media\logo.png", rig.Runtime.Snapshot.SessionState.Layers[Stills].Payload!.Id, "the rejected video changed nothing");
    }

    [TestMethod]
    public async Task A_raw_payload_write_checks_that_the_layer_accepts_the_content()
    {
        LiveRig rig = new(stack: Stack(CustomMedia, CustomSlide));
        RenderPayloadDescriptor videoPayload = MediaRecord(Video("a.mp4"), CustomSlide).Payload;

        DispatchReceipt wrong = await rig.Dispatcher.DispatchAsync(LiveCommandExecutor.SetLayerPayload(CustomSlide, OutputLayerKind.Slide, videoPayload));
        DispatchReceipt right = await rig.Dispatcher.DispatchAsync(LiveCommandExecutor.SetLayerPayload(CustomSlide, OutputLayerKind.Slide, SlideRecord("lower", CustomSlide).Payload));

        Assert.IsFalse(wrong.Succeeded);
        StringAssert.Contains(wrong.Error, "does not accept media");
        Assert.IsTrue(right.Succeeded, right.Error);
    }


    // ── DispatchLiveInputCueAsync (C802 decision) ────────────────────────────────────────────────

    [TestMethod]
    public async Task A_known_live_input_lands_on_the_live_video_layer()
    {
        LiveRig rig = new();
        LayerId liveVideo = new(BuiltInLayerIds.LiveVideo);

        DispatchReceipt receipt = await rig.Dispatcher.DispatchLiveInputCueAsync("cam1");

        Assert.IsTrue(receipt.Succeeded, receipt.Error);
        Assert.AreEqual("cam1", rig.Runtime.Snapshot.SessionState.Layers[liveVideo].Payload!.Id);
    }

    [TestMethod]
    public async Task An_unknown_live_input_fails_and_changes_nothing()
    {
        LiveRig rig = new();
        long version = rig.Runtime.Snapshot.Version;

        DispatchReceipt receipt = await rig.Dispatcher.DispatchLiveInputCueAsync("missing");

        Assert.IsFalse(receipt.Succeeded);
        Assert.AreEqual("Live input not found.", receipt.Error);
        Assert.AreEqual(version, rig.Runtime.Snapshot.Version);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[new LayerId(BuiltInLayerIds.LiveVideo)].Payload);
    }

    [TestMethod]
    public async Task I153_a_live_input_aimed_at_a_layer_that_does_not_accept_LiveVideo_is_rejected()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));

        DispatchReceipt receipt = await rig.Dispatcher.DispatchLiveInputCueAsync("cam1", CustomSlide);

        Assert.IsFalse(receipt.Succeeded);
        Assert.IsFalse(rig.Runtime.Snapshot.SessionState.Layers.TryGetValue(CustomSlide, out LayerState? state) && state.Payload != null);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[new LayerId(BuiltInLayerIds.LiveVideo)].Payload);
    }

    [TestMethod]
    public async Task I153_a_manifest_destination_that_is_not_a_layer_id_rejects_the_take()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        PreparedSlideCue cue = SlideCue("lower") with
        {
            Presentation = new PresentationDocument { Manifest = new PresentationManifestDto { PresentationId = "p1", DestinationLayerId = "not a layer" } },
        };

        DispatchReceipt receipt = await rig.Dispatcher.DispatchSlideCueAsync(cue);

        Assert.IsFalse(receipt.Succeeded, "never falls back to the default layer");
        StringAssert.Contains(receipt.Error, "not a layer");
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload);
    }

    // ── Several media layers: one transport target, picker list (item 1) ─────────────────────────

    [TestMethod]
    public async Task Two_media_layers_live_at_once_have_independent_transport()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        MediaTransportService transport = new(rig.Runtime);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("walk-in.mp4"));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4"), CustomMedia);
        FakeMediaSlotBinding builtIn = rig.Adapter.BindingOf(Media);
        FakeMediaSlotBinding custom = rig.Adapter.BindingOf(CustomMedia);

        Assert.AreSequenceEqual(new[] { CustomMedia, Media }, transport.LiveMediaLayers.Select(option => option.Layer), "the most recent take first");
        Assert.AreEqual(CustomMedia, transport.ActiveMediaLayer);
        Assert.AreEqual(custom.PlayerId, transport.SelectedTransportTarget);
        Assert.AreEqual("lobby", transport.GetDisplay(MediaPlaybackTarget.MediaFiles).Name);

        await transport.PauseAsync(MediaPlaybackTarget.MediaFiles);

        Assert.IsFalse(custom.IsPlaying, "the transport acts on the active layer");
        Assert.IsTrue(builtIn.IsPlaying, "the other media layer keeps playing");

        transport.SelectedMediaLayer = Media;

        Assert.AreEqual(builtIn.PlayerId, transport.SelectedTransportTarget);
        Assert.AreEqual("walk-in", transport.GetDisplay(MediaPlaybackTarget.MediaFiles).Name);
        await transport.PauseAsync(MediaPlaybackTarget.MediaFiles);
        Assert.IsFalse(builtIn.IsPlaying);
        Assert.IsTrue(transport.LiveMediaLayers.Single(option => option.Layer == Media).IsActive);
        Assert.AreEqual("custom-lobby-media", transport.LiveMediaLayers.Single(option => option.Layer == CustomMedia).LayerName);
    }

    [TestMethod]
    public async Task A_selected_media_layer_that_is_cleared_falls_back_to_the_most_recent_live_layer()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        MediaTransportService transport = new(rig.Runtime);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("walk-in.mp4"));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4"), CustomMedia);
        transport.SelectedMediaLayer = CustomMedia;

        await rig.Dispatcher.ClearLayersAsync([CustomMedia]);

        Assert.AreEqual(Media, transport.ActiveMediaLayer);
        Assert.IsEmpty(rig.Runtime.GetActiveMediaBindings(CustomMedia), "a cleared layer keeps no binding");
        Assert.AreEqual(0, rig.Adapter.BindingOf(CustomMedia).SubscriberCount, "the runtime released its handlers");
    }

    [TestMethod]
    public async Task A_retake_on_a_layer_drops_the_player_of_the_older_take_even_when_it_was_bound_through_another_screen()
    {
        // The host shares one player for each take across screens; the slot it names is the screen that bound it first, so two takes can name different slots.
        LiveRig rig = new(stack: Stack(CustomMedia));
        rig.Adapter.PlayerPerTakeOnAnotherScreen = true;
        MediaTransportService transport = new(rig.Runtime);

        await rig.Dispatcher.DispatchMediaCueAsync(Video("first.mp4"), CustomMedia);
        IMediaSlotBinding first = rig.Runtime.GetActiveMediaBindings(CustomMedia).Single();
        await rig.Dispatcher.DispatchMediaCueAsync(Video("second.mp4"), CustomMedia);

        IMediaSlotBinding current = rig.Runtime.GetActiveMediaBindings(CustomMedia).Single();
        Assert.AreNotSame(first, current, "the transport must follow the player of the newest take");
        transport.SelectedMediaLayer = CustomMedia;
        Assert.AreEqual(current.PlayerId, ((FakeMediaSlotBinding)rig.Runtime.ReadTransport(CustomMedia, null).LaneBindings.Single()).PlayerId);
        Assert.AreEqual(0, ((FakeMediaSlotBinding)first).SubscriberCount, "the runtime stopped listening to the older player");
    }

    // ── Media end (item 16, C737) ───────────────────────────────────────────────────────────────

    [TestMethod]
    public async Task Media_end_with_ClearAfterLastFrame_clears_that_layer_only()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("walk-in.mp4"));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4", end: MediaEndBehavior.ClearAfterLastFrame), CustomMedia);

        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\lobby.mp4");

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload);
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[CustomMedia].ClearOverride);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[Media].Payload, "another media layer is not cleared");
        // The layer stays in the frame as a clearing descriptor while its clear transition runs (C734).
        await rig.WaitUntilAsync(() => rig.Adapter.FrameOf("main").Layers.SingleOrDefault(layer => layer.Layer == CustomMedia) is not { ClearState: LayerClearState.None });
    }

    [TestMethod]
    public async Task Media_end_with_FadeToClear_clears_the_layer_with_a_fade()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4", end: MediaEndBehavior.FadeToClear), CustomMedia);

        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\lobby.mp4");

        LayerSlot slot = rig.Runtime.Snapshot.LayerSlots[CustomMedia];
        Assert.IsTrue(slot.ClearOverride);
        Assert.AreEqual("fade", slot.Transition.Type);
        Assert.AreEqual(TimeSpan.FromMilliseconds(800), slot.Transition.Duration);
    }

    [TestMethod]
    public async Task Media_end_with_HoldLastFrame_and_a_loop_keep_the_media_live()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("hold.mp4"), CustomMedia);
        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\hold.mp4");
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "Hold keeps the last frame");

        await rig.Dispatcher.DispatchMediaCueAsync(Video("loop.mp4", end: MediaEndBehavior.ClearAfterLastFrame, loop: true), CustomMedia);
        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\loop.mp4");

        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "a loop restarts and never clears");
    }

    [TestMethod]
    public async Task A_late_end_event_of_a_released_player_does_nothing()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4", end: MediaEndBehavior.ClearAfterLastFrame), CustomMedia);
        FakeMediaSlotBinding binding = rig.Adapter.BindingOf(CustomMedia);
        await rig.Dispatcher.ClearLayersAsync([CustomMedia]);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"), targetLayer: Slide);
        long version = rig.Runtime.Snapshot.Version;

        binding.RaisePlaybackEnded(@"C:\media\lobby.mp4");

        Assert.AreEqual(version, rig.Runtime.Snapshot.Version);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload);
    }

    // ── Take id (I159, C737) ────────────────────────────────────────────────────────────────────

    private long TakeIdOf(LiveRig rig, LayerId layer) => rig.Runtime.Snapshot.SessionState.Layers[layer].Payload!.TakeId;

    [TestMethod]
    public async Task C735_every_take_gets_a_higher_take_id_and_it_is_frozen_in_the_live_payload()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));

        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4"), CustomMedia);
        long first = TakeIdOf(rig, CustomMedia);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4"), CustomMedia);
        long second = TakeIdOf(rig, CustomMedia);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        long slide = TakeIdOf(rig, Slide);

        Assert.IsGreaterThan(0, first);
        Assert.IsGreaterThan(first, second, "a retake of the same file is a new take");
        Assert.IsGreaterThan(second, slide, "one counter for the session");
        Assert.AreEqual(second, rig.Runtime.Snapshot.LayerSlots[CustomMedia].PreparedCue!.Payload.TakeId);
        Assert.AreEqual(second, rig.Adapter.FrameOf("main").Layers.Single(layer => layer.Layer == CustomMedia).Payload.TakeId, "the host gets the take id in the frame");
    }

    [TestMethod]
    public async Task C737_a_late_end_of_an_older_take_of_the_same_file_does_not_clear_the_retake()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4", end: MediaEndBehavior.ClearAfterLastFrame), CustomMedia);
        long first = TakeIdOf(rig, CustomMedia);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4", end: MediaEndBehavior.ClearAfterLastFrame), CustomMedia);
        long second = TakeIdOf(rig, CustomMedia);
        FakeMediaSlotBinding binding = rig.Adapter.BindingOf(CustomMedia);

        binding.RaisePlaybackEnded(@"C:\media\lobby.mp4", first);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "the end of take 1 is ignored: the same file is live as take 2");

        binding.RaisePlaybackEnded(@"C:\media\lobby.mp4", second);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "the end of the live take clears");
    }

    [TestMethod]
    public async Task C737_an_end_without_a_take_id_still_checks_the_source()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4", end: MediaEndBehavior.ClearAfterLastFrame), CustomMedia);
        FakeMediaSlotBinding binding = rig.Adapter.BindingOf(CustomMedia);

        binding.RaisePlaybackEnded(@"C:\media\other.mp4");
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload);

        binding.RaisePlaybackEnded(@"C:\media\lobby.mp4");
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload);
    }

    // ── PlayNext (C737) ─────────────────────────────────────────────────────────────────────────

    [TestMethod]
    public async Task C737_PlayNext_media_that_ends_asks_for_the_next_item_and_a_handled_request_keeps_the_layer()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        List<MediaPlayNextRequestedEventArgs> requests = [];
        rig.Runtime.MediaPlayNextRequested += (_, e) =>
        {
            requests.Add(e);
            e.Handled = true;
        };
        await rig.Dispatcher.DispatchMediaCueAsync(Video("one.mp4", end: MediaEndBehavior.ClearAfterLastFrame, playNext: true), CustomMedia);
        long take = TakeIdOf(rig, CustomMedia);

        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\one.mp4", take);

        Assert.HasCount(1, requests);
        MediaPlayNextRequestedEventArgs request = requests[0];
        Assert.AreEqual(CustomMedia, request.Layer);
        Assert.AreEqual(take, request.TakeId);
        Assert.AreEqual(@"C:\media\one.mp4", request.Media.ResolvedSourcePath);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "Next keeps the layer until the next take replaces it");
    }

    [TestMethod]
    public async Task C737_PlayNext_with_no_handler_or_an_unhandled_request_takes_the_Stop_mapping()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("one.mp4", end: MediaEndBehavior.ClearAfterLastFrame, playNext: true), CustomMedia);
        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\one.mp4", TakeIdOf(rig, CustomMedia));
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "no handler: ClearAfterLastFrame clears");

        int raised = 0;
        rig.Runtime.MediaPlayNextRequested += (_, _) => raised++;
        await rig.Dispatcher.DispatchMediaCueAsync(Video("two.mp4", end: MediaEndBehavior.ClearAfterLastFrame, playNext: true), CustomMedia);
        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\two.mp4", TakeIdOf(rig, CustomMedia));

        Assert.AreEqual(1, raised);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "a handler that finds no next item leaves Handled false: Stop mapping");
    }

    [TestMethod]
    public async Task C737_a_loop_or_media_without_PlayNext_never_asks_for_a_next_item_and_a_stale_end_does_not_ask()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        int raised = 0;
        rig.Runtime.MediaPlayNextRequested += (_, _) => raised++;
        await rig.Dispatcher.DispatchMediaCueAsync(Video("loop.mp4", loop: true, playNext: true), CustomMedia);
        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\loop.mp4", TakeIdOf(rig, CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("plain.mp4"), CustomMedia);
        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\plain.mp4", TakeIdOf(rig, CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("one.mp4", playNext: true), CustomMedia);
        long live = TakeIdOf(rig, CustomMedia);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("one.mp4", playNext: true), CustomMedia);

        rig.Adapter.BindingOf(CustomMedia).RaisePlaybackEnded(@"C:\media\one.mp4", live);

        Assert.AreEqual(0, raised);
    }

    // ── Foreground media rule (I160, item 16) ───────────────────────────────────────────────────

    [TestMethod]
    public async Task A_slide_take_clears_foreground_media_of_its_linked_layer_and_keeps_background_media()
    {
        LiveRig rig = new(stack: LayerTestStacks.Build(
        [
            LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide, slideMediaLayerId: CustomMedia),
            LayerTestStacks.Custom(CustomMedia.Value, LayerContentKinds.Media | LayerContentKinds.Image),
        ]));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("bg.mp4", role: MediaCueRole.Background));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("fg.mp4", role: MediaCueRole.Foreground), CustomMedia);

        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "the built-in slide layer links to the built-in media layer, not this one");

        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "foreground media clears in the take step");
        Assert.AreEqual("lower", rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload!.Id);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[Media].Payload, "background media of another layer stays");

        await rig.Dispatcher.DispatchMediaCueAsync(Video("bg2.mp4", role: MediaCueRole.Background), CustomMedia);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower2"), targetLayer: CustomSlide);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "background media stays on a slide take");
    }

    [TestMethod]
    public async Task A_rejected_slide_take_does_not_clear_foreground_media()
    {
        LiveRig rig = new(stack: LayerTestStacks.Build(
            [
                LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide, slideMediaLayerId: CustomMedia),
                LayerTestStacks.Custom(CustomMedia.Value, LayerContentKinds.Media | LayerContentKinds.Image),
            ],
            change: layer => layer.Id == CustomSlide ? layer with { IsEnabled = false } : layer));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("fg.mp4", role: MediaCueRole.Foreground), CustomMedia);

        DispatchReceipt rejected = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);

        Assert.IsFalse(rejected.Succeeded);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload);
    }

    // ── Race and order (items 5, 6, 7, 10) ──────────────────────────────────────────────────────

    [TestMethod]
    public async Task A_take_on_a_re_added_layer_is_not_wiped_by_a_late_stack_change_handler()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("old"), targetLayer: CustomSlide);
        LayerStackDefinition with = rig.LayerStack.Current;
        LayerStackDefinition without = LayerTestStacks.Build();

        rig.LayerStack.SetCurrentSilently(without);
        rig.LayerStack.SetCurrentSilently(with);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("new"), targetLayer: CustomSlide);
        rig.LayerStack.RaiseChanged(with, without);

        Assert.AreEqual("new", rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload!.Id);
        Assert.IsFalse(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride);
    }

    [TestMethod]
    public async Task A_frame_composed_before_a_newer_frame_is_not_applied_after_it()
    {
        BlockingFrameResolver resolver = new();
        LiveRig rig = new(resolver: resolver);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        resolver.BlockNextCompose();

        Task<DispatchReceipt> older = Task.Run(() => rig.Dispatcher.DispatchSlideCueAsync(SlideCue("old")));
        resolver.WaitUntilBlocked();
        DispatchReceipt newer = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("new"));
        resolver.Release();
        DispatchReceipt olderReceipt = await older;

        Assert.IsTrue(newer.Succeeded && olderReceipt.Succeeded);
        CollectionAssert.DoesNotContain(rig.Adapter.AppliedSlidePayloads.ToList(), "old", "the stale frame was skipped");
        Assert.AreEqual("new", rig.Adapter.AppliedSlidePayloads[^1]);
        Assert.AreEqual("new", rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload!.Id);
    }

    [TestMethod]
    public async Task A_macro_clear_group_uses_the_current_look_and_stack()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        // The Look changes after the last take: the session copy of the Look is stale until the runtime refreshes it.
        rig.Routing.ActiveLook.ClearGroups = [new OutputLookClearGroupDefinition { Id = "slides", Name = "Slides", Scopes = [OutputClearScope.Presentation] }];

        await rig.Dispatcher.ExecuteMacroAsync(new LiveMacroDefinition { Id = "m", Name = "m", Commands = [LiveCommandExecutor.ClearGroup("slides")] });

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload);
    }

    [TestMethod]
    public async Task A_macro_clear_all_goes_through_the_router_like_an_operator_clear()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("main"));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);

        DispatchReceipt receipt = await rig.Dispatcher.ExecuteMacroAsync(new LiveMacroDefinition { Id = "m", Name = "m", Commands = [LiveCommandExecutor.ClearAll()] });

        Assert.IsTrue(receipt.Succeeded);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload);
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[Slide].ClearOverride, "a macro clear sets the router's clear state");
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride);
    }

    [TestMethod]
    public async Task A_macro_batch_with_one_rejected_command_applies_nothing()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("main"));

        DispatchReceipt receipt = await rig.Dispatcher.ExecuteMacroAsync(new LiveMacroDefinition
        {
            Id = "m",
            Name = "m",
            Commands = [LiveCommandExecutor.ClearAll(), LiveCommandExecutor.NextBuild(new LayerId("missing-layer"), OutputLayerKind.Slide)],
        });

        Assert.IsFalse(receipt.Succeeded);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload, "the clear before the rejected command did not apply");
    }

    [TestMethod]
    public async Task A_rejected_take_keeps_the_clearing_frame_of_the_layer()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        rig.LayerStack.Replace(LayerTestStacks.Build(
            [LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide), LayerTestStacks.Custom(CustomMedia.Value, LayerContentKinds.Media)],
            change: layer => layer.Id == CustomSlide ? layer with { IsEnabled = false } : layer));
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride, "the disable cleared the layer");

        DispatchReceipt receipt = await rig.Dispatcher.DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest
        {
            PreparedSlideCue = SlideCue("lower"),
            TargetLayer = CustomSlide,
            ReleaseClearOverride = true,
        });

        Assert.IsFalse(receipt.Succeeded);
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride, "a rejected take does not release the clear override");
    }

    [TestMethod]
    public async Task End_live_resolves_the_layer_list_from_the_stack_at_the_time_of_the_clear()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("a.mp4"));

        DispatchReceipt receipt = await rig.Dispatcher.EndLiveAsync();

        Assert.IsTrue(receipt.Succeeded);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Media].Payload);
        Assert.IsEmpty(rig.Runtime.GetLiveMediaLayers());
    }

    // ── Routing and transitions on a custom layer (items 9, 13, 17) ─────────────────────────────

    [TestMethod]
    public async Task A_theme_variant_of_a_custom_layer_and_the_mask_layer_route_reach_the_frame()
    {
        LiveRig rig = new(stack: Stack(CustomSlide), configure: r =>
            r.Routing.ActiveLook.Routes =
            [
                new OutputLookFeedRouting
                {
                    FeedId = "main",
                    Layers =
                    [
                        new OutputLayerRouteDefinition { Layer = CustomSlide.Value, Enabled = true, ThemeVariantId = "dark" },
                        new OutputLayerRouteDefinition { Layer = BuiltInLayerIds.Mask, Enabled = true, MaskId = "m1" },
                    ],
                },
            ]);

        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);

        AudienceRenderFrame frame = rig.Adapter.FrameOf("main");
        RenderLayerDescriptor custom = frame.Layers.Single(layer => layer.Layer == CustomSlide);
        Assert.AreEqual("dark", ((PresentationRenderPayload)custom.Payload.Detail!).ThemeVariantId);
        RenderLayerDescriptor mask = frame.Layers.Single(layer => layer.Role == OutputLayerKind.Mask);
        Assert.AreEqual("m1", ((OverlayRenderPayload)mask.Payload.Detail!).OverlayId, "the route mask is in the frame");
        Assert.IsGreaterThan(frame.Layers.ToList().IndexOf(custom), frame.Layers.ToList().IndexOf(mask), "the mask draws above the custom layer");
    }

    [TestMethod]
    public async Task The_layer_default_transition_sits_between_the_cue_transition_and_the_global_default()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
            [LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide)],
            change: layer => layer.Id == CustomSlide ? layer with { DefaultTransitionId = "wipe" } : layer);
        LiveRig rig = new(stack: stack);

        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        Assert.AreEqual("wipe", rig.Runtime.Snapshot.LayerSlots[CustomSlide].Transition.Type, "no cue transition: the layer default");

        rig.Preparation.SlideTransition = new SlideTransition { Type = "zoom-in", Duration = 300 };
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower2"), targetLayer: CustomSlide);
        Assert.AreEqual("zoom-in", rig.Runtime.Snapshot.LayerSlots[CustomSlide].Transition.Type, "the cue transition wins");

        rig.Preparation.SlideTransition = null;
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        Assert.AreNotEqual("wipe", rig.Runtime.Snapshot.LayerSlots[Slide].Transition.Type, "a layer without a default does not borrow another layer's default");
    }

    [TestMethod]
    public async Task A_removed_layer_leaves_no_slot_and_a_clear_of_an_unknown_id_prunes_it()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);

        rig.LayerStack.Replace(LayerTestStacks.Build());

        Assert.IsFalse(rig.Runtime.Snapshot.LayerSlots.ContainsKey(CustomSlide));
        Assert.IsFalse(rig.Runtime.Snapshot.SessionState.Layers.ContainsKey(CustomSlide));
        DispatchReceipt receipt = await rig.Dispatcher.ClearLayersAsync([new LayerId("custom-never-existed")]);
        Assert.IsTrue(receipt.Succeeded);
        Assert.IsFalse(rig.Runtime.Snapshot.SessionState.Layers.ContainsKey(new LayerId("custom-never-existed")));
    }

    // ── Build steps on a custom slide layer (item 11) ───────────────────────────────────────────

    [TestMethod]
    public async Task NextBuild_targets_the_most_recent_live_slide_layer_and_accepts_a_layer_id()
    {
        LiveRig rig = new(stack: Stack(CustomSlide, CustomMedia));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("b-song"));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("b-lower"), targetLayer: CustomSlide);

        DispatchReceipt custom = await rig.Dispatcher.NextBuildAsync();
        Assert.IsTrue(custom.Succeeded, custom.Error);
        Assert.AreEqual(1, BuildIndex(rig, CustomSlide), "the most recently taken live slide layer advances");
        Assert.AreEqual(0, BuildIndex(rig, Slide));

        DispatchReceipt builtIn = await rig.Dispatcher.NextBuildAsync(Slide);
        Assert.IsTrue(builtIn.Succeeded, builtIn.Error);
        Assert.AreEqual(1, BuildIndex(rig, Slide));

        DispatchReceipt wrong = await rig.Dispatcher.NextBuildAsync(CustomMedia);
        Assert.IsFalse(wrong.Succeeded);
        StringAssert.Contains(wrong.Error, "does not accept slides");
        DispatchReceipt unknown = await rig.Dispatcher.NextBuildAsync(new LayerId("custom-gone"));
        Assert.IsFalse(unknown.Succeeded);
        StringAssert.Contains(unknown.Error, "was deleted");
    }

    // ── C743: slide actions and the live query reach custom layers ──────────────────────────────

    [TestMethod]
    public async Task Slide_actions_clearpresentation_clearmedia_and_clearall_reach_custom_layers_through_the_runtime()
    {
        LiveRig rig = new(stack: Stack(CustomSlide, CustomMedia));
        SlideActionExecutionService service = new(rig.Dispatcher, new FakeMacroLibrary(MacroCatalog.Empty), new FakeMacroAutomationService(), new FakeShowTimerService(), NullLogger<SlideActionExecutionService>.Instance);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("a.mp4"));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("b.mp4"), CustomMedia);

        service.ExecuteForSlide(new PresentationSlide { Actions = [new SlideActionDefinition { Type = "clearPresentation" }] });

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload, "the custom Slide layer clears with the role");
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride, "a role clear goes through the router like every clear");
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload);

        service.ExecuteForSlide(new PresentationSlide { Actions = [new SlideActionDefinition { Type = "clearMedia" }] });

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Media].Payload);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload);
        Assert.IsEmpty(rig.Runtime.GetLiveMediaLayers());

        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("again"), targetLayer: CustomSlide);
        service.ExecuteForSlide(new PresentationSlide { Actions = [new SlideActionDefinition { Type = "clearAll" }] });

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload, "Clear All uses the stack, not a Look group named clear-all");
    }

    [TestMethod]
    public async Task A_raw_clear_with_layers_goes_through_the_router_and_prunes_a_removed_layer()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);

        DispatchReceipt receipt = await rig.Dispatcher.DispatchAsync(LiveCommandExecutor.ClearLayers([CustomSlide, new LayerId("custom-never-existed")]));

        Assert.IsTrue(receipt.Succeeded, receipt.Error);
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride);
        Assert.IsFalse(rig.Runtime.Snapshot.SessionState.Layers.ContainsKey(new LayerId("custom-never-existed")));
    }

    [TestMethod]
    public async Task Release_of_a_layer_that_is_disabled_or_unknown_fails_and_a_valid_release_composes_again()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        await rig.Dispatcher.ClearLayersAsync([CustomSlide]);
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride);

        DispatchReceipt unknown = await rig.Dispatcher.ReleaseClearedLayersAsync([new LayerId("custom-gone")]);
        DispatchReceipt released = await rig.Dispatcher.ReleaseClearedLayersAsync([CustomSlide]);

        Assert.IsFalse(unknown.Succeeded);
        StringAssert.Contains(unknown.Error, "custom-gone");
        Assert.IsTrue(released.Succeeded);
        Assert.IsFalse(rig.Runtime.Snapshot.LayerSlots[CustomSlide].ClearOverride);
    }

    // ── Round 1 revisions ───────────────────────────────────────────────────────────────────────

    [TestMethod]
    public async Task A_late_end_of_media_A_after_a_retake_of_media_B_on_the_same_layer_does_not_clear_B()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("a.mp4", end: MediaEndBehavior.ClearAfterLastFrame), CustomMedia);
        FakeMediaSlotBinding shared = rig.Adapter.BindingOf(CustomMedia);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("b.mp4", end: MediaEndBehavior.ClearAfterLastFrame), CustomMedia);
        Assert.AreSame(shared, rig.Adapter.BindingOf(CustomMedia), "the retake reuses the shared player");

        shared.RaisePlaybackEnded(@"C:\media\a.mp4");

        Assert.AreEqual(@"C:\media\b.mp4", rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload!.Id, "the end of A does not clear B");
        Assert.IsFalse(rig.Runtime.Snapshot.LayerSlots[CustomMedia].ClearOverride);

        shared.RaisePlaybackEnded(@"C:\media\b.mp4");

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "the end of B clears B");
    }

    [TestMethod]
    public async Task A_still_image_on_another_media_layer_does_not_take_the_transport_from_a_playing_video()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        MediaTransportService transport = new(rig.Runtime);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("walk-in.mp4"));

        await rig.Dispatcher.DispatchMediaCueAsync(Image("logo.png"), CustomMedia);

        Assert.AreEqual(Media, transport.ActiveMediaLayer, "the video keeps the transport");
        Assert.AreSequenceEqual(new[] { Media }, transport.LiveMediaLayers.Select(option => option.Layer), "an image layer is not in the picker");
        Assert.AreEqual("walk-in", transport.GetDisplay(MediaPlaybackTarget.MediaFiles).Name);
        await transport.PauseAsync(MediaPlaybackTarget.MediaFiles);
        Assert.IsFalse(rig.Adapter.BindingOf(Media).IsPlaying);
    }

    [TestMethod]
    public async Task A_chosen_media_layer_that_stops_being_live_is_forgotten()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        MediaTransportService transport = new(rig.Runtime);
        await rig.Dispatcher.DispatchMediaCueAsync(Video("walk-in.mp4"));
        await rig.Dispatcher.DispatchMediaCueAsync(Video("lobby.mp4"), CustomMedia);
        transport.SelectedMediaLayer = CustomMedia;
        await rig.Dispatcher.ClearLayersAsync([CustomMedia]);

        Assert.AreEqual(Media, transport.GetSnapshot(MediaPlaybackTarget.MediaFiles).LiveMediaLayers.Single().Layer);

        Assert.IsNull(transport.SelectedMediaLayer, "a later take on the cleared layer does not silently regain the choice");
    }

    [TestMethod]
    public async Task An_apply_that_never_completes_fails_the_receipt_and_releases_the_apply_queue()
    {
        LiveRig rig = new();
        rig.Runtime.ApplyTimeout = TimeSpan.FromMilliseconds(200);
        rig.Adapter.HangNextApply = true;

        DispatchReceipt hung = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("old"));
        DispatchReceipt next = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("new"));

        Assert.IsFalse(hung.Succeeded);
        StringAssert.Contains(hung.Error, "timed out", StringComparison.OrdinalIgnoreCase);
        Assert.IsTrue(next.Succeeded, next.Error);
        Assert.AreEqual("new", rig.Adapter.AppliedSlidePayloads[^1]);
    }

    [TestMethod]
    public async Task A_frame_that_a_newer_frame_replaces_starts_no_further_step_and_reports_a_note()
    {
        LiveRig rig = new(stack: Stack(CustomMedia));
        rig.Adapter.SlowBind = true;

        Task<DispatchReceipt> older = rig.Dispatcher.DispatchMediaCueAsync(Video("slow.mp4"), CustomMedia);
        await rig.WaitUntilAsync(() => rig.Adapter.BindStarted);
        rig.Adapter.SlowBind = false;
        Task<DispatchReceipt> newer = rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        await Task.Delay(200);
        Assert.AreEqual(0, rig.Adapter.ApplyCount, "the running bind is not stopped halfway");
        rig.Adapter.ReleaseBind();
        DispatchReceipt olderReceipt = await older.WaitAsync(TimeSpan.FromSeconds(5));
        DispatchReceipt newerReceipt = await newer.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.IsTrue(newerReceipt.Succeeded, newerReceipt.Error);
        Assert.IsTrue(olderReceipt.Succeeded, olderReceipt.Error);
        Assert.AreEqual(CuePipelineRuntime.SupersededNote, olderReceipt.Note);
        Assert.AreEqual(1, rig.Adapter.ApplyCount, "only the newer frame reached the adapter");
    }

    [TestMethod]
    public async Task The_live_slide_query_reads_the_most_recent_live_slide_layer_not_only_the_built_in_one()
    {
        LiveRig rig = new(stack: Stack(CustomSlide));
        LiveSessionQueryService query = new(rig.Runtime, rig.Routing, rig.LayerStack);

        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        Assert.AreEqual("song", query.Current.LiveSlideId);

        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        Assert.AreEqual("lower", query.Current.LiveSlideId);
        Assert.AreEqual(Presentation, query.Current.LivePresentationPath);

        await rig.Dispatcher.ClearLayersAsync([CustomSlide]);
        Assert.AreEqual("song", query.Current.LiveSlideId, "with the custom layer cleared, the built-in slide is live");
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────────────────

    private static int BuildIndex(LiveRig rig, LayerId layer) =>
        ((PresentationRenderPayload)rig.Runtime.Snapshot.SessionState.Layers[layer].Payload!.Detail!).BuildIndex;

    private static LayerStackDefinition Stack(params LayerId[] custom) => LayerTestStacks.Build(
        custom.Select(id => id == Both
                ? LayerTestStacks.Custom(id.Value, LayerContentKinds.Slide | LayerContentKinds.Media | LayerContentKinds.Image)
                : id == Stills
                    ? LayerTestStacks.Custom(id.Value, LayerContentKinds.Image)
                    : id == CustomSlide
                        ? LayerTestStacks.Custom(id.Value, LayerContentKinds.Slide)
                        : LayerTestStacks.Custom(id.Value, LayerContentKinds.Media | LayerContentKinds.Image))
            .ToArray());

    private static PreparedSlideCue SlideCue(string slideId) => new()
    {
        PresentationPath = Presentation,
        SlideId = slideId,
        InstanceKey = slideId,
    };

    private static PreparedMediaCue Video(
        string name,
        MediaCueRole role = MediaCueRole.Background,
        MediaEndBehavior end = MediaEndBehavior.HoldLastFrame,
        bool loop = false,
        bool playNext = false) => new()
        {
            Media = new OutputLayerMedia
            {
                MediaId = @"C:\media\" + name,
                DisplayName = Path.GetFileNameWithoutExtension(name),
                MediaType = "video",
                ResolvedSourcePath = @"C:\media\" + name,
                Role = role,
                EndBehavior = end,
                Loop = loop,
                PlayNext = playNext,
            },
        };

    private static PreparedMediaCue Image(string name) => new()
    {
        Media = new OutputLayerMedia
        {
            MediaId = @"C:\media\" + name,
            DisplayName = Path.GetFileNameWithoutExtension(name),
            MediaType = "image",
            ResolvedSourcePath = @"C:\media\" + name,
        },
    };

    private static PreparedCueRecord SlideRecord(string slideId, LayerId target, SlideTransition? transition = null)
    {
        bool builds = slideId.StartsWith("b-", StringComparison.Ordinal);
        string[] steps = builds ? ["layer-a", "layer-b", "layer-c"] : [];
        HashSet<string> initially = steps.ToHashSet(StringComparer.OrdinalIgnoreCase);
        IReadOnlySet<string> visible = FrozenSlidePayloadMutation.ComputeVisibleLayerIds(initially, steps, builds ? 0 : -1);
        return new PreparedCueRecord
        {
            Target = target,
            Role = OutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = slideId },
            Transition = transition,
            Payload = new RenderPayloadDescriptor
            {
                Id = slideId,
                Kind = RenderPayloadKind.Presentation,
                DisplayName = slideId,
                Detail = new PresentationRenderPayload
                {
                    PresentationPath = Presentation,
                    SlideId = slideId,
                    BuildIndex = builds ? 0 : -1,
                    BuildStepLayerIds = steps,
                    InitiallyVisibleLayerIds = initially,
                    VisibleLayerIds = visible,
                    Scene = new SlideScene
                    {
                        Id = "scene:" + slideId,
                        Version = "v1",
                        Nodes = steps.Select(step => (SlideSceneNode)new TextSceneNode
                        {
                            Id = "node-" + step,
                            SourceReference = "slideLayer:" + step,
                            IsVisible = visible.Contains(step),
                        }).ToArray(),
                    },
                },
            },
        };
    }

    private static PreparedCueRecord LiveInputRecord(string id) => new()
    {
        Target = new LayerId(BuiltInLayerIds.LiveVideo),
        Role = OutputLayerKind.LiveVideo,
        ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = id },
        Payload = new RenderPayloadDescriptor
        {
            Id = id,
            Kind = RenderPayloadKind.LiveVideo,
            DisplayName = id,
            SourceReference = id,
            Detail = new LiveVideoRenderPayload { SourceId = id },
        },
    };

    private static PreparedCueRecord MediaRecord(PreparedMediaCue cue, LayerId target) => new()
    {
        Target = target,
        Role = cue.LayerKind,
        ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = cue.Media.MediaId },
        Payload = new RenderPayloadDescriptor
        {
            Id = cue.Media.MediaId,
            Kind = string.Equals(cue.Media.MediaType, "image", StringComparison.OrdinalIgnoreCase) ? RenderPayloadKind.Image : RenderPayloadKind.Video,
            DisplayName = cue.Media.DisplayName ?? string.Empty,
            Detail = new MediaRenderPayload { Media = cue.Media, Target = cue.Target },
        },
    };

    /// <summary>A runtime with one audience screen, a capturing adapter, and a preparation double that builds records for any cue.</summary>
    private sealed class LiveRig
    {
        public LiveRig(
            LayerStackDefinition? stack = null,
            IRenderFrameResolver? resolver = null,
            Action<LiveRig>? configure = null)
        {
            Routing = PipelineTestRuntime.CreateDefaultRouting();
            Routing.ActiveLook.Routes = [];
            LayerStack = new FakeLayerStackService(stack);
            Adapter = new CapturingAdapter();
            Preparation = new RigPreparation();

            FakeCuePreparationCoordinator preparation = new();
            preparation.PrepareSlideAsyncHandler = (cue, _) =>
                Task.FromResult<PreparedCueRecord?>(SlideRecord(cue.SlideId, BuiltInLayerIds.For(cue.LayerKind), Preparation.SlideTransition) with { Role = cue.LayerKind });
            preparation.PrepareAsyncHandler = (request, _) => Task.FromResult<PreparedCueRecord?>(request.CueKind == CueKind.LiveVideo && request.ContentRef.Id == "cam1" ? LiveInputRecord("cam1") : null);
            preparation.PrepareMediaAsyncHandler = (cue, _) =>
                Task.FromResult<PreparedCueRecord?>(MediaRecord(cue, BuiltInLayerIds.For(cue.LayerKind)));

            configure?.Invoke(this);
            Runtime = PipelineTestRuntime.Create(
                routing: Routing,
                preparation: preparation,
                topology: Topology(),
                audienceAdapters: [Adapter],
                frameResolver: resolver,
                layerStack: LayerStack);
            Dispatcher = new CueDispatcher(Runtime);
        }

        public FakeOutputRoutingService Routing { get; }

        public FakeLayerStackService LayerStack { get; }

        public CapturingAdapter Adapter { get; }

        public RigPreparation Preparation { get; }

        public CuePipelineRuntime Runtime { get; }

        public CueDispatcher Dispatcher { get; }

        public async Task WaitUntilAsync(Func<bool> condition)
        {
            for (int attempt = 0; attempt < 200 && !condition(); attempt++)
                await Task.Delay(10);

            Assert.IsTrue(condition(), "the condition did not hold within two seconds");
        }

        private static FakeOutputTopologyService Topology()
        {
            FakeOutputTopologyService topology = new();
            OutputTopologySnapshot snapshot = new()
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    ["main"] = new OutputScreen { Id = "main", Name = "Main", Kind = OutputScreenKind.Audience },
                },
            };
            topology.GetSnapshotHandler = () => snapshot;
            return topology;
        }
    }

    private sealed class RigPreparation
    {
        public SlideTransition? SlideTransition { get; set; }
    }

    /// <summary>Records applied frames and hands out one shared player for each layer, like the host (I159).</summary>
    private sealed class CapturingAdapter : IAudienceHostAdapter
    {
        private readonly Dictionary<string, AudienceRenderFrame> _frames = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<LayerId, FakeMediaSlotBinding> _bindings = [];
        private readonly List<string> _appliedSlidePayloads = [];

        public event EventHandler<HostHealthEvent>? HostHealthRaised
        {
            add { }
            remove { }
        }

        /// <summary>When true, the next frame apply never completes.</summary>
        public bool HangNextApply { get; set; }

        /// <summary>When true, a media bind waits until its token is cancelled.</summary>
        public bool SlowBind { get; set; }

        /// <summary>When true, each take gets its own player, and that player names the slot of a different screen.</summary>
        public bool PlayerPerTakeOnAnotherScreen { get; set; }

        public bool BindStarted { get; private set; }

        public int ApplyCount { get; private set; }

        private readonly TaskCompletionSource _bindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ReleaseBind() => _bindGate.TrySetResult();

        public IReadOnlyList<string> AppliedSlidePayloads
        {
            get
            {
                lock (_frames)
                    return _appliedSlidePayloads.ToArray();
            }
        }

        public FakeMediaSlotBinding BindingOf(LayerId layer)
        {
            lock (_frames)
                return _bindings[layer];
        }

        public AudienceRenderFrame FrameOf(string screenId)
        {
            lock (_frames)
                return _frames[screenId];
        }

        public IReadOnlyList<LayerId> LayersOf(string screenId)
        {
            lock (_frames)
                return _frames.TryGetValue(screenId, out AudienceRenderFrame? frame) ? frame.Layers.Select(layer => layer.Layer).ToArray() : [];
        }

        public Task EnsureSurfacesAsync(ScreenConfiguration configuration, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task ShutdownAsync(string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task ApplyFrameAsync(AudienceRenderFrame frame, CancellationToken cancellationToken = default)
        {
            if (HangNextApply)
            {
                HangNextApply = false;
                return new TaskCompletionSource().Task;
            }

            lock (_frames)
            {
                _frames[frame.ScreenId] = frame;
                ApplyCount++;
                RenderLayerDescriptor? slide = frame.Layers.FirstOrDefault(layer => layer.Layer.Value == BuiltInLayerIds.Slide);
                if (slide?.Payload.Id is { } id && slide.IsVisible && slide.ClearState == LayerClearState.None)
                    _appliedSlidePayloads.Add(id);
            }

            return Task.CompletedTask;
        }

        public async Task<IMediaSlotBinding?> BindMediaSlotAsync(LayerSlotId slotId, RenderPayloadDescriptor payload, CancellationToken cancellationToken = default)
        {
            if (SlowBind)
            {
                BindStarted = true;
                // A host bind that is running always finishes; the test releases it.
                await _bindGate.Task;
            }

            lock (_frames)
            {
                if (PlayerPerTakeOnAnotherScreen)
                {
                    string player = $"player-{slotId.Layer.Value}-take-{payload.TakeId}";
                    if (_bindings.TryGetValue(slotId.Layer, out FakeMediaSlotBinding? same) && same.PlayerId == player)
                        return same;

                    FakeMediaSlotBinding perTake = new(LayerSlotId.For($"screen-{payload.TakeId}", slotId.Layer), player);
                    _bindings[slotId.Layer] = perTake;
                    return perTake;
                }

                if (!_bindings.TryGetValue(slotId.Layer, out FakeMediaSlotBinding? binding))
                {
                    binding = new FakeMediaSlotBinding(slotId, "player-" + slotId.Layer.Value);
                    _bindings[slotId.Layer] = binding;
                }

                return binding;
            }
        }
    }

    /// <summary>A frame resolver that blocks one compose until the test releases it, so an older frame reaches the apply step late.</summary>
    private sealed class BlockingFrameResolver : IRenderFrameResolver
    {
        private readonly BackendRenderFrameResolver _inner = new();
        private readonly ManualResetEventSlim _blocked = new(false);
        private readonly ManualResetEventSlim _release = new(false);
        private int _armed;

        public void BlockNextCompose() => Interlocked.Exchange(ref _armed, 1);

        public void WaitUntilBlocked() => Assert.IsTrue(_blocked.Wait(TimeSpan.FromSeconds(5)), "the older compose never started");

        public void Release() => _release.Set();

        public RenderFrameSet Resolve(LiveRenderSessionState state)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 1)
            {
                _blocked.Set();
                Assert.IsTrue(_release.Wait(TimeSpan.FromSeconds(5)), "the older compose was never released");
            }

            return _inner.Resolve(state);
        }
    }
}
