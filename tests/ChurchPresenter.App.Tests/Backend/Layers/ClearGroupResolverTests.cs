using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Clear group and Clear All resolution (I158).</summary>
[TestClass]
public sealed class ClearGroupResolverTests
{
    private static string[] Resolve(LayerStackDefinition stack, OutputLookClearGroupDefinition group) =>
        ClearGroupResolver.Resolve(group, stack).Select(static l => l.Value).ToArray();

    private static LayerStackDefinition RichStack() => LayerTestStacks.Build(
    [
        LayerTestStacks.Custom("custom-slides", LayerContentKinds.Slide),
        LayerTestStacks.Custom("custom-stills", LayerContentKinds.Image),
        LayerTestStacks.Custom("custom-cam", LayerContentKinds.LiveVideo),
        LayerTestStacks.Custom("custom-props", LayerContentKinds.Prop) with { Occupancy = LayerOccupancy.Multi },
        LayerTestStacks.Custom("custom-msgs", LayerContentKinds.Message) with { Occupancy = LayerOccupancy.Multi },
    ]);

    [TestMethod]
    public void I158_scopes_expand_to_built_in_layers_in_stack_order_with_audio_last()
    {
        var group = new OutputLookClearGroupDefinition
        {
            Scopes = [OutputClearScope.Music, OutputClearScope.Presentation, OutputClearScope.Messages],
        };

        CollectionAssert.AreEqual(new[] { "slide", "messages", "audio" }, Resolve(LayerTestStacks.Build(), group));
    }

    [TestMethod]
    public void I158_presentation_includes_custom_layers_that_accept_slide()
    {
        var group = new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.Presentation] };

        CollectionAssert.AreEqual(new[] { "slide", "custom-slides" }, Resolve(RichStack(), group));
    }

    [TestMethod]
    public void I158_announcements_map_to_the_built_in_layer_only()
    {
        var group = new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.Announcements] };

        CollectionAssert.AreEqual(new[] { "announcements" }, Resolve(RichStack(), group));
    }

    [TestMethod]
    public void I158_presentation_media_includes_media_image_layers_and_the_audio_lane()
    {
        var group = new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.PresentationMedia] };

        CollectionAssert.AreEqual(new[] { "media", "custom-stills", "audio" }, Resolve(RichStack(), group));
    }

    [TestMethod]
    public void I158_video_input_props_and_messages_include_matching_custom_layers()
    {
        LayerStackDefinition stack = RichStack();

        CollectionAssert.AreEqual(new[] { "live-video", "custom-cam" }, Resolve(stack, new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.VideoInput] }));
        CollectionAssert.AreEqual(new[] { "props", "custom-props" }, Resolve(stack, new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.Props] }));
        CollectionAssert.AreEqual(new[] { "messages", "custom-msgs" }, Resolve(stack, new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.Messages] }));
    }

    [TestMethod]
    public void I158_music_and_audio_effects_both_map_to_the_one_audio_lane()
    {
        var group = new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.Music, OutputClearScope.AudioEffects] };

        CollectionAssert.AreEqual(new[] { "audio" }, Resolve(RichStack(), group));
    }

    [TestMethod]
    public void I158_an_explicit_custom_id_is_normalized_and_kept_once()
    {
        var group = new OutputLookClearGroupDefinition { Layers = ["Custom-Slides", "custom-slides"] };

        CollectionAssert.AreEqual(new[] { "custom-slides" }, Resolve(RichStack(), group));
    }

    [TestMethod]
    public void I158_unknown_ids_and_mask_are_dropped_without_error()
    {
        var group = new OutputLookClearGroupDefinition { Layers = ["custom-gone", "mask", "props"] };

        CollectionAssert.AreEqual(new[] { "props" }, Resolve(RichStack(), group));
    }

    [TestMethod]
    public void I158_disabled_layers_are_included()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(change: l => l.Id.Value == "props" ? l with { IsEnabled = false } : l);
        var group = new OutputLookClearGroupDefinition { Scopes = [OutputClearScope.Props] };

        CollectionAssert.AreEqual(new[] { "props" }, Resolve(stack, group));
    }

    [TestMethod]
    public void I158_clear_all_excludes_mask_and_includes_disabled_layers_and_audio()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
            [LayerTestStacks.Custom("custom-lobby", LayerContentKinds.Slide)],
            layer => layer.Id.Value == "props" ? layer with { IsEnabled = false } : layer);

        var layers = ClearGroupResolver.ClearAll(stack).Select(static l => l.Value).ToArray();

        Assert.IsFalse(layers.Contains("mask"));
        Assert.IsTrue(layers.Contains("props"));
        Assert.IsTrue(layers.Contains("custom-lobby"));
        Assert.AreEqual("audio", layers[^1]);
    }
}
