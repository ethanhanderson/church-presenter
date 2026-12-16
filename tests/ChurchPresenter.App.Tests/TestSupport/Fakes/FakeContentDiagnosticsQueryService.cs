using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IContentDiagnosticsQueryService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeContentDiagnosticsQueryService : IContentDiagnosticsQueryService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<CancellationToken, Task<ContentDiagnosticsSnapshot>>? GetSnapshotAsyncHandler { get; set; }

    public List<CancellationToken> GetSnapshotAsyncCalls { get; } = [];

    public Task<ContentDiagnosticsSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetSnapshotAsync));
            GetSnapshotAsyncCalls.Add(cancellationToken);
        }

        return GetSnapshotAsyncHandler is { } handler ? handler(cancellationToken) : Task.FromResult<ContentDiagnosticsSnapshot>(default!);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            GetSnapshotAsyncCalls.Clear();
        }
    }
}
