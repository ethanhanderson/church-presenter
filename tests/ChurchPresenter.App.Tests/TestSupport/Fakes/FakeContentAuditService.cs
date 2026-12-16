using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IContentAuditService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeContentAuditService : IContentAuditService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public ContentAuditResult? LastAuditResult { get; set; }

    public Func<CancellationToken, Task<ContentAuditResult>>? RunAuditAsyncHandler { get; set; }

    public List<CancellationToken> RunAuditAsyncCalls { get; } = [];

    public Task<ContentAuditResult> RunAuditAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RunAuditAsync));
            RunAuditAsyncCalls.Add(cancellationToken);
        }

        return RunAuditAsyncHandler is { } handler ? handler(cancellationToken) : Task.FromResult<ContentAuditResult>(default!);
    }

    public Func<CancellationToken, Task<ContentAuditResult?>>? LoadLastAuditResultAsyncHandler { get; set; }

    public List<CancellationToken> LoadLastAuditResultAsyncCalls { get; } = [];

    public Task<ContentAuditResult?> LoadLastAuditResultAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(LoadLastAuditResultAsync));
            LoadLastAuditResultAsyncCalls.Add(cancellationToken);
        }

        return LoadLastAuditResultAsyncHandler is { } handler ? handler(cancellationToken) : Task.FromResult<ContentAuditResult?>(null);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            RunAuditAsyncCalls.Clear();
            LoadLastAuditResultAsyncCalls.Clear();
        }
    }
}
