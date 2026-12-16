using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>The default stack (I152, I101, I160).</summary>
[TestClass]
public sealed class LayerStackDefaultsTests
{
    [TestMethod]
    public void I152_the_default_stack_matches_the_built_in_layers_and_is_valid()
    {
        LayerStackDefinition stack = LayerStackDefaults.CreateDefault();

        Assert.AreEqual(1, stack.Version);
        CollectionAssert.AreEqual(
            OutputLayerStack.BottomToTop.Where(static kind => kind != OutputLayerKind.Audio).Select(BuiltInLayerIds.For).ToArray(),
            stack.VisualBottomToTop.Select(static layer => layer.Id).ToArray());
        foreach (LayerDefinition layer in stack.VisualBottomToTop)
        {
            LayerDefinition expected = LayerTestStacks.BuiltIn(layer.BuiltInKind!.Value);
            Assert.AreEqual(expected.Accepts, layer.Accepts, layer.Id.Value);
            Assert.AreEqual(expected.Occupancy, layer.Occupancy, layer.Id.Value);
            Assert.IsTrue(layer.IsEnabled, layer.Id.Value);
        }

        Assert.AreEqual(new LayerId(BuiltInLayerIds.Audio), stack.Audio.Id);
        Assert.IsTrue(LayerStackDefinition.TryCreate(stack.Version, stack.VisualBottomToTop, stack.Audio).IsSuccess);
    }

    [TestMethod]
    public void I101_audio_is_hidden_in_new_looks_and_every_visual_layer_is_shown()
    {
        LayerStackDefinition stack = LayerStackDefaults.CreateDefault();

        Assert.IsFalse(stack.Audio.VisibleByDefaultInLooks);
        Assert.IsTrue(stack.VisualBottomToTop.All(static layer => layer.VisibleByDefaultInLooks));
    }

    [TestMethod]
    public void I160_slide_links_to_media_and_announcements_draws_its_own_background_media()
    {
        LayerStackDefinition stack = LayerStackDefaults.CreateDefault();

        Assert.AreEqual(new LayerId(BuiltInLayerIds.Media), stack.Find(new LayerId(BuiltInLayerIds.Slide))!.SlideMediaLayerId);
        Assert.IsNull(stack.Find(new LayerId(BuiltInLayerIds.Announcements))!.SlideMediaLayerId);
    }
}
