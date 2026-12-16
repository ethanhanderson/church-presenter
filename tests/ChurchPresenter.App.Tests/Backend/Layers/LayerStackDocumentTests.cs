using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Stack document conversion (I152).</summary>
[TestClass]
public sealed class LayerStackDocumentTests
{
    [TestMethod]
    public void I152_a_stack_survives_a_round_trip()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
        [
            LayerTestStacks.Custom("custom-media", LayerContentKinds.Media),
            LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide, visibleByDefault: false, slideMediaLayerId: new LayerId("custom-media")),
        ]);

        LayerStackResult result = LayerStackDocument.ToDefinition(LayerStackDocument.FromDefinition(stack));

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(stack.Version, result.Stack!.Version);
        Assert.AreEqual(stack.Audio, result.Stack.Audio);
        CollectionAssert.AreEqual(stack.VisualBottomToTop.ToArray(), result.Stack.VisualBottomToTop.ToArray());
    }

    [TestMethod]
    public void I152_unknown_enum_text_gives_InvalidDocument()
    {
        LayerStackDocument doc = LayerStackDocument.FromDefinition(LayerTestStacks.Build());
        doc.Layers[0].BlendMode = "Sparkle";

        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, LayerStackDocument.ToDefinition(doc).Error!.Code);
    }

    [TestMethod]
    public void I152_a_built_in_id_without_builtInKind_gives_InvalidDocument()
    {
        LayerStackDocument doc = LayerStackDocument.FromDefinition(LayerTestStacks.Build());
        doc.Layers.First(static l => l.Id == BuiltInLayerIds.Slide).BuiltInKind = null;

        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, LayerStackDocument.ToDefinition(doc).Error!.Code);
    }
}
