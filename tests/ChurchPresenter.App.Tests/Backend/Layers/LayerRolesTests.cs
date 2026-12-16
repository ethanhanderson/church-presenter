using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Role of a layer: the built-in kind, or the kind derived from Accepts for a custom layer.</summary>
[TestClass]
public sealed class LayerRolesTests
{
    [TestMethod]
    public void A_built_in_layer_has_its_built_in_kind()
    {
        foreach (OutputLayerKind kind in Enum.GetValues<OutputLayerKind>())
            Assert.AreEqual(kind, LayerRoles.RoleOf(LayerTestStacks.BuiltIn(kind)));
    }

    [TestMethod]
    [DataRow(LayerContentKinds.Slide, OutputLayerKind.Slide)]
    [DataRow(LayerContentKinds.Media, OutputLayerKind.Media)]
    [DataRow(LayerContentKinds.Image, OutputLayerKind.Media)]
    [DataRow(LayerContentKinds.Media | LayerContentKinds.Image, OutputLayerKind.Media)]
    [DataRow(LayerContentKinds.LiveVideo, OutputLayerKind.LiveVideo)]
    [DataRow(LayerContentKinds.Prop, OutputLayerKind.Props)]
    [DataRow(LayerContentKinds.Message, OutputLayerKind.Messages)]
    public void A_custom_layer_takes_the_role_of_what_it_accepts(LayerContentKinds accepts, OutputLayerKind expected) =>
        Assert.AreEqual(expected, LayerRoles.RoleOf(LayerTestStacks.Custom("custom-x", accepts)));

    [TestMethod]
    public void A_custom_layer_that_accepts_several_kinds_uses_the_first_match_in_role_order()
    {
        Assert.AreEqual(OutputLayerKind.Slide, LayerRoles.RoleOf(LayerTestStacks.Custom("custom-a", LayerContentKinds.Slide | LayerContentKinds.Image)));
        Assert.AreEqual(OutputLayerKind.Media, LayerRoles.RoleOf(LayerTestStacks.Custom("custom-b", LayerContentKinds.Image | LayerContentKinds.LiveVideo)));
        Assert.AreEqual(OutputLayerKind.Props, LayerRoles.RoleOf(LayerTestStacks.Custom("custom-c", LayerContentKinds.Prop | LayerContentKinds.Message)));
    }

    [TestMethod]
    public void A_custom_layer_that_accepts_no_role_kind_falls_back_to_Slide() =>
        Assert.AreEqual(OutputLayerKind.Slide, LayerRoles.RoleOf(LayerTestStacks.Custom("custom-none", LayerContentKinds.None)));

    [TestMethod]
    public void Role_of_an_id_reads_the_stack_and_keeps_built_in_roles_for_ids_that_left_the_stack()
    {
        LayerStackDefinition stack = LayerTestStacks.Build([LayerTestStacks.Custom("custom-lobby", LayerContentKinds.Media)]);

        Assert.AreEqual(OutputLayerKind.Media, LayerRoles.RoleOf(stack, new LayerId("custom-lobby")));
        Assert.AreEqual(OutputLayerKind.Slide, LayerRoles.RoleOf(stack, new LayerId(BuiltInLayerIds.Slide)));
        Assert.AreEqual(OutputLayerKind.Audio, LayerRoles.RoleOf(stack, new LayerId(BuiltInLayerIds.Audio)));
        Assert.IsNull(LayerRoles.RoleOf(stack, new LayerId("custom-removed")));
    }

    [TestMethod]
    [DataRow(LayerContentKinds.Slide, OutputLayerKind.Slide)]
    [DataRow(LayerContentKinds.Media, OutputLayerKind.Media)]
    [DataRow(LayerContentKinds.Image, OutputLayerKind.Media)]
    public void RoleFor_gives_a_custom_layer_the_role_of_the_content_it_plays(LayerContentKinds content, OutputLayerKind expected)
    {
        LayerDefinition both = LayerTestStacks.Custom("custom-both", LayerContentKinds.Slide | LayerContentKinds.Media | LayerContentKinds.Image);

        Assert.AreEqual(expected, LayerRoles.RoleFor(both, content));
    }

    [TestMethod]
    public void RoleFor_keeps_the_built_in_kind_and_falls_back_to_RoleOf_for_content_the_layer_does_not_accept()
    {
        Assert.AreEqual(OutputLayerKind.Announcements, LayerRoles.RoleFor(LayerTestStacks.BuiltIn(OutputLayerKind.Announcements), LayerContentKinds.Slide));
        LayerDefinition media = LayerTestStacks.Custom("custom-media", LayerContentKinds.Media);
        Assert.AreEqual(OutputLayerKind.Media, LayerRoles.RoleFor(media, LayerContentKinds.Slide), "not accepted: the layer role");
        LayerStackDefinition stack = LayerTestStacks.Build([LayerTestStacks.Custom("custom-both", LayerContentKinds.Slide | LayerContentKinds.Media)]);
        Assert.AreEqual(OutputLayerKind.Media, LayerRoles.RoleFor(stack, new LayerId("custom-both"), LayerContentKinds.Media));
        Assert.AreEqual(OutputLayerKind.Slide, LayerRoles.RoleFor(stack, new LayerId("custom-both"), LayerContentKinds.Slide));
        Assert.IsNull(LayerRoles.RoleFor(stack, new LayerId("custom-gone"), LayerContentKinds.Slide));
    }
}
