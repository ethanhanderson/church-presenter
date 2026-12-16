using ChurchPresenter.App.Tests.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

/// <summary>
/// Custom layers on the live path targeting, storage, clearing, and composing by <see cref="LayerId"/>.
/// Covers I153, I154, I155, I157, I158 against the real <see cref="CuePipelineRuntime"/>.
/// </summary>
[TestClass]
public sealed class CustomLayerRuntimeTests
{
    private const string Presentation = @"C:\shows\service.cpres";
    private static readonly LayerId Slide = new(BuiltInLayerIds.Slide);
    private static readonly LayerId CustomSlide = new("custom-second-slide");
    private static readonly LayerId CustomMedia = new("custom-lobby-media");

    [TestMethod]
    public async Task A_take_to_a_custom_slide_layer_and_a_take_to_the_built_in_slide_layer_are_live_at_once()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));

        DispatchReceipt custom = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        DispatchReceipt builtIn = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));

        Assert.IsTrue(custom.Succeeded && builtIn.Succeeded);
        Assert.AreEqual("lower", rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload!.Id);
        Assert.AreEqual("song", rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload!.Id);
        Assert.AreEqual(OutputLayerKind.Slide, rig.Runtime.Snapshot.LayerSlots[CustomSlide].Role);
        Assert.AreEqual(CustomSlide, rig.Runtime.Snapshot.LayerSlots[CustomSlide].PreparedCue!.Target);

        // Both layers draw in the frame, in stack order: the built-in slide layer, then the custom layer above it.
        Assert.AreSequenceEqual(new[] { Slide, CustomSlide }, rig.Adapter.LayersOf("main"));
    }

    [TestMethod]
    public async Task A_custom_media_layer_routed_to_one_screen_appears_only_in_that_frame()
    {
        Rig rig = new(rig =>
        {
            rig.Stack(CustomStack());
            rig.Route("main", enabled: true);
            rig.Route("stream", enabled: false);
        });

        DispatchReceipt receipt = await rig.Dispatcher.DispatchMediaCueAsync(VideoCue(), CustomMedia);

        Assert.IsTrue(receipt.Succeeded, receipt.Error);
        CollectionAssert.Contains(rig.Adapter.LayersOf("main").ToList(), CustomMedia);
        CollectionAssert.DoesNotContain(rig.Adapter.LayersOf("stream").ToList(), CustomMedia);
        Assert.AreEqual(OutputLayerKind.Media, rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Role);
    }

    [TestMethod]
    public async Task I153_a_take_to_a_layer_that_does_not_accept_the_content_is_rejected_and_not_moved()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));

        DispatchReceipt receipt = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"), targetLayer: CustomMedia);

        Assert.IsFalse(receipt.Succeeded);
        StringAssert.Contains(receipt.Error, "does not accept slides");
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload);
    }

    [TestMethod]
    public async Task I155_a_take_to_a_disabled_layer_is_rejected_and_changes_no_slot()
    {
        Rig rig = new(rig => rig.Stack(CustomStack(disable: [CustomSlide, Slide])));

        DispatchReceipt custom = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        DispatchReceipt builtIn = await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));

        Assert.IsFalse(custom.Succeeded);
        Assert.IsFalse(builtIn.Succeeded, "a take with no target to a disabled built-in layer is rejected, not moved (C741)");
        StringAssert.Contains(builtIn.Error, "is turned off");
        Assert.IsTrue(rig.Runtime.Snapshot.SessionState.Layers.Values.All(state => state.Payload is null));
    }

    [TestMethod]
    public async Task I155_a_raw_layer_payload_command_to_a_disabled_layer_is_rejected()
    {
        Rig rig = new(rig => rig.Stack(CustomStack(disable: [CustomSlide])));
        LiveCommand command = LiveCommandExecutor.SetLayerPayload(
            CustomSlide, OutputLayerKind.Slide, SlideRecord("lower", CustomSlide).Payload);

        DispatchReceipt receipt = await rig.Dispatcher.DispatchAsync(command);

        Assert.IsFalse(receipt.Succeeded);
        Assert.AreEqual(command.Id, receipt.CommandId);
        Assert.IsFalse(rig.Runtime.Snapshot.SessionState.Layers.ContainsKey(CustomSlide));
    }

    [TestMethod]
    public async Task I155_a_rejected_batch_take_runs_no_companion_command()
    {
        Rig rig = new(rig => rig.Stack(CustomStack(disable: [CustomSlide])));
        LiveCommand companion = LiveCommandExecutor.SetOverlay(new ChurchPresenter.Backend.Overlays.OverlayContentState
        {
            Id = "logo",
            Name = "logo",
            Kind = ChurchPresenter.Backend.Overlays.OverlayContentKind.Prop,
            IsVisible = true,
        });

        DispatchReceipt receipt = await rig.Dispatcher.DispatchSlideTakeBatchAsync(new SlideTakeBatchRequest
        {
            PreparedSlideCue = SlideCue("lower"),
            TargetLayer = CustomSlide,
            CompanionCommands = [companion],
        });

        Assert.IsFalse(receipt.Succeeded);
        Assert.IsEmpty(rig.Runtime.Snapshot.SessionState.GeneratedState.Props);
    }

    [TestMethod]
    public async Task I154_a_stack_edit_that_removes_a_live_layer_clears_it()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));

        rig.LayerStack.Replace(LayerTestStacks.Build());

        // The clear runs through the serial path before the stack edit returns to its caller.
        // A removed layer leaves no slot and no state behind (I154, C743); the frame no longer lists it.
        Assert.IsFalse(rig.Runtime.Snapshot.SessionState.Layers.ContainsKey(CustomSlide));
        Assert.IsFalse(rig.Runtime.Snapshot.LayerSlots.ContainsKey(CustomSlide));
        CollectionAssert.DoesNotContain(rig.Adapter.LayersOf("main").ToList(), CustomSlide);
        Assert.AreEqual("song", rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload!.Id, "other layers stay live");
    }

    [TestMethod]
    public async Task I154_a_stack_edit_that_disables_a_live_layer_clears_it()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));

        rig.LayerStack.Replace(LayerTestStacks.Build([LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide), LayerTestStacks.Custom(CustomMedia.Value, LayerContentKinds.Media)], change: layer => layer.Id == Slide ? layer with { IsEnabled = false } : layer));

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload);
        Assert.IsTrue(rig.Runtime.Snapshot.LayerSlots[Slide].ClearOverride);
    }

    [TestMethod]
    public async Task I154_a_reorder_changes_the_frame_order_without_clearing_content()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("song"));
        LayerStackDefinition before = rig.LayerStack.Current;
        List<LayerDefinition> reordered = before.VisualBottomToTop.Where(layer => layer.Id != CustomSlide).ToList();
        reordered.Insert(0, before.Find(CustomSlide)!);

        rig.LayerStack.Replace(LayerStackDefinition.TryCreate(before.Version + 1, reordered, before.Audio).Stack!);
        await Task.Yield();

        Assert.AreEqual("lower", rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload!.Id);
        Assert.AreSequenceEqual(new[] { CustomSlide, Slide }, rig.Adapter.LayersOf("main"));
    }

    [TestMethod]
    public async Task I158_end_live_clears_every_layer_of_the_stack_including_custom_layers()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        await rig.Dispatcher.DispatchMediaCueAsync(VideoCue(), CustomMedia);

        DispatchReceipt receipt = await rig.Dispatcher.EndLiveAsync();

        Assert.IsTrue(receipt.Succeeded);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload);
    }

    [TestMethod]
    public async Task I158_a_clear_group_scope_reaches_custom_layers_of_that_role()
    {
        Rig rig = new(rig =>
        {
            rig.Stack(CustomStack());
            rig.Routing.ActiveLook.ClearGroups = [new OutputLookClearGroupDefinition { Id = "slides", Name = "Slides", Scopes = [OutputClearScope.Presentation] }];
        });
        await rig.Dispatcher.DispatchSlideCueAsync(SlideCue("lower"), targetLayer: CustomSlide);
        await rig.Dispatcher.DispatchMediaCueAsync(VideoCue(), CustomMedia);

        await rig.Dispatcher.ClearGroupAsync("slides");

        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload);
        Assert.IsNotNull(rig.Runtime.Snapshot.SessionState.Layers[CustomMedia].Payload, "a Slide scope does not clear a media layer");
    }

    [TestMethod]
    public async Task I153_a_presentation_destination_layer_is_the_target_when_the_caller_names_none()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));
        PreparedSlideCue cue = SlideCue("lower") with { Presentation = DocumentWithDestination(CustomSlide.Value) };

        DispatchReceipt receipt = await rig.Dispatcher.DispatchSlideCueAsync(cue);

        Assert.IsTrue(receipt.Succeeded, receipt.Error);
        Assert.AreEqual("lower", rig.Runtime.Snapshot.SessionState.Layers[CustomSlide].Payload!.Id);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload);
    }

    [TestMethod]
    public void I153_the_target_precedence_is_explicit_layer_then_manifest_then_cue_kind()
    {
        PreparedSlideCue withManifest = SlideCue("a") with { Presentation = DocumentWithDestination("Custom-Second-Slide") };
        PreparedSlideCue badManifest = SlideCue("a") with { Presentation = DocumentWithDestination("not a layer") };
        PreparedSlideCue announcement = withManifest with { LayerKind = OutputLayerKind.Announcements };

        Assert.AreEqual(CustomMedia, CuePipelineRuntime.SlideTargetRequest(withManifest, CustomMedia));
        Assert.AreEqual(CustomSlide, CuePipelineRuntime.SlideTargetRequest(withManifest, null), "the manifest id is normalized");
        // C743 (I153): an invalid manifest id no longer falls back to the default layer. The take is rejected (see the next test).
        Assert.AreEqual("not a layer", CuePipelineRuntime.InvalidDestination(badManifest, null));
        Assert.IsNull(CuePipelineRuntime.InvalidDestination(badManifest, CustomSlide), "an explicit layer wins over the manifest");
        Assert.IsNull(CuePipelineRuntime.InvalidDestination(withManifest, null), "a valid id is not invalid");
        Assert.IsNull(CuePipelineRuntime.InvalidDestination(SlideCue("a"), null), "no manifest id is not invalid");
        Assert.IsNull(CuePipelineRuntime.SlideTargetRequest(SlideCue("a"), null));
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Announcements), CuePipelineRuntime.SlideTargetRequest(announcement, null), "an Announcements cue keeps its lane");
    }

    [TestMethod]
    public async Task I153_a_manifest_destination_that_does_not_accept_slides_rejects_the_take()
    {
        Rig rig = new(rig => rig.Stack(CustomStack()));
        PreparedSlideCue cue = SlideCue("lower") with { Presentation = DocumentWithDestination(CustomMedia.Value) };

        DispatchReceipt receipt = await rig.Dispatcher.DispatchSlideCueAsync(cue);

        Assert.IsFalse(receipt.Succeeded);
        Assert.IsNull(rig.Runtime.Snapshot.SessionState.Layers[Slide].Payload, "never moved to the slide layer (I153)");
    }

    private static LayerStackDefinition CustomStack(IEnumerable<LayerId>? disable = null)
    {
        HashSet<LayerId> off = [.. disable ?? []];
        return LayerTestStacks.Build(
            [
                LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide),
                LayerTestStacks.Custom(CustomMedia.Value, LayerContentKinds.Media | LayerContentKinds.Image),
            ],
            change: layer => off.Contains(layer.Id) ? layer with { IsEnabled = false } : layer);
    }

    private static PreparedSlideCue SlideCue(string slideId) => new()
    {
        PresentationPath = Presentation,
        SlideId = slideId,
        InstanceKey = slideId,
    };

    private static PreparedMediaCue VideoCue() => new()
    {
        Media = new OutputLayerMedia
        {
            MediaId = @"C:\media\lobby.mp4",
            DisplayName = "Lobby",
            MediaType = "video",
            ResolvedSourcePath = @"C:\media\lobby.mp4",
        },
    };

    private static PresentationDocument DocumentWithDestination(string destination) => new()
    {
        Manifest = new PresentationManifestDto { PresentationId = "p1", DestinationLayerId = destination },
    };

    private static PreparedCueRecord SlideRecord(string slideId, LayerId target) => new()
    {
        Target = target,
        Role = OutputLayerKind.Slide,
        ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = slideId },
        Payload = new RenderPayloadDescriptor
        {
            Id = slideId,
            Kind = RenderPayloadKind.Presentation,
            DisplayName = slideId,
            Detail = new PresentationRenderPayload { PresentationPath = Presentation, SlideId = slideId },
        },
    };

    /// <summary>A runtime with two audience screens, a capturing adapter, and a preparation double that builds records for any cue.</summary>
    private sealed class Rig
    {
        public Rig(Action<Rig> configure)
        {
            Routing = PipelineTestRuntime.CreateDefaultRouting();
            Routing.ActiveLook.Routes = [];
            LayerStack = new FakeLayerStackService();
            Adapter = new CapturingAdapter();

            FakeCuePreparationCoordinator preparation = new();
            preparation.PrepareSlideAsyncHandler = (cue, _) =>
                Task.FromResult<PreparedCueRecord?>(SlideRecord(cue.SlideId, BuiltInLayerIds.For(cue.LayerKind)) with { Role = cue.LayerKind });
            preparation.PrepareMediaAsyncHandler = (cue, _) => Task.FromResult<PreparedCueRecord?>(new PreparedCueRecord
            {
                Target = BuiltInLayerIds.For(cue.LayerKind),
                Role = cue.LayerKind,
                ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = cue.Media.MediaId },
                Payload = new RenderPayloadDescriptor
                {
                    Id = cue.Media.MediaId,
                    Kind = RenderPayloadKind.Video,
                    DisplayName = "Lobby",
                    Detail = new MediaRenderPayload { Media = cue.Media, Target = cue.Target },
                },
            });

            configure(this);
            Runtime = PipelineTestRuntime.Create(
                routing: Routing,
                preparation: preparation,
                topology: Topology(),
                audienceAdapters: [Adapter],
                layerStack: LayerStack);
            Dispatcher = new CueDispatcher(Runtime);
        }

        public FakeOutputRoutingService Routing { get; }

        public FakeLayerStackService LayerStack { get; }

        public CapturingAdapter Adapter { get; }

        public CuePipelineRuntime Runtime { get; }

        public CueDispatcher Dispatcher { get; }

        public void Stack(LayerStackDefinition stack) => LayerStack.Replace(stack);

        /// <summary>Routes the custom media layer on or off for one feed.</summary>
        public void Route(string feedId, bool enabled) =>
            Routing.ActiveLook.Routes.Add(new OutputLookFeedRouting
            {
                FeedId = feedId,
                Layers = [new OutputLayerRouteDefinition { Layer = CustomMedia.Value, Enabled = enabled }],
            });

        private static FakeOutputTopologyService Topology()
        {
            FakeOutputTopologyService topology = new();
            OutputTopologySnapshot snapshot = new()
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    ["main"] = new OutputScreen { Id = "main", Name = "Main", Kind = OutputScreenKind.Audience },
                    ["stream"] = new OutputScreen { Id = "stream", Name = "Stream", Kind = OutputScreenKind.Audience },
                },
            };
            topology.GetSnapshotHandler = () => snapshot;
            return topology;
        }
    }

    private sealed class CapturingAdapter : IAudienceHostAdapter
    {
        private readonly Dictionary<string, AudienceRenderFrame> _frames = new(StringComparer.OrdinalIgnoreCase);

        public event EventHandler<HostHealthEvent>? HostHealthRaised
        {
            add { }
            remove { }
        }

        /// <summary>The ids of the layers in the last frame of a screen, in draw order.</summary>
        public IReadOnlyList<LayerId> LayersOf(string screenId) =>
            _frames.TryGetValue(screenId, out AudienceRenderFrame? frame) ? frame.Layers.Select(layer => layer.Layer).ToArray() : [];

        public Task EnsureSurfacesAsync(ScreenConfiguration configuration, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task ShutdownAsync(string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task ApplyFrameAsync(AudienceRenderFrame frame, CancellationToken cancellationToken = default)
        {
            lock (_frames)
                _frames[frame.ScreenId] = frame;

            return Task.CompletedTask;
        }

        public Task<IMediaSlotBinding?> BindMediaSlotAsync(LayerSlotId slotId, RenderPayloadDescriptor payload, CancellationToken cancellationToken = default) =>
            Task.FromResult<IMediaSlotBinding?>(null);
    }
}
