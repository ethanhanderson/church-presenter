using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Layers;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>
/// The edits and rows of Settings > Screens > Layers (C736), over the real <see cref="LayerStackService"/> and real files.
/// The host view model only wraps <see cref="LayerStackEditor"/>.
/// </summary>
[TestClass]
public sealed class LayerStackEditorTests
{
    private static async Task<(LayerStackEditor Editor, LayerStackService Service)> CreateAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Configurations"));
        var config = new SharedConfigService(TestContentPaths.Create(root), NullLogger<SharedConfigService>.Instance);
        await config.LoadAsync();
        var service = new LayerStackService(config, NullLogger<LayerStackService>.Instance);
        return (new LayerStackEditor(service), service);
    }

    private static LayerContentChoice Choice(string label) =>
        LayerStackEditor.ContentChoices.Single(choice => choice.Label == label);

    [TestMethod]
    public async Task C736_an_added_layer_appears_directly_below_Mask_with_a_generated_id()
    {
        var (editor, service) = await CreateAsync();

        LayerStackResult result = await editor.AddAsync("Lobby Slides", Choice("Slides"), visibleInNewLooks: true);

        Assert.IsTrue(result.IsSuccess);
        IReadOnlyList<LayerRow> rows = editor.Rows();
        Assert.AreEqual(BuiltInLayerIds.Mask, rows[0].Id.Value);
        Assert.AreEqual("custom-lobby-slides-1", rows[1].Id.Value);
        Assert.AreEqual("Lobby Slides", rows[1].Layer.Name);
        Assert.IsTrue(LayerId.IsValidCustom(rows[1].Id.Value));
        Assert.AreEqual(BuiltInLayerIds.Audio, rows[^1].Id.Value);
        Assert.AreEqual(2, service.Current.Version);
    }

    [TestMethod]
    public async Task C736_two_names_with_one_slug_get_different_ids_and_a_repeated_name_is_refused()
    {
        var (editor, _) = await CreateAsync();

        await editor.AddAsync("Banner", Choice("Props"), visibleInNewLooks: false);
        LayerStackResult repeated = await editor.AddAsync("banner", Choice("Props"), visibleInNewLooks: false);
        LayerStackResult second = await editor.AddAsync("Banner!", Choice("Props"), visibleInNewLooks: false);

        Assert.AreEqual(LayerStackErrorCode.DuplicateName, repeated.Error!.Code);

        Assert.IsTrue(second.IsSuccess);
        Assert.AreSequenceEqual(
            new[] { "custom-banner-2", "custom-banner-1" },
            editor.Rows().Where(static row => !row.Layer.IsBuiltIn).Select(static row => row.Id.Value));
        Assert.IsFalse(editor.Rows().First(static row => !row.Layer.IsBuiltIn).Layer.VisibleByDefaultInLooks);
    }

    [TestMethod]
    public void C736_a_long_or_symbol_only_name_still_gives_a_valid_id()
    {
        LayerStackDefinition stack = LayerStackDefaults.CreateDefault();

        Assert.IsTrue(LayerId.IsValidCustom(LayerStackEditor.NewId(stack, new string('a', 120)).Value));
        Assert.IsTrue(LayerId.IsValidCustom(LayerStackEditor.NewId(stack, "!!! ???").Value));
        Assert.IsTrue(LayerId.IsValidCustom(LayerStackEditor.NewId(stack, string.Empty).Value));
    }

    [TestMethod]
    public async Task C736_only_a_custom_layer_offers_delete_and_a_built_in_delete_is_refused()
    {
        var (editor, _) = await CreateAsync();
        await editor.AddAsync("Extra", Choice("Messages"), visibleInNewLooks: true);

        IReadOnlyList<LayerRow> rows = editor.Rows();
        Assert.IsTrue(rows.Single(static row => !row.Layer.IsBuiltIn).CanDelete);
        Assert.IsFalse(rows.Where(static row => row.Layer.IsBuiltIn).Any(static row => row.CanDelete));

        LayerStackResult refused = await editor.RemoveAsync(new LayerId(BuiltInLayerIds.Slide));
        Assert.AreEqual(LayerStackErrorCode.BuiltInChanged, refused.Error!.Code);
        Assert.IsFalse(string.IsNullOrWhiteSpace(LayerStackEditor.Describe(refused.Error)));
    }

    [TestMethod]
    public async Task C736_Mask_has_no_move_the_layer_below_it_cannot_move_up_and_the_audio_lane_has_only_the_toggle()
    {
        var (editor, _) = await CreateAsync();

        IReadOnlyList<LayerRow> rows = editor.Rows();

        Assert.IsFalse(rows[0].CanMoveUp || rows[0].CanMoveDown);
        Assert.IsFalse(rows[1].CanMoveUp);
        Assert.IsTrue(rows[1].CanMoveDown);
        Assert.IsFalse(rows[^2].CanMoveDown);
        LayerRow audio = rows[^1];
        Assert.IsTrue(audio.IsAudio);
        Assert.IsFalse(audio.CanDelete || audio.CanRename || audio.CanMoveUp || audio.CanMoveDown || audio.CanEditAppearance);
    }

    [TestMethod]
    public async Task C736_move_up_swaps_with_the_layer_above_and_never_passes_Mask()
    {
        var (editor, _) = await CreateAsync();
        List<string> before = editor.Rows().Select(static row => row.Id.Value).ToList();

        LayerStackResult moved = await editor.MoveAsync(new LayerId(before[2]), towardTop: true);
        LayerStackResult pastMask = await editor.MoveAsync(new LayerId(before[2]), towardTop: true);

        Assert.IsTrue(moved.IsSuccess);
        Assert.AreEqual(before[2], editor.Rows()[1].Id.Value);
        Assert.AreEqual(before[1], editor.Rows()[2].Id.Value);
        Assert.IsFalse(pastMask.IsSuccess);
        Assert.AreEqual(BuiltInLayerIds.Mask, editor.Rows()[0].Id.Value);
    }

    [TestMethod]
    public async Task C736_a_toggle_applies_SetEnabled_and_raises_Changed_after_the_save()
    {
        var (editor, service) = await CreateAsync();
        LayerStackChangedEventArgs? seen = null;
        service.Changed += (_, args) => seen = args;

        LayerStackResult result = await editor.SetEnabledAsync(new LayerId(BuiltInLayerIds.Props), enabled: false);

        Assert.IsTrue(result.IsSuccess);
        Assert.IsFalse(service.Current.Find(new LayerId(BuiltInLayerIds.Props))!.IsEnabled);
        Assert.IsNotNull(seen);
        Assert.IsFalse(editor.Rows().Single(static row => row.Id.Value == BuiltInLayerIds.Props).Layer.IsEnabled);
    }

    [TestMethod]
    public async Task C736_the_audio_lane_can_be_turned_off()
    {
        var (editor, service) = await CreateAsync();

        LayerStackResult result = await editor.SetEnabledAsync(service.Current.Audio.Id, enabled: false);

        Assert.IsTrue(result.IsSuccess);
        Assert.IsFalse(service.Current.Audio.IsEnabled);
    }

    [TestMethod]
    public async Task C736_an_error_gives_a_plain_message_and_leaves_the_stack_as_it_was()
    {
        var (editor, service) = await CreateAsync();
        int version = service.Current.Version;

        LayerStackResult blank = await editor.RenameAsync(new LayerId(BuiltInLayerIds.Slide), "   ");
        LayerStackResult opacity = await editor.SetOpacityAsync(new LayerId(BuiltInLayerIds.Slide), 1.5);
        LayerStackResult missing = await editor.SetEnabledAsync(new LayerId("custom-gone-1"), enabled: true);

        Assert.AreEqual(LayerStackErrorCode.EmptyName, blank.Error!.Code);
        Assert.AreEqual("Enter a name for the layer.", LayerStackEditor.Describe(blank.Error));
        Assert.AreEqual(LayerStackErrorCode.OpacityOutOfRange, opacity.Error!.Code);
        Assert.AreEqual(LayerStackErrorCode.UnknownLayer, missing.Error!.Code);
        Assert.AreEqual(version, service.Current.Version);
    }

    [TestMethod]
    public void C736_every_error_code_has_its_own_message()
    {
        foreach (LayerStackErrorCode code in Enum.GetValues<LayerStackErrorCode>())
        {
            string text = LayerStackEditor.Describe(new LayerStackError(code, null, "raw"));
            Assert.AreNotEqual("raw", text, $"{code} has no plain message.");
        }
    }

    [TestMethod]
    public async Task C736_appearance_edits_keep_the_other_two_values()
    {
        var (editor, service) = await CreateAsync();
        var slide = new LayerId(BuiltInLayerIds.Slide);

        await editor.SetBlendModeAsync(slide, LayerBlendMode.Screen);
        await editor.SetDefaultTransitionAsync(slide, "fade");
        await editor.SetOpacityAsync(slide, 0.5);

        LayerDefinition layer = service.Current.Find(slide)!;
        Assert.AreEqual(0.5, layer.Opacity);
        Assert.AreEqual(LayerBlendMode.Screen, layer.BlendMode);
        Assert.AreEqual("fade", layer.DefaultTransitionId);

        await editor.SetDefaultTransitionAsync(slide, null);
        Assert.IsNull(service.Current.Find(slide)!.DefaultTransitionId);
    }

    [TestMethod]
    public async Task C736_the_media_link_offers_media_layers_only_and_can_be_cleared()
    {
        var (editor, service) = await CreateAsync();
        await editor.AddAsync("Overlay media", Choice("Media and images"), visibleInNewLooks: true);
        var slide = new LayerId(BuiltInLayerIds.Slide);

        IReadOnlyList<LayerDefinition> targets = editor.MediaTargets(slide);
        Assert.IsTrue(editor.Rows().Single(row => row.Id == slide).ShowsMediaLink);
        Assert.IsFalse(editor.Rows().Single(static row => row.Id.Value == BuiltInLayerIds.Props).ShowsMediaLink);
        Assert.AreSequenceEqual(
            new[] { "custom-overlay-media-1", BuiltInLayerIds.Media },
            targets.Select(static layer => layer.Id.Value));

        LayerStackResult set = await editor.SetSlideMediaLayerAsync(slide, targets[0].Id);
        Assert.IsTrue(set.IsSuccess);
        Assert.AreEqual(targets[0].Id, service.Current.Find(slide)!.SlideMediaLayerId);

        await editor.SetSlideMediaLayerAsync(slide, null);
        Assert.IsNull(service.Current.Find(slide)!.SlideMediaLayerId);

        LayerStackResult bad = await editor.SetSlideMediaLayerAsync(slide, new LayerId(BuiltInLayerIds.Props));
        Assert.AreEqual(LayerStackErrorCode.InvalidSlideMediaLayer, bad.Error!.Code);
    }

    [TestMethod]
    public async Task C736_removing_a_media_layer_clears_the_link_that_pointed_to_it()
    {
        var (editor, service) = await CreateAsync();
        await editor.AddAsync("Overlay media", Choice("Media and images"), visibleInNewLooks: true);
        var slide = new LayerId(BuiltInLayerIds.Slide);
        await editor.SetSlideMediaLayerAsync(slide, new LayerId("custom-overlay-media-1"));

        LayerStackResult removed = await editor.RemoveAsync(new LayerId("custom-overlay-media-1"));

        Assert.IsTrue(removed.IsSuccess);
        Assert.IsNull(service.Current.Find(slide)!.SlideMediaLayerId);
    }

    [TestMethod]
    public async Task C736_a_rename_keeps_the_id()
    {
        var (editor, service) = await CreateAsync();
        await editor.AddAsync("Old", Choice("Slides"), visibleInNewLooks: true);

        LayerStackResult result = await editor.RenameAsync(new LayerId("custom-old-1"), "  New name ");

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual("New name", service.Current.Find(new LayerId("custom-old-1"))!.Name);
    }

    [TestMethod]
    public async Task C736_too_many_custom_layers_gives_the_limit_message()
    {
        var (editor, _) = await CreateAsync();
        for (int i = 0; i < LayerStackDefinition.MaxCustomLayers; i++)
            Assert.IsTrue((await editor.AddAsync($"Extra {i}", Choice("Slides"), true)).IsSuccess);

        LayerStackResult over = await editor.AddAsync("Extra over", Choice("Slides"), true);

        Assert.AreEqual(LayerStackErrorCode.TooManyCustomLayers, over.Error!.Code);
        StringAssert.Contains(LayerStackEditor.Describe(over.Error), "16");
    }

    [TestMethod]
    public async Task C736_after_a_refused_edit_the_rows_still_show_the_stored_values()
    {
        var (editor, service) = await CreateAsync();
        var slide = new LayerId(BuiltInLayerIds.Slide);
        await editor.SetBlendModeAsync(slide, LayerBlendMode.Add);

        LayerStackResult refused = await editor.SetOpacityAsync(slide, double.NaN);

        // The page asks the rows again after a refusal, so the controls return to these stored values.
        Assert.IsFalse(refused.IsSuccess);
        LayerRow row = editor.Rows().Single(r => r.Id == slide);
        Assert.AreEqual(1.0, row.Layer.Opacity);
        Assert.AreEqual(LayerBlendMode.Add, row.Layer.BlendMode);
        Assert.IsTrue(row.Layer.IsEnabled);
        Assert.AreEqual(2, service.Current.Version);
    }
}
