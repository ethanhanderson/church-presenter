using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>
/// Shared arrange helpers for the macro contract tests. The engine and its collaborators have no constructor yet (C630),
/// so <see cref="CreateEngine"/> is the one place that changes when the real constructor exists.
/// </summary>
internal static class MacroTestRig
{
    public static MacroCatalog Catalog(params MacroDefinition[] macros) =>
        new(new Dictionary<string, MacroDefinition>(macros.ToDictionary(macro => macro.Id), StringComparer.OrdinalIgnoreCase), [], 1);

    /// <summary>A dispatcher double that records every <c>ExecuteMacroAsync</c> batch and accepts it.</summary>
    public static LooseFakeCueDispatcher AcceptingDispatcher() => new()
    {
        ExecuteMacroAsyncHandler = (macro, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = true, CommandId = Guid.NewGuid() }),
    };

    /// <summary>The engine under test, wired to a catalog, the given handlers, and the dispatcher.</summary>
    public static IMacroAutomationService CreateEngine(MacroCatalog catalog, IEnumerable<IMacroActionHandler> handlers, LooseFakeCueDispatcher dispatcher)
    {
        var registry = new MacroActionHandlerRegistry(handlers);
        return new MacroAutomationService(new FakeMacroLibrary(catalog), new MacroValidator(registry, new FakeMacroReferenceCatalog()), registry, dispatcher, TimeProvider.System, new FakeDeferredEffects());
    }

    /// <summary>The engine under test over any library and deferred-effects double.</summary>
    public static IMacroAutomationService CreateEngine(IMacroLibraryService library, IEnumerable<IMacroActionHandler> handlers, LooseFakeCueDispatcher dispatcher, IMacroDeferredEffects effects)
    {
        var registry = new MacroActionHandlerRegistry(handlers);
        return new MacroAutomationService(library, new MacroValidator(registry, new FakeMacroReferenceCatalog()), registry, dispatcher, TimeProvider.System, effects);
    }

    /// <summary>Handlers for the kinds the engine tests use: ClearAll, ClearGroup, and ClearLayers (fails) as commands. Wait has no handler: it is engine-native (Phase 2, C802).</summary>
    public static List<IMacroActionHandler> StandardHandlers() =>
    [
        new FakeCommandHandler(typeof(ClearAllAction)),
        new FakeCommandHandler(typeof(ClearGroupAction)),
        new FakeCommandHandler(typeof(ClearLayersAction), fails: true),
    ];

    /// <summary>Polls until <paramref name="condition"/> is true or five seconds pass.</summary>
    public static async Task<bool> WaitForAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return true;

            await Task.Delay(10);
        }

        return condition();
    }
}

/// <summary>Command handler double: builds one Clear command, or fails the step.</summary>
internal sealed class FakeCommandHandler(Type actionType, bool fails = false) : IMacroCommandHandler
{
    public Type ActionType => actionType;

    public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;

    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        if (fails)
        {
            command = null;
            return new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Failed, MacroStepError.UnknownReference, "fake failure");
        }

        command = new LiveCommand
        {
            Kind = LiveCommandKind.Clear,
            Source = context.Source,
            CorrelationId = context.CorrelationId,
        };
        return new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Succeeded);
    }
}

/// <summary>In-test double of <see cref="IMacroReferenceCatalog"/>: every reference resolves.</summary>
internal sealed class FakeMacroReferenceCatalog : IMacroReferenceCatalog
{
    public bool LayerExists(string layerId) => true;

    public bool LayerEnabled(string layerId) => true;

    public ChurchPresenter.Backend.Rendering.OutputLayerKind? LayerRole(string layerId) => ChurchPresenter.Backend.Rendering.OutputLayerKind.Slide;

    public bool ClearGroupExists(string clearGroupId) => true;

    public bool LookExists(string lookId) => true;

    public bool StageScreenExists(string screenId) => true;

    public bool StageLayoutExists(string screenId, string layoutId) => true;

    public bool TimerExists(string timerId) => true;

    public bool MessageExists(string messageId) => true;

    public bool PropExists(string propId) => true;

    public bool AudioCueExists(string audioCueId) => true;

    public bool MediaItemExists(string mediaItemId) => true;

    public bool LiveInputExists(string inputId) => true;

    public bool PlaylistExists(string playlistId) => true;

    public bool PlaylistItemExists(string playlistId, string itemId) => true;
}

/// <summary>In-test double of <see cref="IMacroLibraryService"/>: serves a fixed catalog.</summary>
internal sealed class FakeMacroLibrary(MacroCatalog catalog) : IMacroLibraryService
{
    public MacroCatalog Current => catalog;

    public event EventHandler<MacroCatalog>? Changed { add { } remove { } }

    public Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(catalog);

    public Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>Records deferred-effect calls and runs nothing. Stands in for the stub <see cref="MacroDeferredEffects"/> in rig-built engines and in Show Controls tests.</summary>
internal sealed class FakeDeferredEffects : IMacroDeferredEffects
{
    public List<string> Cancelled { get; } = [];

    public void Schedule(string key, TimeSpan delay, Func<CancellationToken, Task> effect)
    {
    }

    public bool Cancel(string key)
    {
        Cancelled.Add(key);
        return false;
    }

    public int CancelAllCalls { get; private set; }

    public int CancelAll()
    {
        CancelAllCalls++;
        return 0;
    }
}
