using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IContentBootstrapService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeContentBootstrapService : IContentBootstrapService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public MigrationState CurrentMigrationState { get; set; }

    public Func<CancellationToken, Task>? InitializeAsyncHandler { get; set; }

    public List<CancellationToken> InitializeAsyncCalls { get; } = [];

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(InitializeAsync));
            InitializeAsyncCalls.Add(cancellationToken);
        }

        return InitializeAsyncHandler is { } handler ? handler(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            InitializeAsyncCalls.Clear();
        }
    }
}
