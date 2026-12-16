using ChurchPresenter.App.Tests.Backend.Layers;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

/// <summary>Clear-button read model: rows and <c>IsActive</c> come from the live layer ids and the stack (I158).</summary>
[TestClass]
public sealed class ClearActionProjectionTests
{
    private static readonly LayerId CustomSlide = new("custom-second-slide");

    private static LiveSessionQuerySnapshot Query(IEnumerable<string> liveLayers, IEnumerable<LiveClearGroupQuery>? groups = null) => new()
    {
        LayerStack = LayerTestStacks.Build([LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide)]),
        ActiveLayers = liveLayers
            .Select(id => new LiveLayerStateQuery { Layer = new LayerId(id), IsLive = true })
            .ToArray(),
        ClearGroups = groups?.ToArray() ?? [],
    };

    [TestMethod]
    public void There_is_one_row_for_each_clearable_built_in_layer_and_each_enabled_custom_layer()
    {
        IReadOnlyList<ClearActionQuery> rows = ClearActionProjection.Project(Query([]));

        CollectionAssert.Contains(rows.Select(row => row.Id).ToList(), "clear-layer-slide");
        CollectionAssert.Contains(rows.Select(row => row.Id).ToList(), "clear-layer-custom-second-slide");
        Assert.IsFalse(rows.Any(row => row.Layers.Any(layer => layer.Value == BuiltInLayerIds.Mask)), "Mask has no clear button");
        Assert.IsTrue(rows.All(row => row.ClearGroupId is null));
    }

    [TestMethod]
    public void A_row_is_active_only_when_one_of_its_layers_is_live()
    {
        IReadOnlyList<ClearActionQuery> rows = ClearActionProjection.Project(Query(["custom-second-slide"]));

        Assert.IsTrue(rows.Single(row => row.Id == "clear-layer-custom-second-slide").IsActive);
        Assert.IsFalse(rows.Single(row => row.Id == "clear-layer-slide").IsActive);
    }

    [TestMethod]
    public void A_clear_group_row_is_active_when_any_layer_of_the_group_is_live_and_carries_its_layers()
    {
        LiveClearGroupQuery group = new()
        {
            Id = "slides",
            Name = "Slides",
            Layers = [new LayerId(BuiltInLayerIds.Slide), CustomSlide],
        };

        IReadOnlyList<ClearActionQuery> rows = ClearActionProjection.Project(Query(["custom-second-slide"], [group]));

        ClearActionQuery row = rows.Single(candidate => candidate.ClearGroupId == "slides");
        Assert.IsTrue(row.IsActive);
        Assert.AreSequenceEqual(group.Layers, row.Layers);
    }

    [TestMethod]
    public void Equal_input_gives_equal_rows_and_a_clear_in_the_state_turns_the_row_off()
    {
        LiveSessionQuerySnapshot live = Query(["slide"]);

        IReadOnlyList<ClearActionQuery> first = ClearActionProjection.Project(live);
        IReadOnlyList<ClearActionQuery> second = ClearActionProjection.Project(live);
        IReadOnlyList<ClearActionQuery> cleared = ClearActionProjection.Project(Query([]));

        Assert.AreSequenceEqual(first.Select(row => (row.Id, row.IsActive)), second.Select(row => (row.Id, row.IsActive)));
        Assert.IsTrue(first.Single(row => row.Id == "clear-layer-slide").IsActive);
        Assert.IsFalse(cleared.Single(row => row.Id == "clear-layer-slide").IsActive);
    }

    [TestMethod]
    public void A_disabled_built_in_layer_has_no_row()
    {
        LiveSessionQuerySnapshot query = Query([]) with
        {
            LayerStack = LayerTestStacks.Build(
                [LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide)],
                change: layer => layer.Id.Value == BuiltInLayerIds.Props ? layer with { IsEnabled = false } : layer),
        };

        IReadOnlyList<ClearActionQuery> rows = ClearActionProjection.Project(query);

        Assert.IsFalse(rows.Any(row => row.Id == "clear-layer-props"), "a disabled built-in layer is not offered");
        CollectionAssert.Contains(rows.Select(row => row.Id).ToList(), "clear-layer-slide");
    }

    [TestMethod]
    public void A_disabled_custom_layer_has_no_row()
    {
        LiveSessionQuerySnapshot query = Query([]) with
        {
            LayerStack = LayerTestStacks.Build(
                [LayerTestStacks.Custom(CustomSlide.Value, LayerContentKinds.Slide)],
                change: layer => layer.Id == CustomSlide ? layer with { IsEnabled = false } : layer),
        };

        IReadOnlyList<ClearActionQuery> rows = ClearActionProjection.Project(query);

        Assert.IsFalse(rows.Any(row => row.Id == "clear-layer-custom-second-slide"));
    }
}
