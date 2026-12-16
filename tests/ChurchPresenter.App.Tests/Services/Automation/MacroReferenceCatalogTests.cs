using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Automation;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>Contract tests for <see cref="MacroReferenceCatalog"/> (C811, I161, I167): read-only, case-insensitive, never throws for a blank id.</summary>
[TestClass]
public sealed class MacroReferenceCatalogTests
{
    [TestMethod]
    public async Task Layers_resolve_through_the_stack_including_legacy_spellings_and_disabled_state()
    {
        (MacroReferenceCatalog catalog, SharedConfigService config, FakeLayerStackService stack) = await CreateAsync();
        _ = config;

        Assert.IsTrue(catalog.LayerExists("slide"));
        Assert.IsTrue(catalog.LayerExists("SLIDE"));
        Assert.IsTrue(catalog.LayerExists("live_video"));
        Assert.IsFalse(catalog.LayerExists("custom-missing"));
        Assert.IsTrue(catalog.LayerEnabled("slide"));
        Assert.IsFalse(catalog.LayerEnabled("custom-missing"));

        LayerStackResult disabled = LayerStackEdits.SetEnabled(stack.Current, new LayerId("slide"), false);
        stack.Replace(disabled.Stack!);

        Assert.IsTrue(catalog.LayerExists("slide"), "A disabled layer still exists.");
        Assert.IsFalse(catalog.LayerEnabled("slide"), "The catalog reads the current stack on every call.");
    }

    [TestMethod]
    public async Task Show_references_match_ids_case_insensitively()
    {
        (MacroReferenceCatalog catalog, SharedConfigService config, _) = await CreateAsync();
        config.Show.Messages.Add(new ShowMessageDefinition { Id = "Welcome", Name = "Welcome" });
        config.Show.Props.Add(new ShowPropDefinition { Id = "Bug", Name = "Bug" });
        config.Show.Timers.Add(new ShowTimerDefinition { Id = "Countdown", Name = "Countdown" });

        Assert.IsTrue(catalog.MessageExists("welcome"));
        Assert.IsTrue(catalog.PropExists("BUG"));
        Assert.IsTrue(catalog.TimerExists("countdown"));
        Assert.IsFalse(catalog.MessageExists("bug"));
        Assert.IsFalse(catalog.PropExists("welcome"));
        Assert.IsFalse(catalog.TimerExists("nope"));
    }

    [TestMethod]
    public async Task Looks_clear_groups_and_stage_references_read_the_output_and_stage_configuration()
    {
        (MacroReferenceCatalog catalog, SharedConfigService config, _) = await CreateAsync();
        config.Output.Looks.Add(new OutputLookDefinition
        {
            Id = "Worship",
            Name = "Worship",
            ClearGroups = [new OutputLookClearGroupDefinition { Id = "Announcements", Name = "Announcements" }],
        });
        config.Output.LogicalScreens.Add(new LogicalScreenDefinition { Id = "Stage-1", Name = "Stage", Kind = "stage" });
        config.Output.LogicalScreens.Add(new LogicalScreenDefinition { Id = "Main", Name = "Main", Kind = "audience" });
        config.Stage.Layouts.Add(new StageLayout { Id = "Confidence", Name = "Confidence" });

        Assert.IsTrue(catalog.LookExists("worship"));
        Assert.IsFalse(catalog.LookExists("sermon"));
        Assert.IsTrue(catalog.ClearGroupExists("announcements"));
        Assert.IsFalse(catalog.ClearGroupExists("worship"));
        Assert.IsTrue(catalog.StageScreenExists("stage-1"));
        Assert.IsFalse(catalog.StageScreenExists("main"), "An audience screen is not a stage screen.");
        Assert.IsTrue(catalog.StageLayoutExists("stage-1", "confidence"));
        Assert.IsFalse(catalog.StageLayoutExists("main", "confidence"));
        Assert.IsFalse(catalog.StageLayoutExists("stage-1", "missing"));
    }

    [TestMethod]
    public async Task Live_input_asks_the_live_input_catalog()
    {
        (MacroReferenceCatalog catalog, _, _) = await CreateAsync();

        Assert.IsTrue(catalog.LiveInputExists(LiveInputCatalog.DefaultCameraId));
        Assert.IsTrue(catalog.LiveInputExists("CAMERA:DEFAULT"));
        Assert.IsFalse(catalog.LiveInputExists("camera:missing"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public async Task A_null_empty_or_white_space_id_returns_false_and_never_throws(string? id)
    {
        (MacroReferenceCatalog catalog, SharedConfigService config, _) = await CreateAsync();
        config.Show.Messages.Add(new ShowMessageDefinition { Id = string.Empty });
        config.Output.Looks.Add(new OutputLookDefinition { Id = string.Empty });

        Assert.IsFalse(catalog.LayerExists(id!));
        Assert.IsFalse(catalog.LayerEnabled(id!));
        Assert.IsFalse(catalog.ClearGroupExists(id!));
        Assert.IsFalse(catalog.LookExists(id!));
        Assert.IsFalse(catalog.StageScreenExists(id!));
        Assert.IsFalse(catalog.StageLayoutExists(id!, id!));
        Assert.IsFalse(catalog.TimerExists(id!));
        Assert.IsFalse(catalog.MessageExists(id!));
        Assert.IsFalse(catalog.PropExists(id!));
        Assert.IsFalse(catalog.LiveInputExists(id!));
    }

    [TestMethod]
    public async Task Playlists_and_rows_resolve_through_the_in_memory_content_catalog()
    {
        (MacroReferenceCatalog catalog, _, _) = await CreateAsync();
        Catalog.Catalog.Playlists.Add(new PlaylistDto { Id = "Sunday", Items = [new PresentationRefDto { ItemId = "row-1", Path = "Presentations/Song" }] });

        Assert.IsTrue(catalog.PlaylistExists("sunday"));
        Assert.IsTrue(catalog.PlaylistItemExists("SUNDAY", "ROW-1"));
        Assert.IsFalse(catalog.PlaylistItemExists("sunday", "row-2"));
        Assert.IsFalse(catalog.PlaylistExists("missing"));
    }

    [TestMethod]
    public async Task Media_items_resolve_from_the_snapshot_that_RefreshMediaAsync_fills()
    {
        (MacroReferenceCatalog catalog, _, _) = await CreateAsync();
        Media.GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([new MediaLibraryItem { Id = "clip-1" }]);

        Assert.IsFalse(catalog.MediaItemExists("clip-1"), "before the first refresh the snapshot is empty");
        await catalog.RefreshMediaAsync();
        Assert.IsTrue(catalog.MediaItemExists("CLIP-1"));
    }

    [TestMethod]
    public async Task Audio_cues_resolve_from_the_stored_audio_playlists()
    {
        (MacroReferenceCatalog catalog, SharedConfigService config, _) = await CreateAsync();
        config.Show.AudioPlaylists.Add(new ShowAudioPlaylistDefinition { Id = "bgm", ItemIds = ["Track-1"] });

        Assert.IsTrue(catalog.AudioCueExists("track-1"));
        Assert.IsFalse(catalog.AudioCueExists("track-2"));
        Assert.IsFalse(catalog.AudioCueExists(" "));
    }

    [TestMethod]
    public async Task Layer_role_comes_from_the_layer_stack()
    {
        (MacroReferenceCatalog catalog, _, _) = await CreateAsync();

        Assert.AreEqual(ChurchPresenter.Backend.Rendering.OutputLayerKind.Slide, catalog.LayerRole("slide"));
        Assert.IsNull(catalog.LayerRole("custom-missing"));
        Assert.IsNull(catalog.LayerRole(""));
    }

    [TestMethod]
    public async Task Layer_role_of_a_custom_layer_is_derived_from_what_it_accepts()
    {
        (MacroReferenceCatalog catalog, _, FakeLayerStackService stack) = await CreateAsync();
        LayerStackResult added = LayerStackEdits.AddCustom(stack.Current, new LayerId("custom-lower"), "Lower", LayerContentKinds.Media, LayerOccupancy.Single, 0);
        stack.Replace(added.Stack!);

        Assert.AreEqual(ChurchPresenter.Backend.Rendering.OutputLayerKind.Media, catalog.LayerRole("custom-lower"));
    }

    [TestMethod]
    public async Task A_failed_media_refresh_keeps_the_previous_snapshot_and_cancellation_is_rethrown()
    {
        (MacroReferenceCatalog catalog, _, _) = await CreateAsync();
        Media.GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([new MediaLibraryItem { Id = "clip-1" }]);
        await catalog.RefreshMediaAsync();

        Media.GetRootItemsAsyncHandler = _ => throw new IOException("library unreadable");
        await catalog.RefreshMediaAsync();
        Assert.IsTrue(catalog.MediaItemExists("clip-1"), "A failed read keeps the previous snapshot.");

        Media.GetRootItemsAsyncHandler = _ => throw new OperationCanceledException();
        await Assert.ThrowsAsync<OperationCanceledException>(() => catalog.RefreshMediaAsync());
        Assert.IsTrue(catalog.MediaItemExists("clip-1"));
    }

    // One test method runs per test class instance in MSTest, so the per-test sources are fields.
    private FakeCatalogService Catalog { get; } = new() { Catalog = new CatalogDto() };

    private FakeMediaLibraryService Media { get; } = new();

    private async Task<(MacroReferenceCatalog Catalog, SharedConfigService Config, FakeLayerStackService Stack)> CreateAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        SharedConfigService config = new(paths, NullLogger<SharedConfigService>.Instance);
        await config.LoadAsync();
        FakeLayerStackService stack = new();
        return (new MacroReferenceCatalog(config, stack, new LiveInputCatalog(), Catalog, Media), config, stack);
    }
}
