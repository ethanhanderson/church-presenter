using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

using ChurchPresenter.Backend.Output;
using ChurchPresenter.Services.Output.Screens;

namespace ChurchPresenter.Services.Output;

/// <summary>
/// Materializes dedicated fullscreen output windows for audience and stage roles, keeping hidden windows warm
/// so toggling does not pay repeated creation costs.
/// Ensures: while a role is enabled there is one window per (screen, slot) of that role whose assigned display is connected,
/// keyed <c>{screenId}:{slot}</c>, placed on that slot's monitor, showing <see cref="ScreenViewportCalculator.Compute"/> through
/// <c>AudienceOutputWindow.ApplyViewport</c> (I151); a screen without a connected display opens nothing (I148).
/// The service reconciles on <see cref="IOutputTopologyService.Changed"/> and never polls; it never changes a screen id, a Look, or a live slot (I18).
/// </summary>
public sealed class OutputWindowService : IOutputWindowService, IDisposable
{
    private readonly ILogger<OutputWindowService> _logger;
    private readonly IOutputTopologyService _topology;
    private readonly IScreenConfigurationService _screens;
    private readonly IServiceProvider _services;
    private readonly RoleState _audience = new(OutputScreenKind.Audience);
    private readonly RoleState _stage = new(OutputScreenKind.Stage);
    private bool _disposed;

    public OutputWindowService(
        ILogger<OutputWindowService> logger,
        IOutputTopologyService topology,
        IScreenConfigurationService screens,
        IServiceProvider services)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _topology = topology ?? throw new ArgumentNullException(nameof(topology));
        _screens = screens ?? throw new ArgumentNullException(nameof(screens));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _topology.Changed += OnTopologyChanged;
    }

    /// <inheritdoc />
    public void OpenAudience() => _ = OpenAudienceAsync();

    /// <inheritdoc />
    public Task OpenAudienceAsync(CancellationToken cancellationToken = default) => EnableAsync(_audience, cancellationToken);

    /// <inheritdoc />
    public void CloseAll() => Disable(_audience);

    /// <inheritdoc />
    public void OpenStage() => _ = OpenStageAsync();

    /// <inheritdoc />
    public Task OpenStageAsync(CancellationToken cancellationToken = default) => EnableAsync(_stage, cancellationToken);

    /// <inheritdoc />
    public void CloseStage() => Disable(_stage);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _topology.Changed -= OnTopologyChanged;
        DestroyWindows(_audience, _audience.Windows.Keys.ToList());
        DestroyWindows(_stage, _stage.Windows.Keys.ToList());
    }

    private Task EnableAsync(RoleState role, CancellationToken cancellationToken)
    {
        role.Enabled = true;
        return RunOnUiThreadAsync(() => ReconcileAsync(role, cancellationToken), cancellationToken);
    }

    private static void Disable(RoleState role)
    {
        role.Enabled = false;
        RunOnUiThread(() =>
        {
            foreach (string key in role.Windows.Keys.ToList())
                HideWindow(role, key);
        });
    }

    private void OnTopologyChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        if (_disposed)
            return;

        // The event may arrive on any thread; reconcile on the UI thread.
        RunOnUiThread(() => _ = ReconcileBothAsync());
    }

    private async Task ReconcileBothAsync()
    {
        try
        {
            await ReconcileAsync(_audience, CancellationToken.None).ConfigureAwait(true);
            await ReconcileAsync(_stage, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Output window reconcile after a topology change failed.");
        }
    }

    /// <summary>Brings the windows of one role in line with the current topology. UI thread only; coalesces overlapping runs.</summary>
    private async Task ReconcileAsync(RoleState role, CancellationToken cancellationToken)
    {
        if (_disposed || !role.Enabled)
            return;

        if (role.Reconciling)
        {
            role.Pending = true;
            return;
        }

        role.Reconciling = true;
        try
        {
            do
            {
                role.Pending = false;
                cancellationToken.ThrowIfCancellationRequested();
                await ApplyDesiredAsync(role, ResolveDesired(role), cancellationToken).ConfigureAwait(true);
            }
            while (role.Pending && role.Enabled && !_disposed);
        }
        finally
        {
            role.Reconciling = false;
        }

        if (App.MainWindow is global::ChurchPresenter.MainWindow mainWindow)
            mainWindow.RestoreForegroundFocus();
    }

    private async Task ApplyDesiredAsync(RoleState role, IReadOnlyList<DesiredWindow> desired, CancellationToken cancellationToken)
    {
        HashSet<string> assigned = desired.Select(static item => item.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        DestroyWindows(role, role.Windows.Keys.Where(key => !assigned.Contains(key)).ToList());

        foreach (DesiredWindow item in desired)
        {
            if (item.Monitor is null)
            {
                HideWindow(role, item.Key);
                continue;
            }

            AudienceOutputWindow window = GetOrCreateWindow(role, item.Key);
            window.ConfigureHostTarget(item.ScreenId, item.EndpointId);
            window.ApplyViewport(item.Viewport);
            await window.ShowOnMonitorAsync(item.Monitor, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>Lists every assigned (screen, slot) of the role; a null monitor means its display is not connected.</summary>
    private List<DesiredWindow> ResolveDesired(RoleState role)
    {
        OutputTopologySnapshot snapshot = _topology.GetSnapshot();
        var desired = new List<DesiredWindow>();
        foreach (ConfiguredScreen configured in _screens.Screens.Where(screen => screen.Kind == role.Kind))
        {
            if (snapshot.Screens.TryGetValue(configured.Id, out OutputScreen? screen))
                desired.AddRange(ResolveScreenWindows(snapshot, configured, screen));
        }

        return desired;
    }

    private IEnumerable<DesiredWindow> ResolveScreenWindows(
        OutputTopologySnapshot snapshot,
        ConfiguredScreen configured,
        OutputScreen screen)
    {
        IReadOnlyList<LocalDisplayOutputTarget> targets = snapshot.GetLocalDisplayTargets(configured.Id);
        foreach (ScreenSlotAssignment slot in configured.Slots.Where(static slot => slot.DisplayKey is not null))
        {
            string endpointId = $"local-display:{slot.DisplayKey}";
            LocalDisplayOutputTarget? target = targets.FirstOrDefault(candidate =>
                string.Equals(candidate.EndpointId, endpointId, StringComparison.OrdinalIgnoreCase));
            yield return new DesiredWindow(
                $"{configured.Id}:{slot.Slot}",
                configured.Id,
                endpointId,
                target is { IsConnected: true } ? target.Monitor : null,
                ComputeViewport(screen, slot.Slot));
        }
    }

    private ScreenViewport ComputeViewport(OutputScreen screen, int slot)
    {
        try
        {
            return ScreenViewportCalculator.Compute(screen, slot);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            _logger.LogDebug(ex, "Slot {Slot} is outside screen {ScreenId}; showing the full surface.", slot, screen.Id);
            return ScreenViewport.Full;
        }
    }

    private AudienceOutputWindow GetOrCreateWindow(RoleState role, string key)
    {
        if (role.Windows.TryGetValue(key, out AudienceOutputWindow? existing))
            return existing;

        UIElement page = role.Kind == OutputScreenKind.Stage
            ? _services.GetRequiredService<StageOutputPage>()
            : _services.GetRequiredService<OutputPage>();
        var window = new AudienceOutputWindow(page);
        window.Closed += (_, _) => role.Windows.Remove(key);
        role.Windows[key] = window;
        return window;
    }

    private static void HideWindow(RoleState role, string key)
    {
        if (!role.Windows.TryGetValue(key, out AudienceOutputWindow? window))
            return;

        try { window.Hide(); }
        catch (Exception)
        {
            // A window that is already closing has nothing left to hide.
        }
    }

    private void DestroyWindows(RoleState role, IReadOnlyList<string> keys)
    {
        foreach (string key in keys)
        {
            if (!role.Windows.Remove(key, out AudienceOutputWindow? window))
                continue;

            try { window.Close(); }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to close output window {WindowKey}.", key);
                window.Dispose();
            }
        }
    }

    private static void RunOnUiThread(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        DispatcherQueue? queue = App.MainWindow?.DispatcherQueue;
        if (queue == null || queue.HasThreadAccess)
        {
            action();
            return;
        }

        if (!queue.TryEnqueue(() => action()))
            action();
    }

    private static Task RunOnUiThreadAsync(Func<Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        cancellationToken.ThrowIfCancellationRequested();

        DispatcherQueue? queue = App.MainWindow?.DispatcherQueue;
        if (queue == null || queue.HasThreadAccess)
            return action();

        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.TryEnqueue(async () =>
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await action().ConfigureAwait(true);
                    completion.TrySetResult(null);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            }))
        {
            return action();
        }

        return completion.Task;
    }

    private sealed record DesiredWindow(
        string Key,
        string ScreenId,
        string EndpointId,
        MonitorInfoDto? Monitor,
        ScreenViewport Viewport);

    private sealed class RoleState(OutputScreenKind kind)
    {
        public OutputScreenKind Kind { get; } = kind;

        public Dictionary<string, AudienceOutputWindow> Windows { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool Enabled { get; set; }

        public bool Reconciling { get; set; }

        public bool Pending { get; set; }
    }
}
