using ChurchPresenter.Services.Audio;

using Microsoft.Extensions.DependencyInjection;

namespace ChurchPresenter.Hosting;

internal static class ApplicationServiceRegistration
{
    internal static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddSingleton<IContentStore, ContentStore>();
        services.AddSingleton<IContentChangeBus, ContentChangeBus>();
        services.AddSingleton<IContentWriteSuppressor, ContentWriteSuppressor>();
        services.AddSingleton<IContentRootWatcher, ContentRootWatcher>();
        services.AddSingleton<IContentDirectoryService, ContentDirectoryService>();
        services.AddSingleton<IFolderRepositorySyncService, FolderRepositorySyncService>();
        services.AddSingleton<ICpresDocumentService, CpresDocumentService>();
        services.AddSingleton<ILibraryRegistryService, LibraryRegistryService>();
        services.AddSingleton<IPlaylistRegistryService, PlaylistRegistryService>();
        services.AddSingleton<IContentMaintenanceLogService, ContentMaintenanceLogService>();
        services.AddSingleton<IMachineStateService, MachineStateService>();
        services.AddSingleton<IAudioOutputSettingsService, AudioOutputSettingsService>();
        services.AddSingleton<IAudioRoutingService, AudioRoutingService>();
        services.AddSingleton<IVideoInputSettingsService, VideoInputSettingsService>();
        services.AddSingleton<ILiveVideoInputCatalog, ConfiguredVideoInputCatalog>();
        services.AddSingleton<ISharedConfigService, SharedConfigService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IShowTransitionDefaults, ShowTransitionDefaults>();
        services.AddSingleton<IStageLayoutRegistryService, StageLayoutRegistryService>();
        services.AddSingleton<IWorkspaceService, WorkspaceService>();
        services.AddSingleton<ICatalogService, CatalogService>();
        services.AddSingleton<IPresentationProjectService, PresentationProjectService>();
        services.AddSingleton<IPresentationDocumentService, PresentationDocumentService>();
        services.AddSingleton<IPresentationCommitService, PresentationCommitService>();
        services.AddSingleton<IMediaLibraryService, MediaLibraryService>();
        services.AddSingleton<IThemeLibraryService, ThemeLibraryService>();
        services.AddSingleton<IThemeDocumentService, ThemeDocumentService>();
        services.AddSingleton<IShowSessionCache, ShowSessionCache>();
        services.AddSingleton<ICuePreparationService, CuePreparationService>();
        services.AddSingleton<IContentCacheInvalidator>(static sp => (IContentCacheInvalidator)sp.GetRequiredService<IShowSessionCache>());
        services.AddSingleton<IContentCacheInvalidator>(static sp => (IContentCacheInvalidator)sp.GetRequiredService<ICuePreparationService>());
        services.AddSingleton<ILocalCollectionService, LocalCollectionService>();
        services.AddSingleton<IContentAuditService, ContentAuditService>();
        services.AddSingleton<ISupportPackageService, SupportPackageService>();
        services.AddSingleton<IContentSupportQueryService, ContentSupportQueryService>();
        services.AddSingleton<IContentDiagnosticsQueryService, ContentDiagnosticsQueryService>();
        services.AddSingleton<IContentBootstrapService, ContentBootstrapService>();
        services.AddSingleton<IContentStartupMaintenanceService, ContentStartupMaintenanceService>();
        services.AddSingleton<IContentRootMediaMigrationService, ContentRootMediaMigrationService>();
        services.AddSingleton<IAppActivationService, AppActivationService>();
        services.AddSingleton<ICollectionPackageService, CollectionPackageService>();
        services.AddSingleton<ISettingsHealthService, SettingsHealthService>();
        services.AddSingleton<IThemeApplicationService, ThemeApplicationService>();
        services.AddSingleton<IThemeResolutionService, ThemeResolutionService>();
        services.AddSingleton<IQuickEditTextLayerService, QuickEditTextLayerService>();
        services.AddSingleton<IReflowEditService, ReflowEditService>();
        services.AddSingleton<IActivePresentationService, ActivePresentationService>();
        services.AddSingleton<IPresentationItemActionService, PresentationItemActionService>();
        services.AddSingleton<ISlideItemActionService, SlideItemActionService>();
        services.AddSingleton<ISidebarPresentationClipboardService, SidebarPresentationClipboardService>();
        services.AddSingleton<ISidebarCatalogCommands, SidebarCatalogCommands>();
        services.AddSingleton<IPlaylistItemActivationService, PlaylistItemActivationService>();
        services.AddSingleton<ISlideClipboardService, SlideClipboardService>();
        services.AddSingleton<ISlideTextStyleClipboardService, SlideTextStyleClipboardService>();
        services.AddSingleton<IEditorSessionService, EditorSessionService>();
        services.AddSingleton<IEditorMutationService, EditorMutationService>();
        services.AddSingleton<IEditorCanvasGeometryService, EditorCanvasGeometryService>();
        services.AddSingleton<IEditorCanvasViewportService, EditorCanvasViewportService>();
        services.AddSingleton<IEditorCanvasSnapService, EditorCanvasSnapService>();
        services.AddSingleton<IEditorCanvasGuideStore, EditorCanvasGuideStore>();
        services.AddSingleton<IMediaCueInspectorService, MediaCueInspectorService>();

        return services;
    }
}
