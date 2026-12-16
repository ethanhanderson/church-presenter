using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Macro variable store contract (<see cref="IMacroVariableStore"/>).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroVariableStoreTests
{
    [TestMethod]
    public void Unknown_name_reads_as_none_and_names_are_case_insensitive()
    {
        var store = new MacroVariableStore();
        Assert.AreEqual(MacroValue.None, store.Get("missing"));

        store.Apply("Offering", MacroVariableOperation.Set, MacroValue.Of("open"));

        Assert.AreEqual("open", store.Get("OFFERING").Text);
        Assert.AreEqual(1, store.Snapshot().Count);
    }

    [TestMethod]
    public void Each_operation_follows_the_documented_rules()
    {
        var store = new MacroVariableStore();

        store.Apply("n", MacroVariableOperation.Add, MacroValue.Of(2));
        store.Apply("n", MacroVariableOperation.Add, MacroValue.Of(3.5));
        Assert.AreEqual(5.5, store.Get("n").Number);

        store.Apply("t", MacroVariableOperation.Set, MacroValue.Of("text"));
        store.Apply("t", MacroVariableOperation.Add, MacroValue.Of(4));
        Assert.AreEqual(4d, store.Get("t").Number, "Add on a non-number starts from 0.");

        store.Apply("f", MacroVariableOperation.Toggle, MacroValue.None);
        Assert.AreEqual(true, store.Get("f").Flag);
        store.Apply("f", MacroVariableOperation.Toggle, MacroValue.None);
        Assert.AreEqual(false, store.Get("f").Flag);

        store.Apply("n", MacroVariableOperation.Clear, MacroValue.Of("ignored"));
        Assert.AreEqual(MacroValue.None, store.Get("n"));
        Assert.IsFalse(store.Snapshot().ContainsKey("n"));
    }

    [TestMethod]
    public void Changed_is_raised_once_per_real_change_and_not_for_a_no_op()
    {
        var store = new MacroVariableStore();
        var raised = new List<string>();
        store.Changed += (_, name) => raised.Add(name);

        store.Apply("a", MacroVariableOperation.Set, MacroValue.Of(1));
        store.Apply("a", MacroVariableOperation.Set, MacroValue.Of(1));
        store.Apply("a", MacroVariableOperation.Add, MacroValue.Of(0));
        store.Apply("missing", MacroVariableOperation.Clear, MacroValue.None);
        store.Apply("a", MacroVariableOperation.Set, MacroValue.Of(2));
        store.Apply("a", MacroVariableOperation.Clear, MacroValue.None);

        CollectionAssert.AreEqual(new[] { "a", "a", "a" }, raised);
    }

    [TestMethod]
    public void Snapshot_is_a_copy()
    {
        var store = new MacroVariableStore();
        store.Apply("x", MacroVariableOperation.Set, MacroValue.Of(true));

        IReadOnlyDictionary<string, MacroValue> snapshot = store.Snapshot();
        store.Apply("x", MacroVariableOperation.Set, MacroValue.Of(false));
        store.Apply("y", MacroVariableOperation.Set, MacroValue.Of(1));

        Assert.AreEqual(1, snapshot.Count);
        Assert.AreEqual(true, snapshot["X"].Flag);
    }

    [TestMethod]
    public void Expand_replaces_known_tokens_and_keeps_unknown_and_escaped_ones()
    {
        var store = new MacroVariableStore();
        store.Apply("who", MacroVariableOperation.Set, MacroValue.Of("Ann"));
        store.Apply("n", MacroVariableOperation.Set, MacroValue.Of(1.5));
        store.Apply("on", MacroVariableOperation.Set, MacroValue.Of(true));
        store.Apply("nest", MacroVariableOperation.Set, MacroValue.Of("{who}"));

        Assert.AreEqual("Hi Ann 1.5 true", store.Expand("Hi {WHO} {n} {on}"));
        Assert.AreEqual("{nope} and {", store.Expand("{nope} and {"));
        Assert.AreEqual("{who} } {}", store.Expand("{{who}} }} {}"));
        Assert.AreEqual("{who}", store.Expand("{nest}"), "A value is not expanded again.");
    }

    [TestMethod]
    public void Concurrent_adds_lose_no_updates()
    {
        var store = new MacroVariableStore();
        int raised = 0;
        store.Changed += (_, _) => Interlocked.Increment(ref raised);

        Parallel.For(0, 1000, _ => store.Apply("count", MacroVariableOperation.Add, MacroValue.Of(1)));

        Assert.AreEqual(1000d, store.Get("count").Number);
        Assert.AreEqual(1000, raised);
    }
}
