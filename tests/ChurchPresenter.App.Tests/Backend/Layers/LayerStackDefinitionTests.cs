using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Stack validity rules (I152) and the slide media link (I152, I155, I160).</summary>
[TestClass]
public sealed class LayerStackDefinitionTests
{
    private static LayerStackResult WithCustom(params LayerDefinition[] custom) => LayerTestStacks.TryBuild(custom);

    private static void AssertError(LayerStackResult result, LayerStackErrorCode code)
    {
        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual(code, result.Error!.Code);
    }

    [TestMethod]
    public void I152_a_valid_stack_is_accepted() => Assert.IsTrue(LayerTestStacks.TryBuild().IsSuccess);

    [TestMethod]
    public void I152_16_custom_layers_are_valid_and_17_are_not()
    {
        static LayerDefinition[] Make(int count) =>
            Enumerable.Range(0, count).Select(i => LayerTestStacks.Custom($"custom-l{i}", LayerContentKinds.Slide)).ToArray();

        Assert.AreEqual(16, LayerStackDefinition.MaxCustomLayers);
        Assert.IsTrue(WithCustom(Make(16)).IsSuccess);
        AssertError(WithCustom(Make(17)), LayerStackErrorCode.TooManyCustomLayers);
    }

    [TestMethod]
    public void I152_a_custom_layer_cannot_accept_audio_or_mask()
    {
        AssertError(WithCustom(LayerTestStacks.Custom("custom-a", LayerContentKinds.Audio)), LayerStackErrorCode.ReservedContentKind);
        AssertError(WithCustom(LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide | LayerContentKinds.Mask)), LayerStackErrorCode.ReservedContentKind);
    }

    [TestMethod]
    public void I152_a_built_in_id_needs_the_matching_kind_and_a_custom_id_needs_none()
    {
        AssertError(
            LayerTestStacks.TryBuild(change: l => l.Id.Value == "props" ? l with { BuiltInKind = OutputLayerKind.Messages } : l),
            LayerStackErrorCode.BuiltInChanged);
        AssertError(
            WithCustom(LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide) with { BuiltInKind = OutputLayerKind.Props }),
            LayerStackErrorCode.BuiltInChanged);
    }

    [TestMethod]
    public void I152_the_audio_lane_has_id_audio_and_kind_audio() =>
        AssertError(
            LayerTestStacks.TryBuild(change: l => l.BuiltInKind == OutputLayerKind.Audio ? l with { Id = new LayerId("custom-sound") } : l),
            LayerStackErrorCode.BuiltInChanged);

    [TestMethod]
    public void I152_built_in_accepts_and_occupancy_equal_the_defaults()
    {
        AssertError(
            LayerTestStacks.TryBuild(change: l => l.Id.Value == "slide" ? l with { Accepts = LayerContentKinds.Slide | LayerContentKinds.Image } : l),
            LayerStackErrorCode.BuiltInChanged);
        AssertError(
            LayerTestStacks.TryBuild(change: l => l.Id.Value == "props" ? l with { Occupancy = LayerOccupancy.Single } : l),
            LayerStackErrorCode.BuiltInChanged);
    }

    [TestMethod]
    public void I152_multi_needs_accepts_that_is_a_subset_of_prop_and_message() =>
        AssertError(
            WithCustom(LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide) with { Occupancy = LayerOccupancy.Multi }),
            LayerStackErrorCode.MultiNotAllowedForKind);

    [TestMethod]
    public void I152_multi_with_prop_and_message_is_valid() =>
        Assert.IsTrue(WithCustom(
            LayerTestStacks.Custom("custom-a", LayerContentKinds.Prop | LayerContentKinds.Message) with { Occupancy = LayerOccupancy.Multi }).IsSuccess);

    [TestMethod]
    public void I152_the_first_failing_rule_in_enum_order_wins()
    {
        // MaskNotTop comes before EmptyName in LayerStackErrorCode.
        List<LayerDefinition> visual = LayerTestStacks.Visual();
        (visual[0], visual[^1]) = (visual[^1], visual[0]);
        visual[1] = visual[1] with { Name = string.Empty };

        LayerStackResult result = LayerStackDefinition.TryCreate(1, visual, LayerTestStacks.BuiltIn(OutputLayerKind.Audio));

        AssertError(result, LayerStackErrorCode.MaskNotTop);
    }

    [TestMethod]
    public void I152_a_slide_media_link_on_a_layer_that_does_not_accept_slide_is_rejected() =>
        AssertError(
            WithCustom(LayerTestStacks.Custom("custom-a", LayerContentKinds.Prop, slideMediaLayerId: new LayerId("media"))),
            LayerStackErrorCode.LinkOnNonSlideLayer);

    [TestMethod]
    public void I152_a_missing_slide_media_target_is_rejected() =>
        AssertError(
            WithCustom(LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide, slideMediaLayerId: new LayerId("custom-missing"))),
            LayerStackErrorCode.InvalidSlideMediaLayer);

    [TestMethod]
    public void I152_a_layer_that_accepts_slide_and_media_cannot_name_itself() =>
        AssertError(
            WithCustom(LayerTestStacks.Custom(
                "custom-both",
                LayerContentKinds.Slide | LayerContentKinds.Media,
                slideMediaLayerId: new LayerId("custom-both"))),
            LayerStackErrorCode.InvalidSlideMediaLayer);

    [TestMethod]
    public void I152_a_target_that_accepts_neither_media_nor_image_is_rejected() =>
        AssertError(
            WithCustom(
                LayerTestStacks.Custom("custom-props-like", LayerContentKinds.Prop),
                LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide, slideMediaLayerId: new LayerId("custom-props-like"))),
            LayerStackErrorCode.InvalidSlideMediaLayer);

    [TestMethod]
    public void I152_a_target_that_accepts_image_only_is_valid() =>
        Assert.IsTrue(WithCustom(
            LayerTestStacks.Custom("custom-stills", LayerContentKinds.Image),
            LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide, slideMediaLayerId: new LayerId("custom-stills"))).IsSuccess);

    [TestMethod]
    public void I155_I160_a_link_to_a_disabled_layer_is_valid() =>
        Assert.IsTrue(WithCustom(
            LayerTestStacks.Custom("custom-media", LayerContentKinds.Media) with { IsEnabled = false },
            LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide, slideMediaLayerId: new LayerId("custom-media"))).IsSuccess);
}
