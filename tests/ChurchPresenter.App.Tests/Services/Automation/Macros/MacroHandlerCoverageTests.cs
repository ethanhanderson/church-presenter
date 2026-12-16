using System.Runtime.CompilerServices;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Every macro action kind has exactly one handler, or is run by the engine itself (I132: no member switches over every kind).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroHandlerCoverageTests
{
    // Gap: C802. Phase 3 kind with no handler yet: capture (CaptureAction, C823). midiOut has MidiOutMacroHandler (in DI, C809).
    // Remove a type from this list when its handler is built. audioInput is not a type: it stays UnsupportedMacroAction (I164).
    private static readonly Type[] Phase3KindsWithoutHandler = [typeof(CaptureAction)];

    [TestMethod]
    public void Every_sealed_action_type_has_exactly_one_handler_or_is_engine_native()
    {
        System.Reflection.Assembly assembly = typeof(MacroAction).Assembly;
        Type[] actionTypes = assembly.GetTypes()
            .Where(type => type.IsSealed && typeof(MacroAction).IsAssignableFrom(type) && type != typeof(UnsupportedMacroAction) && !MacroEngineNativeKinds.Types.Contains(type))
            .Where(type => !Phase3KindsWithoutHandler.Contains(type))
            .ToArray();
        Type[] handlerTypes = assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, IsInterface: false } && typeof(IMacroActionHandler).IsAssignableFrom(type) && type != typeof(MacroActionHandlerRegistry))
            .ToArray();

        // ActionType must be an expression-bodied `=> typeof(X)` (a contract of IMacroActionHandlerRegistry), so an uninitialized instance is enough; handlers need DI services to construct.
        IMacroActionHandler[] handlers = handlerTypes
            .Select(type => (IMacroActionHandler)RuntimeHelpers.GetUninitializedObject(type))
            .ToArray();
        var registry = new MacroActionHandlerRegistry(handlers);

        Assert.IsNotEmpty(actionTypes);
        foreach (Type actionType in actionTypes)
            Assert.AreEqual(1, registry.All.Count(handler => handler.ActionType == actionType), $"{actionType.Name} needs exactly one handler");

        Assert.AreEqual(actionTypes.Length, registry.All.Count, "no handler for a type that is not an action kind");
        Assert.IsEmpty(registry.All.Where(handler => handler.ActionType == typeof(UnsupportedMacroAction)));
        Assert.IsNull(registry.Find(new UnsupportedMacroAction("x", "{}")));
        Assert.IsEmpty(registry.All.Where(handler => MacroEngineNativeKinds.Types.Contains(handler.ActionType)), "the engine runs these itself; no handler");
    }
}
