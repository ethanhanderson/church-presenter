# REPO_MAP

ChurchPresenter is a Windows-only (WinUI 3, .NET 10) live presentation app for churches, in the ProPresenter class, with no licensing, accounts, or vendor services.
Operators build presentations, libraries, and playlists that are stored as plain JSON folders under one content root, which people and agents can edit directly while the app runs.
One serial command path owns live truth: the host expresses intent, `ChurchPresenter.Application` decides, and layer payloads freeze at take-live, so edits never change program output.
Looks route one show differently to room, stream, lobby, and stage screens; logical screens outlive cables.
Import from text, `.pptx`, and ProPresenter files is one-way. ZIP packages (`.cpres`, `.cplibrary`, `.cpplaylist`, `.cpsupport`) are for export and import only.

Path prefixes: `App/` = `apps/windows/ChurchPresenter.Application/`, `Cloud/` = `apps/windows/ChurchPresenter.Cloud/`, `Host/` = `apps/windows/ChurchPresenter/`, `Core/` = `apps/windows/ChurchPresenter.Core/`, `Tests/` = `tests/ChurchPresenter.App.Tests/`.
Status words: (stub) = the member throws `NotImplementedException` and is not registered in DI. `Gap: Cn` in a doc comment = the code does not meet that contract yet; see `CAVEATS.md`.
Records: `INVARIANTS.md` (cross-module rules and their checks), `CAVEATS.md` (gaps, target shapes, open decisions), `schemas/` (file formats).

## Projects and dependency direction
- `Core/` — portable `.cpres` read/write. References no project.
- `App/` — runtime, content, documents, services. References `Core/` only. No `Microsoft.UI` (I2).
- `Cloud/` — optional Supabase cloud workspaces and the set-list source (see "Cloud workspaces"). References `Core/` and `App/`. No WinUI. The only project with the Supabase package (I133).
- `Onboarding/` — the first-run setup guide's logic and view model (see "Setup guide"). References `Core/`, `App/`, and `Cloud/`. No WinUI (I142).
- `Host/` — WinUI 3 shell, views, view models, adapters. References `Onboarding/`, `Cloud/`, `App/`, and `Core/`.
- `tests/ChurchPresenter.App.Tests`, `tests/ChurchPresenter.Core.Tests`, `tests/ChurchPresenter.Rendering.Benchmarks`.
- `scripts/windows/` — packaged build, run, UI smoke, screenshots (see the Verification section under the Show operator area).
- Verified by I131 (`Tests/Structure/ProjectDependencyStructureTests.cs`).

## Runtime, live command path, output, and transports

- **live command path** — `App/Backend/Commands/`, `App/Backend/Pipeline/Commands/` — the LiveCommand envelope, expansion, dispatch surface, receipts.
  - `LiveCommandModels.cs` — `LiveCommand`, `LiveCommandSource`, `LiveCommandTarget`, `LiveCommandKind`, `LiveCommandSourceKind`, `LiveCommandTargetKind`, `LiveActionKind`, `LiveAction`, `ActionBatch`, `ActionResult`
  - `LiveCommandExecutor.cs` — `ILiveCommandExecutor { Expand(LiveCommand); Expand(IEnumerable<LiveCommand>, …); ExpandMacro(LiveMacroDefinition, …); Execute(state, command|batch) }`, `LiveCommandExecutor` + static command factories
  - `LiveAutomationModels.cs` — `LiveMacroDefinition`
  - `LiveCommandErrorCode.cs` — `LiveCommandErrorCode` (stub, not used yet)
  - `TransportControlRequest.cs` — `TransportVerb`, `TransportControlRequest(Lane, Verb, Position, MarkerId)` (stub)
  - `Pipeline/Commands/ICueDispatcher.cs` — `ICueDispatcher` (Dispatch, `DispatchSlideCueAsync(cue, source, LayerId? targetLayer)`, `DispatchMediaCueAsync(cue, LayerId? targetLayer)`, `DispatchLiveInputCueAsync(inputId, LayerId? targetLayer, source)`, `ClearLayersAsync(IEnumerable<LayerId>)`, `ReleaseClearedLayersAsync(IEnumerable<LayerId>)`, `NextBuildAsync(LayerId?)`, Look, overlay, timer, capture, stage layout, macro, EndLive = `ClearGroupResolver.ClearAll`, SlideTakeBatch), `SlideTakeBatchRequest` (`TargetLayer`)
  - `Pipeline/Commands/DispatchReceipt.cs` — `DispatchReceipt`; `PipelineTiming.cs` — `PipelineTiming`
  - `Pipeline/Commands/ILiveCommandBus.cs`, `LiveCommandBus.cs` — `ILiveCommandBus`, `LiveCommandBus` (registered, unused: C106)
  - `Pipeline/Commands/ILiveCommandValidator.cs` — `ILiveCommandValidator.ValidateAsync` (stub)
  - `Pipeline/Diagnostics/CommandLog.cs` — `CommandLogEntry`, `ICommandLog` (stub); `PipelineDiagnostics.cs` — `IPipelineDiagnostics`
- **cue preparation** — `App/Backend/Pipeline/Cues/` — cue requests, prepared cues, stamps, cache.
  - `CueRequest.cs` — `CueKind`, `CueRequest`; `PreparedCueRecord.cs` (`Target`: `LayerId`, `Role`); `ResourceStamp.cs` — `ResourceStamp.ToCacheKey`
  - `CuePreparationCoordinator.cs` — `ICuePreparationCoordinator`, `CuePreparationCoordinator`
  - `PreparedCueCache.cs`, `IPreparedCueCache.cs` — size-limited LRU
  - `ICueWarmHints.cs` — `CueWarmReason`, `ICueWarmHints.Hint` (stub)
  - `LiveInputCatalog.cs`, `MaskAssetCatalog.cs`, `ContentRef.cs`, `CacheHitTier.cs`, `IResourceHandle.cs`
- **live state (routing)** — `App/Backend/Pipeline/Routing/` — the only slot writer.
  - `LayerRouter.cs` — `ILayerRouter { ApplyPreparedCue; ClearLayers(snapshot, layers, transition?); RefreshLook; ClearGroup; ReplaceLayerPayload; ReleaseClearedLayers; ApplyNextBuild; TickSlidePayloads }`; the layer default transition (`LayerDefinition.DefaultTransitionId`) sits between the cue transition and the Show default; session Look routes come from the stack (`LayerRoute.Layer`); a clear prunes the slot and state of an id that is not in the stack`
  - `LayerSlot.cs` (`Layer`, `Role`), `LiveSessionSnapshot.cs` — `LayerSlots` keyed by `LayerId`, `LayerStack` and `FeedRoutings` (set by the runtime when it composes), `LiveSessionSnapshot.CreateEmpty`
  - `SourceLineage.cs` — `SourceLineage`, `SourceLineageRules.IsSourceNewerThanLive` (stub)
  - `FrozenSlidePayloadMutation.cs` — build advance on frozen payloads
- **host adapter boundary** — `App/Backend/Pipeline/HostAdapter/` — `IHostAdapter`, `IAudienceHostAdapter`, `IStageHostAdapter`, `IThumbnailHostAdapter`, `IEditorHostAdapter`, `IReflowPreviewHostAdapter`, `LayerSlotId`, `ScreenConfiguration`, `HostHealthEvent`, `IMediaSlotBinding` (`PlaybackEnded` event with `MediaPlaybackEndedEventArgs.SourcePath` and `TakeId`, C737), `ILiveVideoBinding`
- **runtime services** — `App/Services/Pipeline/` — the single live writer and its queries.
  - `CuePipelineRuntime.cs` — `CuePipelineRuntime` (Snapshot, `DispatchStageOnlySlideCueAsync` (I17), stage cursor set in the take gate section (I10), `LayerRejectionText` operator refusal text, DispatchAsync, takes resolved by `LayerTargetResolver` under the gate, `SlideTargetRequest`, `InvalidDestination` (a manifest destination that is not a layer id rejects the take), content kind from the media type (Image or Media), role from content (`LayerRoles.RoleFor`), `GetLiveMediaLayers` (video and audio only), `ReadTransport` (one gate read for the transport), `ApplyTimeout`, `ReleaseClearedLayersAsync` (validates the layer, then composes), clears by `ClearCommand.Scopes`, `ClearAll`, and `Layers` through the router, `GetMostRecentLiveLayer`, the take id stamped into each payload at take-live (`RenderPayloadDescriptor.TakeId`, I159), media end handling (`MediaEndPolicy`, take-id and source check, the `MediaPlayNextRequested` event, `MediaPlayNextRequestedEventArgs`, `IMediaPlayNextSource`) and the foreground rule in the serial path (C737), a compose ticket and one ordered apply step (a frame older than the last applied is skipped, I28), raw and overlay writes checked with `LayerTargetResolver`, `NextBuildAsync(LayerId?)` (default: the most recent live Slide-role layer), EndLive resolved under the gate, clears, SetLookAsync, ReplaceLayerPayloadAsync, `ILayerStackService.Changed` -> clear commands (I154), …)
  - `CueDispatcher.cs` — `CueDispatcher : ICueDispatcher` (`SlideTakeBatchRequest.StageOnly` routes to the stage-only take), `StageCursorFactory` (cursor from the cue arrangement)
  - `MediaTransportService.cs`, `IMediaTransportService.cs` (also forwards `MediaPlayNextRequested`; Media lane acts on one `LayerId`: `SelectedMediaLayer`, `ActiveMediaLayer`, `LiveMediaLayers` for a picker, `GetSnapshot` for one read for each tick); `OperatorSelectionService.cs`, `IOperatorSelectionService.cs`
  - `LiveSessionQueryService.cs`, `PipelineOperatorQueryProjection.cs`, `OutputTargetService.cs`, `RapidSeekCoordinator.cs`
  - `ClearActionProjection.cs` — `ClearActionQuery`, `ClearActionProjection.Project(LiveSessionQuerySnapshot)` (rows per clearable layer, custom layer, and clear group; C120)
- **output topology and Looks** — `App/Backend/Output/`, `App/Services/Output/`, `App/Models/Output/`
  - `Backend/Output/OutputModels.cs` — `OutputScreen`, `OutputEndpoint`, `OutputEndpointKind`, `EndpointCapability`, `EndpointHealth`, `ScreenMapping`, `LayerRoute`, `ScreenLayerRouting` (`Routes(LayerId)`, `Find(LayerId)`), `ClearGroup`, `ClearCommand`, `LookPreset.ResolveRoute`
  - `Backend/Output/OutputScreenTypeModels.cs` — `OutputScreenType`, `ScreenGridSpec`, `ScreenGridCell`, `EdgeBlendMode`, `EdgeBlendSpec` (stub)
  - `Backend/Output/OutputCommandError.cs` — `OutputCommandError`, `OutputCommandResult` (stub)
  - `Backend/Output/OutputCapacity.cs` — `OutputCapacity.MaxUniqueOutputs`, `CountUniqueOutputs` (stub)
  - `Services/Output/Screens/` — operator screens and arrangements (C731): `ScreenArrangementType`, `ScreenArrangement` (`SlotCount`, `Validate`, `CanvasSize`), `ConfiguredScreen`, `ScreenSlotAssignment`, `IScreenConfigurationService`, `ScreenConfigurationService`, `LogicalScreenMapper`, `ScreenViewport`, `ScreenViewportCalculator.Compute/CanvasSize`
  - `Models/Settings/` — `LogicalScreenDefinition` (+ `Arrangement`, `Rows`, `Columns`, `EdgeBlendOverlapPx`), `OutputBinding.ScreenDisplays`, `ScreenDisplayBinding {ScreenId, Slot, DisplayKey, LastKnownName}` (I147); `MonitorInfoDto.DeviceKey/StableKey`
  - `Services/Output/OutputTopologyService.cs` — `IOutputTopologyService.Changed`, `AudienceScreens`, `GetSnapshot`, `ILocalDisplayCatalogService`
  - `Services/Output/OutputRoutingService.cs`, `IOutputRoutingService.cs` — Looks, active Look, clear groups
  - `Services/Output/IOutputConfigurationCommands.cs` — screen CRUD, endpoint map/enable/alpha (stub)
  - `Services/Output/StageLayoutRegistryService.cs`, `AudienceOutputMonitorSelection.cs`
  - `Models/Output/` — `OutputTopologyModels.cs` (`OutputScreenIds`, `OutputTopologySnapshot`), `OutputRoutingModels.cs`, `PresentationDestinationModels.cs` (`SlideDestination`, `SlideDestinationKind`, `LayerDestinationChoice`, `PresentationDestinationResolver.Resolve`/`SlideChoices`/`MediaChoices`/`NonDefaultLabel`/`Chip`, `DestinationChipInfo`), `LiveProductionQueryModels.cs`, `MonitorInfoDto.cs`
- **broadcast transports, capture, identify, hot-plug** — `App/Services/Output/{Transports,Capture,Identify,Displays}/`, `Host/Adapters/{Output,Display}/` — all stubs.
  - `Transports/EndpointTransportContracts.cs` — `IEndpointTransport`, `EndpointHealthReport`, `NdiSendOptions`, `SdiDiscoveryResult` (stub)
  - `Capture/CaptureModels.cs` — `CaptureCodec`, `CaptureProfile`, `CaptureRequest`, `CaptureHealthLevel`, `CaptureHealthReport`, `CapturePresets.For` (stub)
  - `Capture/ICaptureSessionService.cs` — `ICaptureSessionService` (stub)
  - `Identify/IIdentifyModeService.cs` — `IdentifyLabel`, `IIdentifyModeService` (stub)
  - `Displays/IDisplayTopologyWatcher.cs` — `DisplayTopologyChange`, `IDisplayTopologyWatcher` (stub)
  - `Host/Adapters/Output/BroadcastEndpointTransports.cs` — `UnbuiltEndpointTransport`, `NdiEndpointTransport`, `SdiEndpointTransport`, `CaptureEncoderTransport` (stub)
  - `Host/Adapters/Display/DisplayAreaTopologyWatcher.cs` — `DisplayAreaTopologyWatcher` (DisplayAreaWatcher, 300 ms debounce, wake and resume re-reads through `PowerManager`, started in `App.OnLaunched`), `DisplayChangeAccumulator.cs`; `MonitorIdentifyService.cs`, `MonitorService.cs` (fills `DeviceKey` from the display-config monitor device path), `LocalDisplayCatalogService.cs`
- **host output and composition** — `Host/Hosting/`, `Host/Services/Output/`, `Host/Views/OutputHosts/`, `Host/Views/OutputSetup/`, `Host/ViewModels/OutputSetup/`, `Host/Features/Show/Output/`
  - `Hosting/PipelineServiceRegistration.cs` — the only host file that names `CuePipelineRuntime` (I11)
  - `Services/Output/IOutputWindowService.cs`, `OutputWindowService.cs` — audience/stage window lifecycle: one window per connected (screen, slot), reconciled on topology `Changed`
  - `Views/OutputHosts/AudienceOutputWindow.cs`, `StageOutputPage.xaml(.cs)`, `MonitorIdentifyWindow.cs`; `Views/OutputSetup/OutputPage`, `SettingsScreensPage`, `SettingsLooksPage`, `SettingsClearGroupsPage`, `SettingsLayersPage` (+ `LayerRowTemplateSelector`, `LayersPageIds`; C736); `ViewModels/Settings/LayersSettingsViewModel.cs` (`LayersSettingsViewModel`, `LayerItem`, `DefaultTargetItem`, `LayerChoice`, `LayerGlyphs`; Looks and Clear groups list the stack layers, `LooksEditorViewModel` follows `ILayerStackService.Changed`), `ViewModels/OutputSetup/OutputViewModel.cs`, `ScreensConfigurationViewModel.cs` (built: reloads on `IScreenConfigurationService.Changed` and `IOutputTopologyService.Changed`; `AttachAsync`/`Detach`; commands go through the service), `ScreenRowItem.cs` (`ScreenRowItem`, `ScreenSlotRow`, `SlotOption`, `ArrangementChoice`, `ScreenListContext`, `ScreenSummary`), `ArrangementPreviewLayout.cs` (`ArrangementPreviewTile`); `AudienceOutputWindow.ApplyViewport`, `IOutputViewportAware`, `EdgeBlendBrushes`
  - `Features/Show/Output/ProgramOutputSurface.xaml(.cs)`, `ShowOutputColumnView*`, `Flyouts/ClearGroupsFlyoutContent`
- **output layers (target model)** — `App/Backend/Layers/` — implemented and tested; the live path (cue takes, live state, clears, stack changes, frame composition) works by `LayerId`; the host renderer draws each screen's layers in frame order, one slot per `LayerId` (a slot of a layer that left the frame fades out over the transition the layer entered with, then the host removes it) and one media player per (`LayerId`, take id) (I159); static slide surfaces are shared by every screen on the compositor: one `GpuDeviceContext` and one `SharedSurfaceCache` (`Controls/Rendering/Engine/SharedGpuDevices.cs`, `SharedSurfaceCache.cs`; the counting and spare policy is `Backend/Rendering/SharedSurfaceTable.cs`, `KeyedResourceLeases.cs`, `RenderLayerStateKey.BuildContentStamp`), and the in-slide video players are shared per (layer, take id, element) in `WinUiMediaSlotRegistry` (I159); each frame layer carries its own route mask id (`RenderLayerDescriptor.MaskId`), which the host draws on that layer's slot only (C743 keeps a limit); media end behavior and PlayNext are wired (C737 keeps the real-player check, C742).
  - `LayerRoles.cs` — `LayerRoles.RoleOf(LayerDefinition)` and `RoleOf(stack, id)`: the behavior role (built-in kind, or the kind derived from `Accepts` of a custom layer); `RoleFor(layer, content)` and `RoleFor(stack, id, content)`: the role a take of one content kind gives to a layer (a Slide and Media custom layer is Media for a video)
  - `LayerId.cs` — `LayerId` (`IsValidCustom`, `TryNormalize`), `BuiltInLayerIds`, `LayerIdJsonConverter`; `LayerItemKey.cs` — `LayerItemKey`
  - `LayerDefinition.cs` — `LayerContentKinds`, `LayerOccupancy`, `LayerBlendMode`, `LayerDefinition` (incl. `SlideMediaLayerId`)
  - `LayerStackDefinition.cs` — `LayerStackErrorCode` (incl. `LinkOnNonSlideLayer`, `InvalidSlideMediaLayer`, `InvalidDefaultTargetKind`, `UnknownDefaultTarget`, `DefaultTargetNotAccepted`, `ZIndexOutOfRange`, `InvalidDocument`, `IoFailed`), `LayerStackError`, `LayerStackResult`, `LayerStackDefinition` (`Find`, `ZIndexOf`, `TryCreate`, `DefaultTargets`, `DefaultTargetKinds`)
  - `LayerStackDefaults.cs` — `CreateDefault`; `LayerStackEdits.cs` — `AddCustom`, `Remove`, `Move`, `SetEnabled`, `Rename`, `SetAppearance`, `SetSlideMediaLayer`, `SetDefaultTarget` (`AddCustom` has `visibleByDefaultInLooks`)
  - `LayerStackDiff.cs` — `LayerStackDiff.Compute`; `LayerStackDocument.cs` — `LayerStackDocument` (`defaultTargets`), `LayerDocumentEntry` (`ToDefinition`, `FromDefinition`)
  - `LayerTargetResolver.cs` — `LayerTargetErrorCode`, `LayerTargetResult`, `LayerTargetResolver.DefaultFor` (built-in, and per stack), `RequiredAccepts`, `Resolve`
  - `App/Services/Output/LayerStackEditor.cs` — `LayerStackEditor` (rows, `DefaultTargetRows`, edits, `SetDefaultTargetAsync`, error and diagnostic messages, generated ids of the Layers page; no UI types), `LayerRow`, `DefaultTargetRow`, `LayerContentChoice`; `ILayerStackService.cs` — `ILayerStackService` (`Diagnostic`, `DiagnosticChanged`, `ResetToDefaultAsync`), `LayerStackDiagnostic`, `LayerStackChangedEventArgs`; `App/Services/Output/LayerStackService.cs` — `LayerStackService` (singleton in `Host/Hosting/PipelineServiceRegistration.cs`; saves through `ISharedConfigService`)
  - `ScreenLayerPlanner.cs` — `PlannedLayer(Layer, ZIndex, Opacity, BlendMode, ThemeVariantId, MaskId)`, `LookRouteResolver.IsVisible`, `ThemeVariantFor`, `ScreenLayerPlanner.Plan`
  - `ClearGroupResolver.cs` — `Resolve`, `ClearAll`; `ForegroundMediaRule.cs` — `LayersToClearOnSlideTake`
  - `Backend/Media/MediaEndPolicy.cs` — `MediaEndBehavior`, `MediaEndAction`, `MediaEndPolicy.Decide(mode, behavior, hasNext)`

### Data flow
- host view model -> ICueDispatcher : LiveCommand / PreparedSlideCue / PreparedMediaCue
- ICueDispatcher -> CuePipelineRuntime : same (CueDispatcher delegates)
- CuePipelineRuntime -> ICuePreparationCoordinator : PreparedSlideCue / PreparedMediaCue / CueRequest
- ICuePreparationCoordinator -> CuePipelineRuntime : PreparedCueRecord
- CuePipelineRuntime -> ILiveCommandExecutor : LiveCommand / ActionBatch
- CuePipelineRuntime -> ILayerRouter : LiveSessionSnapshot + PreparedCueRecord
- ILayerRouter -> CuePipelineRuntime : LiveSessionSnapshot
- CuePipelineRuntime -> FrameComposer : LiveSessionSnapshot
- FrameComposer -> CuePipelineRuntime : RenderFrameSet
- CuePipelineRuntime -> IAudienceHostAdapter / IStageHostAdapter : AudienceRenderFrame / StageRenderFrame
- CuePipelineRuntime -> IAudienceHostAdapter : LayerSlotId + RenderPayloadDescriptor (BindMediaSlotAsync)
- CuePipelineRuntime -> caller : DispatchReceipt
- IOutputTopologyService -> CuePipelineRuntime : OutputTopologySnapshot
- IOutputRoutingService -> CuePipelineRuntime : OutputLookDefinition (Changed event)
- (target) ILiveCommandBus -> CuePipelineRuntime : LiveCommand (C106)
- (target) CuePipelineRuntime -> ICommandLog : CommandLogEntry (C103)
- (target) IScreenFramePublisher -> IEndpointTransport / ICaptureSessionService : screen surface
- IDisplayTopologyWatcher -> IOutputTopologyService : Changed (DisplayTopologyChange, debounced 500 ms)
- IScreenConfigurationService -> IOutputTopologyService : ConfiguredScreen list + Changed
- IOutputTopologyService -> OutputWindowService / ScreensConfigurationViewModel : Changed, then GetSnapshot
- OutputWindowService -> AudienceOutputWindow -> OutputPage (IOutputViewportAware) -> MirrorSurfaceView/ScreenMirrorBrush : ScreenViewport (ApplyViewport, SetViewport)
- LayerStackDefinition + OutputLookFeedRouting + live layer ids -> ScreenLayerPlanner.Plan : IReadOnlyList<PlannedLayer> (input of the frame composer)

### Tests
- `App/Backend/Layers/`, `App/Backend/Media/MediaEndPolicy.cs` — `Tests/Services/Output/LayerStackEditorTests.cs`, `Tests/Models/Output/OutputRoutingLayerIdTests.cs`, `Tests/Backend/Layers/ScreenLayerPlannerTests.cs`, `LayerRolesTests.cs`, `ClearGroupResolverTests.cs`, `ForegroundMediaRuleTests.cs`, `LayerStackSlideMediaTests.cs`, `LayerStackDefinitionTests.cs`, `LayerStackEditsTests.cs`, `LayerStackDiffTests.cs`, `LayerStackDocumentTests.cs`, `LayerIdTests.cs`, `LayerTargetResolverTests.cs`, `LayerTestStacks.cs` (helper), `Tests/Backend/Media/MediaEndPolicyTests.cs`, `Tests/Backend/Layers/LayerStackReviewTests.cs`, `Tests/Services/Output/LayerStackServiceTests.cs`, `LayerStackDiagnosticsTests.cs`, `LayerStackEditorDefaultTargetsTests.cs` (real files in a temp folder), `Tests/Backend/Layers/LayerDefaultTargetsTests.cs`; run `dotnet test tests/ChurchPresenter.App.Tests -p:Platform=x64 --filter "FullyQualifiedName~Backend.Layers|FullyQualifiedName~LayerStackService"`
- `App/Backend/Commands/` — `Tests/Services/Pipeline/LiveCommandEnvelopeTests.cs` (new), `Tests/Reference/StageOutputReferenceTests.cs`, `Tests/Services/Pipeline/NextBuildCommandTests.cs`
- `App/Backend/Pipeline/Commands/` — `Tests/Services/Pipeline/LiveCommandBusTests.cs`, `CueDispatcherTests.cs`, `LiveRuntimeInvariantTests.cs` (new)
- `App/Backend/Pipeline/Cues/` — `Tests/Services/Pipeline/CuePreparationCoordinatorTests.cs`, `PreparedCueCacheTests.cs`
- `App/Backend/Pipeline/Routing/` — `Tests/Services/Pipeline/LayerRouterTests.cs`, `LiveRuntimeInvariantTests.cs` (new), `Tests/Reference/LivePipelineReferenceTests.cs`
- `App/Services/Pipeline/` — `CueDispatcherTests.cs`, `CustomLayerRuntimeTests.cs`, `LayerRuntimePhase5Tests.cs` (several layers of one kind, media end, foreground rule, stack race, frame order, NextBuild on a custom layer, role from content), `ClearActionProjectionTests.cs`, `MediaTransportServiceTests.cs`, `MediaTakeLiveLatencyTests.cs`, `HostFrameFeedbackTests.cs`, `LiveSessionQueryServiceTests.cs`, `SingleFrameResolutionTests.cs`, `LiveRuntimeInvariantTests.cs` (new)
- `App/Backend/Output/`, `App/Services/Output/`, `App/Models/Output/` — `Tests/Services/Output/OutputTopologyServiceTests.cs`, `OutputTopologyRenderSizeTests.cs`, `TestSupport/TopologyFixture.cs`, `OutputRoutingServiceTests.cs`, `AudienceOutputMonitorSelectionTests.cs`, `OutputTopologyInvariantTests.cs` (new), `Tests/Reference/OutputRoutingReferenceTests.cs`
- `App/Services/Output/Screens/` — `Tests/Services/Output/Screens/ScreenConfigurationServiceTests.cs`, `ScreenArrangementTests.cs`, `ScreenViewportCalculatorTests.cs`
- structure verifiers (I10, I11, I12, I23, I26) — `Tests/Services/Pipeline/PipelineStructureTests.cs` (new)
- data flow host intent -> receipt — `Tests/Services/Pipeline/LiveRuntimeInvariantTests.cs`, `SingleFrameResolutionTests.cs`
- `App/Services/Runtime/` — `Tests/Services/Runtime/ShowTimerServiceTests.cs`, `SlideActionExecutionServiceTests.cs`, `LayerRuntimePhase5Tests.cs` (custom layers in `clearpresentation` and `clearmedia`; stage/timer rows belong to the stage area)

### Structural constraints (add)
- Host files outside `Host/Hosting/` do not name `CuePipelineRuntime`, `LayerRouter`, or `LiveCommandExecutor` — reason: one command path. Verifier: `PipelineStructureTests.I11_*`.
- Only `App/Backend/Pipeline/Routing/` creates `LayerSlot` values. Verifier: `PipelineStructureTests.I12_*`.
- Only `ProgramRenderService.cs` creates a `LayerStackHost`. Verifier: `PipelineStructureTests.I23_*`.
- No Syphon and no licensing/seat/entitlement type in Application or host (README locked decisions). Verifier: `PipelineStructureTests.I26_*` (baseline `MediaContracts.cs`).

## Rendering and slide objects

- **scene compile** — `apps/windows/ChurchPresenter.Application/Backend/Rendering/` — document + theme + Look variant to an immutable `SlideScene`.
  - `SlideSceneCompiler.cs` — `ISlideSceneCompiler.Compile(SceneCompileRequest): SceneCompileResult`, `SlideSceneCompiler`
  - `SlideSceneModels.cs` — `SlideScene`, `SlideSceneNode` (+ Text, DynamicText, Shape, Vector, Media, LiveVideo, Web, Group nodes), `ScenePaintClass`, `RenderIntent`, `SceneFill`, `SceneStroke`, `SceneLayerEffect`, `SceneFeather`, `SceneVisibilityLink`, `DynamicTextBinding`, `BlendModeKind`, `ObjectFillKind`, `GlyphFillKind`, `SceneCompileRequest`, `SceneCompileDiagnostics`
  - `SceneCompileWarnings.cs` — `UnknownShapeType`, `UnknownBlendMode`, `ObjectRefCycle` (stub)
  - `SlideSceneVariants.cs` — `SlideSceneVariants` record, `SlideSceneVariantCompiler.Compile` (stub)
  - `SceneVisibilityConditionKind.cs` — `SceneVisibilityConditionKind` (stub enum)
  - `BuildStepVisibility.cs`, `TextGlyphFillPolicy.cs`, `TextTypeFormatting.cs`, `StrokePaintOptions.cs` — paint and build helpers (existing)
- **render profiles and last-mile budget** — same folder.
  - `RenderProfile.cs` — `RenderProfile(..)`, `ToCacheKey()`, `HybridVectorRasterSize`
  - `RenderProfileResolver.cs` — `ForLiveOutput`, `ForStageOutput`, `ForPreviewSlot`, `ForDeckThumbnail`, `ForEditorViewport`, `ForExport`, `StampFromScene`
  - `RenderProfileConstants.cs` — the one constants home
  - `LastMileRasterBudget.cs` — `ForcesDestinationPixelRaster`, `EnsureOffscreenWithinDestination`, `ResolveEditorCanvasTile`, `ResolveCompositionSessionDpi`, letterbox and checkerboard cell math
  - `MediaDecodePolicy.cs` — `ResolveMaxEdge`
  - `SlideSceneFitter.cs` — `Uniform`, `ResolveUniformContentSize`
  - `SurfaceRenderDiagnostics.cs` — `SurfaceRenderDiagnostics` record, `From` (stub)
- **slide slot planning** — same folder.
  - `SlidePaintRunPlanner.cs` — `Plan`, `RequiresLayeredComposition`, `ResolvePaintClass`, `EnumerateNodes`
  - `IsolationSurfacePlanner.cs` — `NeedsOffscreenIsolationSurface`, `NeedsDirect2DOpacityLayer`
  - `OutputLayerStack.cs` — `BottomToTop`, `OrderByStack`
  - `SlideCheckerboardTone.cs` — content-luminance checkerboard (Gap C205)
- **frame composition** — `ChurchPresenter.Application/Backend/Pipeline/Rendering/`
  - `FrameComposer.cs` — `Compose(LiveSessionSnapshot): RenderFrameSet` (each audience frame from `ScreenLayerPlanner.Plan` with the feed routing in `snapshot.FeedRoutings`; the audio lane is appended), `BackgroundAboveMediaNote`, `BackgroundFillHidesMedia` (stub)
- **canonical compositor and frame publisher (host)** — `apps/windows/ChurchPresenter/Adapters/Rendering/Pipeline/`
  - `ProgramRenderService.cs` — one `LayerStackHost` per screen id; applies a frame in its layer order, keyed by `LayerId`; a layer that left the frame exits through `LayerStackHost.ExitLayerAsync` (fade, then the slot is removed, and the players of the layer are released); a layer's own `MaskId` is resolved with `IMaskAssetCatalog` and applied to its slot (`ApplyLayerMaskScene`); `RenderLayerStateKey` (Application, `Backend/Rendering`) is the redraw key (mask id, take id)
  - `IScreenFramePublisher.cs` — `GetScreenSurface`, `GetScreenRenderSize`, `TryGetVisibleSlideScene`, `Subscribe` (no-op, C213)
  - `IProgramRenderService.cs` — `ApplyDynamicGlyphs(screenId, LayerId, tokens)`
  - `OperatorPreviewSession.cs` — mirrors the canonical surface
- **Win2D scene engine (host)** — `apps/windows/ChurchPresenter/Controls/Rendering/Engine/` — `SceneSurfaceRenderer`, `LayerStackHost`, `SlideLayerComposition`, `SceneCompositor`, `SceneDisplayListCache.TryGet/Record`, `SceneTextLayoutCache.GetOrCreate`, `CompositionSurfacePool.Acquire`, `SceneDrawOptionsFactory.ForLiveOutput/ForDeckThumbnail`, `ThumbnailEngine`, `SharedVideoFrameSource` (one frame copy per player), `VideoSurfaceRenderer` (per-screen brush), `Gradients/ISceneGradientRenderer`, `BackgroundEffectFill`, `InSlideLiveSurfaceKind.cs` (`BackgroundEffectSampleSource`)
- **slide cards and thumbnails (host)** — `Controls/SlideCard/`, `Services/SlideCard/ISlideCardThumbnailService.cs`, `ViewModels/SlideCard/`

### Data flow
- document + theme + Look variant -> `ISlideSceneCompiler` : `SceneCompileRequest`
- `ISlideSceneCompiler` -> `SlideSceneFitter` / `RenderProfileResolver` : `SlideScene`
- `RenderProfileResolver` -> host engine : `RenderProfile`
- `SlideScene` -> `SlidePaintRunPlanner` : `IReadOnlyList<SlidePaintRun>`
- `SlideScene` -> `IsolationSurfacePlanner` : `SlideSceneNode`
- `CuePreparationService` -> `PreparedCue` : `PresentationRenderPayload` (frozen `SlideScene`)
- `FrameComposer` -> host adapters : `RenderFrameSet`
- `ProgramRenderService` -> `LayerStackHost` : layer payloads per screen
- `IScreenFramePublisher` -> windows, stage, `OperatorPreviewSession` : `CompositionVisualSurface` at `RenderSize`
- `ISlideCardThumbnailService` -> `ThumbnailEngine` : `SlideScene` at `RenderIntent.Thumbnail`

### Tests
- `Backend/Rendering/SlideSceneCompiler.cs` — `tests/ChurchPresenter.App.Tests/Rendering/SlideSceneCompilerTests.cs`, `SlideObjectCompilerCompletenessTests.cs`, `SlideSceneCompilerContractTests.cs` (new)
- `Backend/Rendering/RenderProfile*.cs`, `LastMileRasterBudget.cs`, `MediaDecodePolicy.cs`, `SlideSceneFitter.cs`, `SlidePaintRunPlanner.cs` — `RenderProfileLastMileTests.cs`, `LastMileRasterBudgetTests.cs`, `SlideSceneFitterTests.cs`, `SlidePaintRunPlannerTests.cs`, `RenderProfileContractTests.cs` (new)
- `IsolationSurfacePlanner.cs`, `SlideCheckerboardTone.cs`, `Pipeline/Rendering/FrameComposer.cs`, `Services/Editor/LayerEffectStack.cs` — `IsolationSurfacePlannerTests.cs`, `tests/.../Services/Pipeline/FrameComposerTests.cs`, `RenderingPolicyContractTests.cs` (new)
- structure (I30, I33, I34, I35, I46, I47) — `RenderingStructureTests.cs` (new)
- shared fixture slides — `RenderingFixtures.cs` (new)
- data flow compile -> fit -> plan — `RenderProfileContractTests.I37_bound_live_and_dynamic_nodes_never_share_a_static_run`, `I38_fitter_scales_group_children_once_and_keeps_line_height`
- benchmarks — `tests/ChurchPresenter.Rendering.Benchmarks/*`: in-repo Stopwatch harness (`Harness/`, BCL only) with the budget scenarios `CompileFitPlanLyric`, `CoalescedFillPreviewFrames`, `WarmTakeLiveSingleResolution`, and the `ScreenFanOut*` scenarios (`ScreenFanOutBenchmarks.cs`: plan, compose, and take cost for 3 screens with 24 layers; C738). Run `dotnet run --project tests/ChurchPresenter.Rendering.Benchmarks -c Release -p:Platform=x64 -- [--filter X] [--iterations N] [--warmup N] [--json path] [--list]` (not CI gates, C216)

### Structural constraints
- Win2D + Composition for vector/text; `MediaPlayer` -> `CompositionSurfaceBrush`; `MediaPlaybackList` for loops — reason: destination-pixel D2D AA, gapless worship loops (REQ-RND-012/013). Verifier: none in my folders (request to media area).
- App rendering types have no `Microsoft.UI` — existing I2.
- Profiles only through `RenderProfileResolver` — I46 verifier.
- No `Viewbox` around scene rasters — I47 verifier.
- Test stack MSTest (`MSTest.Sdk`, Microsoft.Testing.Platform runner set in `global.json`) with native `Assert` and hand-written fakes in `tests/ChurchPresenter.App.Tests/TestSupport/Fakes/` (no mock library); JSON Schema checks use the in-repo `Schemas/JsonSchemaValidator.cs`. Tests guard logic, data, formats, and invariants; app behavior is verified by driving the packaged app. Packaged E2E only via `scripts/windows/` (see `.claude/rules/windows-build-verification.md`).

## Content root, catalog, packages, settings, and Core


- **content-store (Core)** — `apps/windows/ChurchPresenter.Core/Cpres/` — daily-store folder and `.cpres` ZIP read/write, export rewrite, untrusted-archive guards.
  - `CpresStorage.cs` — `Open(path)`, `Save(path, state)`, `UnpackArchiveToFolder(archive, folder)` (contract; Gap C300)
  - `CpresFolderReader.cs` / `CpresFolderWriter.cs` — `Open`, `ReadMediaFromFolder`; `Save` (contract: read-only old file fails before any write; rename-old, move-new, delete-old swap; Gap C300, C308)
  - `CpresBundleReader.cs` / `CpresBundleWriter.cs` — `Open`, `ReadMediaFromBundle`; `Save`, `ResolveSourceBytes` (contracts; Gap C300, C303, C305-C307)
  - `CpresBundleExporter.cs`, `CpresBundleExportOptions.cs` — `Export(source, dest, options)`, `ResolveBundleMode()` (Gap C310)
  - `CpresPathGuard.cs` — `NormalizeEntryPath`, `ResolveUnderRoot` (stub)
  - `CpresFormatVersion.cs` — `Current`, `IsSupported` (stub)
  - `CpresInventoryVerifier.cs` — `CpresInventoryIssueKind`, `CpresInventoryIssue`, `Verify` (stub)
  - `SafeZipExtractor.cs` — `ZipExtractLimits`, `ExtractTo` (stub)
- **catalog repository** — `apps/windows/ChurchPresenter.Application/Services/Content/` — libraries, playlists, folders over the registries.
  - `ICatalogService.cs` / `CatalogService*.cs` — `Catalog`, `LoadAsync(trigger)`, `SaveAsync()` (data-layer contracts; Gap C304, C336); `CatalogService.PersistenceAndRepair.partial.cs` `RepairContentLayoutAsync` moves orphan presentation storage only (I68)
  - `ILibraryRegistryService.cs` / `IPlaylistRegistryService.cs` (+ impls) — `LoadIndexAsync`, `SaveIndexAsync`, `LoadAllAsync`, `LoadAsync`, `SaveAsync`, `DeleteAsync`, `RegistryExists` (data-layer contracts)
  - `IContentStore.cs` / `ContentStore.cs` — `ReadJsonAsync`, `WriteJsonAsync` (Gap C304), `TryWriteJsonAsync` (atomic), `GetStamp`
  - `IContentDirectoryService.cs` — `EnsureDocumentsLayoutAsync` (Gap C335), `GetMachineStateDirectory`, `GetConfigurationsDirectory`
  - `ContentNaming.cs` — `SanitizeFileName` (Gap C339), `EnsureUniqueDirectoryPath` (Gap C340); `ContentRegistryFolders.cs` (folder name allocation)
  - `IContentRootWatcher.cs` — external-edit events, no write-back (contract)
  - `FolderRepositorySyncService.cs` — `IFolderRepositorySyncService.Preview/Execute` (contract; Gap C345)
  - `IContentSyncService.cs` — `SyncPreviewRowKind`, `SyncPreviewRow`, `SyncPreview`, `IContentSyncService` (stub)
  - `IContentCleanupService.cs` — `CleanupCandidate`, `IContentCleanupService`, `IRecycleBinAdapter` (stub)
  - `IRecoveryCommandService.cs` — `IRecoveryCommandService.RunAsync` (stub)
  - `Search/IQuickSearchService.cs` — `QuickSearchQuery`, `QuickSearchHit`, `IQuickSearchService` (stub)
  - `Bible/IBibleGenerateService.cs` — `BibleSlideOptions`, `BibleGenerateRequest`, `BibleGenerateResult`, `BibleRegeneratePreview`, `IBibleGenerateService` (stub)
- **collection packages** — `Services/Content/` — `.cplibrary` / `.cpplaylist`.
  - `ICollectionPackageService.cs` / `CollectionPackageService.cs` — export, preview, import (contracts; Gap C302, C311-C314, C317, C319, C321-C323, C326)
  - `PackageItemValidator.cs` — internal `Validate(items, rawKinds, isLibrary)` (stub)
  - `AtomicZipFile.cs` — internal `WriteAsync(dest, write, ct)` (stub)
  - `PlaylistPackageFolders.cs` — `folderPath` mapping (unchanged)
- **support packages** — `Services/Support/` — `.cpsupport`.
  - `ISupportPackageService.cs` / `SupportPackageService.cs` — `ExportAsync`, `PreviewImportAsync`, `ImportAsync` (contracts; Gap C301, C302, C319, C320, C327-C329, C333, C334)
  - `ISupportImportReconciler.cs` — `SupportReconciliationIssue`, `SupportReconciliationResult`, `ISupportImportReconciler` (stub)
  - `SupportExportSanitizer.cs` — internal `Sanitize(fileName, json)` (stub)
- **settings storage** — `Services/Settings/`, `Models/Settings/`.
  - `ISharedConfigService.cs` — `LoadAsync`, `SaveAsync`, `TrySaveAsync` (reports failed files, `ConfigSaveResult`), `OutputLoadError` (contracts; Gap C304, C329)
  - `IMachineStateService.cs` — `LoadAsync`, `SaveAsync` (contracts; Gap C304, C331)
  - `MachineStateModels.cs` — `DeviceBindingsState` holds `AudioOutputDevices` (audio output id to device id, I161; legacy `mainAudioOutputDeviceId` read once), `InspectorAudioOutputDeviceId`, `VideoInputs : List<VideoInputBinding>`; `VideoInputBinding {InputId, Name, DeviceId}` (skeleton, I144)
  - `MachineStateModels.cs` — `RecentFilesState.Pickers` (`pickers`: picker id → recent choices, newest first); `Services/Settings/RecentPicks.cs` — `RecentPicks { MaxPerPicker, LookThemePicker(feedId), Get, Push }` (tests: `RecentPicksTests.cs`)
  - `HiddenSettingDefaults.cs` — `HiddenSettingDefaults.Apply` (called by `SettingsService.Assemble`; I145)
  - `PortabilityClass.cs` — `PortabilityClass {PortableShow, UserUi, MachineBinding, Cache}`, `PortabilityAttribute` (new; applied to every settings file record in `SharedConfigModels.cs`, `MachineStateModels.cs`, `WorkspaceDto.cs`)
- **content models** — `Models/Content/`, `Models/Support/`, `Backend/Content/`.
  - `ContentRecoveryModels.cs` — `RelinkState`, `RecoveryCommandKind`, `RecoveryCommandMap.DefaultFor` (stub)
  - `SupportRecordKind.cs` — `SupportRecordKind`, `SupportPackageErrorCode`, `SupportPackageException`
  - Target-shape notes (Gap lines, no type change): `PlaylistItemKind` (C315), `ContentAccessFailureKind` / `ContentResourceStamp` (C342), `ContentChangeKind` (C341), `SupportPackageChangeKind` (C319), `SupportPackagePreviewChange` (C332), `PresentationRefDto` (C313, C318), `PlaylistItemKindLiterals.Parse` (C314)
- **interface contracts** — `schemas/` (new, repo root) — JSON Schema 2020-12, TARGET shape, `$id` = `https://churchpresenter.local/schemas/<file>` so refs resolve by file name.
  - `cpres.manifest.schema.json` (optional `destinationLayerId`: the layer a take goes to when the caller names none), `cpres.slides.schema.json`, `cpres.arrangement.schema.json` (also the daily store files)
  - `cpcollection.common.schema.json`, `cplibrary.manifest.schema.json`, `cplibrary.library.schema.json`, `cpplaylist.manifest.schema.json`, `cpplaylist.playlist.schema.json`
  - `cpsupport.manifest.schema.json`
  - `media.index.schema.json` (`Media/Index.json`: items with `cueDefaults.endBehavior`, `role`, `playNext`, and the item `destinationLayerId`; `$defs/mediaItem` is shared), `media.playlist.schema.json` (`Media/Playlists/<id>/Playlist.json`)
- **Show sidebar (LIB-054..LIB-077)** — unchanged; mapped to the existing REPO_MAP "Show sidebar" entries and I1..I7.

### Data flow
- CpresFolderWriter -> Presentations/{title}/ : BundleSaveState
- CpresFolderReader -> PresentationProjectService : ParsedBundle
- CatalogService -> ILibraryRegistryService / IPlaylistRegistryService : LibraryManifest / PlaylistManifest (then DomainIndex)
- ILibraryRegistryService / IPlaylistRegistryService -> IContentStore : JSON file writes
- CatalogService -> IContentChangeBus : ContentChangeEvent(CatalogRefreshed), one per SaveAsync, after the last write
- IContentRootWatcher -> IContentChangeBus : ContentChangeEvent (external edits); -> CatalogService : LoadAsync(ExternalSync)
- CollectionPackageService -> CpresBundleExporter : source path, CpresBundleExportOptions -> embedded .cpres
- CollectionPackageService -> ICpresDocumentService.UnpackToFolder -> CpresStorage.UnpackArchiveToFolder : untrusted .cpres (target: through CpresPathGuard)
- CollectionPackageService -> ICatalogService : LibraryDto / PlaylistDto (import), CatalogDto (export)
- CollectionPackageService -> IContentChangeBus : PackageImportCompleted
- SupportPackageService -> Configurations/*.json : bytes (target: SupportExportSanitizer on export, sha256 check on import)
- SupportPackageService -> IContentChangeBus : PackageImportCompleted
- ISupportImportReconciler (stub) -> IMachineStateService : OutputBinding
- SharedConfigService -> Configurations/{Name}.json : OutputConfig, ShowConfig, ...
- MachineStateService -> %LocalAppData%/ChurchPresenter/MachineState/{Name}.json : OutputBinding, CacheState, ...
- IContentCleanupService (stub) -> IRecycleBinAdapter : full path
- IRecoveryCommandService (stub) -> IContentChangeBus : one change event per relink

### Tests
- `apps/windows/ChurchPresenter.Core/Cpres/` — `tests/ChurchPresenter.Core.Tests/CpresPathSafetyTests.cs`, `CpresWriterContractTests.cs` (helpers `CpresTestFiles.cs`); existing `CpresRoundTripTests.cs`, `CpresFolderRoundTripTests.cs`
- catalog repository — `tests/ChurchPresenter.App.Tests/Services/Content/CatalogRepositoryContractTests.cs` (real temp root via `ContentRootFixture.cs`; I56, I67, I68); existing `CatalogServiceTests.cs`, `PresentationFolderStorageIntegrationTests.cs`
- ownership and delete — `tests/ChurchPresenter.App.Tests/Services/Content/ContentOwnershipTests.cs`
- collection packages — `tests/ChurchPresenter.App.Tests/Services/Content/CollectionPackageContractTests.cs`; existing `CollectionPackageServiceTests.cs`, `Show/Sidebar/SidebarPersistenceTests.cs`
- support packages — `tests/ChurchPresenter.App.Tests/Services/Support/SupportPackageContractTests.cs`; existing `SupportPackageServiceTests.cs`
- settings storage — `tests/ChurchPresenter.App.Tests/Services/Settings/SettingsStorageContractTests.cs`; existing `SharedConfigServiceTests.cs`, `MachineStateServiceTests.cs`
- structure verifiers (I50, I53, I60, I62, I63) — `tests/ChurchPresenter.App.Tests/Services/Content/ContentStructureTests.cs`
- `schemas/` — `tests/ChurchPresenter.App.Tests/Schemas/PackageSchemaTests.cs` (loader `SchemaSet.cs`)
- data flow export -> import (library and playlist) — `CollectionPackageContractTests.L_REQ_008_*`, `P_REQ_007_*`

## Editor, authoring, documents, and themes


- **authoring documents** — `App/Services/Documents/`, `App/Models/Documents/` — the only writers of presentation bytes (I70).
  - `IPresentationCommitService.cs`, `PresentationCommitService.cs` — `CommitAsync(project, path, selectedSlideId, ct): PresentationCommitResult` (contract; Gap C428, C432)
  - `IPresentationDocumentService.cs` — `Open(path): PresentationDocument` (Gap C405; target `OpenAsync` + `CommitAsync(DocumentMutation)`)
  - `QuickEditTextLayerService.cs` — `IQuickEditTextLayerService.BuildDraftAsync`, `ApplyEdits` (Gap C423)
  - `IQuickEditService.cs` — `IQuickEditService { CreateDraftAsync, CommitAsync }`, `QuickEditCommitResult` (stub, target shape)
  - `IDocumentUndoStack.cs` — `IDocumentUndoStack { PresentationId, CanUndo, CanRedo, Push, Undo, Redo, Reset }`, `DocumentUndoStack` (stub)
  - `IReflowEditService.cs` — `IReflowEditService { InsertSlideBreak, CombineWithPrevious }`, `ReflowEditResult`, `ReflowEditService` (built, pure clone-and-edit; wired into the Reflow page: Ctrl+Enter and Backspace at block start via `ReflowViewModel`)
  - `SlideHotKeyPolicy.cs` — `SlideHotKeyPolicy.TryAssign`, `HotKeyAssignResult`, `HotKeyAssignOutcome` (stub)
  - `PresentationInfoMutation.cs` — `Apply`, `AttachArtwork`, `PresentationInfoState` (built)
  - `Models/Documents/DocumentMutationModels.cs` — `DocumentMutationCategory`, `DocumentMutation`, `DocumentMutationPolicy.PersistsImmediately` (stub)
  - `Models/Documents/ArrangementOccurrenceModels.cs` — `ArrangementOccurrenceKey { Format, TryParse }` (stub)
  - `Models/Documents/PresentationCopyrightInfo.cs` — `PresentationCopyrightInfo` (Gap C406)
- **authoring autosave and shortcuts** — `App/Services/Authoring/`, `Host/Services/Authoring/`
  - `App/Services/Authoring/AuthoringAutosavePolicy.cs` — `ShouldSchedule`, `GetDelay` (Gap C400, C401)
  - `Host/Services/Authoring/AuthoringAutosaveCoordinator.cs` — `Schedule`, `Cancel`, `FlushAsync` (Gap C404)
  - `App/Services/Authoring/AuthoringShortcutRouter.cs` — `AuthoringShortcutRouter.Resolve`, `AuthoringKeyChord`, `AuthoringFocusScope`, `AuthoringShortcutCommand` (stub)
  - `App/Services/Authoring/PresentationTimelineModels.cs` — `ITimelineService { IsPlaying, PlayAsync, Stop, RecordAsync }`, `PresentationTimeline`, `TimelineMarker`, `TimelineMarkerKind` (stub)
- **editor canvas math and session** — `App/Services/Editor/`, `App/Models/Editor/`
  - `EditorCanvasGeometryService.cs` (+ `.Selection.cs`) — `IEditorCanvasGeometryService` (contracts on oriented API; Gap C411, C412, C442), `LayerBounds`, `EditorCanvasTransform`, `EditorTransformHandle`
  - `EditorSelectionGeometry.cs` — `EditorLayerTransform` (Gap C410), `OrientedBox`, `EditorHandleLayout`, `EditorDimensionBadgePlacement`, `EditorSelectionChrome`, `EditorTransformHandleMode`
  - `EditorSelectionChromeModel.cs` — `EditorSelectionChromeModel`, `EditorObjectOutline`, `EditorChromeLayerInput`, `EditorSelectionChromeBuilder.Build` (stub)
  - `EditorTransformSession.cs` — `EditorTransformSession { StartTransforms, ActiveHandle, IsActive, Begin, Commit, CancelRestore }` (stub)
  - `EditorCanvasSelectionPolicy.cs` — `IsCanvasSelectable`, `ResolveCanvasHit`, `MoveLineEndpoint`, `ToggleEditorHidden`, `LineEndpoints` (stub)
  - `EditorCanvasViewportService.cs` — `IEditorCanvasViewportService` (Gap C409)
  - `EditorLivePropertySession.cs` — `EditorLivePropertySession { Begin, Note, TryConsumeFrame, End, Classify, RequiresOverlayReraster }`
  - `IEditorSessionService.cs`, `EditorSessionService.cs` — `InspectorScope`, `Viewport`, selection (Gap C408)
  - `EditorMutationService.cs` — `IEditorMutationService` (contracts; Gap C402, C428, C438)
  - `EditorNumericPrecision.cs`, `TextBoxSizingPolicy.cs` (Gap C441), `PaintStackReorder.cs`, `GradientStopOps.cs`, `InteractiveGeometryPreview.cs`, `LayerZOrder.cs`, `LayerInlineRename.cs`, `LayerEffectStack.cs`, `FontFamilyClassifier.cs`, `CssHexColor.cs` (built)
  - `App/Models/Editor/EditorModels.cs` — `EditorInspectorScope` (Gap C407), `EditorViewportState`, `EditorMutationResult`
- **themes** — `App/Services/Themes/`, `App/Models/Themes/`
  - `ThemeApplicationService.cs` — `IThemeApplicationService` (Gap C427), `ThemeApplyOptions`
  - `ThemeLibraryService.cs` — `IThemeLibraryService` (contract REQ-EDT-019; `DeleteThemeAsync` removes the file and index entry; saves and deletes register their files with `IContentWriteSuppressor`)
  - `ThemeDocumentProjection.cs` — `ThemeDocumentProjection { PseudoPath, TryParsePseudoPath, ProjectedSection, ToWorkingProject, ApplyBack }` (I143)
  - `IThemeDocumentService.cs` — `IThemeDocumentService { OpenAsync, CommitAsync, CreateAsync, DuplicateAsync, CreateFromSlideAsync, DeleteAsync }`, `ThemeDocument`, `ThemeDocumentService` (I143; not in DI until the host Theme shell uses it)
  - `Models/Editor/EditorShellModels.cs` — `EditorShellKind`, `EditorShellCapabilities` (flags), `EditorShellCapabilityTable { For, IsBuilt }` (I143)
  - `Models/Themes/TransitionResolver.cs` — `Resolve`, `Normalize`, `ToLayerTransition` (contract AUTH-044)
- **editor host** — `Host/Features/Editor/`, `Host/Controls/Editor/`, `Host/ViewModels/Editor/`
  - **shared editor core** — `Features/Editor/Shells/` (not a `Core/` folder: a `ChurchPresenter.Features.Editor.Core` namespace would shadow `ChurchPresenter.Core`; `Shells/` is already in the I73 and I9 scans). Canvas, layers panel, inspector, and chrome are shared by every shell; document-specific behavior sits behind the plugin. No per-shell branch in the view model (I143).
    - `IEditorShellPlugin.cs` — `IEditorShellPlugin { Kind, Capabilities, InspectorScopes, LeavePrompt, Labels, EmptyMessage, CreateNavigatorContent, LoadAsync, CommitAsync, SaveAsAsync, AddSlideAsync, DuplicateSlideAsync, DeleteSlideAsync, MoveSlideAsync, OnSlideSelectionChanged, ShowLiveAsync, IsExternalChangeOf }`, `EditorShellDocument`, `EditorLeavePrompt`, `EditorShellLabels { GroupHeader, SectionHeader, LabelHeader, SectionEmptyChoice, WideSectionField }` (contract, Gap C446; `PresentationShellPlugin.LoadAsync` reads disk, `AddSlideAsync` copies the anchor section)
    - `EditorShellCatalog.cs` — `IEditorShellCatalog.Resolve`, `EditorShellCatalog` (in DI; `Resolve` checks `EditorShellCapabilityTable.IsBuilt`)
    - `Presentation/PresentationShellPlugin.cs` — `PresentationShellPlugin` (in DI; owns load, commit, Save As, slide structure with persist-first, Show, selection sync, external change, leave prompt)
    - `Theme/ThemeShellPlugin.cs` — `ThemeShellPlugin` plus theme-only `ListThemesAsync`, `CreateThemeAsync`, `DuplicateThemeAsync`, `DeleteThemeAsync`, `RenameTheme`, `SetThemeAspectRatio`, `MapSlideToGroup`, `AddSlideFromPresentationSlide`, `CreateThemeFromSlideAsync`, `ApplyToOpenPresentationAsync`, and `MoveSlideRelativeAsync` (in-memory; holds the opened `ThemeDocument` baseline; in DI)
    - `EditorShellHost.xaml(.cs)` — `EditorShellHost { Attach, SyncSelection }` (navigator slot from the plugin, canvas host, layers panel, inspector, Editor keyboard accelerators; the navigator column resizes through a `PanelGapSplitter`)
    - `IEditorShellPage.cs` — `IEditorShellPage { Plugin, ShellHost, CanLeaveAsync }` (implemented by `EditorWorkspacePage` and `ThemeEditorPage`; the shell navigation coordinator and the close flush call `CanLeaveAsync`)
    - `Theme/ThemeEditorPage.xaml(.cs)` — `ThemeEditorPage` (routed from the Theme Library tab; reloads on entry, `Detach` on leave)
    - `Theme/ThemeNavigatorView.xaml(.cs)` — `ThemeNavigatorView` (theme picker, theme actions menu, theme slides through `EditorSlideGroupExpander`, add-theme-slide footer; holds no document state; a failed theme command goes to `ReportFailure`, the Editor alert bar; AutomationIds `ThemeNavigatorPicker`, `ThemeNavigatorMore`, `ThemeNavigatorAddSlide`)
    - `../Navigator/IEditorNavigatorHost.cs` — `IEditorNavigatorHost` (what `EditorSlideGroupExpander` needs from `SlideNavigatorView` or `ThemeNavigatorView`)
  - `ViewModels/Editor/EditorWorkspaceViewModel.Shell.partial.cs` — `Shell`, `Capabilities`, `Supports*` flags (Notes, Build, ShowLive, SaveAs, ApplyTheme, SlideTransition, SectionSetsSlideLabel), `Labels`, `AttachShell`
  - `ViewModels/Editor/EditorWorkspaceViewModel.Alert.partial.cs` — `AlertSlot`, `ReportAlert(OperatorAlert)`, `ReportFailure(string)`, `DismissAlert` (the Editor page's own status slot, shown by the icon `EditorAlert` in `Controls/Editor/EditorCanvasViewChromeBar.xaml`, I175; a failed save, flush, load, slide change, or take reports a `Failure`; a successful save or flush clears only a save failure, so another failure stays until dismissed or replaced; `StatusMessage` stays quiet)
  - `Controls/Editor/EditorSelectionAdorner.xaml.cs` — `EditorSelectionAdorner` (Gap C413)
  - `Controls/Editor/PanelGapSplitter.cs` — `PanelGapSplitter { Orientation, DragStarted, DragDelta, ResetRequested }` (hover-revealed resize handle in the 8 DIP gap between editor panels; used by `EditorShellHost` and `RightInspectorPanel`)
  - `ViewModels/Editor/EditorWorkspaceViewModel*.cs` — `ShowLive` (Gap C403)
- **Reflow and Theme Library host** — `Host/Views/Reflow/`, `Host/ViewModels/Reflow/`, `Host/Views/Themes/`, `Host/ViewModels/Themes/`
  - `ViewModels/Reflow/ReflowViewModel.cs` — `ReflowViewModel` (text blocks, split/combine via `IReflowEditService`, thumbnails, slide properties)
  - `ViewModels/Reflow/ReflowTextItem.cs` — `ReflowTextItem`, `ReflowTextGroup`, `ReflowFocusRequest`
  - `ViewModels/Themes/ThemesViewModel.cs` — `ThemesViewModel` (Gap C430, C457)

### Data flow
- `EditorWorkspaceViewModel -> IEditorMutationService : Action<PresentationSlide> / Action<SlideLayer>`
- `IEditorMutationService -> IEditorSessionService : PresentationProject (working copy, dirty flag)`
- `EditorWorkspaceViewModel -> AuthoringAutosaveCoordinator : Schedule(createdChange) / FlushAsync`
- `AuthoringAutosaveCoordinator -> AuthoringAutosavePolicy : EditorSettingsDto`
- `IEditorMutationService -> IPresentationCommitService : PresentationProject + path`
- `IPresentationCommitService -> IPresentationProjectService : PresentationProject (disk write)`
- `IPresentationCommitService -> ICuePreparationService : presentation path (source cue invalidation)`
- `IPresentationCommitService -> IContentChangeBus : ContentChangeEvent (PresentationUpdated)`
- `ReflowViewModel / ThemesViewModel -> IPresentationCommitService : PresentationProject + path`
- `ThemesViewModel -> IThemeLibraryService : ThemeTemplate`
- `EditorWorkspaceViewModel -> IEditorShellPlugin : EditorShellDocument (load, commit, slide structure, Show, selection, leave prompt, capabilities)`
- `PresentationShellPlugin -> IPresentationCommitService / ISlideItemActionService / IShowContentBrowseService / IActivePresentationService`
- `ThemeShellPlugin -> IThemeDocumentService : ThemeDocument (working project)`
- (target) `IThemeDocumentService -> ThemeDocumentProjection : ToWorkingProject / ApplyBack (pure)`
- (target) `IThemeDocumentService -> IThemeLibraryService : ThemeTemplate (one save per commit; delete)`
- `ThemeShellPlugin -> IPresentationCommitService : ApplyToOpenPresentationAsync (presentation commit path, never a live slot)`
- `EditorWorkspaceViewModel -> IShowContentBrowseService : TakeSlideLiveAsync(path, slideId) (Editor Show only) -> IPresentationTakeService.TakeSlideAsync (no target layer, no playlist; C803)`
- `EditorCanvasGestureCoordinator -> IEditorCanvasGeometryService : EditorLayerTransform + EditorCanvasTransform`
- `IEditorCanvasGeometryService -> EditorSelectionAdorner : EditorHandleLayout (target: EditorSelectionChromeModel)`
- `EditorWorkspaceViewModel -> EditorLivePropertySession : EditorLivePropertyKind per sample; TryConsumeFrame per vsync`
- (target) `IReflowEditService -> IPresentationCommitService : ReflowEditResult.Project`
- (target) `IDocumentUndoStack -> IEditorMutationService : PresentationProject (undo state)`
- (target) `ITimelineService -> ICueDispatcher : LiveCommand per marker`

### Tests
- `App/Services/Authoring/` — `tests/ChurchPresenter.App.Tests/Services/Authoring/AuthoringAutosavePolicyTests.cs`, `AuthoringShortcutRouterTests.cs`
- structure I70, I73, I77 — `tests/ChurchPresenter.App.Tests/Services/Authoring/AuthoringStructureTests.cs`
- `App/Services/Documents/` — `tests/.../Services/Documents/PresentationCommitServiceTests.cs`, `AuthoringDocumentRulesTests.cs`, `AuthoringStubContractTests.cs`, `ReflowEditServiceTests.cs` (plus existing `QuickEditTextLayerServiceTests.cs`, `PresentationInfoMutationTests.cs`)
- `App/Services/Editor/` — `tests/.../Services/Editor/EditorUnionGeometryTests.cs`, `EditorTransformSessionTests.cs`, `EditorCanvasSelectionPolicyTests.cs`, `EditorSelectionChromeBuilderTests.cs`, `EditorMutationStructuralTests.cs` (plus the existing 20 files in that folder)
- `App/Services/Themes/`, `App/Models/Themes/` — existing `tests/.../Services/Themes/TransitionResolverTests.cs`, `ThemeVariantOptionCatalogTests.cs`; theme apply preservation in `AuthoringDocumentRulesTests.Theme_apply_keeps_notes_actions_and_media_cues_AUTH_032`
- shared editor core and theme projection (I143) — `tests/.../Services/Themes/ThemeDocumentProjectionTests.cs`, `ThemeDocumentServiceTests.cs`, `ThemeLibraryWriteSuppressionTests.cs` (live; the service tests also cover `ThemeLibraryService.DeleteThemeAsync`); `tests/.../Structure/ThemePseudoPathStructureTests.cs` (I143 pseudo-path scan); `tests/.../Editor/EditorShellCatalogTests.cs` (capability table, host catalog source scan, and no-per-shell-branch scan live). Host plugins, `EditorShellHost`, `ThemeEditorPage`, and `ThemeNavigatorView` have no unit test (the test project does not reference the host, C443); verify in the packaged app. The Editor status icon (I175) has a source scan in `Structure/StatusIconStructureTests.cs`.
- data flow Editor mutation -> commit -> change bus — `PresentationCommitServiceTests.CommitAsync_saves_once_invalidates_cues_once_and_publishes_one_presentation_change_AUTH_006`

## Media, import, and host shell

- **media cues and assets** — `apps/windows/ChurchPresenter.Application/Backend/Media/` — asset identity, cue profile/override/resolve, relink, cleanup graph, playlists.
  - `MediaContracts.cs` — `MediaAssetKind`, `MediaStoragePolicy`, `MediaAvailabilityStatus`, `MediaCueRole`, `MediaScalingMode`, `MediaPlaybackMode`, `MediaCropRegion`, `MediaEffectSettings`, `LiveVideoInputHealth`, `LiveVideoTransportKind`, `MediaAvailability`, `AudioRoutingMetadata`, `MediaAsset`, `AssetReference`, `MediaSearchRoot`, `MediaRelinkResult`, `MediaRelinker.TryRelink`, `LiveVideoInput`
  - `MediaCueContracts.cs` — `MediaTransition`, `MediaCueProfile.ResolveRetriggerBehavior/Apply`, `MediaCueOverride`, `MediaCue.Resolve`, `ResolvedMediaCue`, `AudioCue.Resolve`, `ResolvedAudioCue`
  - `MediaPlaybackContracts.cs` — `MediaPlaybackLayerTarget`, `MediaPlaybackRequest`, `MediaPlaybackCoordinationSnapshot`
  - `MediaPlaylistContracts.cs` — `PlaylistAdvanceMode`, `MediaPlaylist`, `AudioPlaylist`, `MediaReferenceSurface`, `MediaReferenceNode`, `MediaCleanupCandidate`, `MediaCleanupReferenceGraph.Analyze`
  - `MediaCueValidation.cs` — `MediaCueValidation.Validate` (stub), `MediaCueValidationResult`
  - `MediaImportPreset.cs` — `MediaImportPreset.Default`, `CreateProfile` (stub), `ImageDurationKind`, `ImageDurationPolicy`
  - `MediaRelinkPlanner.cs` — `MediaRelinkPlanner.Plan` (stub), `MediaRelinkMatchKind`, `MediaRelinkCandidate`, `MediaRelinkPlan`, `MediaRelinkFileInfo`, `MediaCleanupAction`
  - `LiveInputAudioContracts.cs` — `LinkedAudioMode`, `LinkedAudioPolicy.ShouldPlayLinkedAudio` (stub), `NetworkAudioChannelLimits.Clamp` (stub)
  - `AudioCueCategoryContracts.cs` — `AudioCueCategory`, `AudioCueCategoryDefaults.For` (stub)
  - `PlaybackMarkerContracts.cs` — `PlaybackMarker`, `PlaybackMarkerCrossing.Crossed` (stub)
- **media services** — `apps/windows/ChurchPresenter.Application/Services/Media/` — library, cue prep, `LayerPlayerLeaseTable<T>` (one player per (`LayerId`, take id), I159), `LeaseCounter`, `DisposalBatch`, slide media layers, transport lanes, drawer read model.
  - `Models/Media/MediaLibraryModels.cs` — `MediaCueDefaults` (adds `EndBehavior`, `Role`, `PlayNext`, `ResolveEndBehavior`, `ResolveRole`, `Clone`), `MediaLibraryItem.DestinationLayerId`; `Models/Media/MediaEndChoice.cs` — `MediaEndChoice`, `MediaEndChoices` (`Of`, `Apply`: the "When it ends" choice over `Loop`, `PlayNext`, `EndBehavior`); `Models/Output/MediaDestinationModels.cs` — `MediaDestinationResolver` (`TryChooseTarget`, `Choices`: Default layer plus enabled accepting layers, the stored one checked)
  - `IMediaLibraryService.cs` (+ `MediaLibraryService*.cs`) — `UpdateItemDestinationAsync`, `GetAssetsAsync`, `BuildCleanupReferenceGraphAsync`, `RelinkItemPathAsync`, `RelinkMissingFromSearchRootsAsync`, playlist/item CRUD
  - `MediaPlaybackTarget.cs` — `MediaPlaybackTarget {MediaFiles, AudioFiles, Announcements}`
  - `MediaCatalogCardDto.cs` — `MediaCatalogCardDto`, `MediaCatalogCardProjection.Build` (stub)
  - `IPlaybackMarkerScheduler.cs` — `IPlaybackMarkerScheduler` (stub)
  - `OutputAudioContracts.cs` — `AudioOutputRoutingSnapshot`, `DuplicateAudioAdvisor.ShouldWarn` (stub), `IOutputAudioMonitorService` (stub), `ILiveVideoInputCatalog` (stub)
  - `DeviceCatalogContracts.cs` (skeleton) — `DeviceOption`, `IAudioOutputDeviceCatalog`, `IVideoCaptureDeviceCatalog` (I144)
  - `AudioOutputSettingsService.cs` — `AudioOutputSelection` (`OutputDevices`, `DeviceFor`), `IAudioOutputSettingsService` (`SetOutputDeviceAsync`, `SetInspectorDeviceAsync`), `AudioOutputSettingsService` (in DI; I144, I161)
  - `VideoInputSettingsService.cs` — `IVideoInputSettingsService`, `VideoInputSettingsService` (in DI)
  - `ConfiguredVideoInputCatalog.cs` — `ConfiguredVideoInputCatalog : ILiveVideoInputCatalog` (not in DI; Gap C726)
  - unchanged: `CuePreparationService.cs`, `SlideMediaLayerBuilder.cs`, `MediaInference.cs`, `MediaCueDisplayNameResolver.cs`
- **media models** — `Application/Models/Media/` — `MediaLibraryItem`, `MediaCueDefaults`, `MediaPlaylistManifest`, `MediaLibraryIndex`, prepared-cue and drawer models (unchanged).
- **foreign import (one-way)** — `apps/windows/ChurchPresenter.Application/Services/Import/` — sniff, safe zip, safe XML, text/pptx/ProPresenter mappers, report.
  - `ImportContracts.cs` — `ImportKind`, `ImportPreview`, `ImportCommitRequest`, `ImportResult`, `ImportProvenance`, `IImportService` (stub interface)
  - `ImportSniffer.cs` — `ImportSniffer.Classify` (stub)
  - `ImportLimits.cs` — `ImportLimits.HardMaximum`, `Clamp` (stub)
  - `SafeXml.cs` — `SafeXml.Create` (stub), `ImportLimitExceededException`
  - `SafeZipReader.cs` — `ISafeZipReader` (stub interface), `SafeZipEntryInfo`, `SafeExtractResult`
  - `ImportedDocumentSet.cs` — `ImportedDocumentSet`, `ImportedMediaFile`, `ImportedPlaylist`, `ImportedPlaylistItem`
  - `ImportReport.cs` — `ImportReport`, `ImportReportSeverity`, `ImportReportEntry`; `ImportReportWriter.cs` — `ImportReportWriter.Format` (stub)
  - `ImportSkipCodes.cs` — stable codes (IMP-050)
  - `ProPresenterElementMapper.cs`, `ProPresenterElementDto.cs` — `TryMapProPresenterElementJson`, `MapElement`
  - `Text/TextLyricsImporter.cs` — `TextLyricsImporter.Decode/Parse/ExtractRtfText` (stub), `Extensions`, `GroupLabels`, `TextImportDocument`, `TextImportGroup`, `TextImportSlide`
  - `Office/IPptxImporter.cs` — `IPptxImporter` (stub interface)
  - `ProPresenter/IProPresenterImporter.cs` — `IProPresenterImporter` (stub interface), `ImportedSupportSet`
- **icons** — `Application/Services/Icons/` — `NucleoUiSvgParser`, `NucleoUiSvgModels`.
- **host media adapters** — `apps/windows/ChurchPresenter/Adapters/Media/` — players, sources, thumbnails.
  - `Pipeline/WinUiMediaSlotAdapter.cs` — `BindAsync`, `PreloadAsync`, `SourceFailed`, `LastError`
  - `Pipeline/WinUiPlaybackClockSurfaceHost.cs` — `Attach`
  - `WinUiLiveVideoAdapter.cs`, `WinUiMediaSlotRegistry.cs` (one player per layer take via `LayerPlayerLeaseTable<T>`, `GetOrCreate(slot, takeId, ...)`, `ReleaseBeforeAsync`, I159); `MediaSourceFactory.cs`, `MediaThumbnailLoader.cs`, `MediaFileMetadataReader.cs`
  - `Pipeline/NetworkVideoInputCatalog.cs` — `NetworkVideoInputCatalog : ILiveVideoInputCatalog` (stub, internal)
- **host device catalogs** — `apps/windows/ChurchPresenter/Adapters/Devices/` — `WindowsAudioOutputDeviceCatalog` (`DeviceClass.AudioRender`), `WindowsVideoCaptureDeviceCatalog` (`DeviceClass.VideoCapture`); both in DI (`WinUiHostServiceRegistration`). `Adapters/Media/Pipeline/AudioOutputRouter` (static; `Initialize`, `Attach(player, layer)`, `SetCueVolume`, `ApplyToAll`) sets `MediaPlayer.AudioDevice` and `Volume` on every player that `WinUiMediaSlotAdapter` builds, from `IAudioRoutingService.Resolve(layer)` and the output device in `IAudioOutputSettingsService`, and follows both `Changed` events (I161). `App.LoadDeviceSettingsAsync` loads both settings services at launch. Pages: `Views/Settings/SettingsAudioPage` and `SettingsInputsPage` with `ViewModels/Settings/AudioSettingsViewModel` and `VideoInputsSettingsViewModel` (in `ShellNavigation`).
- **Audio routing** (I161, C744) — ProPresenter-style audio outputs and per-source routes, separate from the visual layer stack and Looks. Status: built.
  - `App/Backend/Audio/AudioOutputId.cs` — `AudioOutputId` (`Main`, `IsMain`, `TryNormalize`: `main` or `output-[a-z0-9-]{1,40}`)
  - `App/Backend/Audio/AudioRoutingDefinition.cs` — `AudioOutputDefinition {Id, Name, Volume}`, `AudioRoutingErrorCode`, `AudioRoutingError`, `AudioRoutingResult`, `AudioRoutingDefinition` (`MaxOutputs` 8, `MaxNameLength` 40, `Outputs`, `AudioBin`, `LayerRoutes`, `TryCreate`, `CreateDefault`, `Find`), `AudioRoutingEdits` (`AddOutput`, `RenameOutput`, `SetVolume`, `RemoveOutput`, `SetAudioBin`, `SetLayerRoute`)
  - `App/Backend/Audio/AudioRouteResolver.cs` — `ResolvedAudioRoute(Output, Gain)`, `AudioRouteResolver.Resolve(routing, muted, layer)`
  - `App/Backend/Audio/AudioRoutingDocument.cs` — `AudioRoutingDocument` (Configurations/Audio.json, schema `schemas/configurations.audio.schema.json`, `ToDefinition`, `FromDefinition`), `AudioOutputDocumentEntry`
  - `App/Services/Audio/IAudioRoutingService.cs`, `AudioRoutingService.cs` — `Current`, `Diagnostic`, `Changed`, `LoadAsync` (one-time migration of `layerStack.audioEnabled`), `ApplyEditAsync`, `IsMuted`/`SetMuted` (session only), `Resolve`; reads and writes through `ISharedConfigService.Audio`/`UpdateAudio` (in DI)
  - Host: `Adapters/Media/Pipeline/AudioOutputRouter.cs`; `Views/Settings/SettingsAudioPage` (Outputs, Routing, Inspector) with `ViewModels/Settings/AudioSettingsViewModel`. Settings > Layers lists visual layers only.
  - Tests: `tests/ChurchPresenter.App.Tests/Backend/Audio/`, `Services/Audio/AudioRoutingServiceTests.cs`, `Services/Media/AudioOutputSettingsServiceTests.cs`, `Schemas/PackageSchemaTests.cs`
- **host control adapters** — `apps/windows/ChurchPresenter/Adapters/Control/` — `RemoteApiHostService : IApiHostService, IRemoteApiStatus` (thin Kestrel transport; tags each request with its listener bind mode; reports Starting, Listening, Failed, Off over `IRemoteApiRouter`: `CreateEmptyBuilder` + `UseKestrelCore`, one `app.Run` delegate, bind from `RemoteApiListenPlan`, 413 over `MaxBodyBytes`, restart on settings change; in DI, C634), `WindowsMidiPortService : IMidiPortService` (picks a backend at start with `MidiBackendSelector`: `IMidiBackend` implementations `MidiServicesBackend` (Windows MIDI Services, built) and `WinRtMidi1Backend` (WinRT `Windows.Devices.Midi`, built); facts from `MidiPlatformProbe`; C819). Status: built and in DI (`Hosting/ControlServiceRegistration.cs`); MIDI Services needs the classes in Windows (C819); no TCP listener (C634).
- **macros panel** — the Show page Macros panel, the main place to run and change macros (I173, I174, C825): Application `Services/Automation/MacroPanel.cs` — `MacroPanelChip`, `MacroPanelRow` (with `IconImagePath`, `IconNucleo`), `MacroPanelCollection`, `MacroPanelLayout { AllMacrosId, MinRunHighlight, RunHighlightUntil, ShowsRunHighlight, ResolveCollectionId, Collections, Rows, MemberIndex, Chips }`, `MacroPanelActionGroup`, `MacroPanelCollectionChoice`, `MacroPanelMenu`, `MacroPanelFieldStyle`, `MacroPanelFieldItem`, `MacroPanelActionMenu`, `MacroPanelBackgroundMenu`, `MacroPanelMenus { MaxMenuChoices, For, ForBackground, FieldItems, ActionGroups }`, `MacroPanelEdits { Rename, SetColor, SetIcon, SetRunOnStartup, ToggleCollection, MoveToCollection, AppendAction, AppendMediaAction, RemoveAction, MoveAction, SetField, SetActionEnabled, ReplaceAction }`, `MacroIconChoice` (with `Set`), `MacroIconSet`, `MacroPanelChoices { DefaultIcon, DefaultColor, Icons, Swatches, GlyphOf, NucleoIconPrefix, NucleoStems, InterfaceNucleoStems, RetiredIcons, NucleoStem, IsMacroNucleoStem, ImageIconPrefix, IconFolderName, MaxImageIconBytes, ImageIconExtensions, MediaFileTypes, ImageIconKey, ImageFileName, IsAudioMedia }`, `MacroPanelEditOutcome`, `MacroPanelEditResult` (with `ActionId`), `IMacroActionPopoverSession`, `IMacroPanelService` (with `AddMediaActionAsync`, `ImportIconAsync`, `IconImagePath`), `MacroPanelService` (its file commands in `MacroPanelImports.cs`; custom icons in `Configurations/MacroIcons/`); `MacroAutoStyle.cs` — `MacroAutoStyle { AutoIconKey, MixedIcon, MinContrast, Colors, ContrastWithWhite, IsAutoIcon, StoredKey, IsAuto, ResolvedIcon, IconFor, ColorFor }` (automatic icon at read time, generated color at creation); `MacroPanelState.cs` — `MacroPanelViewState` (with `Restore`), `MacroPanelViewFields`, `IMacroPanelStateStore`, `MacroPanelStateStore` (machine state `MachineState/MacroPanel.json`, schema `schemas/machinestate.macropanel.schema.json`). Host: `ViewModels/Show/Macros/MacrosPanelViewModel.cs` (`MacrosPanelViewModel`: view state restore and debounced save, run highlight deadlines), `MacrosPanelRows.cs` (`MacroPanelRowViewModel` with `ShowsRunHighlight`, `MacroPanelChipViewModel`, `MacroPanelCollectionViewModel`), `MacroActionPopoverViewModel.cs`; view `Features/Show/ShowControls/Macros/MacrosPanelView.xaml` (with `.Menu.cs` context menu, keyboard commands, color and icon pickers, `.Background.cs` background menu for a right-click away from a macro, `.Media.cs` Add Media Action and Import Icon pickers and the icon bitmaps, and `.Collections.cs` collection flyout; `MacroIconTiles.cs` picker tiles shared with `MacroEditorView`, with the full-width Automatic buttons, the dividers, and `ScrollWithParent`; `MacroEmptyState.xaml` the empty states of the panel and the editor; `MacroTile.xaml` the macro tile (color and icon) of the editor header, macro list, and Icon row; the macro icon SVGs in `Assets/Icons/Nucleo/Macro/`, drawn by `NucleoOutlineIcon.MacroKind`), loaded by `ShowControlsPanelView.xaml` on the Macros tab; `MacroFieldTemplates.xaml` (the field template shared with `MacroEditorView`). Wiring: `ShowViewModel.MacrosPanel` from the `Func<MacrosPanelViewModel>` factory in `Hosting/ViewRegistration.cs`; UI Automation ids start with `MacrosPanel`. Wiring: `IMacroPanelStateStore` in `Hosting/MacroServiceRegistration.cs`. Tests: `Services/Automation/MacroPanelTests.cs`, `MacroAutoStyleTests.cs`, `MacroIconSetTests.cs`, `MacroPanelServiceTests.cs` (and `.Imports.cs`), `MacroPanelStateStoreTests.cs`, `Schemas/MacroPanelStateSchemaTests.cs`, `Hosting/MacroServiceRegistrationTests.cs`, `Structure/MacroPanelStructureTests.cs`.
- **macro editor view models** — `apps/windows/ChurchPresenter/ViewModels/Show/Macros/` — thin adapters over Application rules (I172): `MacroEditorViewModels.cs` (`MacroLibraryViewModel`, `MacroListItemViewModel`), `MacroEditorViewModel.cs` (`MacroEditorViewModel`, `MacroPaletteGroup`, `MacroCollectionToggleViewModel`), `MacroEditorRows.cs` (`MacroActionRowViewModel`, `MacroTriggerRowViewModel`), `MacroFieldViewModels.cs` (`MacroFieldViewModel`, `MacroListOptionViewModel`), `MacroConditionViewModels.cs` (`MacroConditionEditorViewModel`, `MacroConditionRowViewModel`, `MacroTriggerEditorViewModel`). View: `Features/Show/ShowControls/Macros/MacroEditorView.xaml`, `MacroEditorDialog` (opened by Open in Macro Editor in the Macros panel (`MacrosPanelOpenEditorItem`, `MacrosPanelPopoverOpenEditor`) through `ShowViewModel.CreateMacroEditor`), `MacroEditorAutomationIds`. Gaps: C808.
  - Application rules in `Services/Automation/`: `MacroEditorLayout.cs` (`MacroEditorRow`, `MacroEditorTarget`, `MacroMoveTarget`, `MacroEditorLayout`), `MacroEditorFields.cs` (`MacroFieldKind`, `MacroFieldSpec<T>` (with `OffText`), `MacroFieldDisplay`, `MacroFieldText`, `MacroActionFields`, `MacroSlideFields`), `MacroEditorTimerFields.cs` (`MacroTimerOverrideFields`), `MacroEditorConditions.cs` (`MacroConditionList`, `MacroTriggerFields`), `MacroConditionTree.cs` (`MacroConditionNode`, `MacroConditionNodeKind`, `MacroConditionTree`), `MacroEditorTransfer.cs` (`MacroPaletteEntry`, `MacroExportScope`, `MacroEditorTransfer`), `MacroEditorState.cs` (`MacroEditorPrompts` with `MacroPendingAction` and `MacroSaveOutcome`, `MacroEditorStatus`, `MacroPropertyEdits`, `MacroEditorDecisions` with `MacroRevertStep`, `MacroOpenDecision`, `MacroSaveBlock`, and `MacroOpenGate` for the delete, revert, discard, save-block, and latest-open-wins rules), `MacroEditorRowText.cs` (`MacroActionRowInfo`, `MacroTriggerRowInfo`, `MacroEditorRowText`), `MacroFieldEditing.cs`, `MacroReferenceOptions.cs` (`IMacroReferenceOptions`, `MacroReferenceOptions`, singleton in DI). Tests: `Services/Automation/MacroEditorLayoutTests.cs`, `MacroEditorEditingTests.cs`, `MacroEditorStateTests.cs`.


- **host media services** — `ChurchPresenter/Services/Media/` — `IMediaStartupWarmupService.QueueStartupWarmup`, `MediaThumbnailCache`.
- **media drawer** — `ChurchPresenter/Features/Show/MediaDrawer/` — `MediaDrawerView`.
- **host shell** — `ChurchPresenter/` root — `App.OnLaunched`, `MainWindow` (`AppWindow_Closing`, `MainWindow_Closed`), `NavigationTeardown.TeardownCompositionSurfaces`, `AppThemeHelper`, `AppMetadata`; shared `Views/Common`, `ViewModels/Shell`, `Controls/Common`, `Converters`, `Resources`, `Interop`, `Adapters/FileSystem`, `Features/Common`. First-party replacements for toolkit controls: `Controls/Settings/` (`SettingsCard`, `SettingsExpander`, their automation peer and `SettingsControls.xaml` styles; I125) and `Controls/Common/PaneSizer.cs` (+ `PaneSizerAutomationPeer`, `PaneSizerStyles.xaml`).
- **kept shell pages (I178)** — host page XAML roots set `NavigationCacheMode="Required"` (`Views/Show/ShowPage.xaml`, `Features/Editor/EditorWorkspacePage.xaml`, `Features/Editor/Shells/Theme/ThemeEditorPage.xaml`, `Views/Reflow/ReflowPage.xaml`, `Views/Settings/SettingsPage.xaml`); revisits call `EditorWorkspaceViewModel.ResumeAsync` / `ReflowViewModel.ResumeAsync`, which reload only on a content change (Application `PresentationModelUtilities.HasSameContent`); `SceneCanvasView.TeardownForNavigation` and `SlideCardPageLifecycle.OnNavigatedFrom` stop work and keep images. Frame slides: `Hosting/FrameSlideTransition.cs` (suppress the frame's transition, slide the page's RenderTransform), used by `NavigationService.NavigateFrameContent`, `ShowDeckContentNavigation`, `SettingsNavigation`, `SettingsPage`, and `ShellNavigation.FrameBack`. Trace: `Frame.Navigated ... instance=`, `PageReady: page=… revisit=`. Test: `Structure/PageRetentionStructureTests.cs`.
- **deck image retention (I177)** — host `Services/Show/ShowDeckThumbnailService.cs` (`OnShowUnloaded` keeps bindings, `WarmLanes` parallel warm queue), `Services/Show/SlideDeckThumbnailCache.cs` (one shared display source per cache key, bounded by I179), `Controls/SlideDeckThumbnailSurface.cs` (instant swap for a recycled card, stops a running crossfade), `ViewModels/Show/ShowViewModel.ContentWatcher.partial.cs` (`RefreshOpenPresentationOnShowReturnAsync`). `ShowViewModel.TryKeepBrowseStackForOpen` keeps the playlist browse stack when an open does not change its sections (trace `OpenPath: browse stack kept|rebuilt`).
- **deck image memory and live-safe warm (I179)** — Application `Services/Show/Deck/DeckThumbnailResidency.cs` (`DeckThumbnailResidency`: byte budget, least recently used eviction, `Pin`); host `Services/Show/SlideDeckThumbnailCache.cs` (`StoreImage`, `GetDisplaySource`, `PinKeys`, `ResidentBytes`), `Services/Show/DeckThumbnailPixelSnapshot.cs` (GC memory pressure per bitmap), `Services/Show/ShowDeckThumbnailService.cs` (`PinShownImages` pins shown and live keys, `StartWarm` at Low priority, same-cards page-ready dedupe), `Services/Show/DeckThumbnailRasterMetrics.cs` (audience raster target cached until topology `Changed`), `Features/Show/Deck/ShowDeckContentPresenter.xaml` (lyric groups as nested `ItemsRepeater`s, load-once `x:Load` surfaces `LoadSingleDeck*` in `.xaml.cs`), `Controls/SlideCard/SlideCardControl.xaml` (`x:Bind Item.*`). Trace: `DeckThumb.Pin`, `DeckThumb.Evict`.
- **first-open content entrance (I176)** — Application `Services/Shell/FirstOpenGate.cs` (`IFirstOpenGate { TryClaim, HasOpened }`, `FirstOpenGate`, `FirstOpenKeys`; singleton in `Hosting/WinUiHostServiceRegistration.cs`); host `Controls/Common/ContentEntrance.cs` (`ContentEntrance.RunOnFirstOpen`, `EntranceRegion`, `EntranceEdge`: `OpacityTransition` + `TranslationTransition` from the region edge, once per page per launch, trace `Entrance.Play`/`Entrance.Skip`/`Entrance.Start`). Callers: `ShowPage.RunFirstOpenEntrance` (sources pane via `ShowSidebarView.FindPaneEntranceTarget` from the left, deck and media drawer up, output column from the right), `EditorShellHost.RunFirstOpenEntrance` (Editor and Theme Library: navigator left, canvas up, inspector right), `ReflowPage` (text left, thumbnails right), `SettingsPage` (hub up). Tab switches keep the directional slide of `ShellNavigation.Transitions`; the launch navigation has none. Deck selection (`ShowDeckContentNavigation.NavigateForSourceSelection`) commits in place when the deck page type stays the same, and otherwise commits as soon as the incoming page loads. Implicit `ListView`/`GridView` styles in `App.xaml` replace the default item entrance with `ReorderThemeTransition` only, so lists do not replay an entrance on each page build. Trace lines `Startup:`, `ShowInit:`, `DeckSelect:`, and `OpenPath:` time launch and deck selection.

### Data flow
- `IMediaLibraryService -> MediaCatalogCardProjection : IReadOnlyList<MediaAsset>`
- `MediaCatalogCardProjection -> MediaDrawerView (via ViewModels/Show) : IReadOnlyList<MediaCatalogCardDto>`
- `MediaCue + MediaAsset -> MediaCue.Resolve : ResolvedMediaCue`
- `ResolvedMediaCue -> MediaPlaybackRequest.FromResolvedCue : MediaPlaybackRequest`
- `MediaImportPreset -> MediaCueProfile (new cues only) : MediaCueProfile`
- `MediaRelinkPlanner -> IMediaLibraryService.RelinkItemPathAsync : MediaRelinkPlan`
- `IMediaLibraryService.BuildCleanupReferenceGraphAsync -> MediaCleanupReferenceGraph.Analyze : MediaCleanupReferenceGraph`
- `PlaybackMarkerCrossing -> IPlaybackMarkerScheduler -> ILiveCommandBus : IReadOnlyList<PlaybackMarker> -> LiveCommand`
- `ImportSniffer -> IImportService : ImportKind`
- `ISafeZipReader -> IPptxImporter / IProPresenterImporter : SafeExtractResult`
- `SafeXml -> IPptxImporter / IProPresenterImporter : XmlReader`
- `TextLyricsImporter / IPptxImporter / IProPresenterImporter -> IImportService : ImportedDocumentSet + ImportReport`
- `IImportService.PreviewAsync -> import preview dialog : ImportPreview`
- `IImportService.CommitAsync -> catalog + content root : ImportResult`
- `IMediaStartupWarmupService -> WinUiMediaSlotAdapter.PreloadAsync : source path`

### Tests
- `Backend/Media/` — `tests/ChurchPresenter.App.Tests/Backend/Media/MediaCueRuleTests.cs` (new), `MediaRelinkAndCleanupTests.cs` (new), `Reference/MediaCueReferenceTests.cs`
- device settings (I144, I145) — `tests/ChurchPresenter.App.Tests/Services/Media/{AudioOutputSettingsService,VideoInputSettingsService,ConfiguredVideoInputCatalog}Tests.cs`, `Services/Settings/{HiddenSettingDefaults,SettingsServiceHiddenDefaults}Tests.cs`; `MachineStateServiceTests` covers the round trip. Host catalogs and DI are still open (C726)
- `Services/Media/` — `tests/.../Services/Media/MediaStructureTests.cs` (new, I100/I106 verifiers), `MediaLibraryServiceGraphTests.cs`, `MediaLibraryServiceResilienceTests.cs`, `CuePreparationServiceTests.cs`, `LibraryMediaAuthoringTests.cs` (C737, C743), `SlideMediaLayerBuilderTests.cs`, `MediaInferenceTests.cs`, `LayerPlayerLeaseTableTests.cs` (I159, in-slide key and screen release; also `LeaseCounter`, `DisposalBatch`), `Backend/Rendering/SharedSurfaceTableTests.cs` (I159, C738: shared surface counting, spare bound, device generation; `KeyedResourceLeasesTests`), `Backend/Rendering/RenderLayerStateKeyTests.cs` (C743 mask key, I159 take key)
- `Services/Import/` — `tests/.../Services/Import/ImportSecurityTests.cs` (new, I90–I93 verifiers), `ImportContractTests.cs` (new), `ProPresenterElementMapperTests.cs`
- host `Adapters/Media`, `Features/Show/MediaDrawer`, shell root — `MediaStructureTests.I100_*` (source scan only; behavior needs the packaged smoke path)
- data flow import -> catalog — no integration test yet (C529).
- first-open content entrance (I176) — `tests/ChurchPresenter.App.Tests/Services/Shell/FirstOpenGateTests.cs`; `tests/ChurchPresenter.App.Tests/Structure/EntranceStructureTests.cs` (source scan); the animation is checked in the packaged app through the `Entrance.*` trace lines.
- deck image memory (I179) — `tests/ChurchPresenter.App.Tests/Services/Show/Deck/DeckThumbnailResidencyTests.cs`; `tests/ChurchPresenter.App.Tests/Structure/DeckThumbnailCacheStructureTests.cs` (source scan); the warm's effect on takes needs the packaged app.

### Structural constraints (proposed)
- Import parsers live in `Application/Services/Import` with no WinUI — reason: testable, offline parsing (I §7). Verifier: I2 + `ImportSecurityTests`.
- XML only via `SafeXml`, zip only via `ISafeZipReader` — reason: archives are hostile (IMP-036..040). Verifier: `ImportSecurityTests.I92_*`, `I93_*`.
- `MediaPlayer` only in `Adapters/Media/Pipeline` — reason: one player identity for preview and output (REQ-WIN-007). Verifier: `MediaStructureTests.I100_*`.
- .NET 11 (`net11.0-windows10.0.26100.0`, C# 15), min Windows 10 17763, packaged MSIX, MSTest (native `Assert`, hand-written fakes), verification via `scripts/windows` + winapp (W38, W61–W63). Verifier: csproj/manifest (none automated).
- Prefer stock WinUI + Fluent (W46) — guideline, no verifier.

## Stage, Show operator, automation, and administration


- **stage layouts and providers** — `apps/windows/ChurchPresenter.Application/Backend/Stage/` — layout model, providers, projection. Status: partial.
  - `StageModels.cs` — `StageAudienceCommandMode`, `StageLayoutElementKind`, `StageLayoutElement`, `StageLayout`, `StageScreenState`, `StagePresentationSnapshot`, `StageDataRequest`, `StageDataResult`, `IStageDataProvider` (built; target shape differs, C600–C602)
  - `StageDataProviders.cs` — `StageDataProviderCatalog.DefaultProviders`, `StagePresentationDataProvider`, `StagePreviewDataProvider`, `StageGeneratedDataProvider`, `StageCustomDataProvider` (built)
  - `StageCommandError.cs` — `StageCommandError`, `StageCommandResult` (type only; not used yet, C612)
  - `StagePresentationProjector.cs` — `StageSlideEntry`, `StageProjectionInput`, `IStagePresentationProjector.Project`, `StageCursor`, `StagePresentationProjector` (built)
  - `StageLayoutCommands.cs` — `StageLayoutTemplate`, `IStageLayoutCommands { CreateFromTemplateAsync, SaveLayoutAsync, DuplicateLayoutAsync, DeleteLayoutAsync }`, `IStageSceneCompiler { Compile, Invalidate }`, `StageLayoutCommands` (stub)
  - `StageProviderSources.cs` — `StageMessageState`, `StagePlaybackMarkerValue`, `IStageExtendedSources { GetChordChart, GetNextMarker }`, `StagePreviewCost`, `IStagePreviewCostMonitor`, `StageExtendedSources` (stub)
  - Related, other owners: `Services/Output/IStageLayoutRegistryService.cs` (read-only registry, built), Host `Adapters/Rendering/Pipeline/ProgramRenderService.cs` as `IStageHostAdapter` (built). Stage Layout Editor host UI: stub only as caveat C604.
- **overlays, timers, clears** — `apps/windows/ChurchPresenter.Application/Backend/Overlays/` — generated state, timers, message dismiss, clear groups. Status: partial.
  - `OverlayModels.cs` — `OverlayContentKind`, `OverlayLayerIdentity { TryGetAudienceLayer, IsStageOnly }`, `OverlayContentState`, `GeneratedTimerKind`, `TimerDefinition`, `TimerSnapshot`, `TimerTokenValueProvider`, `GeneratedStateSnapshot`, recovery state records (built; C613, C619)
  - `OverlaySceneFactory.cs` (built)
  - `ShowTimerRuntime.cs` — `TimerColorTrigger`, `IShowTimerRuntime { Running, Start, Stop, Reset, Tick }`, `TimerDisplayFormat.Format` (built, C614), `IMessageDismissScheduler { OnShown, OnTick }`
  - `ClearGroupCatalog.cs` — `ClearMember`, `ClearGroupDefinition`, `ClearGroupCatalog { CreateDefaultGroups, ResolveTarget }` (stub)
  - Related, other owners: `Services/Runtime/ShowTimerService.cs` (single-timer runtime, built, C615), `Services/Runtime/ShowTimerControl.cs` (`IShowTimerControl.ApplyAsync`: one-run override (kind, duration, targetTime, allowOverrun) plus source and correlation id over `IShowTimerService`, built, in DI, C807), `Models/Output/OutputRoutingModels.cs` (`OutputRoutingDefaults.ExpandClearScope`, `ResolveClearGroupLayers`, per-Look clear groups, built, C608–C610).
- **Show Controls** — `apps/windows/ChurchPresenter.Application/Services/Show/Controls/`, `Models/Show/` — audio bin, stage, timers, messages, props, macros panels. Status: partial.
  - `IShowControlsService.cs`, `ShowControlsService.cs` — `LoadAsync`, `SaveAudioPlaylistAsync`, `TriggerAudioCueAsync`, `SaveMessageAsync`, `ShowMessageAsync`, `HideMessageAsync`, `SavePropAsync`, `TogglePropAsync`; no macro members (C800): the host builds the macro panel from `IMacroLibraryService.Current`; `ShowControlsService` takes `IMacroDeferredEffects`, `SetStageLayoutAsync`, `SetStageMessageAsync` (built; C612)
  - `ShowControlCommandBuilder.cs` — `IShowControlCommandBuilder { BuildMessage, BuildHideMessage, BuildProp, BuildLook, BuildStageMessage }` (read-only; null for an unknown id; the caller stamps CorrelationId), `ShowControlCommandBuilder` (built; ctor takes `ISharedConfigService`, `ISettingsService`, `ILayerStackService`, `IOutputTopologyService`; not in DI)
  - `Models/Show/ShowControlsModels.cs` — `ShowControlsSnapshot`, panel item records, `ShowControlsModelHelpers` (built)
  - `Models/Show/ShowControlsFeatureIds.cs` — `ShowControlsFeatureIds { AudioBin, Stage, Timers, Messages, Props, Macros, All }` (built constants); `ShowControlsFeatureOrder { Normalize, Move }` (stub)
  - Host `Features/Show/ShowControls/` — `ShowControlsPanelView`, `ShowControlsNavigation.Route` (tags `audio`… — C605), five `Pages/ShowControls*Page` (built; the Macros tab shows `Macros/MacrosPanelView`)
  - Host `ViewModels/Show/ShowViewModel.ShowControls.partial.cs` (built), `ShowControlsViewModel.cs` — `ShowControlsViewModel { FeatureOrder, SelectedFeatureId, MoveFeature }` (stub, C606)
  - Host `ViewModels/Show/ShowViewModel.ClearActions.partial.cs` — `RefreshOutputClearActions`, `SynchronizeActions` (built; C607, C611); `ShowClearGroupsFlyoutViewModel.cs` (built)
  - Announcement transport lane selector: not built (C620).
- **automation and control** — `apps/windows/ChurchPresenter.Application/Services/Automation/` (new) — command sources around the one executor. Status: stub (no macro runs until Phase 1, C630, C800).
  - `MacroAutomation.cs` — `IActionPalette { Available, CreateDefault, Describe }` (defaults always save; Available has handler kinds plus engine-native kinds, never audioInput or capture), `ActionPalette(IMacroActionHandlerRegistry)` (built, singleton in DI, C802), `IShortcutCommandMap` (stub, C636)
  - `MacroEditing.cs` — `MacroActionSlot`, `MacroIfBranch`, `MacroDraftEdits` (pure draft edits), `MacroEditorConflict`, `IMacroEditorSession { Draft, IsDirty, Validation, Conflict, ActiveActionIds, Update, SaveAsync, Revert }`, `IMacroEditorService { OpenAsync, CreateAsync }`, `MacroEditorService` (built, singleton in DI, C808, C817), internal `MacroEditorSession` and `MacroActionTree`, `MacroRunHighlight` (I172)
  - `ControlSettings.cs` — `ControlSettings { RemoteApi, MidiInputDeviceIds, MidiInputDeviceNames, MidiBindings, MidiIndexMaps, MidiOutDefaultDeviceId, MidiOutDefaultDeviceName }` (machine-local `MachineState/Control.json`, schema `machinestate.control.schema.json` mirrors it property for property), `IControlSettingsStore { Current, ReadFailed, Changed, LoadAsync, SaveAsync, GetOrCreateApiTokenAsync, RegenerateApiTokenAsync }`, `ControlSettingsStore` (built, in DI, C822)
  - `ControlSettingsEditing.cs` — `ControlSettingsEditing { Check, SetApiEnabled, SetBindMode, SetHttpPort, SetInputEnabled (with the device name), SetMidiOutDefault, OutputChoices, WithInput, AddBinding, ReplaceBinding, RemoveBinding, Learn (from a `MidiLearnResult`), AddIndexMap, ReplaceIndexMap, RemoveIndexMap, SnapshotTargets, HardwareNote, WithHardwareEnabled, IsHardwareEnabled, DeviceRows, MacroChoices, DescribeApi (from `RemoteApiStatusSnapshot`), ListenAddress, TokenText, NoteName }`, `ControlSettingsEdit`, `MidiDeviceRow`, `ControlMacroChoice` (built; the rules of Settings › Control: every edit starts from the store's current value and passes the store's rules; C822). Host: `Views/Settings/SettingsControlPage` (hub card `SettingsControlCard`), `ViewModels/Settings/ControlSettingsViewModel.cs` (API, token, status from `IRemoteApiStatus`, save), `ControlSettingsViewModel.Midi.cs` (devices on `DevicesChanged`, default output, bindings, Learn through `IControlInputService.BeginLearn`, index maps, collection `HardwareEnabled` through `IMacroLibraryService`), `ControlSettingsRows.cs` (built, in DI)
  - `MacroReferenceCatalog.cs` — `MacroReferenceCatalog` (built): implements the macro reference port `IMacroReferenceCatalog` over `ISharedConfigService`, `ILayerStackService`, `ILiveInputCatalog`, `ICatalogService` (playlists), and `IMediaLibraryService` (media id snapshot), outside the Macros folder (I167); `IMacroReferenceRefresh { RefreshMediaAsync }` (built; one instance with the catalog in DI; called by `App.StartLaunchAutomationAsync` before the trigger service starts, C817)
  - `MacroMediaSource.cs` — `MacroMediaSource` (built, in DI, C802; shares `Services/Media/MediaBinCues.cs` lookup and audio-lane shaping with `ShowControlsService.TriggerAudioCueAsync`): implements `IMacroMediaSource` over `IMediaLibraryService`, `ICuePreparationService`, and `ICuePreparationCoordinator` (live inputs)
- **macros** — `Services/Automation/Macros/` — ProPresenter-parity macros (ordered actions, color, icon, collections, run on startup, nested macros) plus presentation/slide takes, layer control, logic (wait, wait-until, if, variables, stop), event triggers, MIDI, and the remote API. Stored in `Configurations/Show.json` (`macros`, `macroCollections`; schema `schemas/configurations.macros.schema.json`). Status: skeleton (C630, C800–C809). Build phases: 1 engine, library, parity handlers, startup, Show Controls and slide-action callers; 2 take port, presentation/playlist/layer and logic actions, conditions, variables; 3 editor UI, event triggers, MIDI, remote API.
  - `MacroModels.cs` — `MacroDefinition { SchemaVersion, Id, Name, CollectionIds, Color, Icon, Actions, RunOnStartup, Retrigger, EventTriggers }`, `MacroRetriggerPolicy`, `MacroCollection { Id, Name, Order, HardwareEnabled }`, `MacroCatalogOrder.MembersOf`, `MacroEventTrigger` (TimerEnded, LayerBecameEmpty, LayerBecameOccupied, PresentationWentLive, LookActivated, VariableChanged, AtTime), `MacroEventTriggerJsonConverter`, `MacroCatalog { Macros, Collections, Version, Unreadable }`, `UnreadableMacro`, `MacroDefinitionJsonConverter`, `MacroLegacyUpgrade.Upgrade` (stubs)
  - `MacroActions.cs` — `MacroAction` (closed hierarchy, discriminator `kind`), `MacroActionKinds`, `UnsupportedMacroAction`; parity: `ClearLayersAction`, `ClearGroupAction`, `ClearAllAction`, `SetLookAction`, `SetStageLayoutAction`, `StageMessageAction`, `TimerAction` (+ `MacroTimerVerb`, `MacroTimerOverride`), `MessageAction`, `PropAction`, `AudioCueAction`, `MediaItemAction`, `RunMacroAction`; content and layers: `TakeSlideAction`, `TakePlaylistItemAction`, `NextBuildAction`, `ReleaseClearAction`, `SetSlideDestinationAction` (live override, C812), `VideoInputAction`; `MacroActionKinds.AudioInput` (known, not supported: no record, reads as `UnsupportedMacroAction`); logic: `WaitAction`, `WaitUntilAction` (+ `MacroTimeoutBehavior`), `IfAction`, `SetVariableAction` (+ `MacroVariableOperation`), `StopMacroAction`; devices: `MidiOutAction` (+ `MidiMessageType`), `CaptureAction` (+ `MacroCaptureVerb`; both Phase 3, C802); `MacroLimits { MaxNestingDepth, MaxExpandedActions, MaxWait, MaxConcurrentRuns, MinTriggerInterval, ConditionPollInterval }`; `MacroActionJsonConverter` (stub)
  - `MacroConditions.cs` — `MacroCondition` (LayerOccupied, LayerShows, LookActive, TimerIs, VariableCompare, TimeOfDay, All, Any, Not), `MacroTimerState`, `MacroCompareOperator`, `MacroValue` (+ converter), `MacroConditionJsonConverter`, `IMacroConditionEvaluator { Evaluate, WaitUntilAsync }` + `MacroConditionEvaluator(ILiveSessionQueryService, IMacroReferenceCatalog, IMacroVariableStore, TimeProvider)` (stub, not in DI, C805, C815), `IMacroVariableStore { Changed, Get, Snapshot, Apply, Expand }` + `MacroVariableStore` (built, in DI)
  - `MacroEngine.cs` — `MacroTriggerKind`, `MacroRunRequest { Actor }`, `MacroRunOutcome`, `MacroStepOutcome`, `MacroStepError`, `MacroStepResult { Error, Detail, DispatchError }`, `MacroRunResult`, `MacroRunStatus { CurrentMacroId }`, `MacroRunHandle`, `MacroValidationError`, `MacroValidationResult { Warnings }`, `IMacroAutomationService { RunAsync, Start, ActiveRuns, RunStatusChanged, Cancel, CancelAll }`, `IMacroValidator { MaxNestingDepth, Validate }`, `MacroValidator` (built; file `MacroValidator.cs`), `MacroRunContext { Ambient, Chain, Source, EnterAmbient }`, `MacroAutomationService` (built, file `MacroAutomationService.cs`, optional `IMacroConditionEvaluator` parameter; runner `Engine/MacroRunner.cs` (takes `TimeProvider` and the evaluator), run state `Engine/MacroRunState.cs`; Wait, WaitUntil, If run as Skipped until Phase 2, C802)
  - `MacroActionHandlers.cs` — `IMacroActionHandler { ActionType, ValidateShape }`, `IMacroCommandHandler.Build` (batched), `IMacroEffectHandler.ExecuteAsync`, `IMacroRunScope { RunNestedAsync, EndRun }`, `IMacroDeferredEffects { Schedule, Cancel, CancelAll }` + `MacroDeferredEffects` (built), `IMacroActionHandlerRegistry { Find, TryGet, All }`, `MacroEngineNativeKinds.Types` (runMacro, stopMacro, wait, waitUntil, if: run by the engine, no handler), `MacroActionDescriptor`, `MacroActionCategory`. Handlers: `Macros/Handlers/` holds `ClearLayersMacroHandler`, `ClearGroupMacroHandler`, `ClearAllMacroHandler`, `SetLookMacroHandler`, `SetStageLayoutMacroHandler`, `StageMessageMacroHandler`, `MessageMacroHandler` (command), `PropMacroHandler`, `TimerMacroHandler` (effect), `NextBuildMacroHandler` (command, layer role from `IMacroReferenceCatalog.LayerRole`), and the Phase 2 effect handlers `ReleaseClearMacroHandler`, `SetVariableMacroHandler`, `SetSlideDestinationMacroHandler`, `VideoInputMacroHandler`, `TakeSlideMacroHandler`, `TakePlaylistItemMacroHandler`, `AudioCueMacroHandler`, `MediaItemMacroHandler` (built, not in DI yet, C802); `MessageMacroHandler` and `StageMessageMacroHandler` expand `{variable}` tokens (C805); `MacroHandlerSupport` (internal) holds the shared guard. `MidiOutMacroHandler` (Phase 3, effect, over `IMidiPortService`, C809); `capture` has none (C823).
  - `MacroMedia.cs` — `IMacroMediaSource { ResolveAudioCueAsync, ResolveMediaItemAsync, ResolveLiveInputAsync, AudioFadeInSeconds }`, `MacroMediaItemCue` (read-only port for the audioCue, mediaItem, and videoInput handlers; implementation outside the folder, C802)
  - `MacroReferences.cs` — `IMacroReferenceCatalog` (read-only reference port: layers and roles (`LayerRole`), clear groups, Looks, stage screens and layouts, timers, messages, props, audio cues, media items, live video inputs, playlists and rows). The only way handlers and the validator read configuration (I161, I167), besides the media port `IMacroMediaSource` (step-time media resolution); implementation outside the folder (C811).
  - `Json/` — the converters behind `MacroActionJsonConverter`, the condition, value, trigger and definition converters, and `MacroLegacyUpgrade`: `MacroJson`, `MacroActionJson` (kind-to-codec table), `MacroConditionJson`, `MacroReferenceJson`, `MacroTriggerJson`, `MacroDefinitionJson`, `MacroLegacyUpgradeBuilder`. They use default `JsonSerializerOptions` (I164).
  - `MacroLibrary.cs` — `MacroLibraryError`, `MacroLibraryResult`, `IMacroLibraryService { Current, Changed, LoadAsync, SaveMacroAsync, DeleteMacroAsync, DuplicateMacroAsync, SaveCollectionAsync, DeleteCollectionAsync, ExportAsync, ImportAsync }`, `MacroLibraryService` (built, with internal snapshot, slot, export, and import helpers). The only macro file that writes configuration (I167). It is the only parser of `ShowConfig.Macros` and `MacroCollections` (`List<JsonObject>`, C801).
  - `MacroTriggers.cs` — `IMacroTriggerService { StartAsync, Detect }`, `MacroTriggerState` (built: StartAsync, Detect, the serialized event consumer), `MacroTriggerKey`, `MacroTriggerFireLog { ClampInterval, TryFire }`, `IMacroTriggerStateSource { Changed, Capture }`, `MacroTriggerStateSource` (built, in DI, C806; I168). Registered in DI with `MacroServiceRegistration` (`apps/windows/ChurchPresenter/Hosting/MacroServiceRegistration.cs`); `App.StartLaunchAutomationAsync` calls `StartAsync` once per launch
- **slide take port** — `Services/Show/Take/` — one Application path that takes a slide live, for the Show page and for macros, plus the macro playlist row take and the live slide-destination override. Status: built, in DI (`Hosting/MacroServiceRegistration.cs`); the host slide takes (`ShowViewModel.TakeSlideLiveAsync`, `ShowContentBrowseService.TakeSlideLiveAsync`) go through the port, end live clears the override, and the sidebar records operator row takes on the cursor (C803, C812, C816).
  - `PresentationTakeService.cs` — `SlideTakeRequest`, `SlideTakeError` (+ NotLive, NotInArrangement, SlideDisabled), `SlideTakeResult { SlideActionRuns }`, `IPresentationTakeService { TakeSlideAsync, TakeReferenceAsync }`, `PresentationTakeService` (built; `SlideTakeRequest.PlaylistId`, `SlideTakeResult.SlideActionReceipts`; per-layer go-to-next timer; constructor takes `ISlideDestinationOverride` and `ICatalogService` (stored destination from the catalog reference))
  - `SlideDestinationOverride.cs` — `ISlideDestinationOverride { Current, Changed, Set, Clear }`, `SlideDestinationOverride` (built, in DI; session only, I169, C812)
  - `PlaylistItemTakeService.cs` — `PlaylistItemTakeRequest`, `PlaylistItemTakeError`, `PlaylistItemTakeResult`, `IPlaylistItemTakeService { TakeAsync }`, `IPlaylistLiveRowCursor { RecordLiveRow, GetLiveRow }`, `PlaylistItemTakeService(ICatalogService, IPlaylistItemActivationService)` (built, implements both, one singleton for both in DI; takes in one playlist are serialized; C816)
  - `SlideReferences.cs` — `PresentationRef` (ByPath, Live), `SlideRef` (ById, ByPosition, ByGroup, Relative), `SlideStep`; internal `SlideReferenceResolver`, `SlideArrangement`, `SlideTarget`, `DocumentLoad` (reference resolution against the session-cache document and the live query snapshot) (built)
  - `TimeAutomation.cs` — `PlaybackMarker`, `IPlaybackMarkerService`, `TimelineEventOutcome`, `ITimelineService`, `TimecodeHealth`, `ITimecodeInput`, `CalendarItem`, `ICalendarScheduler` (stub)
  - `MidiDeviceMatcher.cs` — `MidiDeviceMatch` (with `Ambiguous`), `MidiOutputMatch`, `MidiDeviceMatcher { Match, MatchOutput }` (open stored inputs, or a present input with the stored name in place of an absent id; the default output the same way; same-name ties go to the lowest id, C819)
  - `MidiLearnSession.cs` — `MidiLearnResult`, `MidiLearnSession { Result, IsActive, IsLearnable, TryCapture }` (MIDI learn from `IControlInputService.BeginLearn`, I171)
  - `MidiUniversalPacket.cs` — `MidiUniversalPacket { ToInputMessage, FromOutputMessage }` (pure UMP conversion for the MIDI Services backend, C819)
  - `HardwareControl.cs` — `ControlIndexOrder`, `MidiIndexMap`, `DmxChannelMap`, `ControlTargetKind`, `ControlInputTarget`, `IControlInputResolver { ResolveMidi, ResolveDmx (rising edge from 0), ResolveStreamDeckKey, ResetDevice }` (returns a target id, not a command), `ControlInputResolver(IMacroLibraryService)` (built; `ResolveStreamDeckKey` reserved, C820), `MidiInputKind { NoteOn, ControlChange, ProgramChange }`, `MidiInputRules`, `MidiInputMessage`, `MidiMacroBinding` (optional `DeviceName`), `IControlInputResolver.ResolveMidiMessage` (I171), `IMidiPortService { MessageReceived, DeviceRemoved, DeviceAdded, DevicesChanged, WhenReadyAsync, Devices, OpenInputsAsync, SendAsync }` (host-implemented port), `MidiBackendKind`, `MidiPlatformFacts`, `MidiServicesApiMode`, `MidiBackendSelector { IsLegacyMode, ShouldProbeService, Select }` (pure backend choice, C819), `IControlInputService { StartAsync, BeginLearn }`, `ControlInputService` (built, in DI, started by `Hosting/ControlSurfaceLifetime.cs`, C809)
  - `RemoteApi.cs` — `ApiBindMode`, `ApiHostOptions { …, RemoteApiToken }`, `RemoteApiAuth.TokenHeader` (`X-ChurchPresenter-Token`, I170), `IApiHostService`, `TcpRequest`, `TcpLineProtocol.TryReadLine` (stub), `IRemoteQueryService` (routes include `/v1/macros`, `/v1/macro_collections`, `/v1/macro_runs`, `/v1/macro_variables`, `/v1/timers`), `IRemoteCommandService { RunMacroAsync → MacroRunHandle, CancelMacroAsync, CancelAllMacroRunsAsync, SetMacroVariableAsync → RemoteCommandResult, … }`, `RemoteApiListenPlan { For, NeedsRestart }` (bind decision, I120), `RemoteApiHostHeader.IsAllowed` (DNS rebinding), `IRemoteApiRouter { Precheck, HandleAsync }`, `RemoteApiRequest.Listener` (the receiving listener's bind mode decides the read token rule), `IRemoteApiStatus { Current, Changed }`, `RemoteApiStatusSnapshot { State, Address, FailureKind, AddressOf, FailureKindOf }`, `RemoteApiState` (Off, Starting, Listening, Failed), `RemoteApiStatusTracker`, `RemoteCommandResult` (every state-changing route needs the token; in Lan mode reads need it too; GET trigger kept for ProPresenter compatibility, I170), `RemoteApiAuth.TokenMatches`, `RemoteApiRequest`, `RemoteApiResponse`, `RemoteApiRoutes`, `IRemoteApiRouter`, `RemoteApiRouter`, `IRemoteMacroRunLog`, `RemoteMacroRunLog`, `RemoteCommandService` (built, in DI; `TryReadLine`, playlist take, and screen enable stay stubs; I170, C634)
  - `RemoteQueries.cs` — `RemoteQueryService : IRemoteQueryService` (macro read routes as `JsonNode` trees: macros, collections, active runs, a run by id from `ActiveRuns` then `IRemoteMacroRunLog`, variables, timers), `RemoteTimerReadModel` (timer JSON from configured and live timers), `RemoteMacroRunLogFeed { Start, Dispose }` (records each `RunStatusChanged` event with a result) (built, in DI, C634)
  - `NetworkLink.cs` — `NetworkLinkHello`, `NetworkLinkCommand`, `INetworkLinkService` (stub)
  - Host edge adapters (MIDI, DMX, Stream Deck, HTTP listener) belong in Host `Adapters/Control/` (not my folder; request below).
- **administration** — `apps/windows/ChurchPresenter.Application/Services/Administration/` (new), `Diagnostics/`, `Services/Show/Queries/` — diagnostics, recovery, localization. Status: partial (query exists; no surface).
  - `CommandLog.cs` — `CommandLogEntry`, `ICommandLog { MinimumCapacity, Append, Recent, Changed }`, `CommandLog` (stub)
  - `Recovery.cs` — `RecoveryActionKind`, `IRecoveryCommandService { RestorePriorPayloadAsync(LayerId), RunAsync }`, `RecoveryCommandService` (stub)
  - `DiagnosticsModels.cs` — `DiagnosticsHealthCategory`, `DiagnosticsLayerRow`, `DiagnosticsIssue`, `DiagnosticsSnapshot`, `IDiagnosticsSnapshotQuery`, `OfflineFeature`, `OfflineFeatureMatrix.WorksWithoutNetwork` (stub)
  - `Localization.cs` — `ILocalizationService`, `ClockHourMode`, `ClockFormat.Format` (stub)
  - `Services/Show/Queries/OperatorQueryServices.cs` — `ILiveDiagnosticsRecoveryQueryService`, `LiveDiagnosticsRecoveryQueryService`, `ILiveMediaQueryService`, `IOutputHostFeedbackQueryService`, `IContentSupportQueryService` (built)
  - `Models/Show/OperatorQueryModels.cs` — `OperatorDiagnosticItem`, `OperatorRecoveryAction`, `LiveDiagnosticsRecoverySnapshot` (built; C651, C652)
  - `Diagnostics/UnexpectedExceptionFormatting.cs` (built)
  - `Diagnostics/RotatingTraceWriter.cs` — `RotatingTraceWriter { TryEnqueue, Flush, Complete, RotatedPathFor }` (background append, 5 MB cap with one `.1` rotation or an empty file when the move fails, drop on a full queue), `AgentTracePath.Resolve` (repo `.agent-logs` in Debug only, else local app data; used by host `Hosting/ShowNavigationDiagnostics.cs` for `.agent-logs/show-navigation-trace.log`, which writes the crash type only in Release; built; test `Hosting/RotatingTraceWriterTests.cs`)
  - Host `ViewModels/Show/ShowControlsViewModel.cs` — `DiagnosticsViewModel.Refresh` (stub)
  - Host `Views/Settings/` — single-column settings shell modeled on Windows Settings and on ProPresenter's Settings tabs: `SettingsPage` (content Frame; a deep link goes through `SettingsNavigation.NavigateFromHub`, which opens a third-level page's parent first), `SettingsCategoryListPage` (hub: a row of `SettingsQuickTile { Glyph, Title, Status, Destination }` tiles modeled on the Bluetooth & devices device tiles (Screens, Looks, Clear groups, Video inputs, Audio, Sunday Manager), then full-width rows in ProPresenter's order: General, Screens (Screens, Looks, Clear groups), Audio, Inputs, Media (with the issue-count badge), Control (remote API and MIDI, C822), Integrations, App (dev-only Run setup again), then the About expander), `SettingsGeneralPage` (workspace and cloud account card to `CloudWorkspacesPage`; library folder with Choose and Open), `SettingsAudioPage`, `SettingsInputsPage`, `SettingsMediaPage` (media management, missing media with relink, search folders), `SettingsIntegrationsPage` (Sunday Manager card to `SundayManagerSettingsPage`), `SettingsControlPage` (remote API and MIDI input, C822), `SettingsDetailHeader { ParentSegmentText, MiddleSegmentText, CurrentSegmentText }` (breadcrumb up to three levels), `SettingsNavigation { NavigateToDetail, NavigateFromHub, GoBack, GoBackWithoutTransition }` (third-level parents: `CloudWorkspacesPage` → General, `SundayManagerSettingsPage` → Integrations, Looks, Clear groups, and Layers → Screens); every second-level page ends with "Related settings" where it has one; there are no Settings pages for Show, editing, appearance, or the folder copy and audit tools (their fields keep saved or default values; I145); `Views/OutputSetup/SettingsScreensPage` (preview of the selected screen as the audience sees it, with no screen switcher: the preview follows the screen that is open below and starts on the first audience screen; numbered monitor tiles with an empty state and edge-blend fades, and a one-row footer with the screen name on the left, the picture size (or "No monitor assigned") on the right, and an Identify `ToggleButton` in the top-right corner of the preview; section headers have an icon-only add button; Audience screens and Stage screens sections, each screen a `SettingsExpander`, a More options menu (Rename dialog; Delete with a confirmation dialog, or the reason it cannot be deleted), an arrangement `ComboBox` row whose items draw where the content (A) goes on the monitors (`ArrangementChoice`: Single, Mirrored, Grouped, Edge blend; Stage: Single and Mirrored), Layout rows × columns, Projectors and Overlap, and one monitor `ComboBox` per slot whose items show a monitor outline with the display number, the name, and use elsewhere (`SlotOption`; both dropdowns are 40 px high and their items share one 24 px row of picture and name; an assigned monitor that is unplugged stays in the list with a plain "Disconnected" note, I148); backed by `ViewModels/OutputSetup/ScreensConfigurationViewModel.cs`; errors show in an `InfoBar`; no polling; cards to `SettingsLooksPage` and `SettingsClearGroupsPage`, related card to Audio) (built); `Views/OutputSetup/SettingsLooksPage` is the Edit Looks editor, modeled on ProPresenter (every Look is editable, I146): a full-width layout (up to 1680 px) with a Looks bar of one tab per Look (right-click for Make live, Rename, Duplicate, Delete; + for New) and, on the right, a Live indicator (icon and "Live") when the selected Look is live, otherwise Make live; a multi-select `GridView` of audience-screen tiles (`LookScreenTile`: an exploded isometric view of the layers that are on: one diamond sheet per layer, the top of the output highest, in front, and lightest (accent shades light to dark), the layer icon on the sheet and its name beside it; every layer kind has a fixed slot (`LookScreenTile.Stack` of `LookLayerChip { Slot, Top }`, `LookLayers.StackOrder`), so an off layer leaves its gap and the grid is the same in every tile; then the screen name and the theme and mask lines; tiles are 236 to 300 px wide and fill each row); one full-height settings panel for the selected screens (`LookLayerSwitch` per layer, a dash when the screens differ; a theme picker button that opens `Controls/Editor/ThemeVariantPicker` (368 × 560: a `BreadcrumbBar` with Search (`AutoSuggestBox`) and New theme (opens the Theme Editor) at the top right; a GridView whose header is the Recent row from `RecentPicks.LookThemePicker(feedId)`; collections from `ThemeTemplate.Folder` show a 2 × 2 grid of their themes; a theme tile shows each slide as the pointer moves across it, with dots); a mask `MenuFlyout`); previews come from `ThemeSlidePreviewRenderer`, which keeps pixels and makes a new `SoftwareBitmapSource` per Image (a display source is single-use) or a durable `WriteableBitmap` for the panel's theme picker button; backed by `ViewModels/Settings/LooksEditorViewModel.cs` (built; an edit updates tiles at once, then writes through `SetLookRoutesAsync` one write at a time; Make live through `ICueDispatcher.SetLookAsync`); the Screens page Looks card opens `SettingsLooksPage` (no live-Look picker there); the title-bar `LooksTitleButton` opens a Look flyout (switch, Edit looks, Configure screens); `ViewModels/Settings/SettingsViewModel.cs` (built; persists only `ManageMediaAutomatically` and the screen choices)

### Roadmap phase status
- P01 live pipeline — partial: project boundaries built (I2); dispatcher + executor built, bus unused (runtime area); `LiveSessionSnapshot` + frozen payload built; command log stub (`ICommandLog`).
- P02 content — built (cpres round trip, multi-library catalog, playlists, sidebar, package preview).
- P03 output — partial (compiler, `ProgramRenderService`, Looks, placeholders built; display watcher, 8-output cap, Identify command missing; output area).
- P04 authoring — built (Editor, Reflow, Quick Edit; authoring area).
- P05 media — partial (gapless list, warm take built; transport not through LiveCommand).
- P06 overlays — partial: announcements, props, messages, masks, per-layer clears and per-Look clear groups built; default groups, feature ids in host, reorder stub.
- P07 stage — partial: `StageLayout`, providers, one timer service, StageOnly layout built; projector, layout CRUD/editor, multi-timer runtime stub.
- P08 broadcast — partial: capture state records only; NDI/SDI/RTMP/alpha unbuilt (output area).
- P09 automation — partial: macros and slide actions built; Action Palette, markers, keyboard source, Stream Deck, MIDI, DMX stub.
- P10 control API — stub (HTTP, TCP, Control, Remote).
- P11 portability — partial: Network Link stub; `.cpsupport` service built without reconciliation/UI (content area); folder repository built; one-way import partial (import area).
- P12 Bibles and themes — partial: themes and timer tokens built; Bibles missing; copyright display partial.
- P13 advanced output and diagnostics — partial: grouped/edge-blend model fields only; diagnostics query built, surface and recovery executor stub.

### Verification process (rule → enforcing script or test)
- One path: tests, packaged `winapp run`, `winapp ui`, WGC stills, `--debug-output` — `scripts/windows/Invoke-AgentE2EVerification.ps1`.
- Core and App tests run before launch; failure throws — `Invoke-AgentE2EVerification.ps1` (test step; `-SkipTests` opt-out).
- Stop → build → run — `Stop-ChurchPresenter.ps1`, `Build-PackagedApp.ps1` (Debug/x64, stops app unless `-SkipStop`, `-Fast` restore retry, `-Documentation`), `Run-PackagedApp.ps1` (`-Mode Detach|DebugOutput`, `-Symbols`, `-CaptureSeconds`, `-WindowTimeoutSeconds 15`).
- `last-run.json` (`mcpAttachArgs.pid`, `windowOk`, `mainWindowTitle`, `sourceExeHash`) — `Run-PackagedApp.ps1 : Write-LaunchManifest`; UIA attach — `Invoke-WinAppUi.ps1`.
- Window placement save/restore — `ChurchPresenter.WindowPlacement.ps1` (called by Stop and Run scripts).
- `-AutoDiagnose` crash markers → `.agent-logs/e2e-summary.json` — `Invoke-AgentE2EVerification.ps1`.
- UI smoke ids + Settings round trip → `.agent-logs/ui-smoke-last.json` — `Invoke-UISmokeTest.ps1`.
- Stills — `Capture-ChurchPresenterScreenshot.ps1`. winapp install — `Install-WinAppCli.ps1`.
- Stop only ChurchPresenter, never `devenv` — `Stop-ChurchPresenter.ps1` scope.
- Warm take < 50 ms, no cold reopen — test `MediaTakeLiveLatencyTests`; single frame resolve — `SingleFrameResolutionTests`; timing DTO — `Backend/Pipeline/Commands/PipelineTiming.cs`; benches — `tests/ChurchPresenter.Rendering.Benchmarks/*`.
- Prose-only rules: see C670.

### Data flow
- `ShowControlsPanelView -> ShowViewModel : feature tag (target: ShowControlsFeatureIds id)`
- `ShowViewModel -> IShowControlsService : message id / prop id / macro id / layout id`
- `ShowViewModel -> IMacroLibraryService.SaveMacroAsync / IMacroAutomationService.Start : macro definition / MacroRunRequest(macroId, ShowControls) (C800)`
- `SlideActionExecutionService -> IMacroAutomationService.Start : MacroRunRequest(macroId, SlideAction, slideId) when the action Value names a library macro (C804); else the inline command copy`
- `ShowViewModel -> IMacroLibraryService.Current : macro panel items and collections (read only)`
- `Macro message / prop handlers -> IShowControlCommandBuilder : read-only LiveCommand build from stored Show config`
- `IShowControlsService -> ICueDispatcher : OverlayContentState / LiveMacroDefinition / SetStageLayout`
- Target macro flow (C630, C800): `Show Controls / slide action / playlist cue / IMacroTriggerService / MIDI adapter / IRemoteCommandService -> IMacroAutomationService : MacroRunRequest(macroId, trigger)`
- Phase 3 flows (built and registered; started by `App.StartLaunchAutomationAsync` and `Hosting/ControlSurfaceLifetime.cs`): `IMacroTriggerStateSource.Changed -> IMacroTriggerService (serialized consumer, Detect, MacroTriggerFireLog) -> IMacroAutomationService.Start : MacroRunRequest(macroId, Event)` (I168); `IMidiPortService.MessageReceived -> IControlInputService -> IControlInputResolver.ResolveMidiMessage -> IMacroAutomationService.Start (Midi)` (I171); `HTTP -> IApiHostService -> IRemoteApiRouter (token check) -> IRemoteCommandService -> IMacroAutomationService.Start (Remote)` (I170); `HTTP GET -> IRemoteApiRouter -> IRemoteQueryService -> IMacroLibraryService.Current / IMacroAutomationService.ActiveRuns / IRemoteMacroRunLog / IMacroVariableStore` (C634); `IMacroAutomationService.RunStatusChanged -> RemoteMacroRunLogFeed -> IRemoteMacroRunLog.Record` (C634); `MacroEditorViewModel -> IMacroEditorSession.Update / SaveAsync -> IMacroLibraryService.SaveMacroAsync` (I172); `macro timer handler (override) -> IShowTimerControl.ApplyAsync -> IShowTimerService.GetTimersAsync + ICueDispatcher.DispatchAsync` (C807).
- `IMacroAutomationService -> IMacroLibraryService : MacroCatalog (validate, then run)`
- `IMacroAutomationService -> IMacroCommandHandler -> ICueDispatcher.ExecuteMacroAsync : LiveMacroDefinition (one batch per segment of adjacent command actions, run correlation id, Macro source; I162)`
- `IMacroAutomationService -> IMacroEffectHandler -> IPresentationTakeService / IPlaylistItemTakeService / IMacroMediaSource then ICueDispatcher / ISlideDestinationOverride / IMacroVariableStore / IShowTimerService / ICueDispatcher.ReleaseClearedLayersAsync : resolved ids at step time (I161; Phase 2 plan in C802; MIDI and capture Phase 3)`
- `IPresentationTakeService -> ISlideDestinationOverride.Current : the live destination override, read once per take (I153, I169, C812); host end live (ShowViewModel.ClearDeletedPresentationAsync) -> IMacroAutomationService.CancelAll, then ISlideDestinationOverride.Clear, then ICueDispatcher.EndLiveAsync`
- `ShowViewModel.TakeSlideLiveAsync (host UI: seek stop, preview clear, document open and focus, instance key, deck refresh after every take, prefetch) -> IPresentationTakeService.TakeSlideAsync : SlideTakeRequest(canonical path, slide id, instance key, TargetLayer = stored catalog layer of the current context, Stage only id, or null when none is stored, Operator source, PlaylistId = selected playlist) (C803)`
- `ContentRootWatcher (Configurations/Show.json -> SupportRecordChanged "show") -> ShowViewModel.ReloadShowConfigurationAsync -> IMacroLibraryService.LoadAsync (raises Changed) -> LoadShowControlsAsync (C801)`
- `ContentRootWatcher (a presentation folder or archive removed outside the app -> PresentationDeleted with the first missing path; hidden `.name.guid.saving`/`.old` swap folders are skipped) -> ShowViewModel.CloseRemovedOpenPresentationAsync (closes the open presentation when its storage is gone; deck empties, Editor and Reflow disable; live output untouched, I10) -> RefreshCatalogAsync`
- `Hosting/MacroServiceRegistration.cs : macro engine, library, validator, MacroConditionEvaluator, variable store, reference catalog (+ IMacroReferenceRefresh, one instance), IMacroMediaSource, IMacroTriggerStateSource, IShowTimerControl, 19 handlers (midiOut needs the host IMidiPortService), take ports (IPlaylistItemTakeService + IPlaylistLiveRowCursor, one instance); the engine and validator get Hosting/DeferredMacroActionHandlerRegistry, which builds the handlers on first use (takeSlide handler -> take port -> slide actions -> engine would be a constructor cycle). Test: Hosting/MacroServiceRegistrationTests (ValidateOnBuild)`
- `Hosting/ControlServiceRegistration.cs : IControlSettingsStore, IRemoteMacroRunLog + RemoteMacroRunLogFeed, IRemoteQueryService, IRemoteCommandService, IRemoteApiRouter, RemoteApiHostService (+ IApiHostService and IRemoteApiStatus, one instance), WindowsMidiPortService (+ IMidiPortService, one instance), IControlInputResolver, IControlInputService, ControlSurfaceLifetime. Host only, no test link (no socket test; checked by driving the packaged app)`
- `App.OnLaunched (UI thread) -> RemoteMacroRunLogFeed.Start; App.StartLaunchAutomationAsync -> IMacroTriggerService.StartAsync -> (thread pool) resolve ControlSurfaceLifetime -> StartAsync ( IControlInputService.StartAsync and IControlSettingsStore.LoadAsync -> IApiHostService.StartAsync(RemoteApi), side by side); window Closed -> ControlSurfaceLifetime.Stop : control input, remote API (bounded), triggers and state source, IMacroAutomationService.CancelAll (I163), MIDI port; then the run log feed (when the surfaces were never built, App stops the triggers and cancels runs itself)`
- `IMacroCommandHandler / IMacroEffectHandler / IMacroValidator -> IMacroReferenceCatalog -> ISharedConfigService / ILayerStackService : reference checks, read only (I161, I167)`
- `Host operator Clear All (ShowViewModel.ClearOutputAction) / end live (ShowViewModel.ClearDeletedPresentationAsync) -> IMacroAutomationService.CancelAll() -> then ICueDispatcher clear (I163, C630); shutdown: ControlSurfaceLifetime.Stop calls CancelAll after inputs and triggers stop`
- `MacroRunner (engine-native wait-until, if) -> IMacroConditionEvaluator -> ILiveSessionQueryService (slots, Look, Timers) / IMacroReferenceCatalog (existence) / IMacroVariableStore / TimeProvider : MacroCondition (I165, C805, C815)` Built (B1).
- `IPresentationTakeService -> ICueDispatcher.DispatchSlideTakeBatchAsync : SlideTakeBatchRequest; -> ISlideActionExecutionService.ExecuteForSlideWithDispatches(slide, source, correlationId) : slide actions in the run's async flow with the take ids, returning the started MacroRunHandles and dispatch tasks, awaited inside a macro run only (MacroRunContext.Ambient, I126, I162); -> ICatalogService.Catalog : the stored destination of the catalog reference`
- `IShowTimerService -> ICueDispatcher : TimerSnapshot`
- `ICueDispatcher -> LiveRenderSessionState.GeneratedState : TimerSnapshot / OverlayContentState`
- `CuePipelineRuntime -> IStagePresentationProjector -> LiveRenderSessionState.StagePresentation : StageCursor (frozen at take, I10) -> StagePresentationSnapshot; a Stage only take writes only the cursor (I17)`
- `LiveRenderSessionState -> IStageDataProvider : StageDataRequest -> StageDataResult`
- `LiveSessionQuerySnapshot -> ShowViewModel.RefreshOutputClearActions : ActiveLayers, ClearGroups`
- `LiveSessionQuerySnapshot.Timers / LiveLayerSlotQuery.PresentationPath, SlideId -> IMacroConditionEvaluator : timer states and what each layer shows (added, not filled by the projection, C815)`
- `ShowViewModel -> ICueDispatcher : ClearLayersAsync / ClearGroupAsync`
- `IControlInputResolver / IPlaybackMarkerService / ICalendarScheduler / IRemoteCommandService / INetworkLinkService -> ICueDispatcher : LiveCommand (stub)`
- `ICueDispatcher -> ICommandLog : CommandLogEntry (stub)`
- `LiveSessionSnapshot -> ILiveDiagnosticsRecoveryQueryService : LiveDiagnosticsRecoverySnapshot`
- `IDiagnosticsSnapshotQuery -> DiagnosticsViewModel : DiagnosticsSnapshot (stub)`
- `DiagnosticsViewModel -> IRecoveryCommandService -> ICueDispatcher : RecoveryActionKind (stub)`

### Tests
- `Backend/Stage/` — `tests/ChurchPresenter.App.Tests/Services/Show/Stage/StageProviderTargetTests.cs`, `tests/ChurchPresenter.App.Tests/Services/Pipeline/StageOnlyTakeTests.cs` (cursor, Stage only take, I17, rejection text), `tests/ChurchPresenter.App.Tests/Reference/StageOutputReferenceTests.cs`
- `Backend/Overlays/`, `Services/Runtime/ShowTimerService.cs`, clear scopes — `tests/ChurchPresenter.App.Tests/Services/Show/Controls/ClearAndTimerTargetTests.cs`, `tests/ChurchPresenter.App.Tests/Services/Runtime/ShowTimerServiceTests.cs`
- `Services/Show/Controls/`, `Models/Show/ShowControlsFeatureIds.cs` — `tests/ChurchPresenter.App.Tests/Services/Show/Controls/ShowControlsServiceTests.cs`, `ShowControlsTargetTests.cs`
- `Services/Show/Queries/` — `tests/ChurchPresenter.App.Tests/Services/Show/Queries/OperatorQueryServicesTests.cs`
- Stage/Overlays/ShowControls/Settings source rules (I110, I115, I118, I125) — `tests/ChurchPresenter.App.Tests/Services/Show/ShowStructureTests.cs`
- Status icons (I175) — `tests/ChurchPresenter.App.Tests/Services/Show/OperatorAlertTests.cs`, `tests/ChurchPresenter.App.Tests/Services/Show/OperatorAlertBoardTests.cs`, `tests/ChurchPresenter.App.Tests/Structure/StatusIconStructureTests.cs`
- `Services/Automation/` — `tests/ChurchPresenter.App.Tests/Services/Automation/AutomationTargetTests.cs`, `ActionPaletteTests.cs`, `MacroEditingTests.cs` and `MacroEditorSessionTests.cs` (I172), `RemoteApiRouterTests.cs` (I170), `RemoteCommandServiceTests.cs` (I170, run log), `RemoteQueryServiceTests.cs` (C634, read models, timers, and run log feed), `ControlSettingsStoreTests.cs` (C822, C810), `ControlSettingsEditingTests.cs` (C822, Settings › Control rules), `ControlInputResolverTests.cs` and `ControlInputServiceTests.cs` (I171), `MidiBackendSelectorTests.cs`, `MidiUniversalPacketTests.cs`, and `MidiDeviceMatcherTests.cs` (C819), `MidiLearnSessionTests.cs` (I171) (Phase 3)
- `Services/Automation/ControlSettings.cs`, `MachineState/Control.json` — `tests/ChurchPresenter.App.Tests/Schemas/ControlSettingsSchemaTests.cs` (samples `Schemas/Samples/Control/`, C822), `Services/Automation/ControlSettingsStoreTests.cs` (load, save, token); `Services/Automation/ControlSettingsEditing.cs` and host `SettingsControlPage` — `Services/Automation/ControlSettingsEditingTests.cs`
- `Services/Automation/MacroPanel.cs`, `MacroPanelSupport.cs`, `MacroAutoStyle.cs`, `MacroPanelImports.cs`, `MacroPanelState.cs`, `MachineState/MacroPanel.json` — `tests/ChurchPresenter.App.Tests/Services/Automation/MacroPanelTests.cs`, `MacroAutoStyleTests.cs`, `MacroIconSetTests.cs`, `MacroPanelServiceTests.cs` and `.Imports.cs` (I173, I174), `MacroPanelStateStoreTests.cs`, `Schemas/MacroPanelStateSchemaTests.cs` (samples `Schemas/Samples/MacroPanel/`, C825)
- `Services/Runtime/ShowTimerControl.cs` — `tests/ChurchPresenter.App.Tests/Services/Runtime/ShowTimerControlTests.cs` (C807)
- `Macros/MacroTriggers.cs` event path, `Macros/Handlers/MidiOutMacroHandler.cs` — `Services/Automation/Macros/MacroTriggerEventTests.cs`, `MacroTriggerTests.cs`, `MacroTriggerStateSourceTests.cs` (built), `Handlers/MidiOutMacroHandlerTests.cs` (C809)
- `Services/Automation/Macros/` — `tests/ChurchPresenter.App.Tests/Services/Automation/Macros/*` (engine: `MacroEngineTests`, `MacroEngineRunTests`; Phase 2 native steps: `MacroEngineNativeStepTests`; `MacroValidatorTests`, `MacroLibraryServiceTests`, JSON, conditions and variables, triggers, handler coverage, `MacroStructureTests` for I167; `Handlers/` holds the Phase 1 handler tests, `MacroPhase2HandlerTests`, and the fakes; `MacroTestRig` holds `FakeMacroReferenceCatalog` and `FakeMacroLibrary`), `tests/ChurchPresenter.App.Tests/Schemas/` (`MacroSchemaTests`, samples in `Schemas/Samples/Macros/`), `AutomationTargetTests` (I126, I161); reference and media ports: `tests/ChurchPresenter.App.Tests/Services/Automation/MacroReferenceCatalogTests.cs`, `MacroMediaSourceTests.cs`
- `Services/Show/Take/` — `tests/ChurchPresenter.App.Tests/Services/Show/Take/PresentationTakeServiceTests.cs`, `MacroTakePortTests.cs` (override store I169, playlist row take and cursor C816)
- `Services/Administration/`, whole Application assembly (I121) — `tests/ChurchPresenter.App.Tests/Services/Administration/AdministrationTargetTests.cs`
- data flow Show Controls → dispatcher → stage frames — `tests/ChurchPresenter.App.Tests/Reference/StageOutputReferenceTests.cs`

## Cloud workspaces

Optional. The local content root stays the source the app runs from and works offline; a cloud workspace keeps a copy and syncs every machine that joined it. Sync is file-level (no per-content-type cloud schema). Path prefix: `Cloud/` = `apps/windows/ChurchPresenter.Cloud/`, `HostCloud/` = `apps/windows/ChurchPresenter/Features/Cloud/`. All stubs here are not in DI.

### Capabilities
- **model** — `Cloud/Model/` — shared types (namespace `ChurchPresenter.Cloud.Model`).
  - `CloudRole.cs` — `CloudRole {Owner, Admin, Editor}`; `CloudEndpoint.cs` — `CloudEndpoint(Url, PublishableKey, Name)`
  - `CloudWorkspaceModels.cs` — `CloudWorkspaceSummary`, `CloudMember`, `CloudInvite` (with `Token`); `CloudAccountState.cs` — closed `SignedOut | SignedIn | Offline | Expired`
  - `SyncPath.cs` — `SyncPath.Parse` (implemented validation, private constructor, OrdinalIgnoreCase equality, I135); `SyncItemKey.cs` — `SyncItemKey.For` (implemented; `SyncItemKeyTests`)
  - `SyncEntries.cs` — `FileStamp`, `BaseEntry`, `RemoteEntry`; `SyncAction.cs` — closed `Upload | Download | DeleteLocal | DeleteRemote | AdoptRemote | Conflict`; `SyncPlan.cs`
  - `SyncStatus.cs` — closed `LocalOnly | SignedOut | Idle | Syncing | Paused | Offline | Failed`; `SyncConflict.cs`; `PauseDuration.cs`
  - `CloudFileModels.cs` — `CommitResult`, `RemoteChangePage`, `CloudTransferProgress`
- **sync** — `Cloud/Sync/` — the pure planner and the engine contracts.
  - `SyncScope.cs` — `IsSynced` (implemented; `SyncScopeTests`); `SyncPlanner.cs` — `Plan(baseline, local, remote)` (implemented; helpers in `Sync/Planning/`; I139)
  - `SyncState.cs` — `SyncState` (MachineBinding, I134); `SyncPathJsonConverter.cs`; `ISyncStateStore.cs` — `LoadAsync`, `SaveAsync`; `SyncStateStore.cs` (internal; atomic write; tests `Tests/Cloud/Sync/SyncStateStoreTests.cs`)
  - `ILocalSnapshotScanner.cs` — `ScanAsync`; `LocalSnapshotScanner.cs` (internal; hash cache; `LocalSnapshotScannerTests.cs`); `IConflictCopyWriter.cs` — `WriteConflictCopyAsync`; `ConflictCopyWriter.cs` (internal; `ConflictCopyWriterTests.cs`); `IWorkspaceSyncEngine.cs` — `Status`, `StatusChanged`, `Conflicts`, `StartAsync`, `StopAsync`, `SyncNowAsync`, `PauseAsync`, `ResumeAsync`, `DismissConflictAsync` (not in DI, C711)
  - `WorkspaceSyncEngine.cs` (internal; the loop, pause, status, vanished workspace; `UnableToSync` is internal because the interface is frozen); `ICloudBindingStore.cs` (internal; `RemoveAsync(binding)`, implemented by the workspace service, C713); `Engine/` helpers: `SyncRound.cs` (pull, merge, scan, plan), `ActionApplier.cs` (apply, re-hash guards, conflict order), `RemoteMap.cs`, `LocalFiles.cs` (atomic replace, `.cloud-trash`), `ChangePublisher.cs` (`IContentChangeBus`), `LocalTrigger.cs` (which bus events are local edits), `SyncMessages.cs` (redacted text), `RoundState.cs`
- **remote** — `Cloud/Remote/` — Supabase access (I133).
  - `ICloudAuthClient.cs`, `ICloudCredentialStore.cs`, `ICloudWorkspaceApi.cs`, `ICloudFileApi.cs`, `ICloudChangeFeed.cs` (contracts; failures as `CloudFailure.cs` closed hierarchy and `CloudException.cs`; `ICloudWorkspaceApi` has `TransferOwnershipAsync`)
  - `SupabaseAuthClient.cs`, `SupabaseWorkspaceApi.cs`, `SupabaseFileApi.cs`, `SupabaseChangeFeed.cs` (bodies written and proven against the hosted project, not in DI; helpers in `Remote/Supabase/`: `CloudErrorMapper`, `CloudRpc`, `CloudSession`, `InviteRows`, `InMemorySessionHandler`; `SupabaseAuthClient.CreateClient` builds the client with session persistence off); `CloudEndpoints.cs` — `Workspaces` (project `church-presenter`), `SundayManager` (project `sunday-manager`)
- **workspaces** — `Cloud/Workspaces/` — `CloudWorkspaceBinding.cs` (MachineBinding), `LocalWorkspaceSummary.cs`, `IWorkspaceCatalog.cs` / `WorkspaceCatalog.cs` (body written), `ICloudWorkspaceService.cs` / `CloudWorkspaceService.cs` — convert, join, leave, delete (body written; first round watched by internal `FirstRoundWatcher.cs`), `CloudBindingStore.cs` (implements internal `ICloudBindingStore`; MachineState `Cloud/Bindings.json` with `bindings` and `knownRoots`, atomic; `GetAsync`, `ListAsync`, `SaveAsync`, `RemoveAsync`, `ListKnownRootsAsync`, `RememberRootAsync`, `ForgetRootAsync`), `WorkspaceStateCleaner.cs`; singletons in DI (Gap C713); `Cloud/CloudComposition.cs` is the public factory, `Cloud/Remote/CloudFailureMessages.cs` the friendly failure text (tests `Tests/Cloud/Host/`)
- **set lists** — `Cloud/SetLists/` — `ExternalSetModels.cs` (`ExternalSetGroup`, `ExternalSet`, `ExternalSetSong`, `SetListPullResult` with `Ambiguous`), `ISetListSource.cs` (`PullSetAsync(setId, libraryId)`), `ISongPresentationFactory.cs`, `SongPresentationFactory.cs` (creates through `ILocalCollectionService`, fills lyric slides; not in DI), `SundayManagerSetListSource.cs` (body written, not in DI; Gap C714; ctor takes a `Supabase.Client` for schema `music`, `ISongPresentationFactory`, `ICatalogService`, `IContentDirectoryService`), `ISundayManagerGateway.cs` (internal network seam, `PresenterLink`) with `SundayManagerGateway.cs` (PostgREST; untested live, Gap C721), `LocalSongIndex.cs` (link and title match), `SetPlaylistItems.cs` (item merge, `sm-` item ids, set link), `LyricsSlideParser.cs`. Replaces the Music Manager code (Gap C715).
- **host** — `HostCloud/` — `PasswordVaultCredentialStore.cs` (singleton; untested; Gap C712), `CloudRegistration.cs` (DI for every cloud service, called from `Hosting/AppServices.cs`; `CloudStack` from `Cloud/CloudComposition.cs` builds the internal types), `CloudLaunchService.cs` (restores both sessions and starts the engine after launch, stops it on window close), `Settings/CloudWorkspacesPage.xaml(.cs)` (Settings → General → Workspaces; ids in `CloudAutomationIds.cs`), `CloudWorkspacesViewModel.cs` (account, workspaces, members, invites; Gap C717). The Settings hub has a "General" row (`SettingsCategoryListPage` → `SettingsGeneralPage` → `CloudWorkspacesPage`, routes in `ShellNavigation`); `SettingsPage.PendingDetailPage` lets the status flyout deep-link to it. `Status/` — `CloudStatusButton` (title-bar button and flyout; hidden when local only or when its view model is not registered), `CloudStatusViewModel(engine, CloudBindingStore, IContentDirectoryService, TimeProvider)`, `SyncStatusPresentation`, `ConflictRow`; `SetLists/` — `SundayManagerAuth(ICloudAuthClient)`, `SetListPullViewModel(ISetListSource, SundayManagerAuth, ICatalogService)`, `SetListPullDialog`, `SetListPullMenuItem` (the sidebar create-menu item "Import from Sunday Manager…", added only while the Sunday Manager account is not signed out), `SundayManagerSettingsPage` + `SundayManagerConnectionViewModel` (Settings → Integrations → Sunday Manager: connect and disconnect). Both view models and `SundayManagerAuth` must be registered in DI (Gap C717).
- **server** — `supabase/` (repo root; project `church-presenter`, ref `ykefwvyhthmcerdyqwri`) — `migrations/20261114120000_cloud_workspaces.sql`: schema `cloud`, RPC `cloud.commit_file`, bucket `workspace-blobs`, row-level security for roles (I137).

### Data flow
- IWorkspaceSyncEngine -> ILocalSnapshotScanner : content root -> IReadOnlyDictionary<SyncPath, FileStamp>
- IWorkspaceSyncEngine -> ICloudFileApi : ListChangesAsync(cursor) -> RemoteChangePage (the pull, I138)
- IWorkspaceSyncEngine -> SyncPlanner : baseline, local, remote -> SyncPlan (pure, I139)
- IWorkspaceSyncEngine -> ICloudFileApi : UploadBlobAsync, CommitFileAsync(baseRevision) -> CommitResult; DownloadBlobAsync -> temp file -> atomic replace under the content root
- IWorkspaceSyncEngine -> IConflictCopyWriter : SyncItemKey -> conflict copy SyncPath
- IWorkspaceSyncEngine -> ISyncStateStore : SyncState -> MachineState/Cloud/{workspaceId}/SyncState.json
- IWorkspaceSyncEngine -> IContentChangeBus : ContentChangeEvent after downloads (catalog and caches refresh; never a live payload, I140)
- ICloudChangeFeed -> IWorkspaceSyncEngine : change_seq (a trigger only; the pull is the truth)
- ICloudAuthClient -> ICloudCredentialStore : refresh token (PasswordVault only, I136)
- CloudWorkspacesViewModel -> ICloudWorkspaceService / IWorkspaceSyncEngine / ICloudAuthClient : intent (target)
- ISetListSource -> ISongPresentationFactory : ExternalSetSong -> presentation id; -> ICatalogService : PlaylistDto with ExternalSetLinkDto

### Tests
- `Tests/Structure/ProjectDependencyStructureTests.cs` — I131 direction with Cloud and no UI stack in Cloud, I133 package isolation; `LiveWritePathStructureTests.cs` I9 over Cloud sources
- `Tests/Structure/ForbiddenProductNameTests.cs` — I8 with the scoped Supabase allowance
- `Tests/Cloud/Remote/*IntegrationTests.cs` (`SupabaseAuthClient`, `SupabaseWorkspaceApi`, `SupabaseFileApi`, `SupabaseChangeFeed`; real hosted project, helper `CloudTestEnvironment` makes throwaway users with the secret key from `CP_CLOUD_TEST_URL` / `CP_CLOUD_TEST_SECRET_KEY` or `.env.supabase.local`) → **I136, I137, I138**
- `Tests/Cloud/SyncPathTests.cs` (I135), `SyncItemKeyTests.cs`, `SyncScopeTests.cs` (I134), `SyncPlannerRuleTableTests.cs`, `SyncPlannerPropertyTests.cs` (I139; seeded random loop, 3000 cases). 
- `Tests/Cloud/Engine/WorkspaceSyncEngineTests.cs` (real temp roots, real state store, scanner, conflict writer, and planner; kit `FakeCloud.cs` = in-memory server with compare-and-set, change_seq, tombstones, blob store, size limit, plus `ManualTimeProvider`; harness `Machine.cs`) → **I138, I139, I140, I141**
- `Tests/Cloud/SetLists/*Tests.cs` (`SundayManagerSetListSourceTests`, `SongPresentationFactoryTests`, `LyricsSlideParserTests`; kit `SetListKit` with `InMemoryGateway` as the network stand-in and the real catalog services on a temp root) → I7, I10 (a pull edits only the catalog and presentations, never live payloads)
- `Tests/Cloud/Workspaces/*Tests.cs` (`CloudWorkspaceServiceTests`, `WorkspaceCatalogTests`, kit `WorkspaceKit`; real temp folders and stores, fake api/auth/engine) → **I134, I138, I141**
- `supabase/tests/cloud_workspaces.test.sql` → pgTAP for the `cloud` schema: RLS, roles, `commit_file` compare-and-set, `change_seq` order, invites, path checks → **I137**. Run: `supabase test db` (needs Docker), or execute the file against the linked project; it rolls back.

## Setup guide

A required dialog that opens at launch until the user finishes it (I142); development builds can open it again from Settings → "Run setup again (internal)". It sets the library location or a cloud workspace (new or joined, with an invite code), the audience and stage screens, the theme and defaults, and the optional Sunday Manager sign-in. Path prefix: `Onboarding/` = `apps/windows/ChurchPresenter.Onboarding/`, `HostOnboarding/` = `apps/windows/ChurchPresenter/Features/Onboarding/`.

### Capabilities
- **model** — `Onboarding/Model/OnboardingModels.cs` — `OnboardingStep`, `WorkspaceChoice {Local, CloudNew, CloudJoin, CurrentCloud}` (CurrentCloud only when the active root is bound), `OnboardingTheme`, `OnboardingOutcome {Completed, Skipped, ExistingInstall}`, `OnboardingIssueKind`, `OnboardingIssue`, `OnboardingDisplay`, `OnboardingChoices`, `OnboardingFacts`, closed `OnboardingApplyResult {Completed, CloudFailed}`
- **state** — `Onboarding/State/` — `OnboardingState` (MachineBinding; `MachineState/Onboarding.json`), `IOnboardingStateStore`, `OnboardingStateStore` (atomic write)
- **flow** — `Onboarding/Flow/` — `OnboardingPolicy` (`CurrentVersion`, `Decide`), `OnboardingFlow` (`StepsFor`, `Next`, `Previous`, `Validate`, `FirstBlocked`), `OnboardingSettingsMapper` (`FromSettings`, `Apply`, `ThemeLiteral`), `OnboardingFolders` (`SuggestJoinFolder`, `IsValidRootedPath`, `IsEmptyOrMissing`, `OverlapsAny`)
- **apply** — `Onboarding/Apply/` — `IOnboardingHost` (host effects seam), `OnboardingCloud` (the cloud services setup uses), `OnboardingApplier` (`ApplyAsync`, `FinishLocalAsync`, `RecordSkippedAsync`)
- **view model** — `Onboarding/OnboardingViewModel.cs` (steps, choices, apply; `CloseRequested`), `OnboardingViewModel.Account.cs` (both sign-ins, invite), `OnboardingViewModel.Summary.cs` (Review lines), `OnboardingStepItem.cs`, `OnboardingSummaryLine`, `JoinableWorkspace`
- **host** — `HostOnboarding/` — `OnboardingDialog.xaml(.cs)` (ContentDialog sized to the window: header, step page, footer with Back and Next arrows; success overlay on Finish), `StepProgress.xaml(.cs)` (footer step segments; done segments go back to their step), `SignInCard.xaml(.cs)` (shared account sign-in card, compact or split; also used by the Sunday Manager import dialog and Settings page), `Steps/StepLayout.cs` (Wide or Narrow at 720 px per step), `Steps/*Step.xaml(.cs)` (one page per step), `Steps/ThemeSwatch.xaml(.cs)` (theme preview tile), `OnboardingBindings.cs` (x:Bind helper functions), `OnboardingStyles.xaml` (choice card and card styles), `OnboardingHost.cs` (implements `IOnboardingHost` with the monitor, identify, theme, Settings save, and output side-effect paths), `OnboardingLauncher.cs` (`ShowIfNeededAsync`, `ShowAsync`; blocks the main window close while shown; called from `App.OnLaunched` and, in DEBUG builds only, the Settings "Run setup again (internal)" nav item), `OnboardingRegistration.cs` (`AddOnboarding`, called from `Hosting/AppServices.cs`), `OnboardingAutomationIds.cs`

### Data flow
- App.OnLaunched -> OnboardingLauncher : ShowIfNeededAsync(XamlRoot) after the shell loads; retries while another dialog is open; cancels AppWindow.Closing while shown
- OnboardingLauncher -> IOnboardingStateStore, OnboardingPolicy : OnboardingState? -> OnboardingLaunchDecision {None, Show}
- OnboardingViewModel -> OnboardingFlow : OnboardingChoices + OnboardingFacts -> steps, OnboardingIssue?
- OnboardingViewModel -> ICloudAuthClient (workspaces, Sunday Manager), ICloudWorkspaceApi : sign-in, invite accept, workspace list (the only effects before Finish)
- OnboardingViewModel -> OnboardingApplier : OnboardingChoices -> IOnboardingHost.ChangeLibraryRootAsync -> IOnboardingHost.SaveSettingsAsync(OnboardingSettingsMapper.Apply) -> ICloudWorkspaceService convert or join -> IOnboardingStateStore.WriteAsync
- OnboardingHost -> SettingsViewModel (library move, reload), ISettingsService (save), ShowViewModel (output windows), AppThemeHelper (theme)

### Tests
- `Tests/Onboarding/OnboardingPolicyTests.cs`, `OnboardingFlowTests.cs`, `OnboardingSettingsMapperTests.cs`, `OnboardingFoldersTests.cs`, `OnboardingStateStoreTests.cs` (real temp folders; I67), `OnboardingApplierTests.cs` (order and cloud failure), `OnboardingViewModelTests.cs`; shared fakes `OnboardingFakes.cs` → **I142**. Run: `dotnet test tests/ChurchPresenter.App.Tests -p:Platform=x64 --filter "FullyQualifiedName~ChurchPresenter.App.Tests.Onboarding"`
- `Tests/Structure/ProjectDependencyStructureTests.cs` — I131 table with Onboarding; `I142_onboarding_sources_and_project_do_not_use_the_UI_stack`

## Cross-cutting verifiers

Structural verification → `tests/ChurchPresenter.App.Tests/Structure/`
- `StructureSources.cs` → `StructureSources.AppsWindows`, `EnumerateAppSources(params string[])`, `Relative(string)`, `Words(string)`, `XamlValues(string)` (internal helpers; skip `obj`, `bin`, `bin_*`, `*.g.cs`, `*.g.i.cs`).
- `CyclomaticComplexity.cs` → `MemberComplexity(Key, Value)`, `CyclomaticComplexity.Measure(string relativePath, string source)` (Roslyn syntax only).
- `complexity-baseline.txt` → E1 baseline, 227 lines, `relative/path.cs|Type.Member(paramcount)|value`, sorted ordinal.

### Verifiers
- `Structure/ForbiddenProductNameTests.cs` → no identifier, string literal, XAML attribute/text value, or file name in `apps/windows/**` (.cs, .xaml) names SongSelect, Planning Center, CCLI reporting, MultiTracks, ProContent, Resi, Syphon, licensing/entitlement/seat/activation-key concepts, a macOS host, an external plan, or a remote credential service (Music Manager; Supabase except under the two cloud folders, I133). Whole-word match after camel-case split; comments not scanned; the importer's `PartnerDataLinkTokens` refusal list is a permanent exemption → **I8**
- `Structure/LiveWritePathStructureTests.cs` → outside `ChurchPresenter.Application/Backend/Pipeline/**` and `Services/Pipeline/CuePipelineRuntime*.cs`, no Application file calls a slot mutator on a receiver (`ReplaceLayerPayloadAsync`, `ReplaceLayerPayload`, `ApplyPreparedCue`, `ReleaseClearedLayers`, `ApplyNextBuild`, `TickSlidePayloads`, `ClearLayers`, `ClearGroup`; the `LiveCommandExecutor.*` static command factories are allowed) or does `new LayerSlot`; no host file under `Features/`, `Views/`, `ViewModels/`, `Controls/` names `CuePipelineRuntime`, `LayerRouter`, `ILayerRouter`, `LiveCommandExecutor`, `ILiveCommandExecutor` → **I9**
- `Structure/XmlHardeningStructureTests.cs` → any file that calls `XmlReader.Create`, `XDocument.Load(Async)`, `XElement.Load(Async)` or creates `XmlDocument`/`XmlTextReader`/`XPathDocument` also contains `DtdProcessing.Prohibit` and `XmlResolver = null`; `XDocument.Parse`/`XElement.Parse` always count → **I130**
- `Structure/ProjectDependencyStructureTests.cs` → `ProjectReference` items: Core → none; Application → Core only; Cloud → Core/Application only (its `.cs` files and csproj have no UI stack, I131; its sources are scanned by I9); host → Cloud/Application/Core only; no project but Cloud references the Supabase package (I133); Core `.cs` has no `using Microsoft.UI*` / `Windows.UI.Xaml*` / `Microsoft.WindowsAppSDK*` and the Core csproj names none of them → **I131**
- `Structure/ComplexityErosionTests.cs` (+ `CyclomaticComplexity.cs`, `complexity-baseline.txt`) → McCabe complexity per method, constructor, destructor, operator, conversion, accessor, expression-bodied property/indexer, and local function in `apps/windows/**/*.cs` is ≤ 10 unless baselined, and a baselined value never grows. Regenerate with `CP_WRITE_COMPLEXITY_BASELINE=1` → **I132** (E1)

### Data flow
- `apps/windows/**/*.cs` text → `CSharpSyntaxTree.ParseText` → `SyntaxToken` / `SyntaxNode` → violation strings `path|kind|name` → compared with in-test `Baseline` `HashSet<string>`.
- `apps/windows/**/*.xaml` text → `StructureSources.XamlValues` (hardened `XmlReader`) → `string` values → `ForbiddenProductNameTests.Match`.
- `apps/windows/**/*.cs` → `CyclomaticComplexity.Measure` → `IReadOnlyList<MemberComplexity>` → `ComplexityErosionTests.Compare(measured, baseline)` → `List<string>` failures.
- `apps/windows/*/*.csproj` → `XDocument` (hardened) → `ProjectReference/@Include` names → allowed-direction table.

### Tests
- Structure verifiers → `ForbiddenProductNameTests` (5), `LiveWritePathStructureTests` (5), `XmlHardeningStructureTests` (2), `ProjectDependencyStructureTests` (6), `ComplexityErosionTests` (4). Each verifier has a deliberate-break detector test on inline source.

## Show sidebar

### Capabilities

Application (`apps/windows/ChurchPresenter.Application`, no `Microsoft.UI`):
- `Models/Content/CatalogDto.cs` : `CatalogDto.Folders`, `PlaylistFolderDto`, `PlaylistDto.FolderId`.
- `Models/Content/StreamUrlRules.cs` : `StreamUrlRules.TryValidate`, `StripUserInfo` (stream URL scheme rule LIB-009b, credential strip REQ-003a).
- `Models/Settings/AppSettingsDto.cs` : `PresentationRefDto` (playlist item row) gains `IsCatalogOnly`, `Hidden`, `Color`, `Url`, `DurationMs`, `Actions`, `ItemKind`; `PlaylistCatalogItemKinds` gains Cue/VideoStream/AudioStream literals.
- `Models/Content/PlaylistItemKindLiterals.cs` : `PersistedKinds`, `ToLiteral`, `Parse` (enum is `Backend/Content/ContentModels.cs` `PlaylistItemKind`).
- `Models/Show/Sidebar/SidebarReadModels.cs` : `SidebarSourceKind`, `SidebarSourceRef`, `SidebarOutlineNodeKind`, `SidebarOutlineNode`, `SidebarOutlineSnapshot`, `SidebarItemRow`, `SidebarItemsSnapshot`.
- `Services/Show/Sidebar/SidebarProjection.cs` : `BuildOutline`, `BuildItems` (built). Helpers: `SidebarFolderTree` (internal, cycle-safe folder tree).
- `Services/Show/Sidebar/ISidebarCatalogCommands.cs` : `ISidebarCatalogCommands`, `SidebarCommandResult`, `SidebarCommandError` (adds `InvalidColor`, `SourceMissing`, `DispatchFailed`).
- `Services/Show/Sidebar/SidebarCatalogCommands*.cs` : implementation, partial files `.Libraries`, `.Folders`, `.Playlists`, `.Items`, `.ItemEdits`; `SidebarCatalogCommands.ChangeSource`; helpers `SidebarNaming`, `SidebarListMove` (internal).
- `Services/Show/Sidebar/IPlaylistItemActivationService.cs`, `PlaylistItemActivationService.cs` : `ActivateAsync` (a media row takes on the stored destination of its Media Bin item), `ActivateOnLayerAsync` (take on a chosen layer and store it; a rejection carries `SidebarCommandResult.Message`) (built). The service listens to `IMediaPlayNextSource.MediaPlayNextRequested` (C737): it records the playlist row of each media take by resolved source path, and on a PlayNext end it takes the next media row of that playlist on the layer that ended, through `ICueDispatcher`.
- `Services/Content/PlaylistPackageFolders.cs` : internal `folderPath` mapping for `.cpplaylist`. `Models/Content/ContentRootModels.cs`: `DomainIndex.Folders`, `PlaylistManifest.FolderId`.

Host (`apps/windows/ChurchPresenter`):
- `Views/Show/ShowPage.xaml(.cs)` : sidebar, splitter, deck, output as sibling columns; wires `OpenPresentation` and `CatalogRefreshed`.
- `Controls/Common/OperatorAlertIndicator.cs` : `OperatorAlertIndicator { Slot, IsBadge }`, the status icon of one place (I175). Hidden while its `OperatorAlertSlot` is empty; a red warning glyph for a `Failure`, a caution info glyph for an `ActionNeeded`; the tooltip shows the message; a click opens a flyout with the full text and Dismiss (clears the slot). Hosts: `ShowDeckAlert` (deck toolbar), `ShowSidebarAlert` (sidebar pane header), `MediaDrawerAlert` (drawer toolbar), `ShowControlsAlert` (Show controls tab bar), `LooksAlert` (title bar, set in `MainWindow.xaml.cs`), `EditorAlert` (Editor canvas chrome bar).
- `ChurchPresenter.Application/Services/Show/OperatorAlert.cs` : `OperatorAlert` (`Failure`, `ActionNeeded` factories; `Message`, `Kind`), `OperatorAlertKind`. The only payload of a status icon (I175). `OperatorAlertBoard.cs` : `OperatorAlertArea` (no global member), `OperatorAlertSlot { Current, HasAlert, Raise, Clear }`, `OperatorAlertBoard { ShowDeck, ShowSidebar, MediaDrawer, ShowControls, Looks, Slot, Report, Clear }` (one DI singleton; `ShowViewModel.Alerts`). Tests: `Services/Show/OperatorAlertTests.cs`, `Services/Show/OperatorAlertBoardTests.cs`, `Structure/StatusIconStructureTests.cs`.
- `Features/Show/Sidebar/ShowSidebarView*.cs/.xaml` : the Show `NavigationView` (`ShowNavigationView`, a `NavigationView` subclass; `Content` = deck, set by `ShowPage`). Outline = menu items (`MenuItemsSource`, header and item templates), `ShowOutlineAddButton` (a button with a `MenuFlyout` filled on open) = the pane header row beside the pane toggle, items pane = pane footer with a `PaneSizer` (`Controls/Common/PaneSizer.cs`, target mode on `ItemsPaneHost`, AutomationId `ShowSidebarPaneSplitter`); the pane-edge `PaneSizer` in `ShowPage.xaml` (value mode on `PaneLength`, AutomationId `ShowSidebarSplitter`). Both expose UIA RangeValue, so agents can use `winapp ui set-value`. Partial files: `.Outline` (selection, invoke, menus, keys, expansion), `.OutlineDragDrop`; `ViewModel` DP. `FocusItemsFilter` (Ctrl+F) opens the pane and calls `SourceItemsView.FocusFilter`. Each outline item template stores its node in `Tag="{x:Bind}"`; code reads it with `ShowSidebarView.NodeOf` (not `MenuItemFromContainer`, whose index goes stale after a reorder).
- `Features/Show/Sidebar/OutlineItemDrag.cs`, `OutlineBadgeStyles.cs`, `SidebarLiveBrushes.xaml` : drag-source behavior for menu items (a manual `StartDragAsync` gesture on the whole item, no `CanDrag`, so a click still selects; a folder item starts a drag only for its own presses), InfoBadge dot styles, shared live brushes (with `LiveDot`).
- `Features/Show/Sidebar/SourceItemsView` : `ShowItemsList` (default `ListViewItem` style), empty-state text, and a header row of `ShowItemsHeaderText`, `ShowItemsFilterBox`, and `ShowItemsAddButton`. Partial `.Header` holds the filter handlers, `FocusFilter`, and the adaptive header: the count text moves under the filter box when the row is too narrow for the full count and the box at its minimum width.
- `Features/Show/Sidebar/SidebarTemplateSelectors.cs` : `OutlineMenuTemplateSelector`, `ItemRowTemplateSelector`.
- `Features/Show/Sidebar/SidebarMenuFactory.cs` : `CreateOutlineCreateMenu`, `CreateOutlineNodeMenu`, `CreateItemsCreateMenu`, `CreateRowMenu` (a single playlist media row also gets a `SidebarPlayOnLayerMenu` submenu, `AddPlayOnLayerForMedia`), `Show`.
- `Features/Show/Sidebar/ISidebarDialogService.cs`, `SidebarDialogService.cs` : prompts and pickers (stub).
- `ViewModels/Show/Sidebar/ShowSidebarViewModel.cs` : `Outline`, `Items`, `ActiveSource`, `LastLibraryId`, `LastPlaylistId`, `IsPaneOpen`, `PaneLength`, `ItemsPaneHeight`, `OpenPresentation`, `RefreshFromCatalog`, `SelectSource` (stub).
- `ViewModels/Show/Sidebar/SourceOutlineViewModel.cs`, `OutlineNodeViewModel.cs` : outline host state and commands (stub).
- `ViewModels/Show/Sidebar/SourceItemsViewModel.cs`, `SourceItemRowViewModel.cs` : items host state and commands (stub). `GetDestinationChoices` reads `ISidebarPresentationHost.LayerStack` each time the menu opens; `SetDestinationCommand` writes the layer id through `IPresentationItemActionService` (I4).
- `Features/Show/MediaDrawer/MediaDrawerView.xaml.cs` : "Play on layer" submenu (`MediaDrawerPlayOnLayerMenu`) is built by `Features/Show/PlayOnLayerMenu.cs` (shared with the sidebar): "Default layer" plus the enabled accepting layers as radio items, the stored `destinationLayerId` checked; a click calls `ShowViewModel.PlayMediaItemOnLayerAsync(item, playlistId, layerId)`, which takes the item and, on success, stores the layer (a rejected take stores nothing, I153). The "Inspector..." item opens the media inspector (`MediaDrawerView.Inspector.cs`, `MediaInspectorDialog`): ComboBoxes `MediaInspectorEndBehavior` ("When it ends": Hold last frame, Clear, Fade to clear, Loop, Play next), `MediaInspectorRole` ("Play as": Background, Foreground), `MediaInspectorDestination` ("Play on layer"), saved through `UpdateMediaItemCueDefaultsAsync` and `SetMediaItemDestinationAsync`. `PreviewMediaItem(item, layer)` takes the explicit layer, else the stored destination. Deck header chip `ShowDeckDestinationChip` shows `ShowPresentationDeckSection.DestinationLabel` for a non-default destination, and a warning chip (`DestinationIsWarning`, `DestinationReason`) when the layer was deleted or turned off; `ShowViewModel` refreshes the chips on `ILayerStackService.Changed` (UI thread, C743).
- `ViewModels/Show/Sidebar/SidebarTarget.cs` : `SidebarTarget`, `SidebarEmptyState`.
- `Features/Show/Sources/ShowSourceNavigationModels.cs` : kept. The deck navigation uses it.

### Data flow

- `ICatalogService -> SidebarProjection : CatalogDto`
- `SidebarProjection -> ShowSidebarViewModel : SidebarOutlineSnapshot / SidebarItemsSnapshot`
- `ShowViewModel -> ShowSidebarViewModel : CatalogRefreshed (via ShowPage)`
- `SourceOutlineViewModel -> ISidebarCatalogCommands : commands`
- `SourceItemsViewModel -> ISidebarCatalogCommands : commands`
- `SourceItemsViewModel -> IPlaylistItemActivationService : itemId; then IPlaylistLiveRowCursor.RecordLiveRow(playlistId, itemId) after a successful take (C816)`
- `IPlaylistItemActivationService -> ICueDispatcher : LiveCommand`
- `SourceItemsViewModel -> ShowSidebarViewModel : SourceItemRowViewModel (presentation selected)`
- `ShowSidebarViewModel -> ShowDeckView : ShowSourceNavigationSelection (existing deck path)`
- `ISidebarCatalogCommands -> ICatalogService, IContentChangeBus : CatalogDto, ContentChangeEvent`

### Tests

- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarSchemaTests.cs` : `CatalogDto`, `PresentationRefDto`, `PlaylistItemKindLiterals`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarProjectionTests.cs` : `SidebarProjection`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarCatalogCommandsTests.cs` : library, folder, playlist, and template commands.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarItemCommandsTests.cs` : playlist item commands, URL table, move-many, I6 seeded loop.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarPersistenceTests.cs` : disk round trips, old roots, package `folderPath`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/PlaylistItemActivationServiceTests.cs` : `PlaylistItemActivationService`, I1.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarHarness.cs` : temp content root with real registries.
- `tests/ChurchPresenter.App.Tests/Structure/SidebarStructureTests.cs` : I2 and I3 verifiers.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/PresentationItemActionServiceTests.cs` : `IPresentationItemActionService`.
- `tests/ChurchPresenter.App.Tests/Models/Output/PresentationDestinationResolverTests.cs` : `PresentationDestinationResolver` (destination layer id to target, rejection, stage only, menu lists, header label; I153, I17, C743).

### Structural constraints

- `ChurchPresenter.Application` has no `Microsoft.UI` reference (I2).
- Sidebar views and view models get services by constructor injection only (I3).
- Catalog mutations go through `ISidebarCatalogCommands` (I4).
- See `INVARIANTS.md`.

### Host sidebar build (added with the host implementation)

Application, WinUI-free helpers (`Services/Show/Sidebar/Ui/`, unit tested in `SidebarUiLogicTests`):
- `SidebarListSync` : in-place keyed diff of a collection (LIB-075). `SidebarSelectionModel` : click, Ctrl, Shift, range, anchor, select all (LIB-067).
- `SidebarDropRules`, `SidebarInsertMath`, `SidebarOutlineQueries` : drop validity, captions, insertion index, folder cycle and move math (LIB-060, LIB-069).
- `SidebarRowMenuModel`, `SidebarActionCatalog`, `SidebarTargetChoices` : which commands each row kind offers, Add Action groups, Add to groups (LIB-070).
- `SidebarHeaderText` (header text, rename rule), `SidebarLiveMarker` (LIB-074), `SidebarDeleteImpact` (LIB-005 confirm text), `SidebarPathExistenceCache` (no disk I/O per row), `SidebarErrorText`.
- `Models/Settings/WorkspaceDto.cs` : sidebar width, outline height, collapsed flag, expanded folders, last source and row.

Host (`apps/windows/ChurchPresenter`):
- `ViewModels/Show/Sidebar/` : `ShowSidebarViewModel(.Persistence)`, `SourceOutlineViewModel(.Create/.Nodes/.DragDrop)`, `SourceItemsViewModel(.Create/.Edit/.Presentation/.Actions/.DragDrop)`, `SidebarNotifier` (the sidebar slot of `OperatorAlertBoard`, shown by the pane header icon: `Slot`, `Error`, `Raise(OperatorAlert)`, `GuardAsync`, and `Report`, which clears the slot on success; no informational notice, I175), `SidebarCommandRunner`, `SidebarDragSession`.
- `Features/Show/Sidebar/` : `ShowSidebarView`, `SourceOutlineView(.DragDrop)`, `SourceItemsView(.Keys/.DragDrop)`, `SidebarMenuFactory`, `SidebarRenameBox` (takes focus once, when loaded and visible and no menu popup is open; `IsFocusFree` tells a host whether to give focus back after a rename), `ISidebarDialogService`/`SidebarDialogService` (one dialog at a time), `ISidebarPresentationHost` (`SidebarHostResult` carries ids and an optional `Alert`, no confirmation text, I175).
- `Features/Show/Dialogs/SidebarPresentationHost.cs` : create, import, export, info, resize, export images. Lives outside the sidebar folders because it writes the catalog through `ILocalCollectionService` and `ICollectionPackageService`.
- `Adapters/Media/MediaSourceFactory.cs` : file or stream URL media source.
- `scripts/windows/Invoke-UISmokeTest.ps1 -Sidebar` : LIB-076 id checks, rows, filter, add menu, collapse.

### Sidebar defect round (added with the defect fixes)

Application:
- `Services/Show/Sidebar/Ui/SidebarMediaExtensions.cs` : `All`, `IsMedia` (the one media extension list; picker, drop, and drag payload use it).
- `Services/Show/Sidebar/ISidebarCatalogCommands.cs` : `RelinkItemAsync` (media rows and presentation occurrences; `InvalidTarget`, `SourceMissing`). Body in `SidebarCatalogCommands.ItemEdits.cs`. `SidebarCatalogCommands` takes an optional `IContentDirectoryService` to resolve presentation paths.
- `Services/Content/CatalogService.PersistenceAndRepair.partial.cs` : `NormalizeOnePresentationRef` keeps missing playlist occurrences (I7).
- `Services/Show/Workspace/ShowSessionCache.cs` : `ResolveSessionPaths` skips catalog-only rows (media, stream, cue, header, placeholder).
- `Services/Show/Sidebar/Ui/SidebarHeaderText.cs` : `1 ITEM`, `1 MINUTE`, `{shown} OF {n} ITEM(S)`.

Host:
- `Features/Show/Sidebar/LiveDot` : live indicator with theme and high-contrast brushes (AUTH-060 hues).
- `Features/Show/Sidebar/ISidebarDialogService.PickMediaAsync` : Media Bin list plus "Browse files...".
- `ViewModels/Show/Sidebar/ShowSidebarViewModel.SyncRowToDeckPresentation` : keeps the items row in step with the deck presentation (startup, Search, Editor round trip).
- `ViewModels/Show/Sidebar/SourceItemsViewModel` : `RelinkCommand`, `ReportSourceFailed`, session-missing marks (`SourceItemRowViewModel.IsSessionMissing`), `ReportUiFailure`, `ReplaceIfRenamed`.
- `Adapters/Media/Pipeline/WinUiMediaSlotAdapter.SourceFailed` : media open or play failure to the sidebar.
- `Features/Show/Sidebar/SourceOutlineView` : re-selects the active node in the tree after the markers apply (`MarkersApplied`, retry timer).

Tests added:
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarMissingOccurrenceTests.cs` : I7, projection `IsMissing`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarRelinkTests.cs` : `RelinkItemAsync`.
- `SidebarUiLogicTests.LIB_062_header_text_uses_the_singular_for_exactly_one`, `ShowSessionCacheTests.LIB_009_media_stream_and_structural_rows_are_never_opened_as_presentations`.
