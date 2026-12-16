using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Contract tests for <see cref="MacroActionHandlerRegistry"/>: lookup by type, null answers, and constructor checks (C802).</summary>
[TestClass]
public sealed class MacroActionHandlerRegistryTests
{
    [TestMethod]
    public void Find_and_TryGet_return_the_handler_registered_for_the_action_type()
    {
        RegistryProbeHandler clearAll = new(typeof(ClearAllAction));
        RegistryProbeHandler clearGroup = new(typeof(ClearGroupAction));
        MacroActionHandlerRegistry registry = new([clearAll, clearGroup]);

        Assert.AreSame(clearGroup, registry.Find(new ClearGroupAction("g1")));
        Assert.IsTrue(registry.TryGet(typeof(ClearAllAction), out IMacroActionHandler found));
        Assert.AreSame(clearAll, found);
        Assert.AreEqual(2, registry.All.Count);
    }

    [TestMethod]
    public void Find_and_TryGet_give_null_and_false_for_unregistered_unsupported_and_foreign_types()
    {
        MacroActionHandlerRegistry registry = new([new RegistryProbeHandler(typeof(ClearAllAction))]);

        Assert.IsNull(registry.Find(new ClearGroupAction("g1")));
        Assert.IsNull(registry.Find(new UnsupportedMacroAction("futureKind", "{}")));
        Assert.IsFalse(registry.TryGet(typeof(ClearGroupAction), out IMacroActionHandler none));
        Assert.IsNull(none);
        Assert.IsFalse(registry.TryGet(typeof(UnsupportedMacroAction), out _));
        Assert.IsFalse(registry.TryGet(typeof(string), out _));
    }

    [TestMethod]
    public void Unsupported_action_type_gives_null_even_when_a_handler_names_it()
    {
        MacroActionHandlerRegistry registry = new([new RegistryProbeHandler(typeof(UnsupportedMacroAction))]);

        Assert.IsFalse(registry.TryGet(typeof(UnsupportedMacroAction), out _));
        Assert.IsNull(registry.Find(new UnsupportedMacroAction("x", "{}")));
    }

    [TestMethod]
    public void Constructor_throws_for_two_handlers_of_one_action_type()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new MacroActionHandlerRegistry([new RegistryProbeHandler(typeof(ClearAllAction)), new RegistryProbeHandler(typeof(ClearAllAction))]));
    }

    [TestMethod]
    public void Constructor_throws_for_a_handler_of_an_engine_native_type()
    {
        foreach (Type native in MacroEngineNativeKinds.Types)
            Assert.Throws<InvalidOperationException>(() => new MacroActionHandlerRegistry([new RegistryProbeHandler(native)]), native.Name);
    }

    private sealed class RegistryProbeHandler(Type actionType) : IMacroActionHandler
    {
        public Type ActionType => actionType;

        public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;
    }
}
