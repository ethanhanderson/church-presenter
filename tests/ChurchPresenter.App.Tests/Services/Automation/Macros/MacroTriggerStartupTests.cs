using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Startup part of the macro trigger service (Phase 1).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroTriggerStartupTests
{
    [TestMethod]
    public async Task Only_RunOnStartup_macros_start_in_catalog_order_with_trigger_Startup()
    {
        var engine = new RecordingEngine();
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "z", Name = "Alpha", RunOnStartup = true },
            new MacroDefinition { Id = "skip", Name = "Bravo" },
            new MacroDefinition { Id = "a", Name = "Charlie", RunOnStartup = true });
        using IMacroTriggerService service = Create(new GateLibrary(catalog), engine);

        await service.StartAsync();

        CollectionAssert.AreEqual(new[] { "z", "a" }, engine.Started.Select(request => request.MacroId).ToArray());
        Assert.IsTrue(engine.Started.All(request => request.Trigger == MacroTriggerKind.Startup));
    }

    [TestMethod]
    public async Task A_second_StartAsync_does_nothing()
    {
        var engine = new RecordingEngine();
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", RunOnStartup = true });
        using IMacroTriggerService service = Create(new GateLibrary(catalog), engine);

        await service.StartAsync();
        await service.StartAsync();

        Assert.HasCount(1, engine.Started);
    }

    [TestMethod]
    public async Task A_macro_that_fails_to_start_does_not_stop_the_others()
    {
        var engine = new RecordingEngine { ThrowFor = "first" };
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "first", Name = "A", RunOnStartup = true },
            new MacroDefinition { Id = "second", Name = "B", RunOnStartup = true });
        using IMacroTriggerService service = Create(new GateLibrary(catalog), engine);

        await service.StartAsync();

        CollectionAssert.AreEqual(new[] { "first", "second" }, engine.Started.Select(request => request.MacroId).ToArray());
    }

    [TestMethod]
    public async Task A_rejected_handle_does_not_stop_the_others_and_a_faulted_completion_is_observed()
    {
        var engine = new RecordingEngine { FaultFor = "first" };
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "first", Name = "A", RunOnStartup = true },
            new MacroDefinition { Id = "second", Name = "B", RunOnStartup = true });
        using IMacroTriggerService service = Create(new GateLibrary(catalog), engine);

        await service.StartAsync();

        Assert.HasCount(2, engine.Started);
    }

    [TestMethod]
    public async Task StartAsync_awaits_LoadAsync_before_it_starts_any_macro()
    {
        var engine = new RecordingEngine();
        var tcs = new TaskCompletionSource<MacroCatalog>();
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", RunOnStartup = true });
        using IMacroTriggerService service = Create(new GateLibrary(catalog) { Pending = tcs.Task }, engine);

        Task start = service.StartAsync();

        Assert.IsFalse(start.IsCompleted, "StartAsync waits for the load");
        Assert.IsEmpty(engine.Started, "nothing starts before the load ends");
        tcs.SetResult(catalog);
        await start;
        Assert.HasCount(1, engine.Started);
    }

    [TestMethod]
    public async Task A_cancel_before_a_Start_leaves_the_remaining_macros_unstarted()
    {
        using var cts = new CancellationTokenSource();
        var engine = new RecordingEngine { OnStart = cts.Cancel };
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "first", Name = "A", RunOnStartup = true },
            new MacroDefinition { Id = "second", Name = "B", RunOnStartup = true });
        using IMacroTriggerService service = Create(new GateLibrary(catalog), engine);

        await service.StartAsync(cts.Token);

        Assert.HasCount(1, engine.Started);
    }

    private static MacroTriggerService Create(IMacroLibraryService library, IMacroAutomationService engine) => new(
        library,
        engine,
        new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty },
        new FakeShowTimerService(),
        new MacroVariableStore(),
        TimeProvider.System);

    private sealed class RecordingEngine : IMacroAutomationService
    {
        public List<MacroRunRequest> Started { get; } = [];

        public string? ThrowFor { get; init; }

        public string? FaultFor { get; init; }

        public Action? OnStart { get; init; }

        public IReadOnlyList<MacroRunStatus> ActiveRuns => [];

        public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged { add { } remove { } }

        public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default)
        {
            Started.Add(request);
            OnStart?.Invoke();
            if (request.MacroId == ThrowFor)
                throw new InvalidOperationException("start failed");

            Task<MacroRunResult> completion = request.MacroId == FaultFor
                ? Task.FromException<MacroRunResult>(new InvalidOperationException("run faulted"))
                : Task.FromResult(new MacroRunResult(Guid.NewGuid(), request.MacroId, "c", MacroRunOutcome.Completed, []));
            return new MacroRunHandle(Guid.NewGuid(), "c", completion);
        }

        public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) => Start(request, cancellationToken).Completion;

        public bool Cancel(Guid runId) => false;

        public int CancelAll(string? macroId = null) => 0;
    }

    private sealed class GateLibrary(MacroCatalog catalog) : IMacroLibraryService
    {
        public Task<MacroCatalog>? Pending { get; init; }

        public MacroCatalog Current => catalog;

        public event EventHandler<MacroCatalog>? Changed { add { } remove { } }

        public Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default) => Pending ?? Task.FromResult(catalog);

        public Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
