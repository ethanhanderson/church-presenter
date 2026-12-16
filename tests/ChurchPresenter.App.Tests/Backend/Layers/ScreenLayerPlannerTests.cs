using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Screen plan rule (I156) and Look route resolution (I157). Stacks are built explicitly with TryCreate.</summary>
[TestClass]
public sealed class ScreenLayerPlannerTests
{
    private static OutputLookFeedRouting Routing(params OutputLayerRouteDefinition[] routes) =>
        new() { FeedId = "audience", Layers = [.. routes] };

    private static HashSet<LayerId> Live(params string[] ids) => [.. ids.Select(static id => new LayerId(id))];

    private static string[] Ids(IEnumerable<PlannedLayer> plan) => plan.Select(static p => p.Layer.Value).ToArray();

    [TestMethod]
    public void I156_a_disabled_layer_is_not_planned()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(change: layer => layer.Id.Value == "slide" ? layer with { IsEnabled = false } : layer);

        var plan = ScreenLayerPlanner.Plan(stack, Routing(), Live("slide", "media"));

        CollectionAssert.AreEqual(new[] { "media" }, Ids(plan));
    }

    [TestMethod]
    public void I156_the_audio_lane_is_never_planned()
    {
        var plan = ScreenLayerPlanner.Plan(LayerTestStacks.Build(), Routing(), Live("audio", "slide"));

        CollectionAssert.AreEqual(new[] { "slide" }, Ids(plan));
    }

    [TestMethod]
    public void I156_a_live_id_that_is_not_in_the_stack_is_skipped()
    {
        var plan = ScreenLayerPlanner.Plan(LayerTestStacks.Build(), Routing(), Live("custom-gone", "slide"));

        CollectionAssert.AreEqual(new[] { "slide" }, Ids(plan));
    }

    [TestMethod]
    public void I156_a_layer_that_is_not_live_is_not_planned()
    {
        var plan = ScreenLayerPlanner.Plan(LayerTestStacks.Build(), Routing(), Live("media"));

        CollectionAssert.AreEqual(new[] { "media" }, Ids(plan));
    }

    [TestMethod]
    public void I157_a_custom_layer_without_a_route_uses_VisibleByDefaultInLooks()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
        [
            LayerTestStacks.Custom("custom-shown", LayerContentKinds.Slide, visibleByDefault: true),
            LayerTestStacks.Custom("custom-hidden", LayerContentKinds.Slide, visibleByDefault: false),
        ]);

        var plan = ScreenLayerPlanner.Plan(stack, Routing(), Live("custom-shown", "custom-hidden"));

        CollectionAssert.AreEqual(new[] { "custom-shown" }, Ids(plan));
    }

    [TestMethod]
    public void I157_an_explicit_route_hides_a_built_in_layer_and_matches_legacy_spelling_and_case()
    {
        var routing = Routing(new OutputLayerRouteDefinition { Layer = "SLIDE", Enabled = false });

        var plan = ScreenLayerPlanner.Plan(LayerTestStacks.Build(), routing, Live("slide", "media"));

        CollectionAssert.AreEqual(new[] { "media" }, Ids(plan));
    }

    [TestMethod]
    public void I157_a_route_with_a_legacy_kind_name_matches_the_canonical_layer()
    {
        var routing = Routing(new OutputLayerRouteDefinition { Layer = "LiveVideo", Enabled = false });

        var plan = ScreenLayerPlanner.Plan(LayerTestStacks.Build(), routing, Live("live-video", "slide"));

        CollectionAssert.AreEqual(new[] { "slide" }, Ids(plan));
    }

    [TestMethod]
    public void I157_the_first_of_several_routes_for_one_layer_wins()
    {
        var routing = Routing(
            new OutputLayerRouteDefinition { Layer = "slide", Enabled = false },
            new OutputLayerRouteDefinition { Layer = "Slide", Enabled = true });

        var plan = ScreenLayerPlanner.Plan(LayerTestStacks.Build(), routing, Live("slide"));

        Assert.IsEmpty(plan);
    }

    [TestMethod]
    public void I157_an_old_layerId_field_in_a_route_file_loads_and_is_ignored()
    {
        const string json = """{ "layer": "slide", "enabled": true, "layerId": "media" }""";
        OutputLayerRouteDefinition? route = System.Text.Json.JsonSerializer.Deserialize<OutputLayerRouteDefinition>(
            json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        var routing = Routing(route!);

        Assert.IsTrue(LookRouteResolver.IsVisible(routing, LayerTestStacks.Build().Find(new LayerId("slide"))!));
        Assert.AreEqual("slide", routing.Layers.Single().Layer);
    }

    [TestMethod]
    public void I157_without_a_route_the_built_in_slide_and_media_layers_use_the_legacy_flags()
    {
        LayerStackDefinition stack = LayerTestStacks.Build();
        var routing = new OutputLookFeedRouting { FeedId = "audience", Slide = false, Media = true };

        Assert.IsFalse(LookRouteResolver.IsVisible(routing, stack.Find(new LayerId("slide"))!));
        Assert.IsTrue(LookRouteResolver.IsVisible(routing, stack.Find(new LayerId("media"))!));
        Assert.IsTrue(LookRouteResolver.IsVisible(routing, stack.Find(new LayerId("props"))!));
    }

    [TestMethod]
    public void I157_the_audio_lane_is_never_visible_even_with_a_route()
    {
        var routing = Routing(new OutputLayerRouteDefinition { Layer = "audio", Enabled = true });

        Assert.IsFalse(LookRouteResolver.IsVisible(routing, LayerTestStacks.Build().Audio));
    }

    [TestMethod]
    public void I156_order_follows_the_stack_and_ignores_route_order()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
        [
            LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide),
            LayerTestStacks.Custom("custom-b", LayerContentKinds.Slide),
        ]);
        var routing = Routing(
            new OutputLayerRouteDefinition { Layer = "custom-b", Enabled = true },
            new OutputLayerRouteDefinition { Layer = "custom-a", Enabled = true });

        var plan = ScreenLayerPlanner.Plan(stack, routing, Live("custom-b", "custom-a"));

        CollectionAssert.AreEqual(new[] { "custom-a", "custom-b" }, Ids(plan));
        Assert.AreEqual(stack.ZIndexOf(new LayerId("custom-a")), plan[0].ZIndex);
        Assert.IsTrue(plan[0].ZIndex < plan[1].ZIndex);
    }

    [TestMethod]
    public void I156_opacity_and_blend_mode_come_from_the_layer()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
            [LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide) with { Opacity = 0.5, BlendMode = LayerBlendMode.Screen }]);

        var plan = ScreenLayerPlanner.Plan(stack, Routing(), Live("custom-a"));

        Assert.AreEqual(0.5, plan.Single().Opacity);
        Assert.AreEqual(LayerBlendMode.Screen, plan.Single().BlendMode);
    }

    [TestMethod]
    public void I156_the_theme_variant_and_mask_of_the_route_are_copied()
    {
        var routing = Routing(new OutputLayerRouteDefinition { Layer = "slide", Enabled = true, ThemeVariantId = "dark", MaskId = "m1" });

        var plan = ScreenLayerPlanner.Plan(LayerTestStacks.Build(), routing, Live("slide", "media"));

        PlannedLayer slide = plan.Single(static p => p.Layer.Value == "slide");
        Assert.AreEqual("dark", slide.ThemeVariantId);
        Assert.AreEqual("m1", slide.MaskId);
        Assert.IsNull(plan.Single(static p => p.Layer.Value == "media").MaskId);
        Assert.AreEqual("dark", LookRouteResolver.ThemeVariantFor(routing, new LayerId("slide")));
        Assert.IsNull(LookRouteResolver.ThemeVariantFor(routing, new LayerId("media")));
    }

    [TestMethod]
    public void I156_the_plan_is_pure_and_equal_for_equal_inputs()
    {
        LayerStackDefinition stack = LayerTestStacks.Build();
        var routing = Routing();

        var first = ScreenLayerPlanner.Plan(stack, routing, Live("slide", "media"));
        var second = ScreenLayerPlanner.Plan(stack, routing, Live("media", "slide"));

        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
    }

    [TestMethod]
    public void I156_a_null_argument_throws()
    {
        LayerStackDefinition stack = LayerTestStacks.Build();

        Assert.ThrowsExactly<ArgumentNullException>(() => ScreenLayerPlanner.Plan(null!, Routing(), Live()));
        Assert.ThrowsExactly<ArgumentNullException>(() => ScreenLayerPlanner.Plan(stack, null!, Live()));
        Assert.ThrowsExactly<ArgumentNullException>(() => ScreenLayerPlanner.Plan(stack, Routing(), null!));
    }
}
