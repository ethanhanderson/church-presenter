using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Edit rules of the layer stack (I152).</summary>
[TestClass]
public sealed class LayerStackEditsTests
{
    private static readonly LayerId Unknown = new("custom-none");
    private static readonly LayerId AudioId = new(BuiltInLayerIds.Audio);

    private static LayerStackDefinition Stack() =>
        LayerTestStacks.Build([LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide)]);

    private static void AssertError(LayerStackResult result, LayerStackErrorCode code)
    {
        Assert.IsFalse(result.IsSuccess);
        Assert.AreEqual(code, result.Error!.Code);
    }

    [TestMethod]
    public void I152_an_unknown_id_gives_UnknownLayer()
    {
        LayerStackDefinition stack = Stack();

        AssertError(LayerStackEdits.SetEnabled(stack, Unknown, false), LayerStackErrorCode.UnknownLayer);
        AssertError(LayerStackEdits.Rename(stack, Unknown, "x"), LayerStackErrorCode.UnknownLayer);
        AssertError(LayerStackEdits.Move(stack, Unknown, 0), LayerStackErrorCode.UnknownLayer);
        AssertError(LayerStackEdits.SetAppearance(stack, Unknown, 1, LayerBlendMode.Normal, null), LayerStackErrorCode.UnknownLayer);
        AssertError(LayerStackEdits.Remove(stack, Unknown), LayerStackErrorCode.UnknownLayer);
    }

    [TestMethod]
    public void I152_AddCustom_with_a_z_index_outside_the_range_gives_ZIndexOutOfRange()
    {
        LayerStackDefinition stack = Stack();
        int count = stack.VisualBottomToTop.Count;

        AssertError(LayerStackEdits.AddCustom(stack, new LayerId("custom-b"), "B", LayerContentKinds.Slide, LayerOccupancy.Single, -1), LayerStackErrorCode.ZIndexOutOfRange);
        AssertError(LayerStackEdits.AddCustom(stack, new LayerId("custom-b"), "B", LayerContentKinds.Slide, LayerOccupancy.Single, count + 1), LayerStackErrorCode.ZIndexOutOfRange);
    }

    [TestMethod]
    public void I152_AddCustom_with_an_existing_id_gives_DuplicateId() =>
        AssertError(
            LayerStackEdits.AddCustom(Stack(), new LayerId("custom-a"), "A2", LayerContentKinds.Slide, LayerOccupancy.Single, 0),
            LayerStackErrorCode.DuplicateId);

    [TestMethod]
    public void I152_AddCustom_places_the_layer_below_mask_and_keeps_the_visibility_flag()
    {
        LayerStackDefinition stack = Stack();

        LayerStackResult result = LayerStackEdits.AddCustom(
            stack, new LayerId("custom-b"), "B", LayerContentKinds.Slide, LayerOccupancy.Single, stack.VisualBottomToTop.Count - 1, visibleByDefaultInLooks: false);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(stack.Version + 1, result.Stack!.Version);
        Assert.IsFalse(result.Stack.Find(new LayerId("custom-b"))!.VisibleByDefaultInLooks);
        Assert.AreEqual(BuiltInLayerIds.Mask, result.Stack.VisualBottomToTop[^1].Id.Value);
    }

    [TestMethod]
    public void I152_an_edit_of_the_audio_lane_other_than_SetEnabled_gives_BuiltInChanged()
    {
        LayerStackDefinition stack = Stack();

        AssertError(LayerStackEdits.Rename(stack, AudioId, "Sound"), LayerStackErrorCode.BuiltInChanged);
        AssertError(LayerStackEdits.SetAppearance(stack, AudioId, 0.5, LayerBlendMode.Normal, null), LayerStackErrorCode.BuiltInChanged);
        AssertError(LayerStackEdits.Move(stack, AudioId, 0), LayerStackErrorCode.BuiltInChanged);
        AssertError(LayerStackEdits.Remove(stack, AudioId), LayerStackErrorCode.BuiltInChanged);
    }

    [TestMethod]
    public void I152_SetEnabled_can_disable_the_audio_lane()
    {
        LayerStackResult result = LayerStackEdits.SetEnabled(Stack(), AudioId, false);

        Assert.IsTrue(result.IsSuccess);
        Assert.IsFalse(result.Stack!.Audio.IsEnabled);
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(-0.1)]
    [DataRow(1.5)]
    public void I152_SetAppearance_with_a_bad_opacity_gives_OpacityOutOfRange(double opacity) =>
        AssertError(
            LayerStackEdits.SetAppearance(Stack(), new LayerId("custom-a"), opacity, LayerBlendMode.Normal, null),
            LayerStackErrorCode.OpacityOutOfRange);

    [TestMethod]
    public void I152_Rename_trims_the_name_and_keeps_the_id()
    {
        LayerStackResult result = LayerStackEdits.Rename(Stack(), new LayerId("custom-a"), "  Lobby  ");

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("Lobby", result.Stack!.Find(new LayerId("custom-a"))!.Name);
    }

    [TestMethod]
    public void I152_Rename_with_a_blank_name_gives_EmptyName() =>
        AssertError(LayerStackEdits.Rename(Stack(), new LayerId("custom-a"), "   "), LayerStackErrorCode.EmptyName);

    [TestMethod]
    public void Rename_to_the_name_of_another_layer_ignoring_case_gives_DuplicateName()
    {
        LayerStackDefinition stack = Stack();
        string slideName = stack.Find(new LayerId(BuiltInLayerIds.Slide))!.Name;

        AssertError(LayerStackEdits.Rename(stack, new LayerId("custom-a"), " " + slideName.ToUpperInvariant() + " "), LayerStackErrorCode.DuplicateName);
    }

    [TestMethod]
    public void Rename_to_its_own_name_with_other_case_is_allowed()
    {
        LayerStackDefinition stack = Stack();
        string own = stack.Find(new LayerId("custom-a"))!.Name;

        Assert.IsTrue(LayerStackEdits.Rename(stack, new LayerId("custom-a"), own.ToUpperInvariant()).IsSuccess);
    }

    [TestMethod]
    public void A_name_longer_than_MaxNameLength_gives_NameTooLong_on_add_and_rename()
    {
        LayerStackDefinition stack = Stack();
        string tooLong = new('x', LayerStackEdits.MaxNameLength + 1);
        string longest = new('y', LayerStackEdits.MaxNameLength);

        AssertError(LayerStackEdits.Rename(stack, new LayerId("custom-a"), tooLong), LayerStackErrorCode.NameTooLong);
        AssertError(
            LayerStackEdits.AddCustom(stack, new LayerId("custom-b"), tooLong, LayerContentKinds.Slide, LayerOccupancy.Single, 0),
            LayerStackErrorCode.NameTooLong);
        Assert.IsTrue(LayerStackEdits.AddCustom(stack, new LayerId("custom-b"), longest, LayerContentKinds.Slide, LayerOccupancy.Single, 0).IsSuccess);
    }

    [TestMethod]
    public void I152_Move_with_a_z_index_outside_the_range_gives_ZIndexOutOfRange()
    {
        LayerStackDefinition stack = Stack();

        AssertError(LayerStackEdits.Move(stack, new LayerId("custom-a"), -1), LayerStackErrorCode.ZIndexOutOfRange);
        AssertError(LayerStackEdits.Move(stack, new LayerId("custom-a"), stack.VisualBottomToTop.Count), LayerStackErrorCode.ZIndexOutOfRange);
    }

    [TestMethod]
    public void I152_Move_above_mask_gives_MaskNotTop()
    {
        LayerStackDefinition stack = Stack();

        AssertError(LayerStackEdits.Move(stack, new LayerId("custom-a"), stack.VisualBottomToTop.Count - 1), LayerStackErrorCode.MaskNotTop);
    }
}
