using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Show.Workspace;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IShowSessionCache"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeShowSessionCache : IShowSessionCache
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public IReadOnlyList<string> SessionPaths { get; set; } = [];

    public Func<IReadOnlyList<PresentationRefDto>, CancellationToken, Task>? LoadSessionAsyncHandler { get; set; }

    public List<(IReadOnlyList<PresentationRefDto> Items, CancellationToken Ct)> LoadSessionAsyncCalls { get; } = [];

    public Task LoadSessionAsync(IReadOnlyList<PresentationRefDto> items, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(LoadSessionAsync));
            LoadSessionAsyncCalls.Add((items, ct));
        }

        return LoadSessionAsyncHandler is { } handler ? handler(items, ct) : Task.CompletedTask;
    }

    public Action<IReadOnlyList<PresentationRefDto>>? SetSessionOrderHandler { get; set; }

    public List<IReadOnlyList<PresentationRefDto>> SetSessionOrderCalls { get; } = [];

    public void SetSessionOrder(IReadOnlyList<PresentationRefDto> items)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetSessionOrder));
            SetSessionOrderCalls.Add(items);
        }

        SetSessionOrderHandler?.Invoke(items);
    }

    public Action? ClearSessionHandler { get; set; }

    public int ClearSessionCallCount { get; private set; }

    public void ClearSession()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ClearSession));
            ClearSessionCallCount++;
        }

        ClearSessionHandler?.Invoke();
    }

    public Func<IReadOnlyList<string>>? PruneMissingFilesHandler { get; set; }

    public int PruneMissingFilesCallCount { get; private set; }

    public IReadOnlyList<string> PruneMissingFiles()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PruneMissingFiles));
            PruneMissingFilesCallCount++;
        }

        return PruneMissingFilesHandler is { } handler ? handler() : [];
    }

    public Func<string, PresentationDocument?>? TryGetHandler { get; set; }

    public List<string> TryGetCalls { get; } = [];

    public PresentationDocument? TryGet(string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(TryGet));
            TryGetCalls.Add(path);
        }

        return TryGetHandler is { } handler ? handler(path) : null;
    }

    public Func<string, PresentationDocument?>? GetOrLoadHandler { get; set; }

    public List<string> GetOrLoadCalls { get; } = [];

    public PresentationDocument? GetOrLoad(string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetOrLoad));
            GetOrLoadCalls.Add(path);
        }

        return GetOrLoadHandler is { } handler ? handler(path) : null;
    }

    public Action<string, PresentationDocument>? UpdateEntryHandler { get; set; }

    public List<(string Path, PresentationDocument Document)> UpdateEntryCalls { get; } = [];

    public void UpdateEntry(string path, PresentationDocument document)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateEntry));
            UpdateEntryCalls.Add((path, document));
        }

        UpdateEntryHandler?.Invoke(path, document);
    }

    public Action<string, int>? SchedulePrefetchHandler { get; set; }

    public List<(string CurrentPath, int LookAhead)> SchedulePrefetchCalls { get; } = [];

    public void SchedulePrefetch(string currentPath, int lookAhead = 2)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SchedulePrefetch));
            SchedulePrefetchCalls.Add((currentPath, lookAhead));
        }

        SchedulePrefetchHandler?.Invoke(currentPath, lookAhead);
    }

    public Action<string>? InvalidateHandler { get; set; }

    public List<string> InvalidateCalls { get; } = [];

    public void Invalidate(string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Invalidate));
            InvalidateCalls.Add(path);
        }

        InvalidateHandler?.Invoke(path);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            LoadSessionAsyncCalls.Clear();
            SetSessionOrderCalls.Clear();
            ClearSessionCallCount = 0;
            PruneMissingFilesCallCount = 0;
            TryGetCalls.Clear();
            GetOrLoadCalls.Clear();
            UpdateEntryCalls.Clear();
            SchedulePrefetchCalls.Clear();
            InvalidateCalls.Clear();
        }
    }
}
