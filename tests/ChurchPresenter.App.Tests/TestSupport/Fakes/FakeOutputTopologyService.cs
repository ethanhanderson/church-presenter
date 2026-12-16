using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Output;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IOutputTopologyService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeOutputTopologyService : IOutputTopologyService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public event EventHandler? Changed;

    /// <summary>Raises <see cref="Changed"/> for a test.</summary>
    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public IReadOnlyList<OutputFeedDefinition> AudienceScreens { get; set; } = [];

    public Func<OutputTopologySnapshot>? GetSnapshotHandler { get; set; }

    public int GetSnapshotCallCount { get; private set; }

    public OutputTopologySnapshot GetSnapshot()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetSnapshot));
            GetSnapshotCallCount++;
        }

        return GetSnapshotHandler is { } handler ? handler() : default!;
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            GetSnapshotCallCount = 0;
        }
    }
}
