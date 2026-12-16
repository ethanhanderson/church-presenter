using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Models.Media;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="ICuePreparationCoordinator"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeCuePreparationCoordinator : ICuePreparationCoordinator
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<CueRequest, CancellationToken, Task<PreparedCueRecord?>>? PrepareAsyncHandler { get; set; }

    public List<(CueRequest Request, CancellationToken CancellationToken)> PrepareAsyncCalls { get; } = [];

    public Task<PreparedCueRecord?> PrepareAsync(CueRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PrepareAsync));
            PrepareAsyncCalls.Add((request, cancellationToken));
        }

        return PrepareAsyncHandler is { } handler ? handler(request, cancellationToken) : Task.FromResult<PreparedCueRecord?>(null);
    }

    public Func<PreparedSlideCue, CancellationToken, Task<PreparedCueRecord?>>? PrepareSlideAsyncHandler { get; set; }

    public List<(PreparedSlideCue Cue, CancellationToken CancellationToken)> PrepareSlideAsyncCalls { get; } = [];

    public Task<PreparedCueRecord?> PrepareSlideAsync(PreparedSlideCue cue, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PrepareSlideAsync));
            PrepareSlideAsyncCalls.Add((cue, cancellationToken));
        }

        return PrepareSlideAsyncHandler is { } handler ? handler(cue, cancellationToken) : Task.FromResult<PreparedCueRecord?>(null);
    }

    public Func<PreparedMediaCue, CancellationToken, Task<PreparedCueRecord?>>? PrepareMediaAsyncHandler { get; set; }

    public List<(PreparedMediaCue Cue, CancellationToken CancellationToken)> PrepareMediaAsyncCalls { get; } = [];

    public Task<PreparedCueRecord?> PrepareMediaAsync(PreparedMediaCue cue, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PrepareMediaAsync));
            PrepareMediaAsyncCalls.Add((cue, cancellationToken));
        }

        return PrepareMediaAsyncHandler is { } handler ? handler(cue, cancellationToken) : Task.FromResult<PreparedCueRecord?>(null);
    }

    public Func<ContentRef, IReadOnlyList<ContentRef>>? HandleInvalidationHandler { get; set; }

    public List<ContentRef> HandleInvalidationCalls { get; } = [];

    public IReadOnlyList<ContentRef> HandleInvalidation(ContentRef contentRef)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(HandleInvalidation));
            HandleInvalidationCalls.Add(contentRef);
        }

        return HandleInvalidationHandler is { } handler ? handler(contentRef) : [];
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            PrepareAsyncCalls.Clear();
            PrepareSlideAsyncCalls.Clear();
            PrepareMediaAsyncCalls.Clear();
            HandleInvalidationCalls.Clear();
        }
    }
}
