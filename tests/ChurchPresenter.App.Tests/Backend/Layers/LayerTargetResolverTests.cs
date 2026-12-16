using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Target resolution (I153, I155).</summary>
[TestClass]
public sealed class LayerTargetResolverTests
{
    private static LayerTargetErrorCode? ErrorOf(LayerStackDefinition stack, LayerContentKinds content, string? requested) =>
        LayerTargetResolver.Resolve(stack, content, requested is null ? null : new LayerId(requested)).Error;

    [TestMethod]
    public void I153_an_unknown_layer_is_an_error_and_never_moved() =>
        Assert.AreEqual(LayerTargetErrorCode.UnknownLayer, ErrorOf(LayerTestStacks.Build(), LayerContentKinds.Slide, "custom-none"));

    [TestMethod]
    public void I153_I155_a_disabled_layer_is_reported_before_the_other_checks()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(change: l => l.Id.Value is "props" or "audio" ? l with { IsEnabled = false } : l);

        // props is disabled and does not accept Slide: LayerDisabled wins over ContentNotAccepted.
        Assert.AreEqual(LayerTargetErrorCode.LayerDisabled, ErrorOf(stack, LayerContentKinds.Slide, "props"));
        // audio is disabled and the content is visual: LayerDisabled wins over NonVisualTarget.
        Assert.AreEqual(LayerTargetErrorCode.LayerDisabled, ErrorOf(stack, LayerContentKinds.Slide, "audio"));
    }

    [TestMethod]
    public void I153_a_visual_content_kind_aimed_at_the_audio_lane_gives_NonVisualTarget() =>
        Assert.AreEqual(LayerTargetErrorCode.NonVisualTarget, ErrorOf(LayerTestStacks.Build(), LayerContentKinds.Slide, "audio"));

    [TestMethod]
    public void I153_a_layer_that_does_not_accept_the_content_gives_ContentNotAccepted() =>
        Assert.AreEqual(LayerTargetErrorCode.ContentNotAccepted, ErrorOf(LayerTestStacks.Build(), LayerContentKinds.Slide, "props"));

    [TestMethod]
    public void I153_no_requested_layer_uses_the_default_for_the_content()
    {
        LayerTargetResult result = LayerTargetResolver.Resolve(LayerTestStacks.Build(), LayerContentKinds.Image, null);

        Assert.AreEqual(BuiltInLayerIds.Media, result.Layer!.Value.Value);
    }

    [TestMethod]
    public void I153_no_requested_layer_and_a_disabled_default_gives_LayerDisabled_and_is_not_moved()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
            [LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide)],
            l => l.Id.Value == "slide" ? l with { IsEnabled = false } : l);

        LayerTargetResult result = LayerTargetResolver.Resolve(stack, LayerContentKinds.Slide, null);

        Assert.AreEqual(LayerTargetErrorCode.LayerDisabled, result.Error);
        Assert.IsNull(result.Layer);
    }

    [TestMethod]
    public void I153_a_content_value_without_exactly_one_flag_throws_ArgumentException()
    {
        LayerStackDefinition stack = LayerTestStacks.Build();

        Assert.ThrowsExactly<ArgumentException>(() => LayerTargetResolver.DefaultFor(LayerContentKinds.Slide | LayerContentKinds.Media));
        Assert.ThrowsExactly<ArgumentException>(() => LayerTargetResolver.Resolve(stack, LayerContentKinds.None, null));
    }
}
