using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Edge cases of stack validation, edits, and documents (I152).</summary>
[TestClass]
public sealed class LayerStackReviewTests
{
    private static LayerStackDefinition Stack() =>
        LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide)]);

    private static void AssertError(LayerStackResult result, LayerStackErrorCode code)
    {
        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual(code, result.Error!.Code);
    }

    [TestMethod]
    public void I152_Remove_of_a_built_in_the_audio_lane_or_an_unknown_id_is_an_error()
    {
        LayerStackDefinition stack = Stack();

        AssertError(LayerStackEdits.Remove(stack, new LayerId("slide")), LayerStackErrorCode.BuiltInChanged);
        AssertError(LayerStackEdits.Remove(stack, new LayerId("audio")), LayerStackErrorCode.BuiltInChanged);
        AssertError(LayerStackEdits.Remove(stack, new LayerId("custom-none")), LayerStackErrorCode.UnknownLayer);
    }

    [TestMethod]
    public void I152_Move_of_mask_gives_MaskNotTop()
    {
        LayerStackDefinition stack = Stack();

        AssertError(LayerStackEdits.Move(stack, new LayerId("mask"), 0), LayerStackErrorCode.MaskNotTop);
        AssertError(LayerStackEdits.Move(stack, new LayerId("mask"), stack.VisualBottomToTop.Count - 1), LayerStackErrorCode.MaskNotTop);
    }

    [TestMethod]
    public void I152_every_edit_adds_one_to_the_version_and_leaves_the_input_stack_unchanged()
    {
        LayerStackDefinition stack = Stack();
        var a = new LayerId("custom-a");
        Func<LayerStackDefinition, LayerStackResult>[] edits =
        [
            s => LayerStackEdits.AddCustom(s, new LayerId("custom-b"), "B", LayerContentKinds.Slide, LayerOccupancy.Single, 0),
            s => LayerStackEdits.Remove(s, a),
            s => LayerStackEdits.Move(s, a, 0),
            s => LayerStackEdits.SetEnabled(s, a, false),
            s => LayerStackEdits.Rename(s, a, "Renamed"),
            s => LayerStackEdits.SetAppearance(s, a, 0.5, LayerBlendMode.Add, "fade"),
            s => LayerStackEdits.SetSlideMediaLayer(s, a, new LayerId("media")),
        ];

        foreach (Func<LayerStackDefinition, LayerStackResult> edit in edits)
        {
            int version = stack.Version;
            LayerDefinition[] visual = stack.VisualBottomToTop.ToArray();
            LayerDefinition audio = stack.Audio;

            LayerStackResult result = edit(stack);

            Assert.IsTrue(result.IsSuccess, result.Error?.Message);
            Assert.AreEqual(version + 1, result.Stack!.Version);
            Assert.AreEqual(version, stack.Version);
            CollectionAssert.AreEqual(visual, stack.VisualBottomToTop.ToArray());
            Assert.AreEqual(audio, stack.Audio);
        }
    }

    [TestMethod]
    public void I152_SetSlideMediaLayer_null_on_a_layer_that_does_not_accept_slide_gives_LinkOnNonSlideLayer() =>
        AssertError(LayerStackEdits.SetSlideMediaLayer(Stack(), new LayerId("props"), null), LayerStackErrorCode.LinkOnNonSlideLayer);

    [TestMethod]
    public void I152_TryCreate_reports_each_rule_with_its_code()
    {
        AssertError(LayerTestStacks.TryBuild(change: l => l.Id.Value == "props" ? l with { Name = " " } : l), LayerStackErrorCode.EmptyName);
        AssertError(LayerTestStacks.TryBuild([LayerTestStacks.Custom("custom-a", LayerContentKinds.None)]), LayerStackErrorCode.AcceptsNothing);
        AssertError(LayerTestStacks.TryBuild([LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide) with { Opacity = 2 }]), LayerStackErrorCode.OpacityOutOfRange);
        AssertError(
            LayerTestStacks.TryBuild([LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide), LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide)]),
            LayerStackErrorCode.DuplicateId);
        AssertError(LayerTestStacks.TryBuild([LayerTestStacks.Custom("Bad Id", LayerContentKinds.Slide)]), LayerStackErrorCode.InvalidCustomId);
    }

    [TestMethod]
    public void I152_a_visual_layer_with_the_audio_kind_gives_AudioInVisualList() =>
        AssertError(
            LayerTestStacks.TryBuild([LayerTestStacks.Custom("custom-snd", LayerContentKinds.Audio) with { BuiltInKind = OutputLayerKind.Audio }]),
            LayerStackErrorCode.AudioInVisualList);

    [TestMethod]
    public void I152_a_null_element_in_the_visual_list_throws_ArgumentException()
    {
        List<LayerDefinition> visual = LayerTestStacks.Visual();
        visual[2] = null!;

        Assert.ThrowsExactly<ArgumentException>(() => LayerStackDefinition.TryCreate(1, visual, LayerTestStacks.BuiltIn(OutputLayerKind.Audio)));
    }

    [TestMethod]
    public void I152_a_document_that_fails_validation_gives_InvalidDocument()
    {
        LayerStackDocument doc = LayerStackDocument.FromDefinition(LayerTestStacks.Build());
        doc.Layers[0].Name = string.Empty;

        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, LayerStackDocument.ToDefinition(doc).Error!.Code);
    }

    [TestMethod]
    public void I152_builtInKind_text_is_case_insensitive()
    {
        LayerStackDocument doc = LayerStackDocument.FromDefinition(LayerTestStacks.Build());
        doc.Layers.First(static l => l.Id == BuiltInLayerIds.Slide).BuiltInKind = "slide";

        Assert.IsTrue(LayerStackDocument.ToDefinition(doc).IsSuccess);
    }

    [TestMethod]
    public void I152_a_default_layer_id_prints_as_an_empty_string() =>
        Assert.AreEqual(string.Empty, default(LayerId).ToString());
}
