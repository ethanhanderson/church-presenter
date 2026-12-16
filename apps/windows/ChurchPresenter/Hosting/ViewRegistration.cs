using ChurchPresenter.Features.Editor.Shells;

using Microsoft.Extensions.DependencyInjection;

namespace ChurchPresenter.Hosting;

internal static class ViewRegistration
{
    internal static IServiceCollection AddAppViewModels(this IServiceCollection services)
    {
        services.AddSingleton<OutputViewModel>();
        services.AddSingleton<AudienceOutputViewModel>();
        services.AddSingleton<StageOutputViewModel>();
        services.AddSingleton<AppNavigationViewModel>();
        services.AddSingleton<OperatorAlertBoard>();
        services.AddSingleton<ShowViewModel>();
        // ActivatorUtilities builds each editor outside the container, so the root container does not keep every disposed editor until exit.
        services.AddSingleton<Func<MacroLibraryViewModel>>(provider => () => ActivatorUtilities.CreateInstance<MacroLibraryViewModel>(provider));
        // The Macros panel (C825) is built the same way; ShowViewModel creates one on first use and keeps it.
        services.AddSingleton<Func<MacrosPanelViewModel>>(provider => () => ActivatorUtilities.CreateInstance<MacrosPanelViewModel>(provider));
        services.AddSingleton<SidebarNotifier>();
        services.AddSingleton<SidebarCommandRunner>();
        services.AddSingleton<SidebarDragSession>();
        services.AddSingleton<SourceOutlineViewModel>();
        services.AddSingleton<SourceItemsViewModel>();
        services.AddSingleton<ShowSidebarViewModel>();
        services.AddTransient<EditorWorkspaceViewModel>();
        services.AddSingleton<PresentationShellPlugin>();
        services.AddSingleton<ThemeShellPlugin>();
        services.AddSingleton<IEditorShellCatalog, EditorShellCatalog>();
        services.AddTransient<ReflowViewModel>();
        services.AddTransient<ThemesViewModel>();
        services.AddTransient<AudioSettingsViewModel>();
        services.AddTransient<VideoInputsSettingsViewModel>();
        services.AddTransient<LooksEditorViewModel>();
        services.AddTransient<LayersSettingsViewModel>();
        services.AddTransient<ControlSettingsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddTransient<ScreensConfigurationViewModel>();

        return services;
    }

    internal static IServiceCollection AddAppPages(this IServiceCollection services)
    {
        foreach (Type pageType in ShellNavigation.Route.ActivePageTypes)
            services.AddTransient(pageType);

        return services;
    }
}
