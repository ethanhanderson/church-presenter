using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Workspaces;
using ChurchPresenter.Features.Cloud.SetLists;
using ChurchPresenter.Onboarding;
using ChurchPresenter.Onboarding.Apply;
using ChurchPresenter.Onboarding.State;
using ChurchPresenter.Services.Content;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ChurchPresenter.Features.Onboarding;

/// <summary>Registers the setup dialog services. Called from <c>AppServices.Build</c> after <c>AddCloudWorkspaces</c>.</summary>
/// <remarks>Ensures: no service touches disk or network while the container builds; the view model is transient, everything else a singleton.</remarks>
internal static class OnboardingRegistration
{
    internal static IServiceCollection AddOnboarding(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IOnboardingStateStore>(static sp =>
            new OnboardingStateStore(() => sp.GetRequiredService<IContentDirectoryService>().GetMachineStateDirectory()));
        services.AddSingleton(static sp => new OnboardingCloud(
            sp.GetRequiredService<ICloudAuthClient>(),
            sp.GetRequiredService<SundayManagerAuth>().Client,
            sp.GetRequiredService<ICloudWorkspaceApi>(),
            sp.GetRequiredService<ICloudWorkspaceService>(),
            sp.GetRequiredService<IWorkspaceCatalog>()));
        services.AddSingleton<OnboardingHost>();
        services.AddSingleton<IOnboardingHost>(static sp => sp.GetRequiredService<OnboardingHost>());
        services.AddSingleton<OnboardingApplier>();
        services.AddTransient<OnboardingViewModel>();
        services.AddSingleton<OnboardingLauncher>();
        return services;
    }
}
