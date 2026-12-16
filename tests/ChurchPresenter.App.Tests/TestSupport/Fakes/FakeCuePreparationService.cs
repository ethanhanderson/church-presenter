using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Media;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="ICuePreparationService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeCuePreparationService : ICuePreparationService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    /// <summary>When true, a call to a method without a handler throws, like a strict mock.</summary>
    public bool Strict { get; init; }

    public Func<string?, string, string?, PresentationDocument?, CancellationToken, Task<PreparedSlideCue?>>? PrepareSlideCueAsyncHandler { get; set; }

    public List<(string? PresentationPath, string SlideId, string? InstanceKey, PresentationDocument? FallbackDocument, CancellationToken CancellationToken)> PrepareSlideCueAsyncCalls { get; } = [];

    public Task<PreparedSlideCue?> PrepareSlideCueAsync(string? presentationPath, string slideId, string? instanceKey = null, PresentationDocument? fallbackDocument = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PrepareSlideCueAsync));
            PrepareSlideCueAsyncCalls.Add((presentationPath, slideId, instanceKey, fallbackDocument, cancellationToken));
        }

        if (Strict && PrepareSlideCueAsyncHandler is null)
            throw new InvalidOperationException("Strict fake: PrepareSlideCueAsync has no handler.");

        return PrepareSlideCueAsyncHandler is { } handler ? handler(presentationPath, slideId, instanceKey, fallbackDocument, cancellationToken) : Task.FromResult<PreparedSlideCue?>(null);
    }

    public Func<string?, string, string?, PreparedSlideCue?>? GetPreparedSlideCueHandler { get; set; }

    public List<(string? PresentationPath, string SlideId, string? InstanceKey)> GetPreparedSlideCueCalls { get; } = [];

    public PreparedSlideCue? GetPreparedSlideCue(string? presentationPath, string slideId, string? instanceKey = null)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPreparedSlideCue));
            GetPreparedSlideCueCalls.Add((presentationPath, slideId, instanceKey));
        }

        if (Strict && GetPreparedSlideCueHandler is null)
            throw new InvalidOperationException("Strict fake: GetPreparedSlideCue has no handler.");

        return GetPreparedSlideCueHandler is { } handler ? handler(presentationPath, slideId, instanceKey) : null;
    }

    public Action<string?>? InvalidatePresentationCuesHandler { get; set; }

    public List<string?> InvalidatePresentationCuesCalls { get; } = [];

    public void InvalidatePresentationCues(string? presentationPath)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(InvalidatePresentationCues));
            InvalidatePresentationCuesCalls.Add(presentationPath);
        }

        if (Strict && InvalidatePresentationCuesHandler is null)
            throw new InvalidOperationException("Strict fake: InvalidatePresentationCues has no handler.");

        InvalidatePresentationCuesHandler?.Invoke(presentationPath);
    }

    public Func<MediaLibraryItem, PreparedMediaCue?>? PrepareMediaCueHandler { get; set; }

    public List<MediaLibraryItem> PrepareMediaCueCalls { get; } = [];

    public PreparedMediaCue? PrepareMediaCue(MediaLibraryItem item)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PrepareMediaCue));
            PrepareMediaCueCalls.Add(item);
        }

        if (Strict && PrepareMediaCueHandler is null)
            throw new InvalidOperationException("Strict fake: PrepareMediaCue has no handler.");

        return PrepareMediaCueHandler is { } handler ? handler(item) : null;
    }

    public Func<PresentationDocument, PresentationSlide, string?, CancellationToken, Task<PreparedSlideCue?>>? PreparePreviewSlideCueAsyncHandler { get; set; }

    public List<(PresentationDocument Document, PresentationSlide Slide, string? InstanceKey, CancellationToken CancellationToken)> PreparePreviewSlideCueAsyncCalls { get; } = [];

    public Task<PreparedSlideCue?> PreparePreviewSlideCueAsync(PresentationDocument document, PresentationSlide slide, string? instanceKey = null, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(PreparePreviewSlideCueAsync));
            PreparePreviewSlideCueAsyncCalls.Add((document, slide, instanceKey, cancellationToken));
        }

        if (Strict && PreparePreviewSlideCueAsyncHandler is null)
            throw new InvalidOperationException("Strict fake: PreparePreviewSlideCueAsync has no handler.");

        return PreparePreviewSlideCueAsyncHandler is { } handler ? handler(document, slide, instanceKey, cancellationToken) : Task.FromResult<PreparedSlideCue?>(null);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            PrepareSlideCueAsyncCalls.Clear();
            GetPreparedSlideCueCalls.Clear();
            InvalidatePresentationCuesCalls.Clear();
            PrepareMediaCueCalls.Clear();
            PreparePreviewSlideCueAsyncCalls.Clear();
        }
    }
}
