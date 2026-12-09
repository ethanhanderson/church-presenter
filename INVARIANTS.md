# INVARIANTS

Each invariant is one checkable rule with its participants and its check. `prose only` means no check exists yet; the matching caveat is in `CAVEATS.md`.
Ids are grouped by area. Gaps in the numbering are unused ids.

## Show sidebar (I1–I7)

- **I1**: Sidebar selection never dispatches a live command (LIB-058, LIB-067, AUTH).
  Enforced by: `PlaylistItemActivationServiceTests.I1_only_the_activation_service_holds_the_cue_dispatcher_among_the_sidebar_services` and `I1_catalog_commands_and_selection_never_reach_the_dispatcher_even_when_a_row_is_added_or_moved`; I3 bars `CuePipelineRuntime` from sidebar host files.
- **I2**: `ChurchPresenter.Application` has no `Microsoft.UI` reference.
  Enforced by: `SidebarStructureTests.I2_application_project_does_not_reference_Microsoft_UI`.
- **I3**: No file under `Features/Show/Sidebar` or `ViewModels/Show/Sidebar` uses `App.Services` or `CuePipelineRuntime`.
  Enforced by: `SidebarStructureTests.I3_sidebar_sources_do_not_resolve_services_or_touch_the_pipeline_runtime` (detector proven by `I3_detector_reports_a_forbidden_token` and one deliberate break).
- **I4**: Every catalog mutation from the sidebar goes through `ISidebarCatalogCommands`.
  Enforced by: types (sidebar view models use `ICatalogService` read-only, in `ShowSidebarViewModel`) and the command tests in `SidebarCatalogCommandsTests` and `SidebarItemCommandsTests`, which prove every mutation goes through the service, saves, and publishes with `SidebarCatalogCommands.ChangeSource` (`Every_successful_command_publishes_one_change_with_the_sidebar_source_and_a_failure_publishes_none`). Host-side check: `SidebarStructureTests.I4_sidebar_sources_do_not_write_the_catalog_or_call_registry_services` (detector proven by `I4_detector_reports_a_direct_catalog_write`).
- **I5**: A folder is never its own ancestor.
  Enforced by: `SidebarCatalogCommandsTests.LIB_060_move_folder_into_itself_or_a_descendant_returns_CycleDetected` (command side, deep descendants, no write) and `SidebarProjectionTests.LIB_060_folder_cycles_in_bad_data_do_not_hang_and_every_folder_shows_once` (read side).
- **I6**: Playlist item ids are unique within a playlist and stable across reorder, hide, and rename.
  Enforced by: `SidebarItemCommandsTests.I6_item_ids_are_unique_and_stable_across_move_hide_rename_and_color_with_a_fixed_seed_loop`, `I6_a_single_row_keeps_its_id_through_every_in_place_edit`, `LIB_066_set_items_hidden_keeps_item_ids_stable`, and `SidebarCatalogCommandsTests.LIB_038_duplicate_playlist_copies_items_with_new_item_ids_and_the_same_refs_and_overrides` (duplicates get new ids).
- **I7**: A playlist occurrence is never removed by load, repair, or save. Only an explicit delete command removes it (LIB-062a, LIB-019). A missing source stays as a row with missing chrome. Library lists are different: they come from disk discovery, so a library row without a file is dropped on load (LIB-006).
  Enforced by: `SidebarMissingOccurrenceTests.I7_a_missing_presentation_occurrence_survives_reload_a_sidebar_command_and_a_second_reload_in_order`, `I7_only_an_explicit_remove_command_deletes_the_missing_occurrence`, `I7_a_missing_row_with_a_blank_path_is_kept_too`, and the library counterpart `LIB_006_a_library_row_without_a_file_is_dropped_because_library_lists_come_from_disk_discovery`. The projection side is `LIB_064_the_projection_marks_the_missing_occurrence_as_IsMissing_and_keeps_it_in_order`. The code is `CatalogService.NormalizeOnePresentationRef` (`keepMissing`).

## Cross-cutting verifiers

### I8 — No forbidden product concept in app source
No identifier, string literal, XAML value, or file name under `apps/windows/**` (.cs, .xaml) names SongSelect, Planning Center, CCLI reporting, MultiTracks, ProContent, Resi, Syphon, licensing / entitlement / seat / activation-key concepts, a macOS host, an external plan (`ExternalPlan*`), or a remote credential service (Music Manager, Supabase). Amendment (I133): the token `supabase` is allowed only in files under `apps/windows/ChurchPresenter.Cloud/**` and `apps/windows/ChurchPresenter/Features/Cloud/**`, where optional cloud workspaces and the Sunday Manager set-list source live; Music Manager stays banned everywhere. Copyright metadata `ccliNumber` and `licenseText` (display only, the `copyright` block in `schemas/cpres.manifest.schema.json`) are allowed. A refusal list that names a concept in order to drop it on import is allowed.
Participants: all four app projects; `PlaylistItemKind`, `GeneratedTimerKind`, `LiveVideoTransportKind`, `ProPresenterElementMapper.PartnerDataLinkTokens`.
Enforced by: `ForbiddenProductNameTests.I8_app_sources_name_no_forbidden_product_concept_beyond_the_baseline` (detectors proven by `I8_detector_reports_identifiers_literals_and_xaml_values`, `I8_detector_ignores_comments_and_unrelated_words_that_share_letters`, `I8_detector_reports_a_forbidden_file_name`, and `I8_detector_allows_a_supabase_token_only_under_the_cloud_folders` for the cloud allowance). Baseline: C701–C702.

### I9 — One live write path
Only `ChurchPresenter.Application/Backend/Pipeline/**` and `Services/Pipeline/CuePipelineRuntime` call the layer-slot mutators (`ILayerRouter` members, `CuePipelineRuntime.ReplaceLayerPayloadAsync`) or create a `LayerSlot`; no host file under `Features/`, `Views/`, `ViewModels/`, or `Controls/` references `CuePipelineRuntime`, `LayerRouter`, `ILayerRouter`, `LiveCommandExecutor`, or `ILiveCommandExecutor`. Host intent reaches the runtime only through `ICueDispatcher`. Widens I3 from the sidebar to the whole host UI.
Participants: `CuePipelineRuntime`, `LayerRouter`, `LiveCommandExecutor`, `ICueDispatcher`, all host UI folders, the `ChurchPresenter.Cloud` sources (scanned like Application, no pipeline owner).
Enforced by: `LiveWritePathStructureTests.I9_only_the_pipeline_writes_live_layer_slots_and_host_ui_never_reaches_the_runtime` (detectors proven by `I9_detector_reports_a_slot_write_outside_the_pipeline`, `I9_detector_reports_host_ui_that_references_the_router_and_allows_the_pipeline_owner`, `I9_detector_allows_live_command_factories_and_reports_new_layer_slots`, `I9_detector_reports_a_slot_write_and_a_runtime_reference_in_the_cloud_project`). No baseline. Does not cover `Hosting/` or `Adapters/` (composition root and platform adapters).

### I130 — XML readers are hardened
Every XML read in `apps/windows/**` goes through a reader with `DtdProcessing.Prohibit` and `XmlResolver = null`; `XDocument.Parse` / `XElement.Parse` are not used (IMP-040).
Participants: `NucleoUiSvgParser`, future `PptxImporter`, `ProPresenterImporter`.
Enforced by: `XmlHardeningStructureTests.I130_app_xml_readers_prohibit_DTDs_and_have_no_resolver` (detector proven by `I130_detector_reports_unhardened_readers_and_accepts_a_hardened_one`). File-level heuristic, see C706. Baseline: C705.

### I131 — Project dependency direction is Core ← Application ← Cloud ← Onboarding ← host
`ChurchPresenter.Core` references no project and no UI stack (`Microsoft.UI`, `Windows.UI.Xaml`, `Microsoft.WindowsAppSDK`); `ChurchPresenter.Application` references only Core; `ChurchPresenter.Cloud` references only Core and Application; `ChurchPresenter.Onboarding` references only Core, Application, and Cloud (I142); the host references only Onboarding, Cloud, Application, and Core. Test projects may reference anything.
Participants: `apps/windows/*/*.csproj`, Core sources.
Enforced by: `ProjectDependencyStructureTests.I131_app_projects_reference_only_lower_layers`, `I131_core_sources_and_project_do_not_use_the_UI_stack` (detector proven by `I131_detector_reports_an_upward_project_reference_and_a_UI_using`). Complements I2 (Application has no `Microsoft.UI`). `ChurchPresenter.Cloud` is scanned for UI usings and UI package names too: `I131_cloud_sources_and_project_do_not_use_the_UI_stack`.

### I132 — Erosion: cyclomatic complexity ≤ 10 (E1)
Every method, constructor, destructor, operator, conversion, accessor, expression-bodied property or indexer, and local function in `apps/windows/**/*.cs` has McCabe complexity ≤ 10, except members listed in `tests/ChurchPresenter.App.Tests/Structure/complexity-baseline.txt`; a listed member's value never grows.
Participants: all app sources; `CyclomaticComplexity`, `complexity-baseline.txt`.
Enforced by: `ComplexityErosionTests.E1_no_member_above_threshold_unless_baselined_and_no_baselined_member_grows` (detector proven by `E1_detector_reports_a_new_complex_member_and_a_grown_baselined_member` and `E1_counts_each_construct_once_and_measures_local_functions_and_accessors_separately`). Baseline: C707.

### I133 — Only the Cloud project knows Supabase
The `Supabase` NuGet package is referenced only by `ChurchPresenter.Cloud`; the token `supabase` appears only in files under `apps/windows/ChurchPresenter.Cloud/**` and `apps/windows/ChurchPresenter/Features/Cloud/**`. Application, Core, and the rest of the host see only the Cloud interfaces (`ICloudAuthClient`, `ICloudWorkspaceApi`, `ICloudFileApi`, `ICloudChangeFeed`, `ISetListSource`). Amends I8.
Participants: `ChurchPresenter.Cloud.csproj`, `Remote/Supabase*.cs`, `SetLists/SundayManagerSetListSource.cs`, `CloudEndpoints`.
Enforced by: `ProjectDependencyStructureTests.I133_only_the_cloud_project_references_the_Supabase_package` (detector proven by `I133_detector_reports_a_Supabase_package_reference`); the token rule by `ForbiddenProductNameTests.I8_app_sources_name_no_forbidden_product_concept_beyond_the_baseline` with the scoped allowance (detector proven by `I8_detector_allows_a_supabase_token_only_under_the_cloud_folders`).

### I134 — Sync touches only the content root, never MachineState
Sync reads and writes only files under the bound content root. `MachineState/` (I50), `.cloud-trash/`, temp files (`*.tmp`, names that start with `~`), and cloud online-only placeholders never sync (`SyncScope.IsSynced`). The one MachineState file the Cloud project writes is its own `MachineState/Cloud/<workspaceId>/SyncState.json` (class `MachineBinding`, I66), through `ISyncStateStore` with an atomic write. `CloudWorkspaceBinding` (stored by `CloudBindingStore`, `MachineState/Cloud/Bindings.json`) and `SyncState` never travel in a package or a sync. Extends I50.
Participants: `SyncScope`, `ISyncStateStore`, `ILocalSnapshotScanner`, `SyncState`, `CloudWorkspaceBinding`.
Enforced by: `SyncStateStoreTests` (state file under MachineState only, atomic write, never under the content root) and `LocalSnapshotScannerTests.Scan_skips_machine_state_cloud_trash_temp_files_and_invalid_names`; `WorkspaceSyncEngineTests.First_sync_uploads_every_synced_file_and_leaves_MachineState_alone` and `A_second_machine_downloads_everything...` (no MachineState in the root).

### I135 — A sync path cannot leave the content root
Every path that crosses the wire or is applied to disk is a `SyncPath`, made only by `SyncPath.Parse` (private constructor; `default` is invalid and every API rejects it). `Parse` applies the SQL `cloud.is_valid_path` rules (length 1 to 1024; no leading or trailing `/`, backslash, `//`, `.` or `..` segment, control character, or leading drive letter; first segment not `MachineState` or `.cloud-trash`, case-insensitive) plus: no `:` anywhere, no segment ending in `.` or a space, no Windows device name (CON, PRN, AUX, NUL, COM1-9, LPT1-9, with or without extension). Equality and hashing are OrdinalIgnoreCase. The engine never builds a disk path from a server string without `SyncPath.Parse`.
Participants: `SyncPath.Parse`, `RemoteEntry`, `ICloudFileApi`, the engine.
Enforced by: `LocalSnapshotScanner` and `ConflictCopyWriter` go through `SyncPath.Parse` (`ConflictCopyWriterTests.A_missing_item_throws_and_a_path_outside_the_root_is_rejected`, `LocalSnapshotScannerTests`); the `Parse` rules are unit-tested in `SyncPathTests` (no verifier yet that the engine uses `Parse`). The server repeats the rules in `cloud.is_valid_path` (migration `20261114130000_cloud_workspaces_review.sql`, pgTAP-tested).

### I136 — Credentials only in the vault; no token in any model or file
A cloud refresh token is stored only through `ICloudCredentialStore` (Windows PasswordVault). No token, password, or secret key is in Configurations, MachineState, `CloudEndpoint`, `CloudAccountState`, `SyncState`, `CloudWorkspaceBinding`, a log, or a package; `CloudEndpoints` holds public values only (project URL, publishable key). The access token is held in memory only. `SupabaseAuthClient.CreateClient` builds the `Supabase.Client` with session persistence off, so the SDK writes no session to disk; the refresh token goes only to `ICloudCredentialStore`. Extends I55.
Participants: `ICloudCredentialStore`, `PasswordVaultCredentialStore`, `ICloudAuthClient`, `CloudEndpoints`.
Enforced by: `SyncStateStoreTests.The_state_file_holds_no_token_field` (the `SyncState` file); `Tests/Cloud/Remote/SupabaseAuthClientIntegrationTests` (refresh token saved on sign-in, deleted on sign-out, rejected token clears the store; all run against the hosted project); the SDK session handler (`InMemorySessionHandler`, no disk) is prose only.

### I137 — Roles are enforced by the server
Owner, Admin, and Editor are decided by row-level security in the `cloud` schema, never by the client. The client may hide a control as a hint; a refused call throws and the client does not pre-judge it.
Participants: `CloudRole`, `ICloudWorkspaceApi`, `supabase/migrations/20261114120000_cloud_workspaces.sql` (`cloud.has_role`, RLS policies, RPC role checks, storage policies).
Enforced by: pgTAP `supabase/tests/cloud_workspaces.test.sql` (65 assertions: non-members see nothing, editor cannot invite or delete, compare-and-set, owner uniqueness, invite email match, path checks). Run against the hosted project; `supabase test db` needs Docker. Client side: `SupabaseWorkspaceApiIntegrationTests.An_editor_cannot_invite_and_gets_Forbidden` (the client sends the call and maps the server refusal).

### I138 — The pull is the truth; downloads are atomic; deletes are recoverable
The local content root is the source the app runs from and works offline. A realtime message only triggers a pull; a missed message is harmless (a 60 second poll backs it). A download writes a temp file in the same folder, checks the sha256, then replaces the target in one move, then publishes through the content change bus. A local delete moves the file to `.cloud-trash/` first.
Participants: `IWorkspaceSyncEngine`, `ICloudChangeFeed`, `ICloudFileApi.DownloadBlobAsync`, `SyncAction.Download`, `SyncAction.DeleteLocal`.
Enforced by: remote parts: `SupabaseChangeFeedIntegrationTests` (callback within 15 s), `SupabaseFileApiIntegrationTests` (paging, download bytes); engine parts: `WorkspaceSyncEngineTests` (second machine downloads, feed message then debounced round, sha mismatch writes nothing, remote delete goes to `.cloud-trash`, cursor only from pulls, refused commit re-pulls).

### I139 — The planner is pure and never loses data
`SyncPlanner.Plan` does no I/O and reads no clock. It never plans `DeleteLocal` for a path whose local sha256 differs from the baseline, never plans `Upload` when the remote revision differs from the baseline revision except over a tombstone, and plans exactly one `Conflict` per conflicted item (a presentation folder is one item; a change on each side anywhere in the item) with no other action on that item's files. Exception: when one side deleted the whole item and the other changed any path, the edit wins for the whole item (restore every path from the editing side). Same sha256 on both sides is `AdoptRemote`, not a conflict; a remote row absent from the map is unchanged; revision-only drift is adopted before an upload or delete. The server compare-and-set (`cloud.commit_file`) is the last guard.
Participants: `SyncPlanner`, `SyncPlan`, `SyncAction`, `SyncItemKey`, `IConflictCopyWriter`.
Enforced by: `SyncPlannerRuleTableTests` (one test per rule-table row, item rule, edit-beats-delete, drift, ordering) and `SyncPlannerPropertyTests` (3000 seeded random cases for the Ensures clauses).

### I140 — Sync never changes live output
Sync, convert, join, set-list pull, and conflict-copy writes never replace a live layer payload. They publish content changes through the content change bus only, and the host reaches the live path only through `ICueDispatcher`. Extends I10 and I9.
Participants: `IWorkspaceSyncEngine`, `ICloudWorkspaceService`, `ISetListSource`, `CloudWorkspacesViewModel`.
Enforced by: I9 (`LiveWritePathStructureTests`) for the host folders under `Features/` and the Cloud sources (no pipeline or router symbol); the engine publishes only through `IContentChangeBus` (`WorkspaceSyncEngineTests` content-change test).

### I141 — Failures are redacted; a vanished workspace falls back to local
A `SyncStatus.Failed` message is user-facing and redacted: no token, no URL with a key, no exception dump (details go to the log). Cloud calls fail only as `CloudException(CloudFailure)`, which carries no secret. When the workspace is missing from `ListWorkspacesAsync` or membership is lost, the engine stops, removes the `CloudWorkspaceBinding`, sets `LocalOnly`, and keeps every local file; the same fallback applies after a soft delete by an Owner or Admin.
Participants: `SyncStatus.Failed`, `CloudFailure`, `CloudException`, `IWorkspaceSyncEngine`, `ICloudWorkspaceService`.
Enforced by: `WorkspaceSyncEngineTests` (vanished workspace and a commit to a deleted workspace give `LocalOnly`, remove the binding, keep every file; a sha mismatch gives a redacted `Failed` with no exception or URL text).

### I142 — Setup is required once per PC and applies only at Finish
The setup dialog opens at launch on every PC until `MachineState/Onboarding.json` holds `Completed` at `OnboardingPolicy.CurrentVersion`; a crash or a killed process before Finish leaves no Completed state, so it opens again. It cannot be skipped: no skip command, Escape and the dialog close are refused, and the main window does not close while it is open. The steps after Library are optional. After Finish nothing in a release build opens it again; development builds have an internal Settings entry. Before Finish, setup changes nothing except sign-ins, an accepted invite, and an unsaved theme preview. Finish applies in a fixed order: library root, settings through the app's own save path, then convert or join, then the state file. A cloud failure leaves the local steps applied and the state file unwritten. A join changes only machine-local settings, because the workspace brings its own shared settings. When the active root is already bound, setup offers only "This cloud workspace" (no move, no cloud call) or a join, never a second convert. The setup logic lives in `ChurchPresenter.Onboarding`, which references Core, Application, and Cloud and has no UI stack.
Participants: `OnboardingPolicy`, `OnboardingFlow`, `OnboardingSettingsMapper`, `OnboardingApplier`, `OnboardingViewModel`, `IOnboardingStateStore`, host `Features/Onboarding/`.
Enforced by: `ProjectDependencyStructureTests` (I131 table, `I142_onboarding_sources_and_project_do_not_use_the_UI_stack`); `tests/ChurchPresenter.App.Tests/Onboarding/` (policy, flow, mapper, applier order and failure, view model).

### I143 — Theme editing is a lossless projection and only the theme document service writes theme bytes
The Theme Editor edits a `PresentationProject`-shaped working document that `ThemeDocumentProjection.ToWorkingProject` builds from a `ThemeTemplate`. `ApplyBack(baseline, working)` writes it back and is the inverse for every theme field: `ApplyBack(t, ToWorkingProject(t))` equals `t` by serialized JSON, including style tokens, role aliases, and extension data. Data with no working-document home (theme-level fields, and per-slide RoleAliases, LegacyTextLayers, ExtensionData) is carried from the baseline by id. When a slide's section equals its projected section, its Roles and LayoutType stay as in the baseline (a multi-role slide survives); only an edited section sets Roles to that one section. Slide-only data (notes, actions, hot key, build steps) is dropped on write-back. From the Editor, only `IThemeDocumentService` writes theme bytes: it saves once through `IThemeLibraryService` and throws on failure, so the caller stays dirty. The `theme:{id}` pseudo path is a session key only and never reaches a file or path service. The shared Editor core calls `IEditorShellPlugin` unconditionally and holds no per-shell branch. Extends I73 and I79.
Participants: `ThemeDocumentProjection`, `IThemeDocumentService`, `ThemeDocumentService`, `IThemeLibraryService`, `ThemeShellPlugin`, `PresentationShellPlugin`, `IEditorShellPlugin`, `EditorWorkspaceViewModel`, `IEditorSessionService`, `IEditorMutationService`.
Enforced by: tests `ThemeDocumentProjectionTests` (round trip, `ApplyBack` rules, pseudo path), `ThemeDocumentServiceTests` (single save, throw on failure, delete, source scan), `EditorShellCatalogTests` (capability table; `Shared_editor_view_model_has_no_per_shell_branch` source scan), `ThemePseudoPathStructureTests.I143_theme_pseudo_path_never_reaches_a_file_or_path_service` (line-based scan, see C456).

### I145 — Settings with no Settings UI load as their fixed defaults
Settings with no Settings UI load as their fixed defaults (`HiddenSettingDefaults`): Show.DefaultCenterView, Editor.AutosaveInterval, Editor.AutoSaveOnCreate, Reflow.PreviewDensity, MaxRecentFiles. A value saved by an older build never changes behavior.
Participants: `HiddenSettingDefaults.Apply`, `SettingsService.Assemble`, `AppSettingsDto`
Enforced by: `tests/ChurchPresenter.App.Tests/Services/Settings/SettingsServiceHiddenDefaultsTests.cs` and `HiddenSettingDefaultsTests.cs`.

## Runtime, live command path, output, and transports

### I10 — Live payloads freeze at take-live
No code path started by a content, theme, or asset change calls `CuePipelineRuntime.ReplaceLayerPayloadAsync` or `LayerRouter.ReplaceLayerPayload`; a live slot's payload changes only by an explicit take, clear, recover, or refresh command.
Participants: `CuePipelineRuntime.ReplaceLayerPayloadAsync`, `LayerRouter.ReplaceLayerPayload`, `ICuePreparationCoordinator.HandleInvalidation`, content change bus and root watcher.
Enforced by: verifier `PipelineStructureTests.I10_only_the_runtime_calls_ReplaceLayerPayloadAsync` (no baseline). The content-change target (stale-mark the source, set `IsSourceNewerThanLive`) is C111.

### I11 — One live writer, one command path
Only `CuePipelineRuntime` assigns the current `LiveSessionSnapshot`; hosts change live state only through `ICueDispatcher`; no host file outside `Host/Hosting/` names `CuePipelineRuntime`, `LayerRouter`, or `LiveCommandExecutor`.
Participants: `CuePipelineRuntime`, `CueDispatcher`, `ILayerRouter`, `ILiveCommandExecutor`, all host files.
Enforced by: verifier `PipelineStructureTests.I11_host_sources_outside_Hosting_do_not_reference_runtime_router_or_executor` (no baseline needed; one deliberate break run); private snapshot field (type). Media transport bypass: C102.

### I12 — Only routing creates layer slots
No Application file outside `Backend/Pipeline/Routing/` creates a `LayerSlot`.
Participants: `LayerRouter`, `LiveSessionSnapshot`, `LayerSlot`.
Enforced by: verifier `PipelineStructureTests.I12_only_the_routing_folder_creates_layer_slots`.

### I13 — Source and correlation travel with every command
Every `DispatchReceipt`, `ActionBatch`, and `LiveAction` from a command carries the command's source and its correlation id; when the caller supplies a correlation id, the receipt returns the same id.
Participants: `LiveCommandExecutor.Expand`, `CuePipelineRuntime.DispatchAsync`, `ICueDispatcher.DispatchSlideTakeBatchAsync`, `DispatchReceipt`.
Enforced by: tests `LiveCommandEnvelopeTests.REQ_RT_002_expand_copies_id_correlation_and_source_onto_the_batch_and_the_action`, `LiveRuntimeInvariantTests.I13_dispatch_receipt_carries_the_command_id_and_correlation_id`; take, clear, Look, and macro paths not yet (skipped `AC_AUT_003_*`, C104, C105).

### I14 — Selection is not live
Selection services hold no dispatcher, runtime, router, or executor, so selection never takes live, changes the Look, or clears.
Participants: `OperatorSelectionService`, sidebar selection (I1).
Enforced by: test `LiveRuntimeInvariantTests.I14_operator_selection_service_holds_no_dispatcher_or_runtime`; I1 for the sidebar.

### I15 — A Look is routing only
Activating a Look leaves every `LayerSlot.PreparedCue` reference, every document, every selection, and every screen mapping unchanged.
Participants: `ICueDispatcher.SetLookAsync`, `CuePipelineRuntime.SetLookAsync`, `IOutputRoutingService.SetActiveLookAsync`, `LookPreset.ResolveRoute`.
Enforced by: test `LiveRuntimeInvariantTests.I15_activating_a_look_keeps_every_live_prepared_cue_reference`; types (`LookPreset` holds routes only).

### I16 — Layers are independent
A command that targets layer L leaves every other slot payload unchanged, Props included.
Participants: `LayerRouter.ApplyPreparedCue`, `ClearLayers`, `ClearGroup`, `CuePipelineRuntime`.
Enforced by: tests `LiveRuntimeInvariantTests.I16_props_persist_across_a_slide_take`, `LivePipelineReferenceTests.Slide_take_updates_only_slide_slot_and_leaves_media_playing`, `Media_take_updates_only_media_slot_and_preserves_slide_payload`, `Clear_slide_slot_does_not_clear_media_slot`.

### I17 — StageOnly never writes audience slots
A command with `DeliveryMode == StageOnly` or a take with a `SlideDestinationKind.StageOnly` destination changes no audience layer slot payload.
Participants: `LiveCommand.DeliveryMode`, `LiveCommandExecutor`, `LayerRouter`, `PresentationDestinationResolver`, `SlideTakeBatchRequest.StageOnly`, `CueDispatcher.DispatchSlideTakeBatchAsync`, `CuePipelineRuntime.DispatchStageOnlySlideCueAsync`, `LiveSessionSnapshot.StageCursor`.
A Stage only slide take changes only `StageCursor`, `SessionState.StagePresentation`, and the version. It runs no cue preparation, releases no clear override, runs no companion command, and ignores `TargetLayer`. The take port (`IPresentationTakeService`) still runs the slide's slide actions after a Stage only take (B6 checker decision); they are separate commands, so the actions they dispatch follow their own rules. The next slide take on a Slide-role layer replaces the cursor; `EndLive` clears it. Advance (next or previous) with no selection continues from the stage cursor while it is Stage only.
Enforced by: tests `LiveRuntimeInvariantTests.I17_stage_only_layout_command_keeps_the_live_audience_slide`, `StageOnlyTakeTests.I17_a_stage_only_take_leaves_every_audience_slot_and_layer_state_unchanged` (every slot and layer state equal before and after, a clear override stays), `StageOnlyTakeTests.A_stage_only_take_does_not_prepare_an_audience_payload_and_runs_no_companion`, `StageOutputReferenceTests.Stage_only_layout_command_preserves_audience_output`, `Stage_message_overlay_command_updates_stage_frames_without_touching_audience_layers`.

### I18 — Content, layer, screen, and endpoint are separate decisions
A take or clear never creates or removes a screen; a Look activation or topology read never changes a screen mapping or a slot; an endpoint mapping change never changes a slot.
Participants: `CuePipelineRuntime`, `IOutputTopologyService.GetSnapshot`, `LookPreset.ResolveRoute`, `IOutputConfigurationCommands` (stub).
Enforced by: test `LiveRuntimeInvariantTests.I18_a_take_never_creates_or_removes_a_screen`; the mapping side is covered by `ScreenConfigurationServiceTests` and `OutputTopologyServiceTests`.

### I19 — Warm players keep their identity
For an unchanged `LayerSlotId` and source path, clear, hide, retake, window toggle, or topology poll never disposes or rebinds the `IMediaSlotBinding`.
Participants: `CuePipelineRuntime` media bindings, `IAudienceHostAdapter.BindMediaSlotAsync`, `IHostAdapter.EnsureSurfacesAsync`, `IOutputWindowService.CloseAll`.
Enforced by: test `MediaTakeLiveLatencyTests.Take_live_reuses_warm_binding_without_reopening_decoder` (retake only); clear and toggle prose only (C125).

### I20 — Screen ids outlive cables
An `OutputScreen.Id` never derives from a monitor index, HWND, display-area id, or device name; the screen id set does not depend on which displays are connected; an unplugged endpoint stays as Missing.
Participants: `OutputTopologyService.GetSnapshot`, `OutputScreenIds`, `IDisplayTopologyWatcher` (stub).
Enforced by: tests `OutputTopologyInvariantTests.I20_screen_ids_do_not_depend_on_which_displays_are_connected`, `I20_an_unplugged_display_keeps_its_screen_and_reports_Missing`.

### I21 — At most eight unique outputs
An enable that would make more than `OutputCapacity.MaxUniqueOutputs` (8) signal-sending endpoints returns `OutputCapacityExceeded` and changes nothing; idle placeholders count 0; logical screens are not capped.
Participants: `OutputCapacity`, `IOutputConfigurationCommands.EnableEndpointAsync`.
Enforced by: test `OutputTopologyInvariantTests.REQ_OUT_004_capacity_limit_is_eight_unique_outputs` (constant), `REQ_OUT_017_eight_logical_screens_compose_at_their_render_size_without_monitors`; count rule skipped (C123).

### I22 — One capture session, fed by canonical frames
At most one capture session is active; a second start returns `CaptureAlreadyRunning` with the active screen id; capture reads published screen frames only and does not restart on a Look change.
Participants: `ICaptureSessionService`, `CaptureEncoderTransport`, `IScreenFramePublisher`.
Enforced by: prose only (C128; stubs).

### I23 — One canonical layer stack per screen
Each logical screen has exactly one `LayerStackHost`, created by `ProgramRenderService`; output windows, previews, and transports mirror its surface.
Participants: `ProgramRenderService`, `AudienceOutputWindow`, `StageOutputPage`, `ProgramOutputSurface`, `IEndpointTransport`.
Enforced by: verifier `PipelineStructureTests.I23_only_ProgramRenderService_creates_a_LayerStackHost`.

### I24 — One frame resolution per command
Each dispatched command calls `FrameComposer.Compose` exactly once.
Participants: `CuePipelineRuntime`, `FrameComposer`, `IRenderFrameResolver`.
Enforced by: test `SingleFrameResolutionTests.Take_live_resolves_composed_frames_exactly_once`.

### I25 — Published snapshots never change
A `LiveSessionSnapshot` read from `CuePipelineRuntime.Snapshot` is never mutated by a later command.
Participants: `LiveSessionSnapshot`, `LayerRouter`, `CuePipelineRuntime`.
Enforced by: test `LiveRuntimeInvariantTests.I25_a_published_snapshot_never_changes_after_a_later_command`; types (immutable records, fresh dictionaries per change).

### I26 — No Syphon and no licensing objects
No Application or host source has a Syphon token or declares a type named for License, Seat, or Entitlement.
Participants: all Application and host sources.
Enforced by: verifier `PipelineStructureTests.I26_no_new_Syphon_or_licensing_type_in_application_or_host` (baseline `MediaContracts.cs`, C122).

### I27 — Clearing never shows the desktop
On an opaque local display, clearing every content layer shows the screen fallback color (default black) from the output host root, never the desktop.
Participants: `AudienceOutputWindow`, `StageOutputPage`, `OutputPage`, `LayerStackHost`.
Enforced by: prose only (C116; packaged smoke only).

### I28 — Commands apply serially in arrival order
Live commands apply one at a time against one snapshot, in arrival order, with no coalescing.
Participants: `CuePipelineRuntime` gate, `ILiveCommandBus`.
Enforced by: runtime lock (type); `LiveCommandBusTests.EnqueueAsync_processes_commands_in_order` (bus only). Frame apply runs one at a time in compose-ticket order and skips a frame older than the last applied one: `LayerRuntimePhase5Tests.A_frame_composed_before_a_newer_frame_is_not_applied_after_it`. A newer compose cancels the apply token of the older one, so an older frame stops before its next media bind or preload (`A_frame_that_a_newer_frame_replaces_stops_its_media_preload_and_reports_a_note`; the receipt carries `DispatchReceipt.Note`). One apply may run for `CuePipelineRuntime.ApplyTimeout` (10 s); then the receipt fails and the queue is released (`An_apply_that_never_completes_fails_the_receipt_and_releases_the_apply_queue`). The ticket, the snapshot, and its frame sequence (the session Version) come from one gate section. Bounded bus with sequence stamps: C106; ordering under concurrency: C145.

## Rendering and slide objects

### I30 — One scene compiler
Exactly one type implements `ISlideSceneCompiler` and exactly one DI registration exists; only `Backend/Rendering` creates a `SlideScene` (overlay and mask scenes are baselined, C239).
Participants: `SlideSceneCompiler`, `PipelineServiceRegistration`, `CuePreparationService`, `ThumbnailEngine`
Enforced by: `RenderingStructureTests.I30_exactly_one_scene_compiler_type_and_one_registration`, `I30_only_the_compiler_folder_creates_slide_scenes` (detector: `Detectors_report_each_forbidden_pattern_and_respect_the_baseline`)

### I31 — Live intents raster at destination pixels
For AudienceOutput, StagePreview, and Preview, `VectorSupersampleFactor == 1` for any request, and an offscreen target larger than `ContentPixelSize` throws.
Participants: `RenderProfile..ctor`, `LastMileRasterBudget.ForcesDestinationPixelRaster`, `EnsureOffscreenWithinDestination`, host `SceneSurfaceRenderer`
Enforced by: `RenderProfileContractTests.I31_live_intents_always_raster_at_factor_one_for_any_request`, `I31_live_intent_throws_for_an_offscreen_target_larger_than_content_and_others_never_throw`, existing `AudienceOutput_ClampsRequestedFactor2_ToDestinationPixels`, `AC_RND_018_LiveIntent_ThrowsWhenOffscreenExceedsContent` (host call sites: prose only, C225)

### I32 — Cache keys follow density and stamp
`RenderProfile.ToCacheKey()` changes when ContentPixelSize or any `ResourceStamp` field changes and is equal for equal inputs.
Participants: `RenderProfile.ToCacheKey`, `SceneDisplayListCache`, `SceneTextLayoutCache`, thumbnail caches
Enforced by: `RenderProfileContractTests.I32_cache_key_changes_with_content_size_or_any_stamp_field`, existing `CacheKey_IncludesResourceStampAndDestinationDensity` (consumer keys: prose only, C235)

### I33 — No editor chrome in scenes
`Backend/Rendering` code names no adorner, ruler, snap guide, selection handle, or operator/speaker notes type, and no `Controls.Editor` namespace.
Participants: `Backend/Rendering/*`, host `Controls/Editor/*`
Enforced by: `RenderingStructureTests.I33_scene_types_never_reference_editor_adorners_or_operator_notes`

### I34 — One canonical compositor per screen
Only `ProgramRenderService` creates a `LayerStackHost`; it keeps at most one per screen id; every consumer mirrors `GetScreenSurface` at `RenderSize`.
Participants: `ProgramRenderService`, `IScreenFramePublisher`, `OperatorPreviewSession`, `MirrorSurfaceView`
Enforced by: `RenderingStructureTests.I34_only_the_program_render_service_creates_a_layer_stack_host` (one-per-id: contract on `ProgramRenderService`, prose)

### I35 — No second semantic player in render code
No file under host `Controls/Rendering`, `Adapters/Rendering`, `Controls/SlideCard`, or `Services/SlideCard` creates a `MediaPlayer`.
Participants: `VideoSurfaceRenderer`, `OperatorPreviewSession`, `SlideLayerComposition`, (media adapters: C231)
Enforced by: `RenderingStructureTests.I35_rendering_and_slide_card_host_code_never_creates_a_media_player` (deliberate break done)

### I36 — Glyph ticks are cheap
A dynamic-glyph or visibility tick never rebuilds a static batch, never allocates a surface at an unchanged size, and never rebinds a player.
Participants: `IProgramRenderService.ApplyDynamicGlyphs`, `DynamicGlyphSurface`, `CompositionSurfacePool.Acquire`, `FrozenSlidePayloadMutation`
Enforced by: prose only (C229); planner side `TimerBetweenLyrics_SplitsStaticBatches_AC_RND_017`

### I37 — Live and dynamic nodes never enter a static run
A bound LiveSurface node or a DynamicGlyphs node is never in a `StaticRaster` run; static runs are maximal contiguous z-runs.
Participants: `SlidePaintRunPlanner.Plan`, `ShouldOmitFromStaticRaster`, host `SlideLayerComposition`
Enforced by: `RenderProfileContractTests.I37_bound_live_and_dynamic_nodes_never_share_a_static_run`, existing `TimerBetweenLyrics_SplitsStaticBatches_AC_RND_017`, `StaticLyricSlide_IsSingleDestinationPixelBatch`

### I38 — Fit once, never scale unitless values
`SlideSceneFitter.Uniform` scales each document-unit length exactly once at the root (group children included) and never scales `LineHeight`.
Participants: `SlideSceneFitter.Uniform`, `SlideSceneCompiler`
Enforced by: `RenderProfileContractTests.I38_fitter_scales_group_children_once_and_keeps_line_height`, existing `AC_RND_029_Uniform_PreservesLineHeightMultipleOnThumbnailDownscale` (stroke/outline/effect lengths: C207)

### I39 — Intent and zoom never move scene geometry
For one slide, every `RenderIntent` gives the same `RenderSize` and the same node boxes; editor zoom and DPI change raster density only.
Participants: `SlideSceneCompiler.Compile`, `LastMileRasterBudget.ResolveEditorCanvasTile`, host `SceneCanvasView`
Enforced by: `SlideSceneCompilerContractTests.I39_intent_never_changes_node_coordinates_or_scene_size`, existing `AC_RND_023_EditorRaster_IncludesArtboardZoomNotDocumentViewbox`

### I40 — Paint stacks: index 0 is top
`fills[]`, `strokes[]`, `effects[]` keep index 0 as top in document, compiler, inspector, and host (host paints last to first).
Participants: `PaintStackOrder`, `PaintStackReorder`, `SlideSceneCompiler`, host `SceneObjectPaint`, `SceneLayerEffectDrawing`
Enforced by: existing `BottomToTop_PaintsLastIndexFirst_REQ_OBJ_010`, `Compile_keeps_fill_stroke_shadow_document_order_index_zero_on_top_REQ_OBJ_010`

### I41 — Bindings, not resolved strings
Documents store runtime text bindings (provider id + format); only a runtime binding compiles to `DynamicTextSceneNode`; resolution happens at prepare and render.
Participants: `RuntimeTextBinding`, `SlideSceneCompiler.CompileTextLayer`, `ProgramRenderService.ApplyDynamicGlyphs`, `PresentationJsonSerialization`
Enforced by: `SlideSceneCompilerContractTests.REQ_OBJ_002_only_a_runtime_binding_makes_dynamic_text`, existing `Json_read_migrates_legacy_runtime_text_binding_shape` (save path: authoring area, C208)

### I42 — objectRef resolution terminates
objectRef and visibility-link resolution terminates on any input; a cycle disables the link with one warning and falls back to solid.
Participants: `SlideSceneCompiler.ResolveObjectRefPaint`, `ClassifyPaintClass`, `FrozenSlidePayloadMutation.CollectVisibilityBindings`
Enforced by: `SlideSceneCompilerContractTests.SEC_OBJ_001_object_ref_cycle_compiles_with_a_warning_and_a_solid_fallback` (SKIPPED, violated today: C200)

### I43 — editorHidden never omits
`editorHidden` never removes a node for any intent; `outputVisibility` and off-artboard bounds remove nodes only for AudienceOutput, StagePreview, Export.
Participants: `SlideSceneCompiler.ShouldOmitForDestination`, host `SceneCanvasView`
Enforced by: `SlideSceneCompilerContractTests.I43_editor_hidden_never_omits_a_node_for_any_intent`, `REQ_OBJ_005_off_artboard_object_is_kept_in_the_editor_and_omitted_from_output`, existing `Compile_output_visibility_omits_on_audience_but_keeps_on_editor`

### I44 — In-slide media and Media-layer media stay separate
In-slide media travels in the Slide/Announcements payload, never occupies `OutputLayerKind.Media`, and never shares a player with the Media layer.
Participants: `SlideSceneCompiler` (`MediaSceneNode`), `LayerRouter`, `WinUiMediaSlotRegistry`
Enforced by: prose only (C230)

### I45 — Thumbnails stay alpha
Thumbnail rasters have no baked grid; the host paper draws the grid from WinUI theme brushes; no cache key holds a content-luminance palette.
Participants: `ThumbnailEngine`, `SceneDrawOptionsFactory.ForDeckThumbnail`, `SlideCheckerboardTone`, `ThemeTransparencyPaper`
Enforced by: `RenderingPolicyContractTests.I45_thumbnail_cache_segment_does_not_depend_on_content_luminance` (SKIPPED, violated today: C205)

### I46 — Profiles come from the resolver
No code outside `RenderProfileResolver.cs` calls `new RenderProfile(` (baseline: `ThumbnailEngine.cs`, `DeckThumbnailRasterMetrics.cs`).
Participants: `RenderProfileResolver`, `RenderProfileConstants`, host thumbnail paths
Enforced by: `RenderingStructureTests.I46_render_profiles_are_built_only_by_the_resolver` (deliberate break done; baseline C227)

### I47 — No Viewbox stretch of scene rasters
No `.cs` or `.xaml` under host `Controls/Rendering` or `Controls/SlideCard` uses a `Viewbox` (baseline: `SlideCardControl.xaml`).
Participants: `SceneCanvasView`, `SlideCardControl`, `EditorSlideCardControl`
Enforced by: `RenderingStructureTests.I47_rendering_hosts_never_wrap_a_scene_raster_in_a_viewbox` (baseline C226)

## Content root, catalog, packages, settings, and Core

- **I50**: No machine-local data (MachineState files, monitor/display ids, device bindings) is stored under the content root or written into any package, and no package writer reads MachineState. Cloud sync never reads or writes MachineState except its own `MachineState/Cloud/<workspaceId>/SyncState.json` (I134).
  Participants: `IContentDirectoryService.GetMachineStateDirectory`, `MachineStateService.SaveAsync`, `CollectionPackageService`, `SupportPackageService.ExportAsync`, `FolderRepositorySyncService.Preview`.
  Enforced by: `ContentStructureTests.I50_package_writers_never_read_MachineState` (detector `Detectors_report_each_forbidden_token`), `SupportPackageContractTests.I50_export_holds_no_MachineState_entry_even_when_machine_state_files_exist`, `SettingsStorageContractTests.I50_MachineState_records_are_machine_bindings_or_caches_only`, `SettingsStorageContractTests.I67_machine_state_save_is_visible_to_a_fresh_instance_and_stays_out_of_the_content_root`, existing `SupportPackageServiceTests.ExportAsync_packages_configurations_without_machine_state`.
- **I51**: A presentation path appears in at most one library (one owner, REQ-CNT-003, LIB-001).
  Participants: `CatalogService.LoadAsync`, `PresentationItemActionService.AddPresentationToLibraryAsync / MovePresentationToLibraryAsync / DuplicatePresentationAsync`.
  Enforced by: `ContentOwnershipTests.I51_after_load_a_presentation_path_appears_in_at_most_one_library` (load side). Command side not enforced: `I51_a_second_library_cannot_own_the_same_presentation` is skipped (C338).
- **I52**: Deleting a presentation, library, or playlist never deletes a file under `Media/`; only a confirmed cleanup moves media, and only to the Recycle Bin.
  Participants: `SidebarCatalogCommands.DeleteLibraryAsync / DeletePlaylistAsync`, `PresentationItemActionService.DeletePresentationAsync`, `ILibraryRegistryService.DeleteAsync`, `IContentCleanupService.MoveToRecycleBinAsync` (stub).
  Enforced by: `ContentOwnershipTests.I52_deleting_a_library_never_deletes_a_file_under_Media`, `I52_deleting_a_playlist_keeps_the_presentation_and_media`, `CatalogRepositoryContractTests.Registry_delete_removes_the_folder_and_entry_and_never_touches_presentations_or_media`.
- **I53**: Every write path emits only native formats (presentation folders, catalog JSON, `.cpres/.cplibrary/.cpplaylist/.cpsupport`); no foreign-format writer exists.
  Participants: `ChurchPresenter.Core/Cpres/*Writer`, `CollectionPackageService`, `SupportPackageService`, `Services/Import/*`.
  Enforced by: `ContentStructureTests.I53_no_foreign_format_writer_exists`.
- **I54**: `externalPlan` never reaches disk, and a package import rejects an unknown or `externalPlan` item kind before any write (the local catalog keeps the lenient read).
  Participants: `PlaylistItemKindLiterals.ToLiteral / Parse`, `PackageItemValidator.Validate` (stub), `CollectionPackageService.ImportPlaylistAsync`.
  Enforced by: existing `SidebarSchemaTests.Seven_kinds_have_literals_and_ExternalPlan_has_none` (write side), `PackageSchemaTests.A_known_bad_sample_is_rejected` (schema); import side skipped: `CollectionPackageContractTests.P_REQ_003_import_rejects_an_externalPlan_row_before_any_write` (C314).
- **I55**: No package contains a credential, token, stream user-info, endpoint `nativeId`, non-empty `endpointIds`, or display id. A cloud refresh token lives only in the Windows PasswordVault through `ICloudCredentialStore` (I136).
  Participants: `CollectionPackageService.StripStreamCredentials`, `StreamUrlRules.StripUserInfo`, `SupportPackageService.ExportAsync`, `SupportExportSanitizer` (stub).
  Enforced by: `CollectionPackageContractTests.I55_playlist_export_strips_stream_credentials_and_holds_no_machine_state_entry`, `SupportPackageContractTests.I50_export_holds_no_MachineState_entry_even_when_machine_state_files_exist` (display id scan), schema bad sample (stream user-info). Skipped: `SupportPackageContractTests.I55_export_never_contains_integration_credentials` (C329).
- **I56**: Library, playlist, presentation, and item ids live only in JSON; a rename may rename a folder but never changes an id, and no allocated folder name is an id.
  Participants: `ContentRegistryFolders`, `ILibraryRegistryService.SaveAsync`, `IPlaylistRegistryService.SaveAsync`, `ContentNaming`, `PresentationItemActionService.RenamePresentationAsync`.
  Enforced by: `CatalogRepositoryContractTests.I56_renaming_a_library_renames_its_folder_and_keeps_its_id`, existing `RenamePresentationAsync_remaps_catalog_and_workspace_paths`, I6.
- **I57**: Caches (thumbnails, prepared cues, extracted bundle files) are never a source for writing a document or media file.
  Participants: `PreparedCueCache`, `BundleAssetCacheService`, `PresentationProjectService.Save`.
  Enforced by: prose only (C355).
- **I58**: A package import or sync apply with a destructive change writes nothing unless `AllowDestructiveReplace` (or `operatorConfirmed`) is true, and a stale preview is rejected before any write.
  Participants: `CollectionPackageService.EnsureConfirmedAsync / EnsurePreviewStillCurrent`, `SupportPackageService.ImportAsync`, `IContentSyncService.ApplyAsync` (stub).
  Enforced by: `SupportPackageContractTests.S_REQ_008_a_destructive_import_without_opt_in_writes_nothing`, existing `SupportPackageServiceTests.PreviewImportAsync_reports_destructive_replaces_and_import_requires_opt_in`.
- **I59**: Every `presentations/*.cpres` entry in a library or playlist package is produced by `CpresBundleExporter.Export` (never a byte copy) and opens with `CpresBundleReader.Open`.
  Participants: `CollectionPackageService.WritePackageAsync`, `CpresBundleExporter`, `CpresBundleReader`.
  Enforced by: existing `PresentationFolderStorageIntegrationTests.Library_package_export_embeds_cpres_built_from_folder_presentations`.
- **I60**: Opening or importing any package needs no network: Core, `Services/Content`, and `Services/Support` reference no HTTP or socket client.
  Participants: `ChurchPresenter.Core`, `CollectionPackageService`, `SupportPackageService`, `IQuickSearchService`, `IBibleGenerateService`.
  Enforced by: `ContentStructureTests.I60_core_and_package_services_use_no_network_client` (one deliberate break done and undone).
- **I61**: A library or playlist created by package import never reuses the package's library/playlist id, and every imported row gets a new item id.
  Participants: `CollectionPackageService.CreateUniqueCatalogId`, `PresentationRefDto.Clone(newItemId: true)`.
  Enforced by: `CollectionPackageContractTests.P_REQ_007_playlist_import_keeps_order_and_duplicates_and_gives_new_item_ids` (item ids). Library/playlist id side skipped: `I61_library_import_never_reuses_the_package_library_id` (C311).
- **I62**: Support import writes or deletes only under `Configurations/`, and `SupportPackageService` depends on no catalog, presentation, or collection-package service.
  Participants: `SupportPackageService`, `IContentDirectoryService.GetConfigurationsDirectory`.
  Enforced by: `ContentStructureTests.I62_support_package_service_depends_on_no_catalog_or_presentation_service`, `SupportPackageContractTests.I62_an_entry_that_escapes_Configurations_is_rejected_and_nothing_is_written_outside`.
- **I63**: Every writer of a presentation folder, `.cpres`, package, or content-root JSON file writes a sibling temp in the destination directory and swaps it in; a throw before the swap leaves the old destination byte-identical.
  Participants: `CpresBundleWriter.Save`, `CpresFolderWriter.Save`, `IContentStore.TryWriteJsonAsync / WriteJsonAsync`, `AtomicZipFile` (stub), `CollectionPackageService.WritePackageAsync`, `SupportPackageService.ExportAsync`.
  Enforced by: `CpresWriterContractTests.REQ_011_failed_bundle_save_leaves_the_destination_byte_identical_and_no_temp`, `REQ_011_failed_folder_save_leaves_the_old_folder_and_no_saving_folder`, `CatalogRepositoryContractTests.I63_TryWriteJsonAsync_failure_leaves_the_old_file_unchanged`, verifier `ContentStructureTests.I63_no_new_in_place_file_writer_in_content_settings_support_or_core` with a baseline (old violations in C330; one deliberate break done and undone). Skipped: package writers (C302), `WriteJsonAsync` (C304).
- **I64**: No reader, extractor, or writer reads or writes outside its root for an entry name or inventory path that is rooted, has a drive prefix, a backslash, or a `..` segment.
  Participants: `CpresPathGuard` (stub), `CpresBundleReader.Open`, `CpresStorage.UnpackArchiveToFolder`, `CpresFolderWriter.WriteBinary`, `CpresFolderReader.ReadMediaFromFolder`, `SafeZipExtractor` (stub), `CollectionPackageService.BuildPackagePresentationPath`, `SupportPackageService.ResolveConfigurationDestination`.
  Enforced by: `CpresPathSafetyTests.I64_folder_reader_refuses_a_media_path_outside_the_folder`, `SupportPackageContractTests.I62_an_entry_that_escapes_Configurations_*`, schema bad sample (`../A.cpres`). Core write/unpack side skipped (C300, HIGH).
- **I65**: Support configuration is workspace-global: the Configurations folder and `ISharedConfigService` take no library parameter, so switching library never loads or unloads Looks, screens, timers, or macros.
  Participants: `IContentDirectoryService.GetConfigurationsDirectory`, `ISharedConfigService`.
  Enforced by: type (no library parameter) and `SettingsStorageContractTests.I65_the_Configurations_folder_takes_no_library_parameter`.
- **I66**: Every persisted settings file record declares exactly one `PortabilityClass`; `Configurations/` (and so `.cpsupport`) holds only `PortableShow` records; MachineState holds only `MachineBinding` and `Cache` records.
  Participants: `PortabilityAttribute`, `SharedConfigModels.cs`, `MachineStateModels.cs`, `WorkspaceDto`, `SupportPackageService.ExportAsync`.
  Enforced by: `SettingsStorageContractTests.I66_every_persisted_settings_record_declares_exactly_one_portability_class` (+ `I66_detector_reports_a_record_without_a_class`), `I50_MachineState_records_are_machine_bindings_or_caches_only`. Skipped: `I66_Configurations_holds_only_PortableShow_records` (C329).
- **I67**: A successful repository write (catalog save, registry save, shared-config save, machine-state save, presentation folder save) is visible to the next read by a fresh service instance over the same root, with the same ids and order.
  Participants: `ICatalogService`, `ILibraryRegistryService`, `IPlaylistRegistryService`, `IContentStore`, `ISharedConfigService`, `IMachineStateService`, `CpresStorage`.
  Enforced by: `CatalogRepositoryContractTests.I67_catalog_save_is_visible_to_a_fresh_instance_with_order_ids_and_duplicates`, `I67_one_save_publishes_exactly_one_CatalogRefreshed_after_the_files_are_written`, `I67_registry_save_appends_a_new_entry_and_load_by_id_returns_it_with_a_fresh_instance`, `SettingsStorageContractTests.I67_shared_config_save_*`, `I67_machine_state_save_*`, `CpresWriterContractTests.I67_a_folder_save_is_visible_to_the_next_open_and_a_second_save_replaces_it`.
- **I68**: Catalog repair moves a folder into `Presentations/` only when the folder opens as a presentation (`manifest.json` with `formatVersion` and `presentationId`, `slides.json`, `arrangement.json`). A file named `manifest.json` is not enough: `Configurations/Manifest.json` has the same name on a case-insensitive file system. Catalog load never moves, renames, or deletes `Configurations/`.
  Participants: `CatalogService.RepairContentLayoutAsync`, `CpresStoragePaths.IsFolderDocument`, `ISharedConfigService`, `IContentDirectoryService.GetConfigurationsManifestPath`.
  Enforced by: `CatalogRepositoryContractTests.I67_I68_catalog_repair_never_moves_the_Configurations_folder_so_a_shared_config_save_survives_the_next_load`, `I68_catalog_repair_still_moves_a_readable_orphan_presentation_folder_into_Presentations`.

Not owned here: content events never replace a live payload (I10, I9), a missing source affects only its own row (I7), one presentation write path (I70), arrangement refs resolve (authoring area), no licensing types (I8).

## Editor, authoring, documents, and themes

### I70 — Only Application document services write presentation bytes
No host authoring file (`Features/Editor`, `ViewModels/Editor`, `Controls/Editor`, `Views|ViewModels/Reflow`, `Views|ViewModels/Themes`) writes files directly; presentation writes go through `IPresentationCommitService` / `IEditorMutationService` (target: `IPresentationDocumentService.CommitAsync(DocumentMutation)`).
Participants: `IPresentationCommitService`, `IEditorMutationService`, Editor/Reflow/Themes view models.
Enforced by: test `AuthoringStructureTests.I70_host_authoring_sources_do_not_write_files_directly` (baseline in the test, see C431; detector `I70_detector_reports_a_direct_write`; deliberate break done).

### I71 — Structural deck operations are on disk when the command returns
Insert, duplicate, delete, reorder slides; split or merge groups; arrangement edits persist immediately when a save path exists. Scene and metadata edits use the debounced autosave.
Participants: `IEditorMutationService.AddSlide*`, `DocumentMutationPolicy`, `IReflowEditService`, `EditorWorkspaceViewModel.Navigator`.
Enforced by: prose only (skipped tests `EditorMutationStructuralTests.StructuralSlidePersistImmediate_AddSlide_commits_when_a_path_exists_AUTH_004`, `AuthoringStubContractTests.Structural_mutations_persist_immediately_and_scene_mutations_debounce_AUTH_004`; see C402).

### I72 — A successful authoring save publishes exactly one content change
One presentation change event per presentation commit (themes: one `ThemeChanged`), plus one source-cue invalidation of that path.
Participants: `PresentationCommitService.CommitAsync`, `ThemeLibraryService`, content-root watcher.
Enforced by: test `PresentationCommitServiceTests.CommitAsync_saves_once_invalidates_cues_once_and_publishes_one_presentation_change_AUTH_006` (presentation side; theme side prose only, C432).

### I73 — No document edit touches live output
Editor, Reflow, Quick Edit, theme apply, undo, and commit never take, clear, or replace a live payload; only retake, clear, or explicit refresh does. Authoring sources hold no `ICueDispatcher` or `CuePipelineRuntime`; Editor Show uses the Show take path.
Participants: authoring Application services, Editor/Reflow/Themes view models, `QuickEditTextLayerService`, `PresentationCommitService`.
Enforced by: tests `AuthoringStructureTests.I73_authoring_sources_do_not_hold_live_dispatch` (+ detector, deliberate break done), `PresentationCommitServiceTests.I73_commit_service_has_no_live_dispatch_dependency`, `AuthoringDocumentRulesTests.I73_quick_edit_service_has_no_live_dependency_AUTH_038`. Frozen-payload side is owned by runtime (`FrozenSlidePayloadMutation`).

### I74 — Scene z-order never reorders output layers
Object z-order orders nodes only inside one Slide/Announcements payload.
Participants: `SlideSceneCompiler`, `LayerRouter`, `IEditorMutationService.ReorderLayers`.
Enforced by: prose only (rendering area owns the compiler; see Requests).

### I75 — Editor chrome is never serialized
Selection, handles, badge, hover, marquee, rulers, grid, guides, snap, checkerboard, zoom, and pan never appear in a saved presentation, audience frame, or thumbnail.
Participants: `EditorSelectionAdorner`, `IEditorSessionService.Viewport`, `PresentationJsonSerialization`.
Enforced by: test `AuthoringDocumentRulesTests.I75_serialized_presentation_holds_no_editor_chrome_or_viewport_keys` (document side); frames/thumbnails prose only.

### I76 — `editorHidden` is Editor-only
`editorHidden` affects only Editor-intent compile and canvas hit-test; audience and stage compile use `outputVisibility` only and never infer it from `editorHidden`.
Participants: `SlideSceneCompiler`, `EditorCanvasSelectionPolicy.IsCanvasSelectable`, `ToggleEditorHidden`.
Enforced by: prose only (compile side owned by rendering; toggle test skipped, C418).

### I77 — Viewport never changes the document
Zoom, pan, fit, and chrome math never change a transform, scene coordinate, or saved file.
Participants: `IEditorCanvasViewportService`, `IEditorCanvasGeometryService`, `IEditorSessionService.Viewport`.
Enforced by: type check `AuthoringStructureTests.I77_viewport_and_geometry_services_take_no_document_types` (neither interface takes a document type).

### I78 — A plain-text notes writer clears `notesRtf`
Participants: `EditorWorkspaceViewModel.SelectedSlideNotes` setter, `ReflowViewModel.SelectedSlideNotes` setter, `IReflowEditService`.
Enforced by: prose only (C445); check by driving the Editor notes field in the packaged app.

### I79 — Navigator and Object List are projections
They hold no document state; every gesture is a document mutation and the lists re-project after commit.
Participants: `SlideNavigatorView`, `LayersTreeView`, `EditorWorkspaceViewModel`, `IEditorMutationService`.
Enforced by: existing `LayerZOrderTests.ReorderLayers_REQ_EDT_004_commits_z_order_and_keeps_selection` and `EditorMutationStructuralTests.ReorderLayers_ignores_unknown_ids_and_keeps_unlisted_layers_after_listed_ones_AUTH_023` (partial).

### I80 — Editor and Reflow share one document state
The other workspace reloads a presentation only after the leaving workspace flushes; last commit wins per mutation.
Participants: `ShellNavigationCoordinator`, `EditorWorkspaceViewModel`, `ReflowViewModel`.
Enforced by: prose only (C433).

### I81 — Committed geometry is whole presentation pixels
Every committed `x`, `y`, `width`, `height` from canvas or Inspector is a whole pixel (nearest, ties away from zero); other Inspector numerics have ≤2 decimals; rotation keeps 2-decimal degrees.
Participants: `EditorNumericPrecision`, `EditorTransformSession.Commit`, `EditorWorkspaceViewModel.Canvas`, align/distribute/tidy.
Enforced by: existing `EditorNumericPrecisionTests` (unit) and skipped `EditorTransformSessionTests.TransformSession_Commit_RoundsToWholePixels_and_ends_REQ_SEL_046` (C414).

### I82 — Locked and `editorHidden` layers are not canvas-hit
Canvas click and marquee never return them; a locked layer selected from the Object List gets `DisabledLocked` handles.
Participants: `EditorCanvasSelectionPolicy.IsCanvasSelectable`, `EditorSelectionChromeBuilder`, `EditorWorkspaceViewModel.Canvas`.
Enforced by: prose only (skipped `EditorCanvasSelectionPolicyTests.LockedLayer_CanvasTransformRejected_HandlesDisabled_REQ_SEL_035`, C417).

### I83 — A live property session does no per-sample rebuild
While `EditorLivePropertySession` or a transform session is active, the host does not clone the slide, rebuild paint-row collections, or rebuild the adorner tree per sample; overlay re-raster runs at most once per vsync.
Participants: `EditorLivePropertySession`, `EditorWorkspaceViewModel.Canvas/PaintRows/TextType`, `EditorSelectionAdorner`.
Enforced by: prose only (C433); the Application session is covered by `EditorLivePropertySessionTests`.

### I84 — A transform session ends in one commit or one full restore
Pointer-up gives exactly one document commit; Escape restores every start transform with zero commits; disk is unchanged while the pointer is down.
Participants: `EditorTransformSession`, `EditorCanvasGestureCoordinator`, `EditorWorkspaceViewModel.Begin/Commit/CancelCanvasTransform`.
Enforced by: prose only (skipped `EditorTransformSessionTests.TransformSession_Escape_RestoresSnapshot_REQ_SEL_063`, C414).

### I85 — Slide hot keys are unique within a presentation
Participants: `SlideHotKeyPolicy.TryAssign`, Navigator hot key gesture, Show hot-key take.
Enforced by: prose only (skipped `AuthoringStubContractTests.Hot_key_*`, C424).

## Media, import, and host shell

### I90 — Import is one-way
No code writes a ProPresenter format, launches ProPresenter, or writes to its folders; only `Services/Import` may name a ProPresenter extension.
Participants: `Services/Import/*`, Core `CpresBundleWriter`, `CollectionPackageService`, `SupportPackageService`
Enforced by: test `ImportSecurityTests.I90_ProPresenter_extensions_appear_only_in_the_import_folder`, `ProPresenterElementMapperTests.TryMapProPresenterElementJson_DoesNotWriteProPresenterOutputFiles`; detector `I90_I91_I92_I93_detectors_report_forbidden_tokens`

### I91 — Import is offline
No file under `Application/Services/Import` references a network type (`HttpClient`, `WebClient`, `WebRequest`, sockets, `System.Net.Http`).
Participants: `IImportService`, all importers
Enforced by: test `ImportSecurityTests.I91_import_code_has_no_network_types`

### I92 — Import XML is hardened
Every XML reader in `Services/Import` comes from `SafeXml.Create` (DTD prohibited, no `XmlResolver`, depth cap).
Participants: `SafeXml`, `IPptxImporter`, `IProPresenterImporter`
Enforced by: test `ImportSecurityTests.I92_only_SafeXml_creates_xml_readers_in_import` (proven by one deliberate break); behavior test skipped (C527)

### I93 — Import writes only under its extract root
In `Services/Import`, only `SafeZipReader.cs` opens archives or calls file-write APIs; no import path writes a file whose canonical path is outside its extract root.
Participants: `ISafeZipReader`, `IImportService`
Enforced by: test `ImportSecurityTests.I93_only_SafeZipReader_opens_archives_or_writes_files_in_import`; zip-slip behavior test skipped (C527)

### I94 — Import commits atomically per source
`PreviewAsync` writes nothing; a cancelled or failed source leaves catalog, content root, and temp dir unchanged; content-change events publish only after the catalog commit succeeds.
Participants: `IImportService`, `ISafeZipReader`, `ICatalogService`, `IContentChangeBus`
Enforced by: prose only (C535)

### I95 — One resolved cue
Cue overrides never change asset defaults; inspector preview, bin thumbnail, and output read the same `MediaCue.Resolve(asset)` result.
Participants: `MediaCueProfile.Apply`, `MediaCue.Resolve`, `AudioCue.Resolve`, `MediaCueValidation.Validate`
Enforced by: tests `MediaCueRuleTests.I95_apply_never_mutates_the_asset_default_and_null_fields_inherit`, `MediaCueReferenceTests.Cue_overrides_resolve_without_mutating_asset_defaults`

### I96 — Retrigger matrix applies at take
WHEN a media cue is taken and the same cue id and stamp is live, THE SYSTEM SHALL restart it only if `ResolvedMediaCue.RetriggersOnTake` (FG always; BG+loop never; override wins); explicit restart and Clear Media ignore it.
Participants: `MediaCueProfile.ResolveRetriggerBehavior`, `MediaCue.Resolve`, `ICueDispatcher.DispatchMediaCueAsync`, runtime media take
Enforced by: rule side `MediaCueRuleTests.MED_007_008_retrigger_matrix_and_override_wins`, `I96_resolved_cue_carries_the_retrigger_decision_of_the_effective_profile`; take side prose only (C510)

### I97 — Presets touch new cues only
Changing an import preset or category default never rewrites stored cues or their overrides.
Participants: `MediaImportPreset.CreateProfile`, `AudioCueCategoryDefaults.For`, `IMediaLibraryService.UpdateItemCueDefaultsAsync`
Enforced by: types (both return new values and take no store); skipped test `MED_018_default_preset_gives_background_stretch_and_foreground_fit` (C515)

### I98 — Cleanup never removes a referenced asset
An asset in any reference-graph node, or pinned, or in referenced (unmanaged) storage, is never eligible for file delete.
Participants: `IMediaLibraryService.BuildCleanupReferenceGraphAsync`, `MediaCleanupReferenceGraph.Analyze`, `MediaCleanupAction`
Enforced by: tests `MediaRelinkAndCleanupTests.I98_a_referenced_managed_asset_is_never_a_cleanup_candidate`, `MED_039_unmanaged_referenced_storage_is_never_eligible_even_when_unreferenced`, `MediaCueReferenceTests.Cleanup_graph_only_marks_unowned_or_unreferenced_assets_as_safe_candidates`, `MediaLibraryServiceGraphTests.BuildCleanupReferenceGraphAsync_includes_playlists_and_presentation_media_references`; surface gap C518

### I99 — Slide-element media follows the slide
Slide-element media follows slide payload lifetime and builds; Media-layer retrigger rules and playback markers never apply to it.
Participants: `SlideMediaLayerBuilder`, `MediaCueProfile.ResolveRetriggerBehavior`, `IPlaybackMarkerScheduler`
Enforced by: prose only (C536)

### I100 — One player identity per slot
Only `Adapters/Media/Pipeline` constructs `MediaPlayer`; operator preview mirrors the audience slot surface and never builds a second muted player.
Participants: `WinUiMediaSlotAdapter`, `WinUiPlaybackClockSurfaceHost`, `OperatorPreviewSession`, `ScreenMirrorBrush`
Enforced by: test `MediaStructureTests.I100_only_media_slot_adapters_construct_a_MediaPlayer` (baseline: `MediaStartupWarmupService.cs`, C524); detector `I100_detector_reports_a_player_built_outside_the_adapters`

### I101 — Looks never route audio
A Look change never changes audio device routing, audio routing (I161), or linked-audio state.
Participants: `LayerRouter`, `AudioRoutingMetadata`, `LinkedAudioPolicy`, `AudioRouteResolver`, `AudioOutputRouter`
Enforced by: prose only (C537); `OutputRoutingLayerIdTests` covers the model (Audio is not routable, `SetRoute(Media)` writes no audio route)

### I102 — Transport lanes are isolated
A command or snapshot for one `MediaPlaybackTarget` never reads or changes another lane's players, Looks, or clears.
Participants: `MediaPlaybackTarget`, `IMediaTransportService`, `MediaTransportPresenter`, `IPlaybackMarkerScheduler`
Enforced by: test `MediaTransportServiceTests.GetDisplay_filters_state_by_selected_playback_target` (read side); command side prose (C543)

### I103 — Portable documents use logical input ids
Portable documents identify live inputs by `LiveVideoInput.InputId`/name; machine-local device ids (`SourceIdentifier`, NDI/SDI/USB ids) live only in `MachineState/`; import drops monitor and device ids.
Participants: `LiveVideoInput`, `MachineStateModels`, `.cpres` serializer, `IProPresenterImporter.MapSupportAsync`, `ILiveVideoInputCatalog`
Enforced by: prose only (C538)

### I104 — One input identity everywhere
One `InputId` resolves to the same health and linked-audio graph from bin cue, slide live-video action, and editor scene node.
Participants: `LiveVideoInput.ToAsset`, `WinUiLiveVideoAdapter`, slide scene compiler
Enforced by: prose only (C538)

### I144 — Audio output and video input device choices live only in MachineState
Audio output and video input device choices live only in `MachineState/DeviceBindings.json`; portable files carry logical input ids (`InputId`), never a device id. A Look change never reads or writes them (I101).
Participants: `DeviceBindingsState` (`AudioOutputDevices` keyed by audio output id), `VideoInputBinding`, `IAudioOutputSettingsService`, `IVideoInputSettingsService`, `ConfiguredVideoInputCatalog`, `IAudioOutputDeviceCatalog`, `IVideoCaptureDeviceCatalog`, `WinUiMediaSlotAdapter`, `AudioOutputRouter`
Enforced by: `SettingsStorageContractTests` portability check (`DeviceBindingsState` is `MachineBinding`); `MachineStateServiceTests` round trip; tests to be written for `AudioOutputSettingsService`, `VideoInputSettingsService`, `ConfiguredVideoInputCatalog` (C726)

### I146 — Every Look is editable; one Look is always live
Every Look is an ordinary Look, as in ProPresenter: it is created, renamed, edited, and deleted by id. No Look is built in or read-only. When no Look is stored (first run), or the stored active id is `default` and no stored Look has it (upgrade), `IOutputRoutingService.Looks` holds a seed Look (id `default`, name "Default", every routable layer on for every feed), and the next write stores it. `ActiveLookId` always names a Look in `Looks`; an unknown id resolves to the first Look. The live Look and the last Look cannot be deleted. Editing any Look, the active one included, changes that Look in place and never changes which Look is active.
Participants: `IOutputRoutingService` (every member), `OutputRoutingDefaults.CreateDefaultLook`, host `LooksEditorViewModel`, title-bar Looks flyout.
Enforced by: `tests/ChurchPresenter.App.Tests/Services/Output/OutputRoutingServiceNamedLookTests.cs`.

### I147 — A display fills at most one slot, and bindings stay on the machine
A display key (`MonitorInfoDto.StableKey`) fills at most one slot of one screen; assigning it elsewhere moves it. Which display sits in which slot lives only in `MachineState/OutputBinding.json` (`ScreenDisplays`); portable files carry screens and arrangements, never display keys. Screen ids never derive from a display (extends I20, I144). Total distinct assigned displays never exceed `OutputCapacity.MaxUniqueOutputs` (I21).
Participants: `IScreenConfigurationService`, `ScreenConfigurationService`, `OutputBinding.ScreenDisplays`, `ScreenDisplayBinding`, `LogicalScreenDefinition`, `OutputTopologyService.GetSnapshot`
Enforced by: `tests/ChurchPresenter.App.Tests/Services/Output/Screens/ScreenConfigurationServiceTests.cs` ; `SettingsStorageContractTests` portability check for `OutputBinding`.

### I148 — Display hot-plug never changes screens, Looks, or live slots
A display connect or disconnect updates the topology, the open output windows, and the Screens page without a restart. It never changes a screen id, a Look, or a live layer slot (I18). An assigned display that is gone shows as `Missing` and keeps its slot; it reattaches by display key. A monitor that wakes from sleep is a reattach: after each watcher burst, display power-on, or system resume, `DisplayAreaTopologyWatcher` re-reads the monitor list a few times over about 20 s and raises one more change when the list differs, because a waking monitor can report its display path late. No consumer polls for displays.
Participants: `IDisplayTopologyWatcher`, `DisplayAreaTopologyWatcher`, `IOutputTopologyService.Changed`, `IScreenConfigurationService.Changed`, `OutputWindowService`, `ScreensConfigurationViewModel`
Enforced by: `ScreenConfigurationServiceTests.cs` (missing display keeps its slot); `OutputTopologyInvariantTests` (I20 tests stay true); window re-apply on `Changed` is verified in the packaged app only.

### I149 — Arrangement slot rules
Single has 1 slot; Mirror has up to 8 (assigned plus one free); Grouped has Rows*Columns; EdgeBlend has Columns. Rows and Columns are 1..4; edge-blend overlap is 0..50% of the cell width. A Stage screen is Single or Mirror only. The last Audience screen cannot be deleted. A smaller arrangement drops assignments outside its slot range. Canvas size: Grouped is Columns*W by Rows*H; EdgeBlend is Columns*W - (Columns-1)*overlap by H; otherwise W by H.
Participants: `ScreenArrangement`, `ScreenViewportCalculator.CanvasSize`, `IScreenConfigurationService`, `LogicalScreenDefinition`
Enforced by: `tests/ChurchPresenter.App.Tests/Services/Output/Screens/ScreenArrangementTests.cs`, `ScreenConfigurationServiceTests.cs`.

### I150 — Backend screen type fields match the arrangement
`OutputScreen.ScreenType` follows the arrangement; `Grid` is set iff Grouped; `EdgeBlend` is set iff EdgeBlend; `RenderSize` is the canvas size of the whole arrangement, not one cell. A topology change reaches the render host at that size: `CuePipelineRuntime` re-reads the screens on `IOutputTopologyService.Changed` and re-applies the live frames, so a stale size never resizes the host back. The slide fit offset is applied in destination pixels (`SceneSurfaceRenderer`: scale, then translate).
Participants: `OutputScreen`, `OutputTopologyService.GetSnapshot`, `ScreenArrangement.CanvasSize`, `CuePipelineRuntime.HandleTopologyChanged`
Enforced by: `OutputTopologyServiceTests.I150_screen_type_grid_edge_blend_and_render_size_follow_the_arrangement`, `OutputTopologyRenderSizeTests`.

### I151 — Each output window shows its viewport of the one screen surface
An output window crops the one canonical screen surface (I23, I34) to the slot viewport from `ScreenViewportCalculator.Compute`; it never creates a second compositor. Single and Mirror show the full surface. Grouped slots are row-major grid cells. Edge-blend fades paint only on inner edges.
Participants: `ScreenViewportCalculator`, `ScreenViewport`, `AudienceOutputWindow.ApplyViewport`, `OutputWindowService`
Enforced by: `tests/ChurchPresenter.App.Tests/Services/Output/Screens/ScreenViewportCalculatorTests.cs` ; crop and fade painting are verified in the packaged app only (no unit test).

### I105 — A live player keeps its opened file
Replacing or relinking a media file never changes a live player's opened source until retrigger or clear.
Participants: `WinUiMediaSlotAdapter`, `MediaAsset.SourceFingerprint`, `IMediaLibraryService.RelinkItemPathAsync`
Enforced by: prose only (C539)

### I106 — Media features are unlocked
Every `MediaScalingMode` and media feature is usable with no license, subscription, or entitlement check.
Participants: `MediaScalingMode`, `Backend/Media`, `Services/Media`
Enforced by: tests `MediaStructureTests.I106_media_code_has_no_license_or_entitlement_gate` (+ detector), `MediaCueRuleTests.MED_017_018_I106_four_scaling_modes_exist_including_scale_and_blur`

### I107 — Missing media stays visible and relinkable
A missing asset is never dropped by load, scan, or failed relink; it stays in bins and drawer as Missing with its last known path.
Participants: `IMediaLibraryService.GetAssetsAsync`, `MediaRelinker.TryRelink`, `MediaCatalogCardProjection.Build`, `MediaDrawerView`
Enforced by: tests `MediaLibraryServiceResilienceTests.GetAssetsAsync_classifies_missing_media_with_failure_kind`, `MediaRelinkAndCleanupTests.MED_034_I107_no_candidate_keeps_the_asset_missing_with_its_last_known_path`; drawer side skipped (C517)

## Output layers (I152–I160)

### I152 — Layer stack validity
A `LayerStackDefinition` exists only when `TryCreate` accepts it. Rules: every built-in layer once; unique ids; valid custom ids; a built-in id carries the matching `BuiltInKind` and a custom id has none; the audio lane is id `audio` with kind Audio; at most 16 custom layers (`MaxCustomLayers`, bounds GPU surfaces per screen, C738); Mask last; Audio outside the visual list; non-empty names; non-empty `Accepts`; a custom layer never accepts Audio or Mask; built-in `Accepts` and `Occupancy` equal the `LayerStackDefaults` values; opacity 0..1; Multi only when `Accepts` is a non-empty subset of {Prop, Message}. `SlideMediaLayerId` is allowed only on a layer that accepts Slide (`LinkOnNonSlideLayer`) and names another layer that accepts Media or Image (`InvalidSlideMediaLayer`). A link to a disabled layer is valid. When several rules fail, the first failing rule in `LayerStackErrorCode` order wins. Edits: an unknown id gives `UnknownLayer`; every edit of the audio lane gives `BuiltInChanged` (it is always enabled; audio routing is I161); z-index outside range gives `ZIndexOutOfRange`; `Rename` trims. Default targets (C741): `DefaultTargets` maps a kind in `DefaultTargetKinds` (Slide, Media, LiveVideo, Prop, Message) to a layer in the stack that accepts it (Media needs Media and Image); the codes are `InvalidDefaultTargetKind`, `UnknownDefaultTarget`, `DefaultTargetNotAccepted`, checked after the layer rules; a disabled default target is valid. `Remove` drops every default target that names the removed layer in the same edit; `SetEnabled` keeps it. A document round trip keeps Version, the audio lane, equal layer records in order, and the default targets. A stored `layerStack` that does not validate, or an Output.json that is not valid JSON, is an `InvalidDocument` diagnostic (`ILayerStackService.Diagnostic`): the default stack runs, edits are refused, and `ResetToDefaultAsync` or a reload of a fixed file clears it. A save that fails gives `IoFailed`, rolls the stack back, and sets the diagnostic (`ISharedConfigService.TrySaveAsync`).
Participants: `LayerStackDefinition.TryCreate`, `LayerStackEdits`, `LayerStackDocument`, `ILayerStackService.Diagnostic`, `ISharedConfigService.TrySaveAsync`, `LayerDefinition.SlideMediaLayerId`, `LayerId`
Enforced by: `LayerStackDefinitionTests`, `LayerStackEditsTests`, `LayerStackSlideMediaTests`, `LayerStackDocumentTests`, `LayerIdTests`, `LayerStackReviewTests`, `LayerStackServiceTests` (serialized edits, `IoFailed`, null-safe pruning on Remove, no deadlock or failure from `Changed` handlers, invalid stored section refuses edits), `LayerStackDiagnosticsTests` (failed write rolls back, invalid section and invalid Output.json give `InvalidDocument`, reset, schema check of a saved `defaultTargets`), `LayerDefaultTargetsTests`, `SharedConfigServiceTests.C742_*`, `PackageSchemaTests` (layer-stack samples).

### I153 — Target resolution never silently moves content
`LayerTargetResolver.Resolve` returns the requested layer or an error. With no requested layer it uses the stack default for the content kind (`DefaultTargets`, Image uses the Media entry), else the built-in layer; when that layer is disabled the result is `LayerDisabled`, never another layer. Error order: `UnknownLayer`, `LayerDisabled`, `NonVisualTarget`, `ContentNotAccepted`. A content value without exactly one flag throws `ArgumentException`.
Participants: `LayerTargetResolver`, `ICueDispatcher` (slide, media, and live input takes), `CuePipelineRuntime` (resolves under the gate after the prepare await; a rejection is a failed `DispatchReceipt`)
Enforced by: `LayerTargetResolverTests`, `CustomLayerRuntimeTests.I153_*` (a rejected take; explicit layer, then the cpres `destinationLayerId`, then the cue kind). `PresentationDestinationResolverTests` (a stored destination layer id gives that layer; an unknown, off, malformed, or non-Slide id is Rejected with a reason and never moved; the destination and "Play on layer" menus list only enabled accepting layers). `LayerRuntimePhase5Tests` (a live input aimed at a layer that does not accept LiveVideo is rejected; a manifest destination that is not a layer id rejects the take; an Image-only layer takes an image and rejects a video; a raw payload write to a layer that does not accept the content is rejected; NextBuild checks its target; a rejected take keeps the clearing frame). Role comes from the content and the layer: `LayerRolesTests.RoleFor_*`, `LayerRuntimePhase5Tests` (Slide and Media layer plays a video as Media).

### I154 — A layer edit clears through the normal command path
A stack edit or reload that removes or disables a layer, or changes its `Accepts`, `Occupancy`, or `BuiltInKind` under the same id, clears that layer's live content with explicit clear commands built from `LayerStackDiff.LayersToClear`. Live content never changes outside a command (I10, I11). `ILayerStackService.Changed` events are queued while the edit gate is held and raised by one drainer at a time after the gate is released, so handlers see them in edit order and never concurrently; `DiagnosticChanged` shares that queue. A macro clear goes through the router like an operator clear.
Participants: `LayerStackDiff.Compute`, `ILayerStackService.Changed`, `CuePipelineRuntime`
Enforced by: `LayerStackDiffTests`, `LayerStackServiceTests.I154_*`, `LayerStackDiagnosticsTests.I154_*` (edit order under concurrent edits, an editing handler), `CustomLayerRuntimeTests.I154_*` (remove and disable clear a live layer; a reorder clears nothing). The clear and the filter run in one gate section against the stack that is current when the handler runs, so a take on a re-added layer is not wiped (`LayerRuntimePhase5Tests.A_take_on_a_re_added_layer_*`). A removed layer leaves no slot and no state (`CustomLayerRuntimeTests.I154_a_stack_edit_that_removes_*`). Media bindings of a cleared, removed, disabled, or replaced layer are released (`LayerRuntimePhase5Tests`).

### I155 — A disabled layer shows nothing and accepts no take
A layer with `IsEnabled == false` is not drawn on any screen, and `LayerTargetResolver.Resolve` returns `LayerDisabled` for it. A slide take whose `SlideMediaLayerId` names a disabled layer still succeeds; the background media sent to that layer is not shown.
Participants: `LayerDefinition.IsEnabled`, `LayerTargetResolver`, `ScreenLayerPlanner`
Enforced by: `LayerTargetResolverTests`, `ScreenLayerPlannerTests`, `CustomLayerRuntimeTests.I155_*` (a cue take with or without a target, and a raw layer payload command, to a disabled layer fail and change no slot). `ClearActionProjectionTests` (a disabled built-in or custom layer has no clear row).

### I156 — Screen plan rule
`ScreenLayerPlanner.Plan` returns only layers that are enabled, visual, visible by `LookRouteResolver.IsVisible`, and in the live layer set. Live ids not in the stack are skipped. Order is bottom to top. `ZIndex` is `LayerStackDefinition.ZIndexOf`. `Opacity` and `BlendMode` come from the layer; `ThemeVariantId` and `MaskId` from the matching route. The method is pure: same inputs, equal output, no I/O, no clock. The runtime calls it once per live-state or Look change, not per frame.
Participants: `ScreenLayerPlanner`, `PlannedLayer`, `LookRouteResolver`, `LayerStackDefinition`
Enforced by: `ScreenLayerPlannerTests`, `CustomLayerRuntimeTests` (a custom layer routed to one screen is only in that frame; frame order follows the stack). The host draws the frame order (`LayerStackHost.SynchronizeLayers`, one slot per `LayerId`); that part is verified in the packaged app only.

### I157 — Look routes are keyed by layer id
`LookRouteResolver` is the only visibility rule of the new path. A route matches a layer when `LayerId.TryNormalize(route.Layer)` equals the layer id; `OutputLayerRouteDefinition` has no `LayerId` field (C740; an old `layerId` JSON field is skipped on load); the first of several matching routes wins. Route ids that name no layer in the stack are ignored. A layer without a route uses `VisibleByDefaultInLooks`; only the built-in slide and media layers use the legacy `Slide` and `Media` flags. Looks never route Audio (I101). `OutputLookFeedRouting.Routes(Audio)` is false and never follows the Media flag; the route normalizer drops a stored audio route on load, so it is not written back. `ScreenLayerRouting` finds a route by `LayerRoute.Layer` only. Every layer of a frame carries the mask id of its own route (`RenderLayerDescriptor.MaskId`); the host masks that layer's own slot with it (`LayerStackHost.ApplyLayerMaskScene`; a vector mask only), and the Mask layer still masks the whole stack (C743). `RenderLayerStateKey` includes the mask id, so a mask change redraws (`RenderLayerStateKeyTests.C743_*`); the slot mask is verified in the packaged app only.
Participants: `LookRouteResolver`, `LayerId.TryNormalize`, `OutputLookFeedRouting`, `OutputLayerRouteDefinition`
Enforced by: `ScreenLayerPlannerTests`, `LayerIdTests`, `OutputRoutingLayerIdTests`.

### I158 — Clear group and Clear All resolution
`ClearGroupResolver.Resolve` maps scopes: Presentation to built-in slide plus custom layers that accept Slide; Announcements to built-in announcements; PresentationMedia to built-in media, custom layers that accept Media or Image, and the audio lane; VideoInput, Props, and Messages to the built-in layer plus custom layers that accept that kind; Music and AudioEffects to the audio lane (C741). Explicit ids are normalized with `LayerId.TryNormalize`; unknown ids and `mask` are dropped, never an error. Disabled layers are included. Each id appears once, in stack order, audio last. `ClearAll` gives every layer in the stack, including disabled layers and the audio lane, except Mask.
Participants: `ClearGroupResolver`, `OutputLookClearGroupDefinition`, `OutputClearScope`
Role-wide clears and Clear All travel as `ClearCommand.Scopes` and `ClearCommand.ClearAll`; the runtime resolves them under its gate and clears through the router (`LayerRuntimePhase5Tests.Slide_actions_clearpresentation_*`, `A_raw_clear_with_layers_*`). Enforced by: `ClearGroupResolverTests`, `CustomLayerRuntimeTests.I158_*` (End Live and a clear group reach custom layers), `ClearActionProjectionTests`; `OutputRoutingServiceTests` (the service keeps explicit custom ids and does not expand scopes).

### I159 — One decoder per live media layer, one raster per slide take
Each live media layer take has one decoder, shared by every screen that shows it. The number of players does not grow with the number of screens. The same holds for the in-slide video players of a slide: one per (`LayerId`, take id, slide media element, source path, loop), shared by every screen and released like the layer players (a newer take, a clear, an exit, or the screen leaving). A static slide raster is shared too: screens on one compositor share one GPU device and one surface for each (`LayerId`, take id, content stamp, variant, pixel size). The surface is reference counted per holder (each sprite owns one lease), and nothing closes it while any brush, visual, or pending release uses it: the holder sets the brush to null, then a later Low-priority turn disposes the brush and releases the lease, and a surface the table retires closes one more turn later. At most 2 idle surfaces stay for reuse.
 A take is keyed by (`LayerId`, `RenderPayloadDescriptor.TakeId`): the runtime gives every take a take id from one session counter and freezes it in the payload (I10), so a new media item, or a retake of the same file, on a live layer gets a new player. The host releases the player of an older take only after the outgoing transition, a clear, or an exit (`ReleaseBeforeAsync`). A media end names its take (`MediaPlaybackEndedEventArgs.TakeId`).
Participants: `WinUiMediaSlotRegistry`, `LayerPlayerLeaseTable`, `LayerSlotId`, `SharedVideoFrameSource`, `VideoSurfaceRenderer`, `SharedSurfaceTable`, `SharedRasterKey`, `KeyedResourceLeases`, `SharedGpuDevices`, `SharedSurfaceCache`, `RenderLayerStateKey.BuildContentStamp`
Enforced by: tests `SharedSurfaceTableTests.*` (one surface for N screens, the first holder draws, release on the last holder only, once per lease, spare bound and reuse, a build step changes the key, device generation, 22 layers on 3 screens use 22 surfaces), `KeyedResourceLeasesTests`, `LayerPlayerLeaseTableInSlideTests` (in-slide key, older take release, screen leave), `RenderLayerContentStampTests`, `LayerPlayerLeaseTableTests.I159_*` (2 and 3 screens give one player; release on last screen only; the lease key is (`LayerId`, take id), so the built-in media layer and a custom media layer on one screen get two players, and a new take on one layer gets a new player; `ReleaseBefore` hands back only the older takes this screen was the last to hold; `Adopt` returns the replaced player), `LayerRuntimePhase5Tests.C735_every_take_gets_a_higher_take_id_*`, `RenderLayerStateKeyTests.C735_*` (a retake of the same media has a new key), `LeaseCounter` and `DisposalBatch` tests. The host draw order and the one slot per `LayerId` in `LayerStackHost` (I156) are verified in the packaged app only. The frame fan-out (`SharedVideoFrameSource`, one copy per player), the shared surface close order, the device-lost redraw, and the in-slide player release are verified in the packaged app only; the packaged app has not run this host path yet.

### I160 — Foreground media follows the slide layer
Foreground media on a slide layer's linked media layer (`SlideMediaLayerId`) clears on the next take on that slide layer. Background media stays. If the linked layer is disabled, background media sent to it is not shown and the slide take still succeeds (I155). `ForegroundMediaRule.LayersToClearOnSlideTake` throws `ArgumentException` when the slide layer is not in the stack.
Participants: `ForegroundMediaRule.LayersToClearOnSlideTake`, `LayerDefinition.SlideMediaLayerId`, `MediaCueRole`, `CuePipelineRuntime` (calls the rule in the same gate section as a take whose role is Slide, before the slide is applied; a rejected take clears nothing), `OutputLayerMedia.Role`
Replace, refresh, and recovery (`ReplaceLayerPayloadAsync`) are not a new slide take and do not clear foreground media. Enforced by: `ForegroundMediaRuleTests`; the runtime calls it in the take step: `LayerRuntimePhase5Tests.A_slide_take_clears_foreground_media_*` (foreground cleared, background kept) and `A_rejected_slide_take_does_not_clear_foreground_media`. The media end action (`MediaEndPolicy.Decide`) runs on the same serial path: `LayerRuntimePhase5Tests.Media_end_*` and `A_late_end_event_of_a_released_player_does_nothing`. An end names its source (`MediaPlaybackEndedEventArgs.SourcePath`) and its take (`TakeId`), and only the live take of the layer ends (`C737_a_late_end_of_an_older_take_of_the_same_file_does_not_clear_the_retake`, `C737_an_end_without_a_take_id_still_checks_the_source`). PlayNext raises `MediaPlayNextRequested` outside the gate; a handler that has a next item sets `Handled` and takes it through `ICueDispatcher` (I9) (`C737_PlayNext_*` in `LayerRuntimePhase5Tests` and `PlaylistItemActivationServiceTests`). The source check alone: `A_late_end_of_media_A_after_a_retake_of_media_B_on_the_same_layer_does_not_clear_B`. A still image never takes the transport (`A_still_image_on_another_media_layer_does_not_take_the_transport_from_a_playing_video`).

### I161 — Each audio source plays on one audio output
Audio routing is separate from the visual layer stack and from Looks (I101). The audio lane (audio bin cues) plays on `AudioRoutingDefinition.AudioBin`; every other layer that plays media plays on its `LayerRoutes` value, or on Main when it has none; a route may be off (the take still happens; nothing is heard). `AudioRouteResolver.Resolve` is the only mapping rule. Main always exists and is first; at most 8 outputs. Portable `Configurations/Audio.json` holds outputs, names, volumes and routes; the Windows device of each output is machine-local (`DeviceBindings.json` `audioOutputDevices`, I144). Output volume, routes and devices apply live to playing players; output mute is session state (never stored); the cue volume freezes at take (I10). Routing is configuration, not a cue: takes still go only through `ICueDispatcher` (I9). The audio lane is always enabled (`LayerStackEdits.SetEnabled` on it gives `BuiltInChanged`). An old `layerStack.audioEnabled: false` migrates once to the audio bin off and is never written back; an old `mainAudioOutputDeviceId` migrates once to `audioOutputDevices["main"]`.
Participants: `AudioOutputId`, `AudioRoutingDefinition`, `AudioRoutingEdits`, `AudioRoutingDocument`, `AudioRouteResolver`, `IAudioRoutingService`, `IAudioOutputSettingsService`, `ISharedConfigService.Audio`, `LayerStackDocument.LegacyAudioEnabled`, `AudioOutputRouter`, `WinUiMediaSlotAdapter`, `AudioSettingsViewModel`
Enforced by: `tests/ChurchPresenter.App.Tests/Backend/Audio/` (definition rules, edits, resolver, document round trip), `Services/Audio/AudioRoutingServiceTests` (migration, broken Audio.json or Output.json never overwritten, save failure, mute), `Services/Media/AudioOutputSettingsServiceTests` (device migration), `Schemas/PackageSchemaTests` (`configurations.audio.schema.json`), `LayerStackEditsTests` (audio lane edit refused), `LayerStackEditorTests` (no audio row). The host part (`AudioOutputRouter`) has no automated check: settings changes were driven in the packaged app while a video played, but the resulting player volume and device were not observed (C744).

## Stage, Show operator, automation, and administration

- **I110**: Stage current/next text, image, notes, group, and chords derive from the live occurrence, its arrangement, and the StageOnly cursor, never from rendered pixels, OCR, or an external feed.
  Participants: `IStagePresentationProjector.Project`, `StageCursor`, `CuePipelineRuntime` (producer of `LiveRenderSessionState.StagePresentation`), `StageCursorFactory`, `StagePresentationSnapshot`, `StagePresentationDataProvider`, `IStageExtendedSources.GetChordChart`.
  Enforced by: `ShowStructureTests.I110_stage_and_overlay_providers_never_read_pixels_or_the_network` (detector proven by `Detector_reports_each_forbidden_token_with_its_file` and one deliberate break); projector contract tests: `StageProviderTargetTests.STG_*` (next skips disabled slides, loops, StageOnly cursor, empty snapshot); the runtime produces the snapshot from `LiveSessionSnapshot.StageCursor` in the take gate section: `StageOnlyTakeTests`.
- **I111**: Stage data providers are pure reads: resolving the same request twice gives equal payloads and never changes `LiveRenderSessionState`.
  Participants: `IStageDataProvider.Resolve`, `StageDataProviderCatalog.DefaultProviders`.
  Enforced by: `StageProviderTargetTests.I111_every_default_provider_is_a_repeatable_pure_read`; records are immutable (type).
- **I112**: Saving, duplicating, or deleting a stage layout source never changes a live stage screen; only `SetStageLayout` or an explicit refresh does.
  Participants: `IStageLayoutCommands`, `IStageSceneCompiler`, `StageScreenState.ActiveLayoutId`, `ICueDispatcher.SetStageLayoutAsync`.
  Enforced by: prose only (no layout editor or compile cache yet; C604).
- **I113**: Show Controls features are addressed by the six `ShowControlsFeatureIds` values; display order is the `featureOrder` UserUi preference and is never used as an API, remote, or Link index.
  Participants: `ShowControlsFeatureIds`, `ShowControlsFeatureOrder`, Host `ShowControlsNavigation.Route`, `ShowControlsViewModel`.
  Enforced by: `ShowControlsTargetTests.I113_show_controls_feature_ids_are_six_unique_stable_ids`; order test skipped and host tags differ (C605).
- **I114**: A clear (layer or group) leaves selection unchanged: playlist item, slide cursor, editor focus.
  Participants: `ICueDispatcher.ClearLayersAsync`, `ClearGroupAsync`, `LayerRouter.ClearLayers`, `ShowViewModel.ClearOutputAction`.
  Enforced by: prose only (C611; `LiveSessionSnapshot` holds no selection, so a test needs the host selection model).
- **I115**: Timer values come from one runtime timer service with a runtime-owned tick; no view or panel holds a canonical countdown.
  Participants: `IShowTimerService` / target `IShowTimerRuntime`, `TimerSnapshot`, `TimerTokenValueProvider`, `StageGeneratedDataProvider`.
  Enforced by: `ShowStructureTests.I115_show_controls_and_show_view_models_hold_no_dispatcher_timer` (deliberate break checked); multi-timer test skipped (C615).
- **I116**: A stage message never reaches an audience layer.
  Participants: `OverlayContentKind.StageMessage`, `OverlayLayerIdentity`, `ShowControlsService.SetStageMessageAsync`, `FrameComposer`.
  Enforced by: `ShowControlsTargetTests.I116_stage_message_is_published_as_a_stage_only_overlay`, `I116_only_the_stage_message_kind_lacks_an_audience_layer`, `StageOutputReferenceTests.Stage_message_overlay_command_updates_stage_frames_without_touching_audience_layers`.
- **I117**: Changing the transport lane never changes Looks, selection, or stage layout.
  Participants: Host transport selector, `MediaTransportPresenter`.
  Enforced by: prose only (C620).
- **I118**: Show Controls panels and every automation, control, and administration service change live state only through `ICueDispatcher`; none of them reference `LayerRouter`, `CuePipelineRuntime`, `ProgramRenderService`, `new LiveCommandExecutor`, `App.Services`, or `Microsoft.UI`.
  Participants: Host `Features/Show/ShowControls/*`, `Services/Automation/*`, `Services/Administration/*`.
  Enforced by: `ShowStructureTests.I118_show_controls_panels_use_injected_services_and_the_dispatcher_only`, `AutomationTargetTests.I118_automation_and_administration_services_reach_live_state_only_through_the_dispatcher` (detector `I118_detector_reports_a_direct_router_call`; both deliberate breaks checked). Host adapters and other host folders: not covered yet.
- **I119**: No wire message (Network Link, HTTP, TCP) addresses a target by list index or display position; targets are stable string ids. MIDI/DMX index maps stay machine-local.
  Participants: `NetworkLinkCommand`, `NetworkLinkHello`, `TcpRequest`, `IRemoteCommandService`, `MidiIndexMap`.
  Enforced by: `AutomationTargetTests.I119_network_link_wire_records_address_targets_by_string_id_never_by_index`.
- **I120**: The API listener is off by default and binds loopback unless the operator picks LAN in Settings.
  Participants: `ApiHostOptions`, `ApiBindMode`, `IApiHostService.StartAsync`.
  Enforced by: `AutomationTargetTests.I120_api_listener_is_off_and_localhost_by_default`.
- **I121**: The Application assembly has no licensing, seat, entitlement, Syphon, sACN, macOS, product-key, telemetry, or CCLI-reporting type or enum value.
  Participants: `ChurchPresenter.Application` assembly.
  Enforced by: `AdministrationTargetTests.I121_application_has_no_licensing_seat_syphon_sacn_or_reporting_types_or_enum_values` with baseline `LiveVideoTransportKind.Syphon` (C657); detector `I121_detector_reports_a_license_type_and_an_enum_value`.
- **I122**: A recovery command runs as a live command with a Recovery source and never changes selection.
  Participants: `IRecoveryCommandService`, `RecoveryActionKind`, `ICueDispatcher`, `LayerSlot.PriorPayload`.
  Enforced by: test `I122_restore_prior_payload_without_a_prior_payload_fails_and_changes_nothing` (skipped, C652).
- **I123**: The command log keeps at least the last 200 commands, including rejected ones with reason codes; the oldest drops first.
  Participants: `ICommandLog`, `CommandLogEntry`.
  Enforced by: test `I123_command_log_keeps_the_last_200_entries_including_rejects` (skipped, C650).
- **I125**: Every Settings detail page uses `SettingsCard` or `SettingsExpander` (in-repo, `Controls/Settings/`), and no Settings XAML sets `OnContent`/`OffContent`.
  Participants: Host `Views/Settings/*.xaml`.
  Enforced by: `ShowStructureTests.I125_settings_pages_use_settings_cards_and_no_toggle_on_off_content`.
- **I126**: Nested macro expansion is acyclic and depth-capped; A→B→A (through `RunMacroAction`, in either `IfAction` branch, disabled actions included) is a validation error and runs nothing. A `RunMacroAction` to an id not in the catalog is not a validation error (the step fails with `UnknownReference`); an unknown top-level id is `UnknownMacroId`. At run time, a macro whose id is held by an ACTIVE run of the ambient run chain (a slide taken by the run started it) is rejected with `MacroCycle` and dispatches nothing; a chain entry whose run has ended is ignored. The runtime cycle check runs before the retrigger policy. When the rejected run was started by a slide action of a macro take, that take step fails with `CycleAtRuntime`.
  Participants: `IMacroValidator.Validate`, `RunMacroAction`, `IfAction`, `MacroLimits.MaxNestingDepth`, `MacroRunContext.Ambient`, `IMacroAutomationService.Start`, `IPresentationTakeService`, `SlideTakeResult.SlideActionRuns`.
  Enforced by: test `I126_nested_macro_cycle_is_a_validation_error`; runtime chain tests in `Macros/MacroEngineTests` and `MacroEngineRunTests` (cycle at run time, nesting depth).
- **I161**: A stored macro action holds stable ids and parameters, never a resolved `LiveCommand`; its handler resolves the ids through `IMacroReferenceCatalog` (and media, audio cue, and live input ids through `IMacroMediaSource`) when the step runs (an unknown id fails that step only). Every source (Show Controls, slide, playlist cue, startup, event, MIDI, DMX, Stream Deck, remote) runs a macro by id through `IMacroAutomationService`.
  Participants: `MacroAction` hierarchy, `IMacroActionHandler`, `IMacroReferenceCatalog`, `IMacroAutomationService.RunAsync`/`Start`.
  Enforced by: test `AutomationTargetTests.I161_stored_macro_actions_hold_ids_and_parameters_never_a_resolved_live_command`. One entry point: Show Controls and stored slide-action macros use it; legacy inline slide commands do not (C804). Reference port: partly built (C811).
- **I162**: In a macro run, adjacent command actions (`IMacroCommandHandler`) dispatch as one `ExecuteMacroAsync` batch (every command is checked against the pre-batch state, then applied in order through the same path as `DispatchAsync`, composed once; `SessionState.Version` rises once per command); any non-command action ends the batch, except `RunMacroAction`, whose nested command actions join it (the engine runs it itself), so actions reach the pipeline in stored order. An `IfAction` first flushes the batch (its condition sees the commands before it), then runs the chosen branch inline: the branch's adjacent command actions batch together in a new segment. Every `ICueDispatcher` dispatch of a run carries the run correlation id and a `Macro` source whose id is the macro that holds the action and whose actor is `trigger:{kind}` or `trigger:{kind}:{detail}`. When a batch receipt fails, every step of the batch is Failed and the run ends with outcome `Failed`.
  Participants: `MacroAutomationService`, `MacroRunRequest.Actor`, `MacroRunContext.Source`, `ICueDispatcher.ExecuteMacroAsync`, `LiveCommandExecutor.ExpandMacro`, `MacroRunner` (If), `ISlideActionExecutionService.ExecuteForSlide(slide, source, correlationId)`, `IPlaylistItemTakeService`.
  Enforced by: tests `MacroEngineTests.I162_adjacent_command_actions_share_one_batch_and_the_run_correlation_id` and `MacroEngineRunTests` (batching, inline RunMacro, failed batch, source and actor). Gap: C104 (the engine stamps each command's correlation id; only the batch correlation id is dropped for more than one command, and each command keeps its own Source). Timer changes and slide-action dispatches inside a take do not carry the run correlation id yet (C807, C803); release-clear and media dispatches lose it in the pipeline (C105); playlist row takes have no source path (C816). If batching: test `MacroEngineNativeStepTests.I162_If_flushes_the_pending_batch_before_it_evaluates_and_runs_the_chosen_branch_inline` (skipped, C802).
- **I163**: A macro wait holds no lock or pipeline gate. Every active run is cancellable. `Cancel`, `CancelAll`, the caller's token, a `StopMacroAction` that names another macro, and retrigger Restart end the run before its next action with outcome `Cancelled`; the step that was running is `Cancelled` and later actions are not listed; a batch already handed to `ExecuteMacroAsync` completes (`CancelAll()` does not wait for a batch already past its cancel check); actions already dispatched stay; `RunAsync` never throws `OperationCanceledException`. A `StopMacroAction` with a null or its own top-level id, and a `WaitUntilAction` timeout with `StopMacro`, end the run with outcome `Stopped`. An operator Clear All or end live (any source that is not `LiveCommandSourceKind.Macro`: UI, MIDI, remote, Stream Deck; not a `ClearAllAction` inside a macro) and app shutdown call `CancelAll()` before they dispatch; a batch already handed to the pipeline may land before or after the clear. The call sites are host and Show Controls code, never Backend (I131). `CancelAll(null)` also cancels pending deferred effects (`PropAction.AutoClearAfter`), which otherwise survive the normal end of the run.
  Participants: `WaitAction`, `WaitUntilAction`, `StopMacroAction`, `PropAction`, `IMacroDeferredEffects`, `IMacroConditionEvaluator.WaitUntilAsync`, `IMacroAutomationService.Cancel`/`CancelAll`, `ICueDispatcher.EndLiveAsync`.
  Enforced by: `MacroEngineRunTests` (cancel mid-run, caller token, CancelAll with deferred effects, StopMacro); `MacroEngineTests.I163_a_cancelled_run_dispatches_nothing_after_its_wait` stays skipped until Wait is built (C802). Operator call sites: Clear All button and end live call `CancelAll()` first (W7); shutdown calls `CancelAll()` first (`App.xaml.cs`).
- **I164**: A macro action of an unknown `kind` (including the known, not supported `audioInput`) reads as `UnsupportedMacroAction`, runs as Skipped, and writes back unchanged; reading a macro never drops an action.
  Participants: `MacroActionJsonConverter`, `MacroDefinitionJsonConverter`, `IMacroLibraryService`.
  Enforced by: test `MacroJsonTests.I164_unknown_action_kind_round_trips_unchanged`; schema `configurations.macros.schema.json` allows unknown kinds (sample `good.audio-input-unsupported.json`).
- **I165**: Macro conditions read only `ILiveSessionQueryService.Current` (layer slots, active Look, timer states), `IMacroReferenceCatalog` (whether a layer, Look, or timer exists), `IMacroVariableStore`, and the clock; they change nothing; an unknown layer, Look, or timer anywhere in a condition makes the whole condition false (also under `Not`). An event trigger's `VariableChanged.When` reads only the variables of the new trigger state.
  Participants: `IMacroConditionEvaluator`, `MacroCondition`, `IMacroTriggerService.Detect`, `LiveSessionQuerySnapshot.Timers`, `LiveLayerSlotQuery.PresentationPath`/`SlideId`.
  Enforced by: test `MacroConditionTests.I165_unknown_references_are_false_and_evaluation_changes_nothing` and the other `MacroConditionTests` cases. Gap: C815 (the query projection does not fill timers or per-slot presentation yet).
- **I166**: Timers change through `IShowTimerService`, or through `IShowTimerControl` for a one-run override with run correlation (C807, built: the macro timer handler uses it for an override); only those two Runtime services build a `TimerSnapshot` command (they set `StartedAt` and `EndsAt` from their `TimeProvider`: `EndsAt` only for a Running countdown, cleared by a pause that keeps `Remaining` (a countdown) or `Elapsed` (an elapsed timer, `Remaining` null); a Start after a pause resumes from the kept value; readers such as `MacroTimerExpiry` and the Timers panel derive the shown value and the end from it and keep no end time of their own): macro timer actions, slide actions, and slide go-to-next timers never build one themselves. An override is never written to `Show.json`. A take through `IPresentationTakeService` stops the previous go-to-next timer that the port started on that layer (operator-visible since B6, C803).
  Participants: `TimerAction` handler, `SlideActionExecutionService`, `IPresentationTakeService`, `ShowControlsService`, `IShowTimerControl`.
  Enforced by: tests `ShowTimerControlTests` (one snapshot command with the request source and correlation id; no `SaveTimerAsync`), `MacroEffectHandlerTests` (an override goes through the port and never touches `IShowTimerService`), `MacroServiceRegistrationTests.C807_the_timer_handler_gets_the_registered_timer_control` (the host passes the port); the "only two services build a `TimerSnapshot`" part is prose only (C807).
- **I167**: Macros change live state only. Files under `Services/Automation/Macros/` read configuration only through `IMacroReferenceCatalog`, `IMacroLibraryService`, `IMacroMediaSource` (media library and live inputs, at step time), and (handlers that build a message, prop, Look, or stage message command) the read-only `IShowControlCommandBuilder` (outside the folder), and (the `midiOut` handler, for the default output) the read-only `IControlSettingsStore.Current`, and never write it, except `MacroLibrary.cs`. Only `MacroLibraryService` parses or writes `ShowConfig.Macros` and `MacroCollections` (raw `JsonObject` lists, C801); other services keep them as they are. They never reference `ILayerStackService`, `ISharedConfigService`, `ISettingsService`, or a document or catalog writer; the reference port's implementation (`Services/Automation/MacroReferenceCatalog.cs`) and the media port's (`Services/Automation/MacroMediaSource.cs`) live outside the folder.
  Participants: `Services/Automation/Macros/**`, `MacroLibraryService`, `IMacroReferenceCatalog`, `MacroReferenceCatalog`, `IShowControlCommandBuilder`, `IControlSettingsStore`, `ShowConfig.Macros`.
  Enforced by: test `MacroStructureTests.I167_macro_sources_outside_the_library_write_no_configuration` (detector checked with one deliberate break). The detector matches each forbidden token as a substring, so `IShowControlsService` is banned and `IShowControlCommandBuilder` is not (no shared substring).
- **I168**: An event trigger fires on a state edge (a diff of two trigger states), not on a level, and at most once per its `MinInterval` (at least 500 ms, `MacroLimits.MinTriggerInterval`; a lower stored value is clamped up by `MacroTriggerFireLog.ClampInterval`), so a macro that changes the state its own trigger watches cannot loop faster than that interval. The last-fire time is kept in `MacroTriggerFireLog`, keyed by `MacroTriggerKey` (macro id, case-insensitive, and trigger index), survives library reloads, and is used up when `Detect` returns the trigger, even if the start is then ignored or rejected. The baseline state captured at `StartAsync` fires nothing. A state that could not be read (`MacroTriggerState.IsReadable` false) is never diffed. `atTime` also fires once per occurrence (date and time) when the wall clock passes a time twice (a fall-back hour). `presentationWentLive` compares the live (presentation, slide) pair of a layer, so taking the slide that is already live again is no edge and does not fire (intended). The fire log drops the keys of a macro that left the catalog. A timer is expired by one shared rule, `MacroTimerExpiry` (status Completed or Overrun, or a running countdown whose end, `TimerSnapshot.EndsAt`, is at or before now), used by `ExpiredTimerIds` and by `timerIs expired`; the state source ticks at the earliest running-timer end, so `timerEnded` fires at the end, and a restart (a new snapshot) is a new edge. `atTime` fires once when the clock crosses the time, across midnight, and not when the crossing is older than `MacroLimits.AtTimeGrace`. Event starts run from one serialized consumer with no ambient run chain, so a self-trigger is not a `MacroCycle`; the interval, retrigger, and the run cap bound it. At most `MacroLimits.MaxConcurrentRuns` (16) runs are active; a start past it is rejected with `TooManyRuns`.
  Participants: `IMacroTriggerService.Detect`, `IMacroTriggerService.StartAsync`, `IMacroTriggerStateSource`, `MacroTriggerFireLog`, `MacroEventTrigger.MinInterval`, `MacroLimits`, `IMacroAutomationService.Start`.
  Enforced by: tests `MacroTriggerTests.I168_a_trigger_fires_once_per_edge_and_not_within_its_min_interval`, `MacroTriggerTests.I168_the_interval_is_clamped_up_to_the_floor`, `MacroTriggerTests.I168_the_fire_log_keys_by_macro_and_trigger_index_and_ignores_id_case`, `MacroTriggerTests.AtTime_fires_across_midnight_once_and_not_after_the_grace`, `MacroTriggerEventTests` (including the self-trigger loop guard: a macro that causes its own trigger is not a `MacroCycle`), `MacroTriggerStateSourceTests`, and `MacroServiceRegistrationTests.C806_the_trigger_service_gets_the_registered_state_source` (the host passes the state source).
- **I169**: The live slide-destination override (`ISlideDestinationOverride`) is session state only: set only by the `setSlideDestination` macro handler, read only by the take port (`IPresentationTakeService`, after an explicit target and the stored `DestinationLayerId`, before the default slide layer, I153), never written to a document or configuration (I167), empty at startup, and cleared by every host caller of `ICueDispatcher.EndLiveAsync` (today only `ShowViewModel.ClearDeletedPresentationAsync`), after `CancelAll()` and before `EndLiveAsync`. An operator Clear All does not clear it. It never moves a slide that is already live.
  Participants: `ISlideDestinationOverride`, `SetSlideDestinationAction`, `IPresentationTakeService`, `ShowViewModel` (end live).
  Enforced by: tests `MacroTakePortTests.I169_the_override_raises_Changed_only_when_the_value_changes_and_Clear_empties_it`, `MacroTakePortTests.I169_the_override_is_empty_at_startup`, `PresentationTakeServiceTests.The_live_destination_override_is_used_only_when_neither_the_take_nor_the_presentation_names_a_layer`, and `PresentationTakeServiceTests.A_stored_id_that_is_not_a_layer_id_is_rejected_and_does_not_fall_through_to_the_override`. The end-live call has no automated check (`ShowViewModel` is a WinUI view model with no unit test host); review it with the host end-live path.
- **I170**: The remote API has one route table, `IRemoteApiRouter` (Application, transport-neutral); the host transport (`IApiHostService`) only converts requests and responses. Every state-changing route (POST, and the ProPresenter-compatible `GET /v1/macro/{id}/trigger`) needs the `X-ChurchPresenter-Token` header that matches the machine-local token (`RemoteApiAuth.TokenMatches`, constant-time, case-sensitive; no expected token means no match); a missing or wrong token answers 401 and changes nothing. The order is 404, 405, 401, 400, then the service call. The token never appears in a response, a log, or a package. A remote macro run uses trigger `Remote` with the client address as the actor detail. Read routes (macros, collections, runs, variables, timers) need no token only in `ApiBindMode.Localhost`; in `ApiBindMode.Lan`, and in any other bind mode (fail closed), every route needs the token, reads included, so other computers on the network cannot read macros, variables, or timers (I120). The bind mode is the one of the listener that received the request (`RemoteApiRequest.Listener`, set by the transport from its `RemoteApiListenPlan`), so a LAN listener that is still open during a LAN to Localhost restart never serves a token-free read; only a request with no listener (no transport plan) reads `IControlSettingsStore.Current`. The token is `ApiHostOptions.RemoteApiToken`: machine-local, made by `IControlSettingsStore.GetOrCreateApiTokenAsync` (64 hex characters from `RandomNumberGenerator`) when the host starts, never in a portable package; a stored token that breaks `ControlSettingsRules.IsStrongToken` (at least 32 characters, no white space or control character, not one character repeated) is dropped and replaced. The transport answers 400 before routing when the Host header is not loopback in Localhost mode, or in LAN mode not an IP literal, a `.local` (mDNS) name, the machine name, the DNS host name, or the FQDN (`RemoteApiHostHeader`, DNS rebinding). `ApiHostOptions.ToString` prints the token as `<redacted>`. A token-free read never carries exception text: an ended run's steps carry the error enum and a fixed text, never `MacroStepResult.Detail`.
  Participants: `IRemoteApiRouter`, `RemoteApiRoutes`, `RemoteApiAuth`, `IControlSettingsStore`, `IRemoteCommandService`, `IApiHostService`, `RemoteApiRequest.Listener`, `RemoteApiHostHeader`.
  Enforced by: tests `RemoteApiRouterTests` (token compare, check order, every route, no token in a body, token rule, Host header, both bind modes, the receiving listener decides), `RemoteCommandServiceTests` (trigger `Remote` with the address, no request token on the run), `ControlSettingsStoreTests.C810_*` (token made once and kept), `RemoteQueryServiceTests` (read models; `C634_an_ended_step_sends_the_error_and_a_fixed_text_never_the_detail`). The host transport has no socket test (the test project does not reference the host); it is checked by driving the packaged app (C634).
- **I171**: MIDI input starts a macro only on an edge: a Note On with velocity above 0 fires on every press; velocity 0 (a note off) never fires; a Control Change fires only when its value crosses from below `MidiInputRules.ControlChangeThreshold` (64) to that value or above, with the last value kept per (device, channel, controller) and starting at 0; a Program Change fires on every message (no state) and matches only a `ProgramChange` binding, never an index map. While a `MidiLearnSession` is active, no MIDI message starts a macro (the edge state still updates). An explicit `MidiMacroBinding` (first match in stored order) wins over an index map. The MIDI start goes through `IMacroAutomationService.Start` with trigger `Midi`, so I168's run cap and the retrigger policy apply.
  Participants: `IControlInputResolver.ResolveMidiMessage`, `MidiInputMessage`, `MidiMacroBinding`, `MidiIndexMap`, `IControlInputService`, `MidiLearnSession`, `IMidiPortService`.
  Enforced by: tests `ControlInputResolverTests` (edges, per-input state, bindings, index maps, Program Change) and `ControlInputServiceTests` (trigger `Midi`, detail `{kind}:{channel}:{number}`, flow suppressed, learn suppresses starts).
- **I172**: The macro editor changes a draft only. The draft reaches the library only through `IMacroEditorSession.SaveAsync`, which calls `IMacroLibraryService.SaveMacroAsync`; nothing in the editor writes Configurations itself (I167). Draft edits (`MacroDraftEdits`) return a new macro, keep the input unchanged, and keep action ids unique across the whole macro (If branches included). A Run from the editor runs the stored macro, never the draft. A stored change under a dirty draft is a conflict (`MacroEditorConflict`), never a silent overwrite.
  Participants: `IMacroEditorService`, `IMacroEditorSession`, `MacroDraftEdits`, `MacroEditorViewModel`, `IMacroLibraryService`.
  Enforced by: tests `MacroEditingTests`, `MacroEditorSessionTests`.
- **I173**: The Show page Macros panel is the main place to run and change macros. Every panel change goes through `IMacroPanelService`: a macro change opens one `IMacroEditorSession`, applies one pure `MacroPanelEdits` edit, and saves only a draft that adds no validation error (an Invalid result writes nothing; the library still refuses any invalid macro, so an already-invalid macro changes only through an edit that makes it valid); collection changes go through `IMacroLibraryService`. The action popover (`IMacroActionPopoverSession`) commits a field edit only when the draft validates and discards an unsaved draft when it closes; a stored change under an unsaved popover draft is a conflict, never a silent overwrite. A run from the panel runs the stored macro, never a draft. Panel view models never call `IMacroLibraryService` write members, `CuePipelineRuntime`, or `LayerRouter` (I3, I9, I11).
  Participants: `IMacroPanelService`, `MacroPanelService`, `IMacroActionPopoverSession`, `MacroPanelEdits`, `MacroPanelLayout`, `MacrosPanelViewModel`, `IMacroEditorService`, `IMacroLibraryService`.
  Enforced by: the structure check `MacroPanelStructureTests` (no library write members in the panel view models); tests `MacroPanelTests` and `MacroPanelServiceTests`.
- **I174**: A custom macro icon is stored as `MacroDefinition.Icon = "image:{fileName}"`, where `fileName` is a bare file name in the one icon folder `{content root}/Configurations/MacroIcons/` (`MacroPanelChoices.IconFolderName`). Macro JSON comes from import and hand edits, so no reader trusts the key: only `MacroPanelChoices.ImageFileName` turns a key into a file name, and it rejects an empty or white-space name, a rooted name, `/`, `\`, `..`, and characters not valid in a file name; a rejected key, a missing file, or an image that does not decode shows the default glyph, like any unknown key (I164). Only `IMacroPanelService.ImportIconAsync` writes icon files (PNG, JPEG, or BMP, at most 2 MB, named `{guid}{ext}`), and only `IMacroPanelService.IconImagePath` turns a key into a path. Application hands the host a path string, never an image (I2).
  Participants: `MacroPanelChoices`, `MacroPanelService`, `MacroPanelLayout.Rows`, `MacroPanelRow.IconImagePath`, `MacrosPanelView`, `schemas/configurations.macros.schema.json`.
  Enforced by: tests `MacroPanelTests` (`ImageFileName_rejects`) and `MacroPanelServiceTests` (Import Icon on a real temp folder, `IconImagePath_is_null_for_a_missing_file_a_glyph_key_and_an_untrusted_key`).
- **I175**: An issue the operator must act on shows as one status icon (`OperatorAlertIndicator`) in the place where its action happened, and there is no global alert bar. The icon's only payload is `OperatorAlert` (Application), which has two kinds, `Failure` (red warning glyph) and `ActionNeeded` (caution info glyph), and no informational kind. Hover or keyboard focus shows the message; a click opens a flyout with the full text and a Dismiss button. Each place has one `OperatorAlertSlot`: the Show and title-bar places are the slots of the one `OperatorAlertBoard` (`OperatorAlertArea` `ShowDeck`, deck toolbar; `ShowSidebar`, sidebar pane header; `MediaDrawer`, drawer toolbar; `ShowControls`, Show controls tab bar; `Looks`, a badge on the Looks button), and each Editor page owns `EditorWorkspaceViewModel.AlertSlot` (canvas chrome bar, on both Editor pages). A report names its area (`ShowViewModel.ReportAlert(area, alert)`; `SidebarNotifier` for the sidebar; `EditorWorkspaceViewModel.ReportAlert`/`ReportFailure` for an Editor page), so an issue never shows in two places. A new issue replaces the old one in its slot. An icon clears when the operator dismisses it or the next action in the same place succeeds (a take, a sidebar command, an open, a media play, a Look switch; an Editor save clears only an Editor save failure); no timer clears it. A refused page switch shows no icon: with no presentation open, the disabled Editor and Reflow tabs are the only signal. An icon sits beside stretch space, at the inner end of a right-aligned group, or as a badge, so showing it moves no control. `ShowViewModel.StatusMessage` and `EditorWorkspaceViewModel.StatusMessage` are quiet status text and never light an icon. A confirmation or a state change ("Opened ...", "Copied ...", "Saved ...") shows nothing. A local page or dialog message (Onboarding, Cloud, Settings, Macros) is not part of this rule.
  Participants: `OperatorAlert`, `OperatorAlertKind`, `OperatorAlertArea`, `OperatorAlertSlot`, `OperatorAlertBoard`, `OperatorAlertIndicator`, `ShowViewModel.ReportAlert`/`ClearAlert`/`Alerts`, `SidebarNotifier`, `SidebarHostResult.Alert`, `ShowSidebarView.ApplyNotice`, `EditorWorkspaceViewModel.AlertSlot`, `EditorCanvasViewChromeBar`, `MainWindow` (title-bar icons).
  Enforced by: tests `OperatorAlertTests` (two kinds only, blank text rejected, one instance per report) and `OperatorAlertBoardTests` (one slot per area, a report lights only its area, a new issue replaces the old, clear is per area); the structure check `StatusIconStructureTests` (no `SidebarNoticeSeverity`, `Notifier.Info(`, `Notifier.Show(`, `nameof(...StatusMessage)`, or old bar automation id in the host; every `OperatorAlertArea` has exactly one icon in its view; no Editor failure goes only to `StatusMessage`; the chrome bar shows `AlertSlot` on both Editor pages). Which call site is a failure and which area it belongs to is a review decision; the packaged app is the check that each icon shows where its action happened.

- **I176**: The main content of a shell page (Show, Editor, Reflow, Theme Library, Settings) plays its entrance only the first time the page opens after launch; every later open shows the content in place. Each region enters from the edge it sits against (left pane from the left, right pane from the right, main content and bottom drawer up), all regions at once, after the region content is ready (at most 1.5 s). The content entrance never replaces the tab-switch slide, whose direction follows the tab order; the launch page has no navigation transition.
  Participants: `IFirstOpenGate`, `FirstOpenGate`, `FirstOpenKeys`, `ContentEntrance`, `EntranceRegion`, `ShowPage`, `EditorShellHost`, `EditorWorkspacePage`, `ThemeEditorPage`, `ReflowPage`, `SettingsPage`, `ShellNavigationCoordinator`, `App.xaml` (implicit list styles).
  Enforced by: tests `FirstOpenGateTests` (one claim per key per session, keys independent, ordinal keys, concurrent claims, a new session starts empty); `EntranceStructureTests` (no `EntranceThemeTransition` or `EntranceNavigationTransitionInfo` in host source outside `ContentEntrance.cs`, every shell page starts its entrance with its own key, the implicit `ListView` and `GridView` styles in `App.xaml` keep only `ReorderThemeTransition`); the animation itself is checked in the packaged app by the `Entrance.Play`/`Entrance.Skip` trace lines.
- **I177**: Slide deck images stay bound when Show leaves the frame. A deck item keeps its image across page navigation, and every card that shows the same slide at the same raster size shares one display bitmap from the pixel cache. A return to Show re-renders only slides whose `UpdatedAt` changed, or every open slide after a theme change; an unchanged presentation draws no slide and uploads no bitmap. The first Show load renders the deck in `ShowDeckThumbnailService.WarmLanes` lanes at Low priority (I179); draws stay on the UI thread because the Win2D scene caches are not thread-safe, a newer warm queue for other cards stops the older one, and a second page-ready call for the same cards leaves the running queue alone.
- **I179**: The slide deck image cache has a memory limit, and the deck warm yields to takes and input. Each cache key keeps one display source and no pixel buffer, and is charged width x height x 4 bytes. Keys of the deck shown now and of the live presentation are pinned; the other keys stay within `DeckThumbnailResidency.DefaultUnpinnedBudgetBytes` (256 MB), least recently used out first. An evicted image stays on any card that still binds it. Each bitmap reports its native bytes to the garbage collector, so dropped images are freed. The deck warm runs at `DispatcherQueuePriority.Low` and gives the UI thread back after each image, so a take and input run before the next image. A card's cache key reads the audience raster target from a cache that clears on `IOutputTopologyService.Changed`, so a refresh does not enumerate the monitors once per card. Deck cards are built only for the viewport: every card list in the deck presenter is an `ItemsRepeater` (lyric groups nest one per group), slide cards use `x:Bind`, and each single-deck view surface loads the first time it is shown and is then kept (`x:Load`, never unloaded).
  Participants: `DeckThumbnailResidency`, `ISlideDeckThumbnailCache`, `SlideDeckThumbnailCache`, `DeckThumbnailPixelSnapshot`, `ShowDeckThumbnailService` (`PinShownImages`, `StartWarm`), `DeckThumbnailRasterMetrics.TryResolveAudienceRasterTarget`, `SlideCardItem`, `ILiveSessionQueryService`.
  Enforced by: tests `DeckThumbnailResidencyTests` (budget, least recently used order, pinned keys never evicted, unpin evicts, an oversize image kept alone, replace cost, prefix removal); `DeckThumbnailCacheStructureTests` (no `byte[]` in the cache, the warm pins shown and live keys and uses no Normal or High priority, bitmap memory pressure added and removed, no `GridView`, `ListView`, or `ElementName` in the deck presenter, six load-once single-deck surfaces, no `{Binding}` in `SlideCardControl`); in the packaged app, by the `DeckThumb.Pin count= live= residentMB=` and `DeckThumb.Evict` trace lines.
  Participants: `IShowDeckThumbnailService`, `ShowDeckThumbnailService`, `ISlideDeckThumbnailCache`, `SlideDeckThumbnailCache`, `SlideCardItem`, `SlideDeckThumbnailSurface`, `ShowNavigationLifecycle`, `ShowViewModel.RefreshOpenPresentationOnShowReturnAsync`.
  Enforced by: the packaged app, by the `ThumbnailEngine.Raster` and `DeckThumb.Bitmap` trace counts, which stay flat across Show round trips through Editor, Reflow, Theme Library, and Settings. No unit test covers it: the cache and surfaces need a WinUI dispatcher.
- **I178**: The content frame keeps one instance of each SelectorBar page (Show, Editor, Reflow, Theme Library, Settings) for the session, so a click on a title-bar tab shows the kept page under the tab slide and builds nothing. Leaving a page stops its work (render, preview pump, thumbnail warm, autosave, content-change reloads) but keeps its view model, document, canvas image, and slide card images. A revisit reloads the document only when the active presentation is another one or its content changed (`PresentationModelUtilities.HasSameContent`); an unchanged document keeps its slide list, so no item container is rebuilt and no list item animates in. Live output does not depend on any page: the app-lifetime program render service keeps running while another page is shown. A frame that holds a kept page, or sits inside one (the shell content frame, the Show deck frame, the Settings frame), navigates with `FrameSlideTransition.FrameInfo` (a suppress) and slides the new page with `FrameSlideTransition.Play`, so it stores no transition to replay: on a return the whole page, nested frame content included, moves as one under the tab slide.
  Participants: `NavigationService`, the five shell page XAML roots (`NavigationCacheMode="Required"`), `EditorWorkspaceViewModel.Detach`/`ResumeAsync`, `ReflowViewModel.ResumeAsync`, `EditorWorkspacePage`, `ThemeEditorPage`, `ReflowPage`, `SceneCanvasView.TeardownForNavigation`, `SlideCardPageLifecycle`, `ShowNavigationLifecycle` (cached revisit path).
  Enforced by: tests `PageRetentionStructureTests` (every shell page root is cached; leaving keeps the canvas image and compositor; slide cards are not released on leave); in the packaged app, by the `Frame.Navigated ... instance=` trace line (one instance per page type per session) and `PageReady: page=… revisit=True`.

(I124 is unused: the support-is-workspace-global rule belongs to the content area.)
