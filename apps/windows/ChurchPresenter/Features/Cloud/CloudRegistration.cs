using ChurchPresenter.Cloud;
using ChurchPresenter.Cloud.Remote;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Features.Cloud;

/// <summary>Registers the cloud workspace services. Called from <c>AppServices.Build</c>.</summary>
/// <remarks>
/// Ensures: every cloud service is a singleton; <see cref="ICloudAuthClient"/> without a key is the workspaces account, and the
/// Sunday Manager account is the <c>SundayManagerAuth</c> wrapper; the stack is built lazily, so no network call runs while the container builds.
/// </remarks>
internal static class CloudRegistration
{
    internal static IServiceCollection AddCloudWorkspaces(this IServiceCollection services)
    {
        services.AddSingleton<ICloudCredentialStore, PasswordVaultCredentialStore>();
        services.AddSingleton(static sp => CloudComposition.Create(
            sp.GetRequiredService<ICloudCredentialStore>(),
            sp.GetRequiredService<IContentChangeBus>(),
            sp.GetRequiredService<IContentDirectoryService>(),
            sp.GetRequiredService<ICatalogService>(),
            sp.GetRequiredService<ILocalCollectionService>(),
            sp.GetRequiredService<IPresentationProjectService>(),
            sp.GetRequiredService<ILoggerFactory>()));

        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().WorkspacesAuth);
        services.AddSingleton(static sp => new SetLists.SundayManagerAuth(sp.GetRequiredService<CloudStack>().SundayManagerAuth));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().WorkspaceApi);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().FileApi);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().ChangeFeed);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().Bindings);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().Engine);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().WorkspaceService);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().Catalog);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().SongFactory);
        services.AddSingleton(static sp => sp.GetRequiredService<CloudStack>().SetListSource);

        services.AddSingleton<CloudLaunchService>();
        services.AddSingleton<CloudWorkspacesViewModel>();
        services.AddSingleton<Status.CloudStatusViewModel>();
        services.AddTransient<SetLists.SetListPullViewModel>();
        services.AddTransient<SetLists.SundayManagerConnectionViewModel>();
        return services;
    }
}
