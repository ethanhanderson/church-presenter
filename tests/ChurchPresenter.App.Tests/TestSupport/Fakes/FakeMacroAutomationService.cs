using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>Records <see cref="Start"/> requests and <see cref="CancelAll"/> calls and runs nothing.</summary>
internal sealed class FakeMacroAutomationService : IMacroAutomationService
{
    public List<MacroRunRequest> Started { get; } = [];

    public int CancelAllCalls { get; private set; }

    public IReadOnlyList<MacroRunStatus> ActiveRuns => [];

    public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged { add { } remove { } }

    public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default)
    {
        Started.Add(request);
        return new MacroRunHandle(
            Guid.NewGuid(),
            "c",
            Task.FromResult(new MacroRunResult(Guid.NewGuid(), request.MacroId, "c", MacroRunOutcome.Completed, [])));
    }

    public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) =>
        Start(request, cancellationToken).Completion;

    public bool Cancel(Guid runId) => false;

    public int CancelAll(string? macroId = null)
    {
        CancelAllCalls++;
        return 0;
    }
}
