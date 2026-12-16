using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IContentRootWatcher"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeContentRootWatcher : IContentRootWatcher
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Action? StartHandler { get; set; }

    public int StartCallCount { get; private set; }

    public void Start()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Start));
            StartCallCount++;
        }

        StartHandler?.Invoke();
    }

    public Action? StopHandler { get; set; }

    public int StopCallCount { get; private set; }

    public void Stop()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Stop));
            StopCallCount++;
        }

        StopHandler?.Invoke();
    }

    public Action? DisposeHandler { get; set; }

    public int DisposeCallCount { get; private set; }

    public void Dispose()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(Dispose));
            DisposeCallCount++;
        }

        DisposeHandler?.Invoke();
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            StartCallCount = 0;
            StopCallCount = 0;
            DisposeCallCount = 0;
        }
    }
}
