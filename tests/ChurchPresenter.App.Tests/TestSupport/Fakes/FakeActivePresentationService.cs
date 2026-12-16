using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Show.Browse;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IActivePresentationService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeActivePresentationService : IActivePresentationService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public PresentationProject? CurrentProject { get; set; }

    public string? CurrentPath { get; set; }

    public string? SelectedSlideId { get; set; }

    public Action<PresentationProject?, string?>? SetCurrentPresentationHandler { get; set; }

    public List<(PresentationProject? Project, string? Path)> SetCurrentPresentationCalls { get; } = [];

    public void SetCurrentPresentation(PresentationProject? project, string? path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetCurrentPresentation));
            SetCurrentPresentationCalls.Add((project, path));
        }

        SetCurrentPresentationHandler?.Invoke(project, path);
    }

    public Action<string?>? SetSelectedSlideIdHandler { get; set; }

    public List<string?> SetSelectedSlideIdCalls { get; } = [];

    public void SetSelectedSlideId(string? slideId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetSelectedSlideId));
            SetSelectedSlideIdCalls.Add(slideId);
        }

        SetSelectedSlideIdHandler?.Invoke(slideId);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            SetCurrentPresentationCalls.Clear();
            SetSelectedSlideIdCalls.Clear();
        }
    }
}
