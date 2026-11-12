# REPO_MAP (Show sidebar capability only)

ChurchPresenter is a ProPresenter-class live presentation app. The host expresses intent. Application owns live truth.
This file covers only the Show sidebar rebuild (spec LIB-009..LIB-077). Application bodies are built and tested. Host bodies marked "stub" still throw or return empty.

## Capabilities

Application (`apps/windows/ChurchPresenter.Application`, no `Microsoft.UI`):
- `Models/Content/CatalogDto.cs` : `CatalogDto.Folders`, `PlaylistFolderDto`, `PlaylistDto.FolderId`.
- `Models/Content/StreamUrlRules.cs` : `StreamUrlRules.TryValidate`, `StripUserInfo` (stream URL scheme rule LIB-009b, credential strip REQ-003a).
- `Models/Settings/AppSettingsDto.cs` : `PresentationRefDto` (playlist item row) gains `IsCatalogOnly`, `Hidden`, `Color`, `Url`, `DurationMs`, `Actions`, `ItemKind`; `PlaylistCatalogItemKinds` gains Cue/VideoStream/AudioStream literals.
- `Models/Content/PlaylistItemKindLiterals.cs` : `PersistedKinds`, `ToLiteral`, `Parse` (enum is `Backend/Content/ContentModels.cs` `PlaylistItemKind`).
- `Models/Show/Sidebar/SidebarReadModels.cs` : `SidebarSourceKind`, `SidebarSourceRef`, `SidebarOutlineNodeKind`, `SidebarOutlineNode`, `SidebarOutlineSnapshot`, `SidebarItemRow`, `SidebarItemsSnapshot`.
- `Services/Show/Sidebar/SidebarProjection.cs` : `BuildOutline`, `BuildItems` (built). Helpers: `SidebarFolderTree` (internal, cycle-safe folder tree).
- `Services/Show/Sidebar/ISidebarCatalogCommands.cs` : `ISidebarCatalogCommands`, `SidebarCommandResult`, `SidebarCommandError` (adds `InvalidColor`, `SourceMissing`, `DispatchFailed`).
- `Services/Show/Sidebar/SidebarCatalogCommands*.cs` : implementation, partial files `.Libraries`, `.Folders`, `.Playlists`, `.Items`, `.ItemEdits`; `SidebarCatalogCommands.ChangeSource`; helpers `SidebarNaming`, `SidebarListMove` (internal).
- `Services/Show/Sidebar/IPlaylistItemActivationService.cs`, `PlaylistItemActivationService.cs` : `ActivateAsync` (built).
- `Services/Content/PlaylistPackageFolders.cs` : internal `folderPath` mapping for `.cpplaylist` (spec section 4.3). `Models/Content/ContentRootModels.cs`: `DomainIndex.Folders`, `PlaylistManifest.FolderId`.

Host (`apps/windows/ChurchPresenter`):
- `Views/Show/ShowPage.xaml(.cs)` : sidebar, splitter, deck, output as sibling columns; wires `OpenPresentation` and `CatalogRefreshed`.
- `Features/Show/Sidebar/ShowSidebarView*.cs/.xaml` : the Show `NavigationView` (`ShowNavigationView`, a `NavigationView` subclass; `Content` = deck, set by `ShowPage`). Outline = menu items (`MenuItemsSource`, header and item templates), `ShowItemsFilterBox` = AutoSuggestBox slot, `ShowOutlineAddButton` = pane header, items pane = pane footer with a `ContentSizer`. Partial files: `.Outline` (selection, invoke, menus, keys, expansion), `.OutlineDragDrop`, `.Filter`; `ViewModel` DP. Each outline item template stores its node in `Tag="{x:Bind}"`; code reads it with `ShowSidebarView.NodeOf` (not `MenuItemFromContainer`, whose index goes stale after a reorder).
- `Features/Show/Sidebar/OutlineItemDrag.cs`, `OutlineBadgeStyles.cs`, `SidebarLiveBrushes.xaml` : drag-source behavior for menu items (a manual `StartDragAsync` gesture on the whole item, no `CanDrag`, so a click still selects; a folder item starts a drag only for its own presses), InfoBadge dot styles, shared live brushes (with `LiveDot`).
- `Features/Show/Sidebar/SourceItemsView` : `ShowItemsList` (default `ListViewItem` style), `ShowItemsAddButton`, empty-state text.
- `Features/Show/Sidebar/SidebarTemplateSelectors.cs` : `OutlineMenuTemplateSelector`, `ItemRowTemplateSelector`.
- `Features/Show/Sidebar/SidebarMenuFactory.cs` : `CreateOutlineCreateMenu`, `CreateOutlineNodeMenu`, `CreateItemsCreateMenu`, `CreateRowMenu`, `Show`.
- `Features/Show/Sidebar/ISidebarDialogService.cs`, `SidebarDialogService.cs` : prompts and pickers (stub).
- `ViewModels/Show/Sidebar/ShowSidebarViewModel.cs` : `Outline`, `Items`, `ActiveSource`, `LastLibraryId`, `LastPlaylistId`, `IsPaneOpen`, `PaneLength`, `ItemsPaneHeight`, `OpenPresentation`, `RefreshFromCatalog`, `SelectSource` (stub).
- `ViewModels/Show/Sidebar/SourceOutlineViewModel.cs`, `OutlineNodeViewModel.cs` : outline host state and commands (stub).
- `ViewModels/Show/Sidebar/SourceItemsViewModel.cs`, `SourceItemRowViewModel.cs` : items host state and commands (stub).
- `ViewModels/Show/Sidebar/SidebarTarget.cs` : `SidebarTarget`, `SidebarEmptyState`.
- `Features/Show/Sources/ShowSourceNavigationModels.cs` : kept. The deck navigation uses it.

## Data flow

- `ICatalogService -> SidebarProjection : CatalogDto`
- `SidebarProjection -> ShowSidebarViewModel : SidebarOutlineSnapshot / SidebarItemsSnapshot`
- `ShowViewModel -> ShowSidebarViewModel : CatalogRefreshed (via ShowPage)`
- `SourceOutlineViewModel -> ISidebarCatalogCommands : commands`
- `SourceItemsViewModel -> ISidebarCatalogCommands : commands`
- `SourceItemsViewModel -> IPlaylistItemActivationService : itemId`
- `IPlaylistItemActivationService -> ICueDispatcher : LiveCommand`
- `SourceItemsViewModel -> ShowSidebarViewModel : SourceItemRowViewModel (presentation selected)`
- `ShowSidebarViewModel -> ShowDeckView : ShowSourceNavigationSelection (existing deck path)`
- `ISidebarCatalogCommands -> ICatalogService, IContentChangeBus : CatalogDto, ContentChangeEvent`

## Tests

- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarSchemaTests.cs` : `CatalogDto`, `PresentationRefDto`, `PlaylistItemKindLiterals`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarProjectionTests.cs` : `SidebarProjection`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarCatalogCommandsTests.cs` : library, folder, playlist, and template commands.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarItemCommandsTests.cs` : playlist item commands, URL table, move-many, I6 seeded loop.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarPersistenceTests.cs` : disk round trips, old roots, package `folderPath`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/PlaylistItemActivationServiceTests.cs` : `PlaylistItemActivationService`, I1.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarHarness.cs` : temp content root with real registries.
- `tests/ChurchPresenter.App.Tests/Structure/SidebarStructureTests.cs` : I2 and I3 verifiers.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/PresentationItemActionServiceTests.cs` : `IPresentationItemActionService`.

## Structural constraints

- `ChurchPresenter.Application` has no `Microsoft.UI` reference (I2).
- Sidebar views and view models get services by constructor injection only (I3).
- Catalog mutations go through `ISidebarCatalogCommands` (I4).
- See `INVARIANTS.md`.

## Host sidebar build (added with the host implementation)

Application, WinUI-free helpers (`Services/Show/Sidebar/Ui/`, unit tested in `SidebarUiLogicTests`):
- `SidebarListSync` : in-place keyed diff of a collection (LIB-075). `SidebarSelectionModel` : click, Ctrl, Shift, range, anchor, select all (LIB-067).
- `SidebarDropRules`, `SidebarInsertMath`, `SidebarOutlineQueries` : drop validity, captions, insertion index, folder cycle and move math (LIB-060, LIB-069).
- `SidebarRowMenuModel`, `SidebarActionCatalog`, `SidebarTargetChoices` : which commands each row kind offers, Add Action groups, Add to groups (LIB-070).
- `SidebarHeaderText` (header text, rename rule), `SidebarLiveMarker` (LIB-074), `SidebarDeleteImpact` (LIB-005 confirm text), `SidebarPathExistenceCache` (no disk I/O per row), `SidebarErrorText`.
- `Models/Settings/WorkspaceDto.cs` : sidebar width, outline height, collapsed flag, expanded folders, last source and row.

Host (`apps/windows/ChurchPresenter`):
- `ViewModels/Show/Sidebar/` : `ShowSidebarViewModel(.Persistence)`, `SourceOutlineViewModel(.Create/.Nodes/.DragDrop)`, `SourceItemsViewModel(.Create/.Edit/.Presentation/.Actions/.DragDrop)`, `SidebarNotifier`, `SidebarCommandRunner`, `SidebarDragSession`.
- `Features/Show/Sidebar/` : `ShowSidebarView`, `SourceOutlineView(.DragDrop)`, `SourceItemsView(.Keys/.DragDrop)`, `SidebarMenuFactory`, `SidebarRenameBox` (takes focus once, when loaded and visible and no menu popup is open; `IsFocusFree` tells a host whether to give focus back after a rename), `ISidebarDialogService`/`SidebarDialogService` (one dialog at a time), `ISidebarPresentationHost`.
- `Features/Show/Dialogs/SidebarPresentationHost.cs` : create, import, export, info, resize, export images. Lives outside the sidebar folders because it writes the catalog through `ILocalCollectionService` and `ICollectionPackageService`.
- `Adapters/Media/MediaSourceFactory.cs` : file or stream URL media source.
- `scripts/windows/Invoke-UISmokeTest.ps1 -Sidebar` : LIB-076 id checks, rows, filter, add menu, collapse.

## Sidebar defect round (added with the defect fixes)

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
- `Adapters/Media/Pipeline/WinUiMediaSlotAdapter.SourceFailed` (static event, also raised by `WinUiAudioRoutingAdapter`) : media open or play failure to the sidebar.
- `Features/Show/Sidebar/SourceOutlineView` : re-selects the active node in the tree after the markers apply (`MarkersApplied`, retry timer).

Tests added:
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarMissingOccurrenceTests.cs` : I7, projection `IsMissing`.
- `tests/ChurchPresenter.App.Tests/Services/Show/Sidebar/SidebarRelinkTests.cs` : `RelinkItemAsync`.
- `SidebarUiLogicTests.LIB_062_header_text_uses_the_singular_for_exactly_one`, `ShowSessionCacheTests.LIB_009_media_stream_and_structural_rows_are_never_opened_as_presentations`.
