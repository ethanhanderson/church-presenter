using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="ISlideActionExecutionService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeSlideActionExecutionService : ISlideActionExecutionService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Action<PresentationSlide?>? ExecuteForSlideHandler { get; set; }

    public List<PresentationSlide?> ExecuteForSlideCalls { get; } = [];

    public void ExecuteForSlide(PresentationSlide? slide)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ExecuteForSlide));
            ExecuteForSlideCalls.Add(slide);
        }

        ExecuteForSlideHandler?.Invoke(slide);
    }

    public Func<PresentationSlide?, LiveCommandSource, string?, IReadOnlyList<MacroRunHandle>>? ExecuteForSlideWithSourceHandler { get; set; }

    public IReadOnlyList<MacroRunHandle> ExecuteForSlide(PresentationSlide? slide, LiveCommandSource source, string? correlationId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ExecuteForSlide));
            ExecuteForSlideCalls.Add(slide);
        }

        // The take port calls this overload; the old handler still sees the call, so tests written against either overload observe it.
        ExecuteForSlideHandler?.Invoke(slide);
        return ExecuteForSlideWithSourceHandler is { } handler ? handler(slide, source, correlationId) : [];
    }

    public Func<PresentationSlide?, IReadOnlyList<LiveCommand>>? ExpandCommandsForSlideHandler { get; set; }

    public List<PresentationSlide?> ExpandCommandsForSlideCalls { get; } = [];

    public IReadOnlyList<LiveCommand> ExpandCommandsForSlide(PresentationSlide? slide)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ExpandCommandsForSlide));
            ExpandCommandsForSlideCalls.Add(slide);
        }

        return ExpandCommandsForSlideHandler is { } handler ? handler(slide) : [];
    }

    public Action<PresentationSlide?>? ExecuteMacroActionsForSlideHandler { get; set; }

    public List<PresentationSlide?> ExecuteMacroActionsForSlideCalls { get; } = [];

    public void ExecuteMacroActionsForSlide(PresentationSlide? slide)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ExecuteMacroActionsForSlide));
            ExecuteMacroActionsForSlideCalls.Add(slide);
        }

        ExecuteMacroActionsForSlideHandler?.Invoke(slide);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            ExecuteForSlideCalls.Clear();
            ExpandCommandsForSlideCalls.Clear();
            ExecuteMacroActionsForSlideCalls.Clear();
        }
    }
}
