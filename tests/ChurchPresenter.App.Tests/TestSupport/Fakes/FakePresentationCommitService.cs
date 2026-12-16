using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IPresentationCommitService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakePresentationCommitService : IPresentationCommitService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<PresentationProject, string, string?, CancellationToken, Task<PresentationCommitResult>>? CommitAsyncHandler { get; set; }

    public List<(PresentationProject Project, string PresentationPath, string? SelectedSlideId, CancellationToken CancellationToken)> CommitAsyncCalls { get; } = [];

    public Task<PresentationCommitResult> CommitAsync(PresentationProject project, string presentationPath, string? selectedSlideId = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(CommitAsync));
            CommitAsyncCalls.Add((project, presentationPath, selectedSlideId, cancellationToken));
        }

        return CommitAsyncHandler is { } handler ? handler(project, presentationPath, selectedSlideId, cancellationToken) : Task.FromResult<PresentationCommitResult>(default!);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            CommitAsyncCalls.Clear();
        }
    }
}
