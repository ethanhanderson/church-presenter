using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>The one ordering rule for collection members (MIDI and Stream Deck index maps use it).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroCatalogOrderTests
{
    [TestMethod]
    public void MembersOf_lists_ordered_members_first_then_the_rest_by_name_and_ignores_non_members()
    {
        MacroCatalog catalog = Catalog(
            [new MacroCollection { Id = "c", Name = "C", Order = ["charlie", "zzz-unknown", "delta"] }],
            Macro("alpha", "Alpha", "c"),
            Macro("bravo", "Bravo", "c"),
            Macro("charlie", "Charlie", "c"),
            Macro("delta", "Delta"),
            Macro("echo", "Echo", "c"));

        IReadOnlyList<MacroDefinition> members = MacroCatalogOrder.MembersOf(catalog, "c");

        CollectionAssert.AreEqual(new[] { "charlie", "alpha", "bravo", "echo" }, members.Select(m => m.Id).ToArray());
        CollectionAssert.AreEqual(members.Select(m => m.Id).ToArray(), MacroCatalogOrder.MembersOf(catalog, "c").Select(m => m.Id).ToArray(), "deterministic");
    }

    [TestMethod]
    public void MembersOf_null_gives_every_macro_by_name()
    {
        MacroCatalog catalog = Catalog([], Macro("z", "Zulu"), Macro("a", "Alpha"), Macro("m", "Mike", "c"));

        CollectionAssert.AreEqual(new[] { "a", "m", "z" }, MacroCatalogOrder.MembersOf(catalog, null).Select(m => m.Id).ToArray());
    }

    private static MacroDefinition Macro(string id, string name, params string[] collections) =>
        new() { Id = id, Name = name, CollectionIds = collections };

    private static MacroCatalog Catalog(IReadOnlyList<MacroCollection> collections, params MacroDefinition[] macros) =>
        MacroTestRig.Catalog(macros) with { Collections = collections };
}
