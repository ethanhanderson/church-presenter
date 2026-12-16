using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Diff of two stacks (I154).</summary>
[TestClass]
public sealed class LayerStackDiffTests
{
    private static string[] Ids(IEnumerable<LayerId> ids) => ids.Select(static id => id.Value).ToArray();

    [TestMethod]
    public void I154_a_removed_layer_is_cleared()
    {
        LayerStackDefinition before = LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide)]);
        LayerStackDefinition after = LayerTestStacks.Build();

        CollectionAssert.AreEqual(new[] { "custom-a" }, Ids(LayerStackDiff.Compute(before, after).LayersToClear));
    }

    [TestMethod]
    public void I154_a_layer_disabled_by_the_edit_is_cleared_and_one_enabled_is_not()
    {
        LayerStackDefinition enabled = LayerTestStacks.Build();
        LayerStackDefinition disabled = LayerTestStacks.Build(change: l => l.Id.Value == "props" ? l with { IsEnabled = false } : l);

        CollectionAssert.AreEqual(new[] { "props" }, Ids(LayerStackDiff.Compute(enabled, disabled).LayersToClear));
        Assert.IsEmpty(LayerStackDiff.Compute(disabled, enabled).LayersToClear);
    }

    [TestMethod]
    public void I154_a_layer_whose_accepts_changed_under_the_same_id_is_cleared()
    {
        LayerStackDefinition before = LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide)]);
        LayerStackDefinition after = LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Media)]);

        CollectionAssert.AreEqual(new[] { "custom-a" }, Ids(LayerStackDiff.Compute(before, after).LayersToClear));
    }

    [TestMethod]
    public void I154_a_layer_whose_occupancy_changed_under_the_same_id_is_cleared()
    {
        LayerStackDefinition before = LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Prop)]);
        LayerStackDefinition after = LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Prop) with { Occupancy = LayerOccupancy.Multi }]);

        CollectionAssert.AreEqual(new[] { "custom-a" }, Ids(LayerStackDiff.Compute(before, after).LayersToClear));
    }

    [TestMethod]
    public void I154_added_layers_and_order_changes_are_reported()
    {
        LayerStackDefinition before = LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide)]);
        LayerStackDefinition added = LayerTestStacks.Build(
        [
            LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide),
            LayerTestStacks.Custom("custom-b", LayerContentKinds.Slide),
        ]);
        LayerStackDefinition reordered = LayerTestStacks.Build(
        [
            LayerTestStacks.Custom("custom-b", LayerContentKinds.Slide),
            LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide),
        ]);

        LayerStackDiff addedDiff = LayerStackDiff.Compute(before, added);
        CollectionAssert.AreEqual(new[] { "custom-b" }, Ids(addedDiff.Added));
        Assert.IsFalse(addedDiff.OrderChanged);
        Assert.IsTrue(LayerStackDiff.Compute(added, reordered).OrderChanged);
    }
}
