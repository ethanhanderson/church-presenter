using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Show.Workspace;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IWorkspaceService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeWorkspaceService : IWorkspaceService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public WorkspaceDto Workspace { get; set; } = default!;

    public Func<Task>? LoadAsyncHandler { get; set; }

    public int LoadAsyncCallCount { get; private set; }

    public Task LoadAsync()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(LoadAsync));
            LoadAsyncCallCount++;
        }

        return LoadAsyncHandler is { } handler ? handler() : Task.CompletedTask;
    }

    public Func<Task>? SaveAsyncHandler { get; set; }

    public int SaveAsyncCallCount { get; private set; }

    public Task SaveAsync()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SaveAsync));
            SaveAsyncCallCount++;
        }

        return SaveAsyncHandler is { } handler ? handler() : Task.CompletedTask;
    }

    public Action<Action<WorkspaceDto>>? UpdateHandler { get; set; }

    public List<Action<WorkspaceDto>> UpdateCalls { get; } = [];

    public void Update(Action<WorkspaceDto> mutator)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Update));
            UpdateCalls.Add(mutator);
        }

        UpdateHandler?.Invoke(mutator);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            LoadAsyncCallCount = 0;
            SaveAsyncCallCount = 0;
            UpdateCalls.Clear();
        }
    }
}
