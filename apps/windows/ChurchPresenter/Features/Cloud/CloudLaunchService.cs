using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.Sync;
using ChurchPresenter.Cloud.Workspaces;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Features.Cloud;

/// <summary>Restores the cloud sessions and starts sync for a bound content root after launch.</summary>
/// <remarks>
/// Requires: called after the content root is ready, off the startup path (never awaited before the first window).
/// Ensures: no exception escapes; a failure is logged and the app keeps running on local files (I138); only the content root's own
/// binding starts the engine; <see cref="StopAsync"/> stops the engine and waits a short time for it.
/// </remarks>
public sealed class CloudLaunchService(
    ICloudAuthClient workspacesAuth,
    SetLists.SundayManagerAuth sundayManagerAuth,
    IWorkspaceSyncEngine engine,
    CloudBindingStore bindings,
    IContentDirectoryService directories,
    ILogger<CloudLaunchService> log)
{
    private static readonly TimeSpan StopWait = TimeSpan.FromSeconds(3);

    /// <summary>Restores both sessions, then starts the engine when the active root is bound.</summary>
    public async Task StartAsync()
    {
        await TryAsync(() => sundayManagerAuth.Client.RestoreSessionAsync(), "Sunday Manager session restore").ConfigureAwait(false);
        await TryAsync(() => workspacesAuth.RestoreSessionAsync(), "workspaces session restore").ConfigureAwait(false);
        await TryAsync(StartEngineIfBoundAsync, "sync start").ConfigureAwait(false);
    }

    /// <summary>Stops the engine. Waits up to three seconds.</summary>
    public async Task StopAsync()
    {
        var stop = TryAsync(engine.StopAsync, "sync stop");
        await Task.WhenAny(stop, Task.Delay(StopWait)).ConfigureAwait(false);
    }

    private async Task StartEngineIfBoundAsync()
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directories.GetDocumentsDataDirectory()));
        var binding = await bindings.GetAsync(root).ConfigureAwait(false);
        if (binding is not null)
            await engine.StartAsync(binding).ConfigureAwait(false);
    }

    private async Task TryAsync(Func<Task> step, string what)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            log.LogWarning(ex, "Cloud {Step} did not complete; continuing offline.", what);
        }
    }
}
