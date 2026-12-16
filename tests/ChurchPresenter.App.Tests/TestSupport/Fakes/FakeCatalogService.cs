using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="ICatalogService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeCatalogService : ICatalogService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public CatalogDto Catalog { get; set; } = default!;

    public Func<ContentMaintenanceTrigger, Task>? LoadAsyncHandler { get; set; }

    public List<ContentMaintenanceTrigger> LoadAsyncCalls { get; } = [];

    public Task LoadAsync(ContentMaintenanceTrigger trigger = (ChurchPresenter.Models.Content.ContentMaintenanceTrigger)0)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(LoadAsync));
            LoadAsyncCalls.Add(trigger);
        }

        return LoadAsyncHandler is { } handler ? handler(trigger) : Task.CompletedTask;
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

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            LoadAsyncCalls.Clear();
            SaveAsyncCallCount = 0;
        }
    }
}
