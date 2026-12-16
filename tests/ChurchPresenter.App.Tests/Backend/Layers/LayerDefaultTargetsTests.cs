using System.Text.Json;

using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.App.Tests.Backend.Layers;

/// <summary>Per-kind default target layer (C741): validation, edits, document, and resolution (I152, I153).</summary>
[TestClass]
public sealed class LayerDefaultTargetsTests
{
    private static readonly LayerId Lobby = new("custom-lobby");
    private static readonly LayerId LobbyMedia = new("custom-lobby-media");

    private static LayerStackDefinition WithCustom() =>
        LayerTestStacks.Build(
        [
            LayerTestStacks.Custom("custom-lobby", LayerContentKinds.Slide),
            LayerTestStacks.Custom("custom-lobby-media", LayerContentKinds.Media | LayerContentKinds.Image),
        ]);

    private static LayerStackResult TryWith(LayerStackDefinition stack, LayerContentKinds kind, LayerId layer) =>
        LayerStackDefinition.TryCreate(stack.Version, stack.VisualBottomToTop, stack.Audio, new Dictionary<LayerContentKinds, LayerId> { [kind] = layer });

    [TestMethod]
    public void C741_a_stack_has_no_default_targets_by_default() =>
        Assert.IsEmpty(LayerStackDefaults.CreateDefault().DefaultTargets);

    [TestMethod]
    public void C741_a_default_target_must_be_in_the_stack()
    {
        LayerStackResult result = TryWith(WithCustom(), LayerContentKinds.Slide, new LayerId("custom-gone"));

        Assert.AreEqual(LayerStackErrorCode.UnknownDefaultTarget, result.Error!.Code);
    }

    [TestMethod]
    public void C741_a_default_target_must_accept_the_kind()
    {
        Assert.AreEqual(LayerStackErrorCode.DefaultTargetNotAccepted, TryWith(WithCustom(), LayerContentKinds.Slide, new LayerId("props")).Error!.Code);
        Assert.AreEqual(LayerStackErrorCode.DefaultTargetNotAccepted, TryWith(WithCustom(), LayerContentKinds.Media, Lobby).Error!.Code);
    }

    [TestMethod]
    public void C741_a_kind_without_a_default_setting_is_refused()
    {
        LayerStackResult result = TryWith(WithCustom(), LayerContentKinds.Mask, new LayerId(BuiltInLayerIds.Mask));

        Assert.AreEqual(LayerStackErrorCode.InvalidDefaultTargetKind, result.Error!.Code);
    }

    [TestMethod]
    public void C741_SetDefaultTarget_stores_the_layer_and_adds_one_to_the_version()
    {
        LayerStackDefinition stack = WithCustom();

        LayerStackResult result = LayerStackEdits.SetDefaultTarget(stack, LayerContentKinds.Slide, Lobby);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(stack.Version + 1, result.Stack!.Version);
        Assert.AreEqual(Lobby, result.Stack.DefaultTargets[LayerContentKinds.Slide]);
        Assert.IsEmpty(stack.DefaultTargets);
    }

    [TestMethod]
    public void C741_SetDefaultTarget_to_null_or_the_built_in_layer_clears_the_entry()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Slide, Lobby).Stack!;

        Assert.IsEmpty(LayerStackEdits.SetDefaultTarget(set, LayerContentKinds.Slide, null).Stack!.DefaultTargets);
        Assert.IsEmpty(LayerStackEdits.SetDefaultTarget(set, LayerContentKinds.Slide, new LayerId(BuiltInLayerIds.Slide)).Stack!.DefaultTargets);
    }

    [TestMethod]
    public void C741_other_edits_keep_the_default_targets()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Slide, Lobby).Stack!;

        Assert.AreEqual(Lobby, LayerStackEdits.Rename(set, Lobby, "Lobby 2").Stack!.DefaultTargets[LayerContentKinds.Slide]);
        Assert.AreEqual(Lobby, LayerStackEdits.Move(set, Lobby, 0).Stack!.DefaultTargets[LayerContentKinds.Slide]);
    }

    [TestMethod]
    public void C741_removing_the_default_layer_resets_that_kind_in_the_same_edit()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Slide, Lobby).Stack!;
        set = LayerStackEdits.SetDefaultTarget(set, LayerContentKinds.Media, LobbyMedia).Stack!;

        LayerStackResult removed = LayerStackEdits.Remove(set, Lobby);

        Assert.IsTrue(removed.IsSuccess);
        Assert.IsFalse(removed.Stack!.DefaultTargets.ContainsKey(LayerContentKinds.Slide));
        Assert.AreEqual(LobbyMedia, removed.Stack.DefaultTargets[LayerContentKinds.Media]);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Slide), LayerTargetResolver.DefaultFor(removed.Stack, LayerContentKinds.Slide));
    }

    [TestMethod]
    public void C741_disabling_the_default_layer_keeps_the_setting()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Slide, Lobby).Stack!;

        LayerStackDefinition off = LayerStackEdits.SetEnabled(set, Lobby, false).Stack!;

        Assert.AreEqual(Lobby, off.DefaultTargets[LayerContentKinds.Slide]);
    }

    [TestMethod]
    public void C741_Resolve_uses_the_stack_default_when_the_cue_names_no_layer()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Slide, Lobby).Stack!;

        LayerTargetResult none = LayerTargetResolver.Resolve(set, LayerContentKinds.Slide, null);
        LayerTargetResult named = LayerTargetResolver.Resolve(set, LayerContentKinds.Slide, new LayerId(BuiltInLayerIds.Slide));

        Assert.AreEqual(Lobby, none.Layer);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Slide), named.Layer);
    }

    [TestMethod]
    public void C741_images_use_the_Media_default()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Media, LobbyMedia).Stack!;

        Assert.AreEqual(LobbyMedia, LayerTargetResolver.DefaultFor(set, LayerContentKinds.Image));
        Assert.AreEqual(LobbyMedia, LayerTargetResolver.DefaultFor(set, LayerContentKinds.Media));
    }

    [TestMethod]
    public void I153_a_disabled_default_gives_LayerDisabled_and_never_moves_the_take()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Slide, Lobby).Stack!;
        LayerStackDefinition off = LayerStackEdits.SetEnabled(set, Lobby, false).Stack!;

        LayerTargetResult result = LayerTargetResolver.Resolve(off, LayerContentKinds.Slide, null);

        Assert.IsNull(result.Layer);
        Assert.AreEqual(LayerTargetErrorCode.LayerDisabled, result.Error);
    }

    [TestMethod]
    public void C741_the_document_round_trips_default_targets()
    {
        LayerStackDefinition set = LayerStackEdits.SetDefaultTarget(WithCustom(), LayerContentKinds.Slide, Lobby).Stack!;

        LayerStackDocument document = LayerStackDocument.FromDefinition(set);
        LayerStackResult back = LayerStackDocument.ToDefinition(JsonSerializer.Deserialize<LayerStackDocument>(JsonSerializer.Serialize(document))!);

        Assert.AreEqual("custom-lobby", document.DefaultTargets!["Slide"]);
        Assert.IsTrue(back.IsSuccess);
        Assert.AreEqual(Lobby, back.Stack!.DefaultTargets[LayerContentKinds.Slide]);
    }

    [TestMethod]
    public void C741_a_stack_without_targets_writes_no_defaultTargets()
    {
        Assert.IsNull(LayerStackDocument.FromDefinition(LayerStackDefaults.CreateDefault()).DefaultTargets);
    }

    [TestMethod]
    public void C741_a_document_with_a_bad_default_target_is_InvalidDocument()
    {
        LayerStackDocument unknownKind = LayerStackDocument.FromDefinition(WithCustom());
        unknownKind.DefaultTargets = new Dictionary<string, string> { ["Banana"] = "custom-lobby" };
        LayerStackDocument unknownLayer = LayerStackDocument.FromDefinition(WithCustom());
        unknownLayer.DefaultTargets = new Dictionary<string, string> { ["Slide"] = "custom-gone" };
        LayerStackDocument duplicate = LayerStackDocument.FromDefinition(WithCustom());
        duplicate.DefaultTargets = new Dictionary<string, string> { ["Slide"] = "custom-lobby", ["slide"] = "custom-lobby" };

        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, LayerStackDocument.ToDefinition(unknownKind).Error!.Code);
        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, LayerStackDocument.ToDefinition(unknownLayer).Error!.Code);
        Assert.AreEqual(LayerStackErrorCode.InvalidDocument, LayerStackDocument.ToDefinition(duplicate).Error!.Code);
    }
}
