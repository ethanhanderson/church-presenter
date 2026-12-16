using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Services.Output;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IStageLayoutRegistryService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeStageLayoutRegistryService : IStageLayoutRegistryService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<IReadOnlyDictionary<string, StageLayout>>? GetLayoutsHandler { get; set; }

    public int GetLayoutsCallCount { get; private set; }

    public IReadOnlyDictionary<string, StageLayout> GetLayouts()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLayouts));
            GetLayoutsCallCount++;
        }

        return GetLayoutsHandler is { } handler ? handler() : new Dictionary<string, StageLayout>();
    }

    public Func<IReadOnlyDictionary<string, string>>? GetDefaultLayoutIdsByScreenIdHandler { get; set; }

    public int GetDefaultLayoutIdsByScreenIdCallCount { get; private set; }

    public IReadOnlyDictionary<string, string> GetDefaultLayoutIdsByScreenId()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetDefaultLayoutIdsByScreenId));
            GetDefaultLayoutIdsByScreenIdCallCount++;
        }

        return GetDefaultLayoutIdsByScreenIdHandler is { } handler ? handler() : new Dictionary<string, string>();
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            GetLayoutsCallCount = 0;
            GetDefaultLayoutIdsByScreenIdCallCount = 0;
        }
    }
}
