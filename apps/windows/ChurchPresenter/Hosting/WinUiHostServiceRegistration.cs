using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;

using ChurchPresenter.Features.Show.Sidebar;
using ChurchPresenter.Services.Output.Displays;
using ChurchPresenter.Services.SlideCard;

namespace ChurchPresenter.Hosting;

internal static class WinUiHostServiceRegistration
{
    internal static IServiceCollection AddWinUiHostServices(this IServiceCollection services)
    {
        services.AddSingleton(static _ =>
            DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("DispatcherQueue is required for WinUI host services."));
        services.AddSingleton<IMonitorService, MonitorService>();
        services.AddSingleton<IDisplayTopologyWatcher, DisplayAreaTopologyWatcher>();
        services.AddSingleton<IAudioOutputDeviceCatalog, ChurchPresenter.Adapters.Devices.WindowsAudioOutputDeviceCatalog>();
        services.AddSingleton<IVideoCaptureDeviceCatalog, ChurchPresenter.Adapters.Devices.WindowsVideoCaptureDeviceCatalog>();
        services.AddSingleton<ILocalDisplayCatalogService, LocalDisplayCatalogService>();
        services.AddSingleton<IMonitorIdentifyService, MonitorIdentifyService>();
        services.AddSingleton<IBundleAssetCacheService, BundleAssetCacheService>();
        services.AddSingleton<IMediaThumbnailCache, MediaThumbnailCache>();
        services.AddSingleton<ISlideDeckThumbnailCache, SlideDeckThumbnailCache>();
        services.AddSingleton<ISlideCardThumbnailService, SlideCardThumbnailService>();
        services.AddSingleton<IShowRenderSession, ShowRenderSession>();
        services.AddSingleton<IShowDeckThumbnailService, ShowDeckThumbnailService>();
        services.AddSingleton<ISidebarDialogService, SidebarDialogService>();
        services.AddSingleton<ISidebarPresentationHost, ChurchPresenter.Features.Show.Dialogs.SidebarPresentationHost>();
        services.AddSingleton<IMediaStartupWarmupService, MediaStartupWarmupService>();
        services.AddSingleton<IOutputWindowService, OutputWindowService>();
        services.AddSingleton<IAudienceWindowService, AudienceWindowService>();
        services.AddSingleton<IStageWindowService, StageWindowService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IShellNavigationCoordinator, ShellNavigationCoordinator>();
        services.AddSingleton<ChurchPresenter.Services.Shell.IFirstOpenGate, ChurchPresenter.Services.Shell.FirstOpenGate>();
        services.AddTransient<MainWindow>();

        return services;
    }
}
