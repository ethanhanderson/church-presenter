using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Foreground media on a slide layer's linked media layer (I160).</summary>
[TestClass]
public sealed class ForegroundMediaRuleTests
{
    private static LayerStackDefinition LinkedStack() => LayerTestStacks.Build(
    [
        LayerTestStacks.Custom("custom-lobby-media", LayerContentKinds.Media | LayerContentKinds.Image),
        LayerTestStacks.Custom("custom-lobby-slides", LayerContentKinds.Slide, slideMediaLayerId: new LayerId("custom-lobby-media")),
    ]);

    [TestMethod]
    public void I160_foreground_media_on_the_linked_layer_is_cleared()
    {
        var layers = ForegroundMediaRule.LayersToClearOnSlideTake(
            LinkedStack(),
            new LayerId("custom-lobby-slides"),
            static layer => layer.Value == "custom-lobby-media" ? MediaCueRole.Foreground : null);

        CollectionAssert.AreEqual(new[] { "custom-lobby-media" }, layers.Select(static l => l.Value).ToArray());
    }

    [TestMethod]
    public void I160_background_media_on_the_linked_layer_is_kept()
    {
        var layers = ForegroundMediaRule.LayersToClearOnSlideTake(
            LinkedStack(),
            new LayerId("custom-lobby-slides"),
            static layer => layer.Value == "custom-lobby-media" ? MediaCueRole.Background : null);

        Assert.IsEmpty(layers);
    }

    [TestMethod]
    public void I160_no_live_media_on_the_linked_layer_clears_nothing()
    {
        var layers = ForegroundMediaRule.LayersToClearOnSlideTake(
            LinkedStack(),
            new LayerId("custom-lobby-slides"),
            static _ => null);

        Assert.IsEmpty(layers);
    }

    [TestMethod]
    public void I160_a_slide_layer_with_no_link_clears_nothing()
    {
        LayerStackDefinition stack = LayerTestStacks.Build([LayerTestStacks.Custom("custom-plain", LayerContentKinds.Slide)]);

        var layers = ForegroundMediaRule.LayersToClearOnSlideTake(
            stack,
            new LayerId("custom-plain"),
            static _ => MediaCueRole.Foreground);

        Assert.IsEmpty(layers);
    }

    [TestMethod]
    public void I160_a_slide_layer_that_is_not_in_the_stack_throws_ArgumentException() =>
        Assert.ThrowsExactly<ArgumentException>(() => ForegroundMediaRule.LayersToClearOnSlideTake(
            LinkedStack(),
            new LayerId("custom-none"),
            static _ => null));
}
