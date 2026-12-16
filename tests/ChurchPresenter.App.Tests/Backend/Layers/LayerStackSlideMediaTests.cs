using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Slide media link edits of the layer stack (I152, I160).</summary>
[TestClass]
public sealed class LayerStackSlideMediaTests
{
    private static LayerStackDefinition StackWithLink() => LayerTestStacks.Build(
    [
        LayerTestStacks.Custom("custom-media", LayerContentKinds.Media),
        LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide, slideMediaLayerId: new LayerId("custom-media")),
    ]);

    [TestMethod]
    public void I152_removing_the_target_layer_nulls_the_reference()
    {
        LayerStackResult removed = LayerStackEdits.Remove(StackWithLink(), new LayerId("custom-media"));

        Assert.IsTrue(removed.IsSuccess);
        Assert.IsNull(removed.Stack!.Find(new LayerId("custom-slides"))!.SlideMediaLayerId);
    }

    [TestMethod]
    public void I152_SetSlideMediaLayer_on_a_layer_that_does_not_accept_slide_gives_LinkOnNonSlideLayer()
    {
        LayerStackResult result = LayerStackEdits.SetSlideMediaLayer(StackWithLink(), new LayerId("props"), new LayerId("custom-media"));

        Assert.AreEqual(LayerStackErrorCode.LinkOnNonSlideLayer, result.Error!.Code);
    }

    [TestMethod]
    public void I152_SetSlideMediaLayer_with_a_target_that_does_not_accept_media_gives_InvalidSlideMediaLayer()
    {
        LayerStackResult result = LayerStackEdits.SetSlideMediaLayer(StackWithLink(), new LayerId("custom-slides"), new LayerId("props"));

        Assert.AreEqual(LayerStackErrorCode.InvalidSlideMediaLayer, result.Error!.Code);
    }

    [TestMethod]
    public void I152_SetSlideMediaLayer_null_clears_the_link()
    {
        LayerStackResult result = LayerStackEdits.SetSlideMediaLayer(StackWithLink(), new LayerId("custom-slides"), null);

        Assert.IsTrue(result.IsSuccess);
        Assert.IsNull(result.Stack!.Find(new LayerId("custom-slides"))!.SlideMediaLayerId);
    }

    [TestMethod]
    public void I152_SetSlideMediaLayer_with_an_unknown_layer_gives_UnknownLayer()
    {
        LayerStackResult result = LayerStackEdits.SetSlideMediaLayer(StackWithLink(), new LayerId("custom-none"), null);

        Assert.AreEqual(LayerStackErrorCode.UnknownLayer, result.Error!.Code);
    }
}
