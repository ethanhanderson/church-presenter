using System.Text.Json;

using ChurchPresenter.App.Tests.Backend.Layers;
using ChurchPresenter.App.Tests.Schemas;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Rendering;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Media;

/// <summary>Library media end behavior, role, and stored destination (C737, C743, I153).</summary>
[TestClass]
public sealed class LibraryMediaAuthoringTests
{
    [TestMethod]
    [DataRow(MediaEndChoice.HoldLastFrame)]
    [DataRow(MediaEndChoice.Clear)]
    [DataRow(MediaEndChoice.FadeToClear)]
    [DataRow(MediaEndChoice.Loop)]
    [DataRow(MediaEndChoice.PlayNext)]
    public void Every_end_choice_round_trips_through_the_cue_defaults(MediaEndChoice choice)
    {
        MediaCueDefaults defaults = new() { Loop = true, EndBehavior = "fadeToClear", PlayNext = true };

        MediaEndChoices.Apply(defaults, choice);

        Assert.AreEqual(choice, MediaEndChoices.Of(defaults));
        Assert.AreEqual(choice == MediaEndChoice.Loop, defaults.Loop);
        Assert.AreEqual(choice == MediaEndChoice.PlayNext, defaults.PlayNext);
    }

    [TestMethod]
    public void An_unknown_end_behavior_or_role_text_gives_the_default()
    {
        MediaCueDefaults defaults = new() { EndBehavior = "explode", Role = "midground" };

        Assert.AreEqual(MediaEndBehavior.HoldLastFrame, defaults.ResolveEndBehavior());
        Assert.AreEqual(MediaCueRole.Background, defaults.ResolveRole());
        Assert.AreEqual(MediaCueRole.Foreground, new MediaCueDefaults { Role = "Foreground" }.ResolveRole());
    }

    [TestMethod]
    public void Clone_copies_the_new_fields()
    {
        MediaCueDefaults copy = new MediaCueDefaults { EndBehavior = "clearAfterLastFrame", Role = "foreground", PlayNext = true }.Clone();

        Assert.AreEqual("clearAfterLastFrame", copy.EndBehavior);
        Assert.AreEqual("foreground", copy.Role);
        Assert.IsTrue(copy.PlayNext);
    }

    [TestMethod]
    public void A_default_item_writes_none_of_the_new_fields_and_still_matches_the_schema()
    {
        string json = JsonSerializer.Serialize(new MediaLibraryIndex { Items = [new MediaLibraryItem { Id = "m1", Path = "Media/Files/a.mp4", Type = "video" }] }, WriteOptions);

        Assert.IsFalse(json.Contains("endBehavior", StringComparison.Ordinal));
        Assert.IsFalse(json.Contains("destinationLayerId", StringComparison.Ordinal));
        Assert.IsEmpty(SchemaSet.Validate("media.index.schema.json", json));
    }

    [TestMethod]
    public async Task A_stored_destination_end_behavior_and_role_persist_and_match_the_schema()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var source = Path.Combine(root, "source.mp4");
        await File.WriteAllTextAsync(source, "media");
        var service = new MediaLibraryService(paths, NullLogger<MediaLibraryService>.Instance);
        var item = await service.AddRootItemAsync(source);
        item.CueDefaults.EndBehavior = "clearAfterLastFrame";
        item.CueDefaults.Role = "foreground";

        Assert.IsTrue(await service.UpdateItemCueDefaultsAsync(null, item.Id, item.CueDefaults));
        Assert.IsTrue(await service.UpdateItemDestinationAsync(null, item.Id, " custom-lobby-media "));

        var stored = (await service.GetRootItemsAsync()).Single();
        Assert.AreEqual("custom-lobby-media", stored.DestinationLayerId);
        Assert.AreEqual(MediaEndBehavior.ClearAfterLastFrame, stored.CueDefaults.ResolveEndBehavior());
        Assert.AreEqual(MediaCueRole.Foreground, stored.CueDefaults.ResolveRole());
        Assert.IsEmpty(SchemaSet.Validate("media.index.schema.json", await File.ReadAllTextAsync(paths.GetMediaIndexPath())));

        Assert.IsTrue(await service.UpdateItemDestinationAsync(null, item.Id, null));
        Assert.IsNull((await service.GetRootItemsAsync()).Single().DestinationLayerId, "Default layer clears the stored destination");
        Assert.IsFalse(await service.UpdateItemDestinationAsync(null, "ghost", "media"));
    }

    [TestMethod]
    public void PrepareMediaCue_freezes_the_end_behavior_role_and_play_next_into_the_payload()
    {
        var tempPath = Path.GetTempFileName();
        try
        {
            MediaLibraryItem item = new()
            {
                Id = "m1",
                Name = "Intro",
                Path = "Media/Files/intro.mp4",
                Type = "video",
                CueDefaults = new MediaCueDefaults { Loop = false, PlayNext = true, EndBehavior = "fadeToClear", Role = "foreground" },
            };
            FakeMediaLibraryService library = new() { ResolveStoredMediaPathHandler = _ => tempPath };
            CuePreparationService service = new(new FakeShowSessionCache(), new FakePresentationDocumentService(), library);

            PreparedMediaCue? prepared = service.PrepareMediaCue(item);

            Assert.IsNotNull(prepared);
            Assert.AreEqual(MediaEndBehavior.FadeToClear, prepared.Media.EndBehavior);
            Assert.AreEqual(MediaCueRole.Foreground, prepared.Media.Role);
            Assert.IsTrue(prepared.Media.PlayNext);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    [TestMethod]
    public void PrepareMediaCue_without_authored_fields_keeps_hold_and_background()
    {
        var tempPath = Path.GetTempFileName();
        try
        {
            FakeMediaLibraryService library = new() { ResolveStoredMediaPathHandler = _ => tempPath };
            CuePreparationService service = new(new FakeShowSessionCache(), new FakePresentationDocumentService(), library);

            PreparedMediaCue prepared = service.PrepareMediaCue(new MediaLibraryItem { Id = "m1", Path = "a.mp4", Type = "video" })!;

            Assert.AreEqual(MediaEndBehavior.HoldLastFrame, prepared.Media.EndBehavior);
            Assert.AreEqual(MediaCueRole.Background, prepared.Media.Role);
            Assert.IsFalse(prepared.Media.PlayNext);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    [TestMethod]
    public void An_explicit_layer_wins_over_the_stored_destination()
    {
        Assert.IsTrue(MediaDestinationResolver.TryChooseTarget("custom-a", new LayerId("custom-b"), out LayerId? target, out string? error));
        Assert.AreEqual(new LayerId("custom-b"), target);
        Assert.IsNull(error);
    }

    [TestMethod]
    public void A_stored_destination_becomes_the_target_and_nothing_stored_leaves_the_media_kind_to_decide()
    {
        Assert.IsTrue(MediaDestinationResolver.TryChooseTarget("custom-lobby-media", null, out LayerId? stored, out _));
        Assert.AreEqual(new LayerId("custom-lobby-media"), stored);

        Assert.IsTrue(MediaDestinationResolver.TryChooseTarget("  ", null, out LayerId? none, out _));
        Assert.IsNull(none);
    }

    [TestMethod]
    public void A_stored_destination_that_is_not_a_layer_id_rejects_and_never_falls_back()
    {
        Assert.IsFalse(MediaDestinationResolver.TryChooseTarget("Lower Third", null, out LayerId? target, out string? error));
        Assert.IsNull(target);
        StringAssert.Contains(error, "Lower Third");
    }

    [TestMethod]
    public void The_play_on_layer_menu_checks_the_stored_layer_and_lists_Default_layer_first()
    {
        LayerStackDefinition stack = LayerTestStacks.Build([LayerTestStacks.Custom("custom-lobby-media", LayerContentKinds.Media | LayerContentKinds.Image)]);

        var none = MediaDestinationResolver.Choices(stack, isImage: false, isAudio: false, null);
        var stored = MediaDestinationResolver.Choices(stack, isImage: false, isAudio: false, "custom-lobby-media");

        Assert.AreEqual(MediaDestinationResolver.DefaultLayerLabel, none[0].Label);
        Assert.AreEqual(1, none.Count(choice => choice.IsChecked));
        Assert.IsTrue(none[0].IsChecked);
        Assert.AreEqual("custom-lobby-media", stored.Single(choice => choice.IsChecked).Id);
        Assert.IsFalse(stored[0].IsChecked);
    }

    [TestMethod]
    public void A_stored_layer_that_is_off_or_missing_checks_no_entry_and_audio_has_no_entries()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
            [LayerTestStacks.Custom("custom-lobby-media", LayerContentKinds.Media | LayerContentKinds.Image)],
            change: layer => layer.Id == new LayerId("custom-lobby-media") ? layer with { IsEnabled = false } : layer);

        Assert.IsFalse(MediaDestinationResolver.Choices(stack, false, false, "custom-lobby-media").Any(choice => choice.IsChecked), "an off layer is not listed");
        Assert.IsFalse(MediaDestinationResolver.Choices(stack, false, false, "custom-gone").Any(choice => choice.IsChecked));
        Assert.IsEmpty(MediaDestinationResolver.Choices(stack, false, true, null));
    }

    [TestMethod]
    public void A_stored_destination_on_a_layer_that_is_off_is_rejected_by_the_target_resolver_and_never_moved()
    {
        LayerStackDefinition stack = LayerTestStacks.Build(
            [LayerTestStacks.Custom("custom-lobby-media", LayerContentKinds.Media | LayerContentKinds.Image)],
            change: layer => layer.Id == new LayerId("custom-lobby-media") ? layer with { IsEnabled = false } : layer);
        MediaDestinationResolver.TryChooseTarget("custom-lobby-media", null, out LayerId? target, out _);

        LayerTargetResult off = LayerTargetResolver.Resolve(stack, LayerContentKinds.Media, target);
        LayerTargetResult missing = LayerTargetResolver.Resolve(stack, LayerContentKinds.Media, new LayerId("custom-gone"));

        Assert.AreEqual(LayerTargetErrorCode.LayerDisabled, off.Error);
        Assert.AreEqual(LayerTargetErrorCode.UnknownLayer, missing.Error);
        Assert.IsNull(off.Layer);
    }

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
