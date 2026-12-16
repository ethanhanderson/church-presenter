using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Rendering;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.App.Tests.Reference;

/// <summary>
/// Audience/stage frame resolution, Looks, and layer clears from
/// the output part of the runtime area in <c>REPO_MAP.md</c> and
/// the runtime area of <c>REPO_MAP.md</c>.
/// </summary>
[ReferenceArea(ReferenceAreas.OutputRouting)]
[TestClass]
public sealed class OutputRoutingReferenceTests
{
    [TestMethod]
    public void Screen_mapping_allows_zero_one_and_many_endpoints()
    {
        Dictionary<string, OutputEndpoint> endpoints = new(StringComparer.OrdinalIgnoreCase)
        {
            ["main-monitor"] = new OutputEndpoint
            {
                Id = "main-monitor",
                Name = "Main Monitor",
                Kind = OutputEndpointKind.LocalDisplay,
                Capabilities = EndpointCapability.LocalWindow,
                Health = EndpointHealth.Connected,
            },
            ["stream-placeholder"] = OutputEndpoint.Placeholder("stream-placeholder", "Stream Setup"),
        };

        ScreenMapping zero = new() { ScreenId = "lobby" };
        ScreenMapping one = new() { ScreenId = "main", EndpointIds = ["main-monitor"] };
        ScreenMapping many = new() { ScreenId = "stream", EndpointIds = ["main-monitor", "stream-placeholder"] };

        Assert.IsEmpty(zero.ResolveEndpoints(endpoints));
        Assert.ContainsSingle(endpoint => endpoint.Id == "main-monitor", one.ResolveEndpoints(endpoints));
        Assert.HasCount(2, many.ResolveEndpoints(endpoints));
    }

    [TestMethod]
    public void Placeholder_endpoint_participates_without_monitor_or_window()
    {
        OutputEndpoint placeholder = OutputEndpoint.Placeholder("placeholder-main", "Main Placeholder");
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
            ],
            endpoints:
            [
                placeholder,
            ],
            mappings:
            [
                new ScreenMapping { ScreenId = "main", EndpointIds = [placeholder.Id] },
            ]);

        RenderFrameSet frames = ComposeFrames(state);

        Assert.AreEqual(OutputEndpointKind.Placeholder, placeholder.Kind);
        Assert.IsNull(placeholder.NativeId);
        Assert.AreEqual(EndpointHealth.Placeholder, placeholder.Health);
        Assert.AreSequenceEqual(new string[] { "placeholder-main" }, frames.AudienceFrames["main"].Diagnostics.EndpointIds);
    }

    [TestMethod]
    public void Slide_scene_compiler_preserves_gradient_background_attributes()
    {
        PresentationProject project = new()
        {
            Manifest = new PresentationManifest { PresentationId = "presentation-1" },
        };
        PresentationSlide slide = new()
        {
            Id = "slide-1",
            Background = new GradientSlideBackground
            {
                Angle = 35,
                Stops =
                [
                    new GradientStop { Color = "#112233", Position = 0 },
                    new GradientStop { Color = "#445566", Position = 100 },
                ],
            },
        };

        SceneCompileResult result = new SlideSceneCompiler().Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = slide,
            Intent = RenderIntent.AudienceOutput,
        });

        Assert.AreEqual("gradient", result.Scene.Background.Color);
        Assert.AreEqual<double?>(35, result.Scene.Background.GradientAngle);
        Assert.IsTrue(Sequences.ContainsInOrder(
            result.Scene.Background.GradientStops.Select(stop => (stop.Color, stop.Position)),
            [("#112233", 0), ("#445566", 100)]));
    }

    [TestMethod]
    public void Look_routes_layers_per_audience_screen()
    {
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
                AudienceScreen("stream"),
            ],
            layers: ActiveLayers(
                Layer(OutputLayerKind.Slide, "slide-1", RenderPayloadKind.Presentation),
                Layer(OutputLayerKind.Media, "walk-in", RenderPayloadKind.Video)),
            look: new LookPreset
            {
                Id = "sunday-am",
                Name = "Sunday AM",
                ScreenRoutes =
                [
                    Route("main", Enabled(OutputLayerKind.Slide), Enabled(OutputLayerKind.Media)),
                    Route("stream", Enabled(OutputLayerKind.Slide, themeVariantId: "lower-third"), Disabled(OutputLayerKind.Media)),
                ],
            });

        RenderFrameSet frames = ComposeFrames(state);

        AudienceRenderFrame main = frames.AudienceFrames["main"];
        AudienceRenderFrame stream = frames.AudienceFrames["stream"];

        Assert.IsTrue(main.Layers.Single(layer => layer.Role == OutputLayerKind.Media).IsVisible);
        // A layer the Look hides on a feed is absent from that feed's frame (I156, I157).
        Assert.DoesNotContain(layer => layer.Role == OutputLayerKind.Media, stream.Layers);
        Assert.AreEqual("lower-third", stream.Layers.Single(layer => layer.Role == OutputLayerKind.Slide)
            .Payload.ThemeVariantId);
    }

    [TestMethod]
    public void Look_mask_assignment_creates_screen_specific_mask_layer()
    {
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
                AudienceScreen("stream"),
            ],
            layers: ActiveLayers(Layer(OutputLayerKind.Slide, "slide-1", RenderPayloadKind.Presentation)),
            look: new LookPreset
            {
                Id = "masked",
                Name = "Masked",
                ScreenRoutes =
                [
                    Route("main", Enabled(OutputLayerKind.Slide), Enabled(OutputLayerKind.Mask, maskId: "main-mask")),
                    Route("stream", Enabled(OutputLayerKind.Slide), Disabled(OutputLayerKind.Mask)),
                ],
            });

        RenderFrameSet frames = ComposeFrames(state);

        Assert.ContainsSingle(layer =>
            layer.Role == OutputLayerKind.Mask
            && layer.IsVisible
            && layer.Payload.Id == "mask:main-mask", frames.AudienceFrames["main"].Layers);
        Assert.DoesNotContain(layer => layer.Role == OutputLayerKind.Mask, frames.AudienceFrames["stream"].Layers);
    }

    [TestMethod]
    public void Clear_slide_layer_preserves_media_layer_and_provenance()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens: [AudienceScreen("main")],
            layers: ActiveLayers(
                Layer(OutputLayerKind.Slide, "slide-1", RenderPayloadKind.Presentation),
                Layer(OutputLayerKind.Media, "video-1", RenderPayloadKind.Video)));
        LiveCommand clearSlide = new()
        {
            Kind = LiveCommandKind.Clear,
            Source = new LiveCommandSource { Kind = LiveCommandSourceKind.Operator, Id = "toolbar-clear" },
            Clear = new ClearCommand
            {
                Layers = new HashSet<LayerId> { BuiltInLayerIds.For(OutputLayerKind.Slide) },
            },
            CorrelationId = "corr-clear-slide",
        };

        ActionResult result = executor.Execute(state, clearSlide);

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(LayerClearState.Cleared, result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Slide)].ClearState);
        Assert.AreEqual("corr-clear-slide", result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Slide)].Provenance.CorrelationId);
        Assert.AreEqual(LayerClearState.None, result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Media)].ClearState);
        Assert.IsNotNull(result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Media)].Payload);
        Assert.ContainsSingle(layer => layer.Role == OutputLayerKind.Media && layer.IsVisible, new BackendRenderFrameResolver().Resolve(result.State).AudienceFrames["main"].Layers);
        Assert.ContainsSingle(layer =>
            layer.LayerKind == OutputLayerKind.Slide
            && layer.ClearState == LayerClearState.Cleared
            && layer.CorrelationId == "corr-clear-slide", result.State.GeneratedState.RecoveryDiagnostics.Layers);
    }

    [TestMethod]
    public void Stage_frames_resolve_independently_from_audience_looks()
    {
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
                StageScreen("stage"),
            ],
            layers: ActiveLayers(Layer(OutputLayerKind.Slide, "slide-1", RenderPayloadKind.Presentation)),
            look: new LookPreset
            {
                Id = "audience-blackout",
                Name = "Audience Blackout",
                ScreenRoutes =
                [
                    Route("main", Disabled(OutputLayerKind.Slide)),
                ],
            },
            stageLayouts: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["stage"] = "confidence",
            });

        RenderFrameSet frames = ComposeFrames(state);

        Assert.DoesNotContain(layer => layer.Role == OutputLayerKind.Slide, frames.AudienceFrames["main"].Layers);
        Assert.AreEqual("confidence", frames.StageFrames["stage"].StageLayoutId);
        Assert.ContainsSingle(payload => payload.Id == "slide-1", frames.StageFrames["stage"].Payloads);
    }

    [TestMethod]
    public void Live_command_correlation_flows_to_action_layer_frame_and_recovery_state()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(screens: [AudienceScreen("main")]);
        LiveCommand command = new()
        {
            Kind = LiveCommandKind.SetLayerPayload,
            Source = new LiveCommandSource
            {
                Kind = LiveCommandSourceKind.Remote,
                Id = "remote-1",
                Actor = "producer",
            },
            Target = LiveCommandTarget.ForLayer(OutputLayerKind.Slide),
            Payload = Payload("slide-1", RenderPayloadKind.Presentation),
            CorrelationId = "corr-slide-1",
            Transition = new LayerTransitionState
            {
                Type = "fade",
                Duration = TimeSpan.FromMilliseconds(300),
                Phase = LayerTransitionPhase.Pending,
            },
        };

        ActionResult result = executor.Execute(state, command);

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("corr-slide-1", result.Batch.CorrelationId);
        Assert.ContainsSingle(action =>
            action.SourceCommandId == command.Id
            && action.CorrelationId == "corr-slide-1"
            && action.Source.Kind == LiveCommandSourceKind.Remote, result.Batch.Actions);

        LayerState layer = result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Slide)];
        Assert.AreEqual<Guid?>(command.Id, layer.SourceCommandId);
        Assert.AreEqual("corr-slide-1", layer.Provenance.CorrelationId);
        Assert.AreEqual(LiveCommandSourceKind.Remote.ToString(), layer.Provenance.SourceKind);
        Assert.AreEqual("producer", layer.Provenance.Actor);
        Assert.AreEqual("fade", layer.Transition.Type);
        Assert.AreEqual<Guid?>(command.Id, layer.Transition.Provenance.CommandId);

        AudienceRenderFrame frame = new BackendRenderFrameResolver().Resolve(result.State).AudienceFrames["main"];
        Assert.AreEqual("corr-slide-1", frame.Provenance.CorrelationId);
        Assert.ContainsSingle(renderLayer =>
            renderLayer.Role == OutputLayerKind.Slide
            && renderLayer.SourceCommandId == command.Id
            && renderLayer.Provenance.CorrelationId == "corr-slide-1"
            && renderLayer.Transition.Type == "fade", frame.Layers);

        Assert.ContainsSingle(recoveryLayer =>
            recoveryLayer.LayerKind == OutputLayerKind.Slide
            && recoveryLayer.CorrelationId == "corr-slide-1"
            && recoveryLayer.SourceKind == LiveCommandSourceKind.Remote.ToString()
            && recoveryLayer.Transition.Type == "fade", result.State.GeneratedState.RecoveryDiagnostics.Layers);
    }

    [TestMethod]
    public void Render_errors_and_endpoint_health_are_attached_to_resolved_frames()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens: [AudienceScreen("main")],
            endpoints:
            [
                new OutputEndpoint
                {
                    Id = "local-display:1",
                    Name = "Projector",
                    Kind = OutputEndpointKind.LocalDisplay,
                    Health = EndpointHealth.Missing,
                },
            ],
            mappings:
            [
                new ScreenMapping { ScreenId = "main", EndpointIds = ["local-display:1", "capture:missing"] },
            ]);
        LiveCommand invalidCommand = new()
        {
            Kind = LiveCommandKind.SetLayerPayload,
            Source = new LiveCommandSource { Kind = LiveCommandSourceKind.Automation, Id = "macro-invalid" },
            Target = LiveCommandTarget.ForLayer(OutputLayerKind.Media),
            CorrelationId = "corr-invalid",
        };

        ActionResult result = executor.Execute(state, invalidCommand);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual("SetLayerPayload action requires a target layer and payload.", Assert.ContainsSingle(result.Diagnostics));
        Assert.ContainsSingle(error =>
            error.LayerKind == OutputLayerKind.Media
            && error.Provenance.CorrelationId == "corr-invalid", result.State.RenderErrors);

        RenderDiagnostics diagnostics = new BackendRenderFrameResolver().Resolve(result.State).AudienceFrames["main"].Diagnostics;
        Assert.AreSequenceEqual(new string[] { "local-display:1", "capture:missing" }, diagnostics.EndpointIds);
        Assert.Contains(endpoint =>
            endpoint.EndpointId == "local-display:1"
            && endpoint.Health == EndpointHealth.Missing
            && endpoint.Kind == OutputEndpointKind.LocalDisplay, diagnostics.Endpoints);
        Assert.ContainsSingle(error =>
            error.Provenance.CorrelationId == "corr-invalid"
            && error.Message.Contains("SetLayerPayload", StringComparison.Ordinal), diagnostics.RenderErrors);
    }

    [TestMethod]
    public void Player_state_hook_flows_from_layer_state_to_frame_descriptor()
    {
        MediaPlaybackCoordinationSnapshot playerState = new()
        {
            ActiveRequest = new MediaPlaybackRequest
            {
                CueId = "cue-1",
                AssetId = "asset-1",
                DisplayName = "Loop",
                AssetKind = MediaAssetKind.Video,
                LayerTarget = MediaPlaybackLayerTarget.MediaUnderlay,
                IsPlayable = true,
            },
            Authority = MediaPlaybackAuthority.Authority,
            ActivePlayerCount = 2,
            IsPlaying = true,
            Position = TimeSpan.FromSeconds(12),
            Duration = TimeSpan.FromMinutes(3),
        };
        LiveRenderSessionState state = CreateState(
            screens: [AudienceScreen("main")],
            layers: ActiveLayers(Layer(OutputLayerKind.Media, "asset-1", RenderPayloadKind.Video) with
            {
                PlayerState = playerState,
            }));

        RenderFrameSet frames = ComposeFrames(state);

        RenderLayerDescriptor mediaLayer = frames.AudienceFrames["main"].Layers
            .Single(layer => layer.Role == OutputLayerKind.Media);
        Assert.AreSame(playerState, mediaLayer.PlayerState);
        Assert.IsTrue(mediaLayer.PlayerState!.HasActiveCue);
    }

    [TestMethod]
    public void Action_batch_from_live_command_mutates_state_and_produces_new_frames()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
            ]);
        LiveCommand command = LiveCommandExecutor.SetLayerPayload(BuiltInLayerIds.For(OutputLayerKind.Slide), OutputLayerKind.Slide,
            Payload("slide-2", RenderPayloadKind.Presentation));

        ActionResult result = executor.Execute(state, command);

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(command.Id, result.Batch.SourceCommandId);
        Assert.ContainsSingle(action => action.Kind == LiveActionKind.SetLayerPayload, result.Batch.Actions);
        RenderFrameSet frames = new BackendRenderFrameResolver().Resolve(result.State);
        Assert.AreEqual<long>(1, frames.AudienceFrames["main"].Sequence);
        Assert.ContainsSingle(layer => layer.Role == OutputLayerKind.Slide && layer.Payload.Id == "slide-2", frames.AudienceFrames["main"].Layers);
    }

    [TestMethod]
    public void Audience_frame_preserves_presentation_scene_payload_detail()
    {
        SlideScene scene = new()
        {
            Id = "scene:presentation-1:slide-1:default",
            Version = "v1",
            SlideId = "slide-1",
            Nodes =
            [
                new TextSceneNode
                {
                    Id = "text-1",
                    Text = "Welcome",
                    Transform = new SceneNodeTransform { Width = 800, Height = 100 },
                },
            ],
        };
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("stream"),
            ],
            layers: ActiveLayers(new LayerState
            {
                Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), Role = OutputLayerKind.Slide,
                IsVisible = true,
                Payload = new RenderPayloadDescriptor
                {
                    Id = "slide-1",
                    Kind = RenderPayloadKind.Presentation,
                    DisplayName = "Slide 1",
                    Detail = new PresentationRenderPayload
                    {
                        PresentationId = "presentation-1",
                        SlideId = "slide-1",
                        Scene = scene,
                        VariantScenes = new Dictionary<string, SlideScene>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["lower-third"] = scene with
                            {
                                Id = "scene:presentation-1:slide-1:lower-third",
                                Nodes =
                                [
                                    new TextSceneNode
                                    {
                                        Id = "lower-third-text",
                                        Text = "Welcome",
                                        Transform = new SceneNodeTransform { Width = 600, Height = 80 },
                                    },
                                ],
                            },
                        },
                    },
                },
            }),
            look: new LookPreset
            {
                Id = "stream-look",
                Name = "Stream Look",
                ScreenRoutes =
                [
                    Route("stream", Enabled(OutputLayerKind.Slide, themeVariantId: "lower-third")),
                ],
            });

        AudienceRenderFrame frame = ComposeFrames(state).AudienceFrames["stream"];

        RenderPayloadDescriptor payload = frame.Layers.Single(layer => layer.Role == OutputLayerKind.Slide).Payload;
        Assert.ContainsSingle(node => node.Id == "lower-third-text", Assert.IsExactInstanceOfType<PresentationRenderPayload>(payload.Detail).Scene.Nodes);
        Assert.AreEqual("lower-third", ((PresentationRenderPayload)payload.Detail).ThemeVariantId);
    }

    [TestMethod]
    public void Unresolved_slide_theme_variant_falls_back_to_base_scene_with_diagnostic()
    {
        SlideScene scene = new()
        {
            Id = "scene:presentation-1:slide-1:default",
            Version = "v1",
            SlideId = "slide-1",
            Nodes =
            [
                new TextSceneNode
                {
                    Id = "text-1",
                    Text = "Welcome",
                    Transform = new SceneNodeTransform { Width = 800, Height = 100 },
                },
            ],
        };
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("stream"),
            ],
            layers: ActiveLayers(new LayerState
            {
                Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), Role = OutputLayerKind.Slide,
                IsVisible = true,
                Payload = new RenderPayloadDescriptor
                {
                    Id = "slide-1",
                    Kind = RenderPayloadKind.Presentation,
                    DisplayName = "Slide 1",
                    Detail = new PresentationRenderPayload
                    {
                        PresentationId = "presentation-1",
                        SlideId = "slide-1",
                        Scene = scene,
                        VariantScenes = new Dictionary<string, SlideScene>(StringComparer.OrdinalIgnoreCase),
                    },
                },
            }),
            look: new LookPreset
            {
                Id = "stream-look",
                Name = "Stream Look",
                ScreenRoutes =
                [
                    Route("stream", Enabled(OutputLayerKind.Slide, themeVariantId: "missing-variant")),
                ],
            });

        AudienceRenderFrame frame = ComposeFrames(state).AudienceFrames["stream"];
        RenderLayerDescriptor layer = frame.Layers.Single(layer => layer.Role == OutputLayerKind.Slide);

        Assert.ContainsSingle(node => node.Id == "text-1", Assert.IsExactInstanceOfType<PresentationRenderPayload>(layer.Payload.Detail).Scene.Nodes);
        Assert.AreEqual("missing-variant", ((PresentationRenderPayload)layer.Payload.Detail).ThemeVariantId);
        Assert.ContainsSingle(error => error.Message.Contains("missing-variant"), layer.RenderErrors);
        Assert.Contains("Look theme variant", layer.RenderErrors.Single().Message);
        Assert.Contains("Look theme variant", layer.Diagnostics!);
    }

    /// <summary>
    /// Composes frames the way the runtime does: the planner decides each feed's layers from the feed routing.
    /// The feed routing is built from the routes of the test Look.
    /// </summary>
    private static RenderFrameSet ComposeFrames(LiveRenderSessionState state)
    {
        Dictionary<string, OutputLookFeedRouting> feeds = new(StringComparer.OrdinalIgnoreCase);
        foreach (ScreenLayerRouting screen in state.ActiveLook.ScreenRoutes)
        {
            feeds[screen.ScreenId] = new OutputLookFeedRouting
            {
                FeedId = screen.ScreenId,
                Layers = screen.Layers
                    .Select(route => new OutputLayerRouteDefinition
                    {
                        Layer = route.Layer.Value,
                        Enabled = route.IsEnabled,
                        ThemeVariantId = route.ThemeVariantId,
                        MaskId = route.MaskId,
                    })
                    .ToList(),
            };
        }

        return new FrameComposer(new BackendRenderFrameResolver())
            .Compose(new LiveSessionSnapshot { SessionState = state, FeedRoutings = feeds });
    }

    private static BackendRenderEngine CreateEngine()
    {
        return new BackendRenderEngine();
    }

    private static OutputScreen AudienceScreen(string id)
    {
        return new OutputScreen
        {
            Id = id,
            Name = id,
            Kind = OutputScreenKind.Audience,
        };
    }

    private static OutputScreen StageScreen(string id)
    {
        return new OutputScreen
        {
            Id = id,
            Name = id,
            Kind = OutputScreenKind.Stage,
        };
    }

    private static LayerState Layer(OutputLayerKind kind, string payloadId, RenderPayloadKind payloadKind)
    {
        return new LayerState
        {
            Layer = BuiltInLayerIds.For(kind), Role = kind,
            Payload = Payload(payloadId, payloadKind),
            IsVisible = true,
        };
    }

    private static RenderPayloadDescriptor Payload(string id, RenderPayloadKind payloadKind)
    {
        return new RenderPayloadDescriptor
        {
            Id = id,
            Kind = payloadKind,
            DisplayName = id,
        };
    }

    private static IReadOnlyDictionary<LayerId, LayerState> ActiveLayers(params LayerState[] layers)
    {
        Dictionary<LayerId, LayerState> states = new(LiveRenderSessionState.CreateEmptyLayers());
        foreach (LayerState layer in layers)
        {
            states[layer.Layer] = layer;
        }

        return states;
    }

    private static ScreenLayerRouting Route(string screenId, params LayerRoute[] layers)
    {
        return new ScreenLayerRouting
        {
            ScreenId = screenId,
            Layers = layers,
        };
    }

    private static LayerRoute Enabled(OutputLayerKind layerKind, string? themeVariantId = null, string? maskId = null)
    {
        return new LayerRoute
        {
            Layer = BuiltInLayerIds.For(layerKind),
            IsEnabled = true,
            ThemeVariantId = themeVariantId,
            MaskId = maskId,
        };
    }

    private static LayerRoute Disabled(OutputLayerKind layerKind)
    {
        return new LayerRoute
        {
            Layer = BuiltInLayerIds.For(layerKind),
            IsEnabled = false,
        };
    }

    private static LiveRenderSessionState CreateState(
        IReadOnlyList<OutputScreen>? screens = null,
        IReadOnlyList<OutputEndpoint>? endpoints = null,
        IReadOnlyList<ScreenMapping>? mappings = null,
        IReadOnlyDictionary<LayerId, LayerState>? layers = null,
        LookPreset? look = null,
        IReadOnlyDictionary<string, string>? stageLayouts = null)
    {
        return new LiveRenderSessionState
        {
            Screens = (screens ?? Array.Empty<OutputScreen>())
                .ToDictionary(screen => screen.Id, StringComparer.OrdinalIgnoreCase),
            Endpoints = (endpoints ?? Array.Empty<OutputEndpoint>())
                .ToDictionary(endpoint => endpoint.Id, StringComparer.OrdinalIgnoreCase),
            ScreenMappings = mappings ?? Array.Empty<ScreenMapping>(),
            Layers = layers ?? LiveRenderSessionState.CreateEmptyLayers(),
            ActiveLook = look ?? new LookPreset { Id = "default", Name = "Default" },
            StageLayoutIdsByScreenId = stageLayouts
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        };
    }
}