using ChurchPresenter.App.Tests.Backend.Layers;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.App.Tests.Models.Output;

/// <summary>Presentation destination resolution and the destination and "Play on layer" menu lists (I153, I155, C743).</summary>
[TestClass]
public sealed class PresentationDestinationResolverTests
{
    private static LayerStackDefinition WithLobby(Func<LayerDefinition, LayerDefinition>? change = null) =>
        LayerTestStacks.Build([LayerTestStacks.Custom("custom-lobby", LayerContentKinds.Slide | LayerContentKinds.Image)], change);

    [TestMethod]
    public void I153_a_null_destination_goes_to_the_default_slide_layer_and_is_not_explicit()
    {
        SlideDestination result = PresentationDestinationResolver.Resolve(null, WithLobby());

        Assert.AreEqual(SlideDestinationKind.Layer, result.Kind);
        Assert.AreEqual(BuiltInLayerIds.Slide, result.Layer!.Value.Value);
        Assert.IsFalse(result.IsExplicit);
    }

    [TestMethod]
    public void I153_a_stored_custom_layer_id_goes_to_that_layer()
    {
        SlideDestination result = PresentationDestinationResolver.Resolve("custom-lobby", WithLobby());

        Assert.AreEqual(SlideDestinationKind.Layer, result.Kind);
        Assert.AreEqual("custom-lobby", result.Layer!.Value.Value);
        Assert.IsTrue(result.IsExplicit);
    }

    [TestMethod]
    public void I153_a_legacy_announcements_id_goes_to_the_announcements_layer_with_its_payload_role()
    {
        SlideDestination result = PresentationDestinationResolver.Resolve("Announcements", WithLobby());

        Assert.AreEqual(BuiltInLayerIds.Announcements, result.Layer!.Value.Value);
        Assert.AreEqual(OutputLayerKind.Announcements, PresentationDestinationResolver.PayloadRole(result));
    }

    [TestMethod]
    public void I17_the_stage_only_ids_give_StageOnly_with_no_layer()
    {
        foreach (string id in new[] { PresentationDestinationResolver.StageOnlyLayerId, "STAGE-ONLY", OutputFeedIds.Stage })
        {
            SlideDestination result = PresentationDestinationResolver.Resolve(id, WithLobby());

            Assert.AreEqual(SlideDestinationKind.StageOnly, result.Kind, id);
            Assert.IsNull(result.Layer, id);
        }
    }

    [TestMethod]
    public void I153_I155_an_unknown_disabled_non_accepting_or_malformed_id_is_rejected_with_a_reason_and_never_moved()
    {
        LayerStackDefinition stack = WithLobby(l => l.Id.Value == "custom-lobby" ? l with { IsEnabled = false } : l);

        foreach (string id in new[] { "custom-gone", "custom-lobby", "props", "not a layer" })
        {
            SlideDestination result = PresentationDestinationResolver.Resolve(id, stack);

            Assert.AreEqual(SlideDestinationKind.Rejected, result.Kind, id);
            Assert.IsNull(result.Layer, id);
            Assert.IsFalse(string.IsNullOrWhiteSpace(result.Reason), id);
        }
    }

    [TestMethod]
    public void I153_a_disabled_default_slide_layer_rejects_a_take_without_a_stored_destination()
    {
        LayerStackDefinition stack = WithLobby(l => l.Id.Value == "slide" ? l with { IsEnabled = false } : l);

        Assert.AreEqual(SlideDestinationKind.Rejected, PresentationDestinationResolver.Resolve(null, stack).Kind);
    }

    [TestMethod]
    public void The_slide_menu_lists_enabled_slide_layers_then_stage_only_and_checks_the_current_one()
    {
        LayerStackDefinition stack = WithLobby();

        IReadOnlyList<LayerDestinationChoice> choices = PresentationDestinationResolver.SlideChoices(stack, "custom-lobby");

        CollectionAssert.AreEqual(
            new[] { "slide", "announcements", "custom-lobby", PresentationDestinationResolver.StageOnlyLayerId },
            choices.Select(c => c.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "custom-lobby" }, choices.Where(c => c.IsChecked).Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public void The_slide_menu_checks_the_default_layer_for_no_stored_destination_and_stage_only_for_stage_only()
    {
        LayerStackDefinition stack = WithLobby();

        Assert.AreEqual("slide", PresentationDestinationResolver.SlideChoices(stack, null).Single(c => c.IsChecked).Id);
        Assert.AreEqual(
            PresentationDestinationResolver.StageOnlyLayerId,
            PresentationDestinationResolver.SlideChoices(stack, "stage-only").Single(c => c.IsChecked).Id);
    }

    [TestMethod]
    public void The_slide_menu_drops_a_disabled_layer_and_checks_nothing_for_an_unavailable_stored_id()
    {
        LayerStackDefinition stack = WithLobby(l => l.Id.Value == "custom-lobby" ? l with { IsEnabled = false } : l);

        IReadOnlyList<LayerDestinationChoice> choices = PresentationDestinationResolver.SlideChoices(stack, "custom-lobby");

        Assert.IsFalse(choices.Any(c => c.Id == "custom-lobby"));
        Assert.IsFalse(choices.Any(c => c.IsChecked));
    }

    [TestMethod]
    public void The_media_menu_lists_enabled_layers_that_accept_the_content_with_the_built_in_media_layer_first()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
            [
                LayerTestStacks.Custom("custom-lobby", LayerContentKinds.Image),
                LayerTestStacks.Custom("custom-video", LayerContentKinds.Media),
                LayerTestStacks.Custom("custom-off", LayerContentKinds.Media),
            ],
            l => l.Id.Value == "custom-off" ? l with { IsEnabled = false } : l);

        CollectionAssert.AreEqual(
            new[] { "media", "custom-video" },
            PresentationDestinationResolver.MediaChoices(stack, isImage: false).Select(c => c.Id).ToArray());
        CollectionAssert.AreEqual(
            new[] { "media", "custom-lobby" },
            PresentationDestinationResolver.MediaChoices(stack, isImage: true).Select(c => c.Id).ToArray());
    }

    [TestMethod]
    public void The_header_label_names_a_non_default_destination_only()
    {
        LayerStackDefinition stack = WithLobby();

        Assert.IsNull(PresentationDestinationResolver.NonDefaultLabel(null, stack));
        Assert.IsNull(PresentationDestinationResolver.NonDefaultLabel("slide", stack));
        Assert.AreEqual("custom-lobby", PresentationDestinationResolver.NonDefaultLabel("custom-lobby", stack));
        Assert.AreEqual(PresentationDestinationResolver.StageOnlyLabel, PresentationDestinationResolver.NonDefaultLabel("stage-only", stack));
    }
}
