using ChurchPresenter.Adapters.Control;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Hosting;

/// <summary>
/// Starts and stops the macro control surfaces: MIDI input and the remote API (I163, I170, I171; C634, C806, C809). The service provider
/// is never disposed, so this class disposes them in order. Requires: resolved off the UI thread (building it builds the MIDI port and
/// the Kestrel host). The remote run log feed is not here: the host starts it on the UI thread before any macro can run.
/// Ensures: no step blocks or stops the launch, and no step failure stops a later step; each failure is logged with its step name and
/// the exception type only (a message could hold request or file data).
/// </summary>
internal sealed class ControlSurfaceLifetime(
    IControlSettingsStore settings,
    IControlInputService inputs,
    RemoteApiHostService remoteApi,
    IMacroTriggerService triggers,
    IMacroTriggerStateSource triggerState,
    IMacroAutomationService macros,
    WindowsMidiPortService midiPorts,
    ILogger<ControlSurfaceLifetime> logger)
{
    private volatile bool _stopped;

    /// <summary>
    /// Starts MIDI input and the remote API side by side on the thread pool, so a slow MIDI backend selection never holds the API back.
    /// Requires: called after the trigger service starts (the macro engine is ready). Ensures: returns a task that never faults; does nothing
    /// after <see cref="Stop"/>; the remote API starts with the stored settings and follows later settings changes, and listens on nothing
    /// while the API is off (I120).
    /// </summary>
    public Task StartAsync() => Task.WhenAll(
        Task.Run(() => RunAsync("control input start", () => inputs.StartAsync(CancellationToken.None))),
        Task.Run(() => RunAsync("remote API start", StartRemoteApiAsync)));

    /// <summary>
    /// Stops in this order: MIDI input, the remote API, event triggers and their state source, every macro run and pending deferred effect
    /// (I163), and the MIDI port last. Ensures: a second call does nothing; the remote API wait is bounded
    /// (<see cref="RemoteApiHostService.DisposeTimeout"/>), so exit never hangs on a client.
    /// </summary>
    public void Stop()
    {
        if (_stopped)
            return;

        _stopped = true;
        Run("control input stop", inputs.Dispose);
        Run("remote API stop", StopRemoteApi);
        Run("event trigger stop", triggers.Dispose);
        Run("trigger state stop", triggerState.Dispose);
        Run("macro run cancel", () => macros.CancelAll());
        Run("MIDI port stop", midiPorts.Dispose);
    }

    /// <summary>Writes one line to the agent trace. The debug logger writes only under a managed debugger. Requires: no exception text.</summary>
    internal static void Trace(string detail) => ShowNavigationDiagnostics.Log("Automation", detail);

    private async Task StartRemoteApiAsync()
    {
        ControlSettings loaded = await settings.LoadAsync(CancellationToken.None).ConfigureAwait(false);
        await remoteApi.StartAsync(loaded.RemoteApi, CancellationToken.None).ConfigureAwait(false);
        logger.LogInformation("Remote API start done (enabled: {Enabled}).", loaded.RemoteApi.Enabled);
        Trace("remote API enabled=" + loaded.RemoteApi.Enabled);
    }

    // DisposeAsync bounds itself; the outer wait adds a margin. Task.Run keeps the UI thread's context out of the listener's continuations.
    private void StopRemoteApi() =>
        Task.Run(async () => await remoteApi.DisposeAsync().ConfigureAwait(false))
            .Wait(RemoteApiHostService.DisposeTimeout + TimeSpan.FromSeconds(1));

    private async Task RunAsync(string step, Func<Task> action)
    {
        if (_stopped)
            return;

        try
        {
            await action().ConfigureAwait(false);
            logger.LogInformation("Control surface step done: {Step}.", step);
            Trace(step + " done; MIDI backend=" + (midiPorts.ActiveBackend?.ToString() ?? "none yet"));
        }
        catch (Exception ex)
        {
            logger.LogWarning("Control surface step failed: {Step} ({ErrorType}). The app continues without it.", step, ex.GetType().Name);
            Trace(step + " failed (" + ex.GetType().Name + ")");
        }
    }

    private void Run(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            logger.LogWarning("Control surface step failed: {Step} ({ErrorType}).", step, ex.GetType().Name);
            Trace(step + " failed (" + ex.GetType().Name + ")");
        }
    }
}
