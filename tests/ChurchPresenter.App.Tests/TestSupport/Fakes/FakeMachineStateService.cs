using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Settings;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IMachineStateService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeMachineStateService : IMachineStateService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public OutputBinding OutputBinding { get; set; } = default!;

    public RecentFilesState RecentFiles { get; set; } = default!;

    public UpdatesState Updates { get; set; } = default!;

    public DeviceBindingsState DeviceBindings { get; set; } = default!;

    public CredentialsState Credentials { get; set; } = default!;

    public CacheState Caches { get; set; } = default!;

    public DiagnosticsState Diagnostics { get; set; } = default!;

    public SettingsHealthSnapshot? SettingsHealth { get; set; }

    public Func<CancellationToken, Task>? LoadAsyncHandler { get; set; }

    public List<CancellationToken> LoadAsyncCalls { get; } = [];

    public Task LoadAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(LoadAsync));
            LoadAsyncCalls.Add(cancellationToken);
        }

        return LoadAsyncHandler is { } handler ? handler(cancellationToken) : Task.CompletedTask;
    }

    public Func<CancellationToken, Task>? SaveAsyncHandler { get; set; }

    public List<CancellationToken> SaveAsyncCalls { get; } = [];

    public Task SaveAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SaveAsync));
            SaveAsyncCalls.Add(cancellationToken);
        }

        return SaveAsyncHandler is { } handler ? handler(cancellationToken) : Task.CompletedTask;
    }

    public Action<Action<OutputBinding>>? UpdateOutputBindingHandler { get; set; }

    public List<Action<OutputBinding>> UpdateOutputBindingCalls { get; } = [];

    public void UpdateOutputBinding(Action<OutputBinding> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateOutputBinding));
            UpdateOutputBindingCalls.Add(mutator);
        }

        UpdateOutputBindingHandler?.Invoke(mutator);
    }

    public Action<Action<RecentFilesState>>? UpdateRecentFilesHandler { get; set; }

    public List<Action<RecentFilesState>> UpdateRecentFilesCalls { get; } = [];

    public void UpdateRecentFiles(Action<RecentFilesState> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateRecentFiles));
            UpdateRecentFilesCalls.Add(mutator);
        }

        UpdateRecentFilesHandler?.Invoke(mutator);
    }

    public Action<Action<UpdatesState>>? UpdateUpdatesHandler { get; set; }

    public List<Action<UpdatesState>> UpdateUpdatesCalls { get; } = [];

    public void UpdateUpdates(Action<UpdatesState> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateUpdates));
            UpdateUpdatesCalls.Add(mutator);
        }

        UpdateUpdatesHandler?.Invoke(mutator);
    }

    public Action<Action<DeviceBindingsState>>? UpdateDeviceBindingsHandler { get; set; }

    public List<Action<DeviceBindingsState>> UpdateDeviceBindingsCalls { get; } = [];

    public void UpdateDeviceBindings(Action<DeviceBindingsState> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateDeviceBindings));
            UpdateDeviceBindingsCalls.Add(mutator);
        }

        UpdateDeviceBindingsHandler?.Invoke(mutator);
    }

    public Action<Action<CredentialsState>>? UpdateCredentialsHandler { get; set; }

    public List<Action<CredentialsState>> UpdateCredentialsCalls { get; } = [];

    public void UpdateCredentials(Action<CredentialsState> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateCredentials));
            UpdateCredentialsCalls.Add(mutator);
        }

        UpdateCredentialsHandler?.Invoke(mutator);
    }

    public Action<Action<CacheState>>? UpdateCachesHandler { get; set; }

    public List<Action<CacheState>> UpdateCachesCalls { get; } = [];

    public void UpdateCaches(Action<CacheState> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateCaches));
            UpdateCachesCalls.Add(mutator);
        }

        UpdateCachesHandler?.Invoke(mutator);
    }

    public Action<Action<DiagnosticsState>>? UpdateDiagnosticsHandler { get; set; }

    public List<Action<DiagnosticsState>> UpdateDiagnosticsCalls { get; } = [];

    public void UpdateDiagnostics(Action<DiagnosticsState> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateDiagnostics));
            UpdateDiagnosticsCalls.Add(mutator);
        }

        UpdateDiagnosticsHandler?.Invoke(mutator);
    }

    public Func<SettingsHealthSnapshot, CancellationToken, Task>? SaveHealthSnapshotAsyncHandler { get; set; }

    public List<(SettingsHealthSnapshot Snapshot, CancellationToken CancellationToken)> SaveHealthSnapshotAsyncCalls { get; } = [];

    public Task SaveHealthSnapshotAsync(SettingsHealthSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SaveHealthSnapshotAsync));
            SaveHealthSnapshotAsyncCalls.Add((snapshot, cancellationToken));
        }

        return SaveHealthSnapshotAsyncHandler is { } handler ? handler(snapshot, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            LoadAsyncCalls.Clear();
            SaveAsyncCalls.Clear();
            UpdateOutputBindingCalls.Clear();
            UpdateRecentFilesCalls.Clear();
            UpdateUpdatesCalls.Clear();
            UpdateDeviceBindingsCalls.Clear();
            UpdateCredentialsCalls.Clear();
            UpdateCachesCalls.Clear();
            UpdateDiagnosticsCalls.Clear();
            SaveHealthSnapshotAsyncCalls.Clear();
        }
    }
}
