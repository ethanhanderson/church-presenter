using ChurchPresenter.Adapters.Control;
using ChurchPresenter.Services.Automation;

using Microsoft.Extensions.DependencyInjection;

namespace ChurchPresenter.Hosting;

/// <summary>
/// Registers the machine-local control settings, the remote API (router, commands, queries, run log, Kestrel host), and MIDI input
/// (port, resolver, input service) (I170, I171; C634, C809, C819, C822). <see cref="ControlSurfaceLifetime"/> starts and stops them.
/// Ensures: one instance each, so the router, the host, and the input service read one settings store and one token.
/// </summary>
internal static class ControlServiceRegistration
{
    internal static IServiceCollection AddControlServices(this IServiceCollection services)
    {
        services.AddSingleton<IControlSettingsStore, ControlSettingsStore>();

        // Remote API. The feed records ended runs from the engine; the query service reads them for /v1/macro_runs/{runId}.
        services.AddSingleton<IRemoteMacroRunLog, RemoteMacroRunLog>();
        services.AddSingleton<RemoteMacroRunLogFeed>();
        services.AddSingleton<IRemoteQueryService, RemoteQueryService>();
        services.AddSingleton<IRemoteCommandService, RemoteCommandService>();
        services.AddSingleton<IRemoteApiRouter, RemoteApiRouter>();
        // One instance serves both, so exit can dispose the listener that start opened.
        services.AddSingleton<RemoteApiHostService>();
        services.AddSingleton<IApiHostService>(provider => provider.GetRequiredService<RemoteApiHostService>());
        services.AddSingleton<IRemoteApiStatus>(provider => provider.GetRequiredService<RemoteApiHostService>());

        // MIDI. The port picks its backend once, on the thread pool, when it is first built (C819).
        services.AddSingleton<WindowsMidiPortService>();
        services.AddSingleton<IMidiPortService>(provider => provider.GetRequiredService<WindowsMidiPortService>());
        services.AddSingleton<IControlInputResolver, ControlInputResolver>();
        services.AddSingleton<IControlInputService, ControlInputService>();

        services.AddSingleton<ControlSurfaceLifetime>();
        return services;
    }
}
