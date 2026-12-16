using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;

namespace ChurchPresenter.App.Tests.Reference;

/// <summary>
/// Stage-only commands and overlays from
/// the Show operator area of <c>REPO_MAP.md</c>.
/// </summary>
[ReferenceArea(ReferenceAreas.OutputRouting)]
[TestClass]
public sealed class StageOutputReferenceTests
{
    [TestMethod]
    public void Stage_only_layout_command_preserves_audience_output()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
                StageScreen("stage"),
            ],
            layers: ActiveLayers(Layer(OutputLayerKind.Slide, "slide-live", RenderPayloadKind.Presentation)));

        ActionResult result = executor.Execute(
            state,
            LiveCommandExecutor.SetStageLayout("stage", "confidence", StageAudienceCommandMode.StageOnly));

        Assert.IsTrue(result.Succeeded);
        Assert.ContainsSingle(action =>
            action.Kind == LiveActionKind.SetStageLayout
            && action.DeliveryMode == StageAudienceCommandMode.StageOnly, result.Batch.Actions);
        RenderFrameSet frames = new BackendRenderFrameResolver().Resolve(result.State);
        Assert.ContainsSingle(layer => layer.Role == OutputLayerKind.Slide && layer.Payload.Id == "slide-live" && layer.IsVisible, frames.AudienceFrames["main"].Layers);
        Assert.AreEqual("confidence", frames.StageFrames["stage"].StageLayoutId);
        Assert.AreEqual(StageAudienceCommandMode.StageOnly, frames.StageFrames["stage"].CommandMode);
    }

    [TestMethod]
    public void Timer_generated_state_flows_to_stage_layouts_and_token_provider()
    {
        TimerTokenValueProvider provider = new();
        LiveRenderSessionState state = CreateState(
            screens:
            [
                StageScreen("stage"),
            ],
            stageLayouts: new Dictionary<string, StageLayout>(StringComparer.OrdinalIgnoreCase)
            {
                ["confidence"] = new StageLayout
                {
                    Id = "confidence",
                    Name = "Confidence",
                    Elements =
                    [
                        new StageLayoutElement
                        {
                            Id = "service-timer",
                            Kind = StageLayoutElementKind.Timer,
                            SourceId = "service-start",
                        },
                    ],
                },
            },
            stageAssignments: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["stage"] = "confidence",
            },
            generatedState: new GeneratedStateSnapshot
            {
                Timers = new Dictionary<string, TimerSnapshot>(StringComparer.OrdinalIgnoreCase)
                {
                    ["service-start"] = new TimerSnapshot
                    {
                        Id = "service-start",
                        Name = "Service Start",
                        Kind = GeneratedTimerKind.Countdown,
                        Status = GeneratedTimerStatus.Running,
                        Elapsed = TimeSpan.FromSeconds(2),
                        Remaining = TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(58),
                        DisplayValue = "09:58",
                        ActiveColor = "green",
                    },
                },
            });

        RenderFrameSet frames = new BackendRenderFrameResolver().Resolve(state);
        IReadOnlyList<GeneratedTokenValue> tokens = provider.Resolve(state.GeneratedState, "service-start");

        Assert.ContainsSingle(payload =>
            payload.Id == "timer:service-start"
            && payload.DisplayName == "09:58"
            && payload.ThemeVariantId == "green", frames.StageFrames["stage"].Payloads);
        Assert.Contains(token => token.Token == "timer.display" && token.Value == "09:58", tokens);
        Assert.Contains(token => token.Token == "timer.status" && token.Value == GeneratedTimerStatus.Running.ToString(), tokens);
    }

    [TestMethod]
    public void Overlay_layer_identity_reserves_distinct_layer_roles()
    {
        Assert.IsTrue(OverlayLayerIdentity.TryGetAudienceLayer(OverlayContentKind.Message, out OutputLayerKind messageLayer));
        Assert.IsTrue(OverlayLayerIdentity.TryGetAudienceLayer(OverlayContentKind.Prop, out OutputLayerKind propLayer));
        Assert.IsTrue(OverlayLayerIdentity.TryGetAudienceLayer(OverlayContentKind.Announcement, out OutputLayerKind announcementLayer));
        Assert.IsTrue(OverlayLayerIdentity.TryGetAudienceLayer(OverlayContentKind.Mask, out OutputLayerKind maskLayer));
        Assert.IsFalse(OverlayLayerIdentity.TryGetAudienceLayer(OverlayContentKind.StageMessage, out _));

        Assert.AreEqual(OutputLayerKind.Messages, messageLayer);
        Assert.AreEqual(OutputLayerKind.Props, propLayer);
        Assert.AreEqual(OutputLayerKind.Announcements, announcementLayer);
        Assert.AreEqual(OutputLayerKind.Mask, maskLayer);
        Assert.IsTrue(OverlayLayerIdentity.IsStageOnly(OverlayContentKind.StageMessage));
    }

    [TestMethod]
    public void Overlay_command_updates_generated_state_and_audience_layer()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
            ]);

        ActionResult result = executor.Execute(
            state,
            LiveCommandExecutor.SetOverlay(new OverlayContentState
            {
                Id = "welcome-message",
                Name = "Welcome",
                Kind = OverlayContentKind.Message,
                IsVisible = true,
                Text = "Welcome!",
            }));

        Assert.IsTrue(result.Succeeded);
        Assert.IsTrue(result.State.GeneratedState.Messages.ContainsKey("welcome-message"));
        Assert.AreEqual("Welcome!", result.State.GeneratedState.Messages["welcome-message"].Text);
        Assert.IsTrue(result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Messages)].IsVisible);
        Assert.ContainsSingle(layer =>
            layer.Role == OutputLayerKind.Messages
            && layer.IsVisible
            && layer.Payload.DisplayName == "Welcome!", new BackendRenderFrameResolver().Resolve(result.State).AudienceFrames["main"].Layers);
    }

    [TestMethod]
    public void Stage_message_overlay_command_updates_stage_frames_without_touching_audience_layers()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
                StageScreen("stage"),
            ],
            stageLayouts: new Dictionary<string, StageLayout>(StringComparer.OrdinalIgnoreCase)
            {
                ["confidence"] = new StageLayout
                {
                    Id = "confidence",
                    Name = "Confidence",
                    Elements =
                    [
                        new StageLayoutElement
                        {
                            Id = "stage-message",
                            Kind = StageLayoutElementKind.StageMessage,
                        },
                    ],
                },
            },
            stageAssignments: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["stage"] = "confidence",
            });

        ActionResult result = executor.Execute(
            state,
            LiveCommandExecutor.SetOverlay(new OverlayContentState
            {
                Id = "hold-message",
                Name = "Hold",
                Kind = OverlayContentKind.StageMessage,
                IsVisible = true,
                Text = "Stand by",
            }));

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual("Stand by", result.State.GeneratedState.StageMessageText);
        Assert.IsNull(result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Messages)].Payload);
        Assert.ContainsSingle(payload =>
            payload.SourceReference == "stage-message"
            && payload.DisplayName == "Stand by", new BackendRenderFrameResolver().Resolve(result.State).StageFrames["stage"].Payloads);
    }

    [TestMethod]
    public void Macro_expansion_flattens_commands_into_one_batch()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveMacroDefinition macro = new()
        {
            Id = "walk-in",
            Name = "Walk In",
            Commands =
            [
                LiveCommandExecutor.SetLayerPayload(BuiltInLayerIds.For(OutputLayerKind.Messages), OutputLayerKind.Messages,
                    Payload("countdown-message", RenderPayloadKind.Overlay)),
                LiveCommandExecutor.SetStageLayout("stage", "confidence", StageAudienceCommandMode.StageOnly),
            ],
        };

        ActionBatch batch = executor.ExpandMacro(macro);

        Assert.AreEqual("walk-in", batch.MacroId);
        Assert.AreEqual(LiveCommandSourceKind.Macro, batch.Source.Kind);
        Assert.AreEqual("walk-in", batch.Source.Id);
        Assert.HasCount(2, batch.Actions);
        Assert.Contains(action =>
            action.Kind == LiveActionKind.SetStageLayout
            && action.DeliveryMode == StageAudienceCommandMode.StageOnly, batch.Actions);
    }

    [TestMethod]
    public void Multi_command_expansion_uses_same_normalizer_as_individual_commands()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveCommandSource source = new() { Kind = LiveCommandSourceKind.Automation, Id = "playback-sync" };
        LiveCommand[] commands =
        [
            LiveCommandExecutor.SetLayerPayload(BuiltInLayerIds.For(OutputLayerKind.Slide), OutputLayerKind.Slide,
                Payload("slide-live", RenderPayloadKind.Presentation),
                source),
            LiveCommandExecutor.ClearLayers([BuiltInLayerIds.For(OutputLayerKind.Media), BuiltInLayerIds.For(OutputLayerKind.Audio)], source),
        ];

        ActionBatch batch = executor.Expand(commands, source);

        Assert.AreEqual(source, batch.Source);
        Assert.HasCount(2, batch.Actions);
        Assert.Contains(action =>
            action.Kind == LiveActionKind.SetLayerPayload
            && action.Target.Role == OutputLayerKind.Slide
            && action.Payload!.Id == "slide-live", batch.Actions);
        Assert.Contains(action =>
            action.Kind == LiveActionKind.ClearLayers
            && action.Clear!.Layers.SetEquals(new HashSet<LayerId>
            {
                BuiltInLayerIds.For(OutputLayerKind.Media),
                BuiltInLayerIds.For(OutputLayerKind.Audio),
            }), batch.Actions);
    }

    [TestMethod]
    public void Clear_group_command_clears_only_configured_layers()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
            ],
            layers: ActiveLayers(
                Layer(OutputLayerKind.Messages, "message-live", RenderPayloadKind.Overlay),
                Layer(OutputLayerKind.Props, "prop-live", RenderPayloadKind.Overlay),
                Layer(OutputLayerKind.Slide, "slide-live", RenderPayloadKind.Presentation)),
            look: new LookPreset
            {
                Id = "service",
                Name = "Service",
                ClearGroups =
                [
                    new ClearGroup
                    {
                        Id = "overlay-reset",
                        Name = "Overlay Reset",
                        Layers = new HashSet<LayerId>
                        {
                            BuiltInLayerIds.For(OutputLayerKind.Messages),
                            BuiltInLayerIds.For(OutputLayerKind.Props),
                        },
                    },
                ],
            });

        ActionResult result = executor.Execute(state, LiveCommandExecutor.ClearGroup("overlay-reset"));

        Assert.IsTrue(result.Succeeded);
        Assert.IsNull(result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Messages)].Payload);
        Assert.IsNull(result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Props)].Payload);
        Assert.IsNotNull(result.State.Layers[BuiltInLayerIds.For(OutputLayerKind.Slide)].Payload);
        Assert.Contains("overlay-reset", result.State.GeneratedState.RecoveryDiagnostics.AvailableClearGroupIds);
    }

    [TestMethod]
    public void Capture_session_state_surfaces_in_stage_payloads_and_recovery_state()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens:
            [
                AudienceScreen("main"),
                StageScreen("stage"),
            ],
            stageLayouts: new Dictionary<string, StageLayout>(StringComparer.OrdinalIgnoreCase)
            {
                ["confidence"] = new StageLayout
                {
                    Id = "confidence",
                    Name = "Confidence",
                    Elements =
                    [
                        new StageLayoutElement
                        {
                            Id = "capture",
                            Kind = StageLayoutElementKind.CaptureStatus,
                            SourceId = "stream-main",
                        },
                    ],
                },
            },
            generatedState: new GeneratedStateSnapshot
            {
                CaptureSessions = new Dictionary<string, CaptureSessionState>(StringComparer.OrdinalIgnoreCase)
                {
                    ["stream-main"] = new CaptureSessionState
                    {
                        Metadata = new CaptureSessionMetadata
                        {
                            Id = "stream-main",
                            Name = "Main Stream",
                            SourceScreenId = "main",
                            DestinationKind = CaptureDestinationKind.Rtmp,
                            Destination = "rtmp://example/live",
                            Codec = "h264",
                            Resolution = "1920x1080",
                            FrameRate = 30,
                        },
                        IsActive = true,
                        Health = CaptureSessionHealth.Degraded,
                        Elapsed = TimeSpan.FromMinutes(12),
                        Detail = "Dropping frames",
                    },
                },
            });

        ActionResult result = executor.Execute(
            state,
            LiveCommandExecutor.SetStageLayout("stage", "confidence", StageAudienceCommandMode.StageOnly));

        Assert.ContainsSingle(payload =>
            payload.Id == "capture:stream-main"
            && payload.DisplayName == "Main Stream: Degraded", new BackendRenderFrameResolver().Resolve(result.State).StageFrames["stage"].Payloads);
        Assert.Contains("stream-main", result.State.GeneratedState.RecoveryDiagnostics.ActiveCaptureSessionIds);
        Assert.IsTrue(result.State.GeneratedState.RecoveryDiagnostics.StageLayoutsByScreenId.ContainsKey("stage"));
    }

    [TestMethod]
    public void Timer_and_capture_commands_mutate_generated_state_through_shared_pipeline()
    {
        BackendRenderEngine engine = CreateEngine();
        LiveCommandExecutor executor = new(engine);
        LiveRenderSessionState state = CreateState(
            screens:
            [
                StageScreen("stage"),
            ],
            stageLayouts: new Dictionary<string, StageLayout>(StringComparer.OrdinalIgnoreCase)
            {
                ["confidence"] = new StageLayout
                {
                    Id = "confidence",
                    Name = "Confidence",
                    Elements =
                    [
                        new StageLayoutElement
                        {
                            Id = "service-timer",
                            Kind = StageLayoutElementKind.Timer,
                            SourceId = "service-start",
                        },
                        new StageLayoutElement
                        {
                            Id = "capture",
                            Kind = StageLayoutElementKind.CaptureStatus,
                            SourceId = "stream-main",
                        },
                    ],
                },
            },
            stageAssignments: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["stage"] = "confidence",
            });

        ActionBatch batch = new()
        {
            Source = new LiveCommandSource { Kind = LiveCommandSourceKind.Automation, Id = "automation" },
            Actions =
            [
                executor.Expand(LiveCommandExecutor.SetTimer(new TimerSnapshot
                {
                    Id = "service-start",
                    Name = "Service Start",
                    Kind = GeneratedTimerKind.Countdown,
                    Status = GeneratedTimerStatus.Running,
                    Elapsed = TimeSpan.FromSeconds(5),
                    Remaining = TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(55),
                    DisplayValue = "09:55",
                    ActiveColor = "green",
                })).Actions.Single(),
                executor.Expand(LiveCommandExecutor.SetCaptureSession(new CaptureSessionState
                {
                    Metadata = new CaptureSessionMetadata
                    {
                        Id = "stream-main",
                        Name = "Main Stream",
                        SourceScreenId = "stage",
                        DestinationKind = CaptureDestinationKind.Rtmp,
                        Destination = "rtmp://example/live",
                    },
                    IsActive = true,
                    Health = CaptureSessionHealth.Healthy,
                })).Actions.Single(),
            ],
        };

        ActionResult result = executor.Execute(state, batch);

        Assert.IsTrue(result.Succeeded);
        Assert.IsTrue(result.State.GeneratedState.Timers.ContainsKey("service-start"));
        Assert.IsTrue(result.State.GeneratedState.CaptureSessions.ContainsKey("stream-main"));
        RenderFrameSet resolvedFrames = new BackendRenderFrameResolver().Resolve(result.State);
        Assert.Contains(payload =>
            payload.Id == "timer:service-start" && payload.DisplayName == "09:55", resolvedFrames.StageFrames["stage"].Payloads);
        Assert.Contains(payload =>
            payload.Id == "capture:stream-main" && payload.DisplayName == "Main Stream: Healthy", resolvedFrames.StageFrames["stage"].Payloads);
        Assert.Contains("stream-main", result.State.GeneratedState.RecoveryDiagnostics.ActiveCaptureSessionIds);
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

    private static LiveRenderSessionState CreateState(
        IReadOnlyList<OutputScreen>? screens = null,
        IReadOnlyDictionary<LayerId, LayerState>? layers = null,
        LookPreset? look = null,
        IReadOnlyDictionary<string, StageLayout>? stageLayouts = null,
        IReadOnlyDictionary<string, string>? stageAssignments = null,
        GeneratedStateSnapshot? generatedState = null)
    {
        return new LiveRenderSessionState
        {
            Screens = (screens ?? Array.Empty<OutputScreen>())
                .ToDictionary(screen => screen.Id, StringComparer.OrdinalIgnoreCase),
            Layers = layers ?? LiveRenderSessionState.CreateEmptyLayers(),
            ActiveLook = look ?? new LookPreset { Id = "default", Name = "Default" },
            StageLayouts = stageLayouts
                ?? new Dictionary<string, StageLayout>(StringComparer.OrdinalIgnoreCase),
            StageLayoutIdsByScreenId = stageAssignments
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            GeneratedState = generatedState ?? new GeneratedStateSnapshot(),
        };
    }
}