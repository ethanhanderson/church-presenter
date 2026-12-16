using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IShowTimerService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeShowTimerService : IShowTimerService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public string? CurrentTimerId { get; set; }

    public ShowTimerDefinition? CurrentTimer { get; set; }

    public DateTimeOffset? CurrentTimerStartedAt { get; set; }

    public Func<CancellationToken, Task<IReadOnlyList<ShowTimerDefinition>>>? GetTimersAsyncHandler { get; set; }

    public List<CancellationToken> GetTimersAsyncCalls { get; } = [];

    public Task<IReadOnlyList<ShowTimerDefinition>> GetTimersAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetTimersAsync));
            GetTimersAsyncCalls.Add(cancellationToken);
        }

        return GetTimersAsyncHandler is { } handler ? handler(cancellationToken) : Task.FromResult<IReadOnlyList<ShowTimerDefinition>>([]);
    }

    public Func<ShowTimerDefinition, CancellationToken, Task<ShowTimerDefinition>>? SaveTimerAsyncHandler { get; set; }

    public List<(ShowTimerDefinition Timer, CancellationToken CancellationToken)> SaveTimerAsyncCalls { get; } = [];

    public Task<ShowTimerDefinition> SaveTimerAsync(ShowTimerDefinition timer, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SaveTimerAsync));
            SaveTimerAsyncCalls.Add((timer, cancellationToken));
        }

        return SaveTimerAsyncHandler is { } handler ? handler(timer, cancellationToken) : Task.FromResult<ShowTimerDefinition>(default!);
    }

    public Func<string, CancellationToken, Task>? DeleteTimerAsyncHandler { get; set; }

    public List<(string TimerId, CancellationToken CancellationToken)> DeleteTimerAsyncCalls { get; } = [];

    public Task DeleteTimerAsync(string timerId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DeleteTimerAsync));
            DeleteTimerAsyncCalls.Add((timerId, cancellationToken));
        }

        return DeleteTimerAsyncHandler is { } handler ? handler(timerId, cancellationToken) : Task.CompletedTask;
    }

    public Action<string?>? ActivateTimerHandler { get; set; }

    public List<string?> ActivateTimerCalls { get; } = [];

    public void ActivateTimer(string? timerId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ActivateTimer));
            ActivateTimerCalls.Add(timerId);
        }

        ActivateTimerHandler?.Invoke(timerId);
    }

    public Action<string>? StartTimerHandler { get; set; }

    public List<string> StartTimerCalls { get; } = [];

    public void StartTimer(string timerId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(StartTimer));
            StartTimerCalls.Add(timerId);
        }

        StartTimerHandler?.Invoke(timerId);
    }

    public Action<string>? StopTimerHandler { get; set; }

    public List<string> StopTimerCalls { get; } = [];

    public void StopTimer(string timerId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(StopTimer));
            StopTimerCalls.Add(timerId);
        }

        StopTimerHandler?.Invoke(timerId);
    }

    public Action<string>? ResetTimerHandler { get; set; }

    public List<string> ResetTimerCalls { get; } = [];

    public void ResetTimer(string timerId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ResetTimer));
            ResetTimerCalls.Add(timerId);
        }

        ResetTimerHandler?.Invoke(timerId);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            GetTimersAsyncCalls.Clear();
            SaveTimerAsyncCalls.Clear();
            DeleteTimerAsyncCalls.Clear();
            ActivateTimerCalls.Clear();
            StartTimerCalls.Clear();
            StopTimerCalls.Clear();
            ResetTimerCalls.Clear();
        }
    }
}
