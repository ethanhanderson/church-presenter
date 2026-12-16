using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Pipeline;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Activation per row kind (LIB-009a, LIB-009b, LIB-010, LIB-023, LIB-066, LIB-067) and invariant I1.</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class PlaylistItemActivationServiceTests
{
    private sealed class Rig
    {
        public required SidebarHarness H { get; init; }
        public required string Playlist { get; init; }
        public required FakeCueDispatcher Dispatcher { get; init; }
        public required FakeShowTimerService Timers { get; init; }
        public required FakeCuePreparationService Preparation { get; init; }
        public required PlaylistItemActivationService Service { get; init; }
        public required FakePlayNextSource PlayNext { get; init; }

        public Task<SidebarCommandResult> ActivateAsync(string itemId) => Service.ActivateAsync(Playlist, itemId, default);

        public int Dispatched => Dispatcher.CommandBatches.Count + Dispatcher.DispatchMediaCueCount + Dispatcher.DispatchSlideCueCount;
    }

    private static async Task<Rig> NewRigAsync(ICueDispatcher? dispatcher = null)
    {
        var h = await SidebarHarness.CreateAsync();
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        var fake = new FakeCueDispatcher();
        var timers = new FakeShowTimerService();
        var preparation = new FakeCuePreparationService();
        var actions = new SlideActionExecutionService(dispatcher ?? fake, new FakeMacroLibrary(MacroCatalog.Empty), new FakeMacroAutomationService(), timers, NullLogger<SlideActionExecutionService>.Instance);
        var playNext = new FakePlayNextSource();
        return new Rig
        {
            H = h,
            Playlist = playlist,
            Dispatcher = fake,
            Timers = timers,
            Preparation = preparation,
            PlayNext = playNext,
            Service = new PlaylistItemActivationService(h.Catalog, dispatcher ?? fake, actions, h.Media, preparation, playNext),
        };
    }

    [TestMethod]
    public async Task Unknown_playlist_or_item_returns_NotFound_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));

        Assert.AreEqual(SidebarCommandError.NotFound, (await rig.ActivateAsync("ghost")).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await rig.Service.ActivateAsync("ghost", cue, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await rig.Service.ActivateAsync(rig.Playlist, " ", default)).Error);

        Assert.AreEqual(0, rig.Dispatched);
    }

    [TestMethod]
    public async Task LIB_009a_a_cue_dispatches_its_actions_in_order()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "1", Type = "clearAll" }, default);
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "2", Type = "message", Value = "Welcome" }, default);

        var result = await rig.ActivateAsync(cue);

        Assert.IsTrue(result.Success);
        Assert.AreSequenceEqual(new string[] { cue }, result.AffectedIds);
        Assert.HasCount(2, rig.Dispatcher.CommandBatches);
        Assert.IsTrue(rig.Dispatcher.CommandBatches[0].Single().Clear!.ClearAll, "Clear All is resolved from the stack by the runtime, not from a Look group (I158)");
        Assert.AreEqual("Welcome", rig.Dispatcher.CommandBatches[1].Single().Overlay!.Text);
        Assert.AreEqual(0, rig.Dispatcher.DispatchMediaCueCount, "a cue holds no layer slot");
        Assert.AreEqual(0, rig.Dispatcher.DispatchSlideCueCount);
    }

    [TestMethod]
    public async Task LIB_009a_a_cue_with_zero_actions_is_a_valid_no_op()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));

        var result = await rig.ActivateAsync(cue);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, rig.Dispatched);
    }

    [TestMethod]
    public async Task LIB_023_a_header_dispatches_its_actions_only_and_a_timer_action_starts_the_timer()
    {
        var rig = await NewRigAsync();
        var header = SidebarHarness.Id(await rig.H.Commands.AddHeaderAsync(rig.Playlist, "Worship", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, header, new SlideActionDefinition { Id = "t", Type = "startTimer", Value = "countdown" }, default);

        var result = await rig.ActivateAsync(header);

        Assert.IsTrue(result.Success);
        Assert.ContainsSingle(call => Equals(call, "countdown"), rig.Timers.ActivateTimerCalls);
        Assert.AreEqual(0, rig.Dispatcher.DispatchMediaCueCount);
        Assert.AreEqual(0, rig.Dispatcher.DispatchSlideCueCount);
    }

    [TestMethod]
    public async Task LIB_023_a_header_with_no_actions_changes_no_layer()
    {
        var rig = await NewRigAsync();
        var header = SidebarHarness.Id(await rig.H.Commands.AddHeaderAsync(rig.Playlist, "Worship", null, default));

        Assert.IsTrue((await rig.ActivateAsync(header)).Success);

        Assert.AreEqual(0, rig.Dispatched);
        Assert.IsEmpty(rig.Timers.Invocations);
    }

    [TestMethod]
    public async Task LIB_010_a_placeholder_is_not_executable()
    {
        var rig = await NewRigAsync();
        var placeholder = SidebarHarness.Id(await rig.H.Commands.AddPlaceholderAsync(rig.Playlist, "Message", null, default));

        var result = await rig.ActivateAsync(placeholder);

        Assert.AreEqual(SidebarCommandError.InvalidTarget, result.Error);
        Assert.AreEqual(0, rig.Dispatched);
    }

    [TestMethod]
    public async Task A_presentation_row_succeeds_with_no_affected_ids_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var path = rig.H.WritePresentation("Song");
        await rig.H.AddLibraryAsync("Songs", path);
        rig.H.Playlist(rig.Playlist).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Song", DateTime.UtcNow.ToString("O")));
        var row = rig.H.Playlist(rig.Playlist).Items[0].ItemId!;

        var result = await rig.ActivateAsync(row);

        Assert.IsTrue(result.Success);
        Assert.IsEmpty(result.AffectedIds);
        Assert.AreEqual(0, rig.Dispatched);
    }

    [TestMethod]
    public async Task LIB_066_a_hidden_row_can_still_be_activated_explicitly()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "1", Type = "clearAll" }, default);
        await rig.H.Commands.SetItemsHiddenAsync(rig.Playlist, new[] { cue }, true, default);

        Assert.IsTrue((await rig.ActivateAsync(cue)).Success);

        Assert.HasCount(1, rig.Dispatcher.CommandBatches);
    }

    [TestMethod]
    public async Task LIB_010_a_media_row_is_prepared_and_dispatched_like_the_media_drawer_does()
    {
        var rig = await NewRigAsync();
        var file = Path.Combine(rig.H.Root, "loop.mp4");
        await File.WriteAllTextAsync(file, "x");
        var media = SidebarHarness.Id(await rig.H.Commands.AddMediaAsync(rig.Playlist, file, "Loop", null, default));
        MediaLibraryItem? prepared = null;
        var prepareMediaCueResult = new PreparedMediaCue { Media = new OutputLayerMedia { MediaId = file, MediaType = "video", ResolvedSourcePath = file } };
        rig.Preparation.PrepareMediaCueHandler = item =>
        {
            prepared = item;
            return prepareMediaCueResult;
        };

        var result = await rig.ActivateAsync(media);

        Assert.AreSequenceEqual(new string[] { media }, result.AffectedIds);
        Assert.AreEqual(file, prepared!.Path);
        Assert.AreEqual(1, rig.Dispatcher.DispatchMediaCueCount);
        Assert.IsNull(rig.Dispatcher.LastMediaCueTarget);
    }

    [TestMethod]
    public async Task C743_a_media_row_takes_on_the_stored_destination_of_its_Media_Bin_item_and_releases_that_layer()
    {
        var rig = await NewRigAsync();
        var (media, _) = await AddBinMediaRowAsync(rig, "custom-lobby-media");

        var result = await rig.ActivateAsync(media);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(new LayerId("custom-lobby-media"), rig.Dispatcher.LastMediaCueTarget);
    }

    [TestMethod]
    public async Task C743_a_stored_destination_that_is_not_a_layer_id_rejects_the_take_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var (media, _) = await AddBinMediaRowAsync(rig, "Lower Third");

        var result = await rig.ActivateAsync(media);

        Assert.IsFalse(result.Success);
        StringAssert.Contains(result.Message, "Lower Third");
        Assert.AreEqual(0, rig.Dispatched, "the take never falls back to the default layer");
    }

    [TestMethod]
    public async Task C743_play_on_layer_takes_on_that_layer_and_stores_it_on_the_Media_Bin_item()
    {
        var rig = await NewRigAsync();
        var (media, binId) = await AddBinMediaRowAsync(rig, null);

        var result = await rig.Service.ActivateOnLayerAsync(rig.Playlist, media, "custom-lobby-media", default);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(new LayerId("custom-lobby-media"), rig.Dispatcher.LastMediaCueTarget);
        Assert.AreSequenceEqual(new[] { ((string?)null, binId, (string?)"custom-lobby-media") }, rig.H.Media.UpdateItemDestinationAsyncCalls);
    }

    [TestMethod]
    public async Task C743_Default_layer_takes_on_the_default_layer_and_clears_the_stored_destination()
    {
        var rig = await NewRigAsync();
        var (media, binId) = await AddBinMediaRowAsync(rig, "custom-lobby-media");

        var result = await rig.Service.ActivateOnLayerAsync(rig.Playlist, media, null, default);

        Assert.IsTrue(result.Success);
        Assert.IsNull(rig.Dispatcher.LastMediaCueTarget);
        Assert.AreSequenceEqual(new[] { ((string?)null, binId, (string?)null) }, rig.H.Media.UpdateItemDestinationAsyncCalls);
    }

    [TestMethod]
    public async Task C743_a_rejected_play_on_layer_names_the_reason_and_stores_nothing()
    {
        var refusing = new LooseFakeCueDispatcher();
        refusing.DispatchMediaCueAsyncHandler = (_, _, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "Layer 'custom-lobby-media' is turned off (LayerDisabled)." });
        var rig = await NewRigAsync(refusing);
        var (media, _) = await AddBinMediaRowAsync(rig, null);

        var result = await rig.Service.ActivateOnLayerAsync(rig.Playlist, media, "custom-lobby-media", default);

        Assert.AreEqual(SidebarCommandError.DispatchFailed, result.Error);
        StringAssert.Contains(result.Message, "LayerDisabled");
        Assert.IsEmpty(rig.H.Media.UpdateItemDestinationAsyncCalls);
    }

    [TestMethod]
    public async Task C743_play_on_layer_is_for_media_rows_only()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));

        var result = await rig.Service.ActivateOnLayerAsync(rig.Playlist, cue, "media", default);

        Assert.AreEqual(SidebarCommandError.InvalidTarget, result.Error);
        Assert.AreEqual(0, rig.Dispatched);
    }

    private sealed class FakePlayNextSource : IMediaPlayNextSource
    {
        public event EventHandler<MediaPlayNextRequestedEventArgs>? MediaPlayNextRequested;

        public void Raise(MediaPlayNextRequestedEventArgs args) => MediaPlayNextRequested?.Invoke(this, args);
    }

    // Two playlist media rows, a then b, both with PlayNext. Returns the paths.
    private static async Task<(string A, string B)> AddTwoPlayNextRowsAsync(Rig rig)
    {
        string a = Path.Combine(rig.H.Root, "a.mp4");
        string b = Path.Combine(rig.H.Root, "b.mp4");
        await File.WriteAllTextAsync(a, "x");
        await File.WriteAllTextAsync(b, "x");
        await rig.H.Commands.AddMediaAsync(rig.Playlist, a, "A", null, default);
        await rig.H.Commands.AddMediaAsync(rig.Playlist, b, "B", null, default);
        MediaLibraryItem[] bin =
        [
            new() { Id = "bin-a", Name = "A", Path = a, Type = "video" },
            new() { Id = "bin-b", Name = "B", Path = b, Type = "video" },
        ];
        rig.H.Media.GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>(bin);
        rig.Preparation.PrepareMediaCueHandler = item => new PreparedMediaCue
        {
            Media = new OutputLayerMedia { MediaId = item.Path, MediaType = "video", ResolvedSourcePath = item.Path, PlayNext = true },
        };
        return (a, b);
    }

    private static string RowOf(Rig rig, string path) =>
        rig.H.Catalog.Catalog.Playlists.Single(p => p.Id == rig.Playlist).Items.First(i => i.Path == path).ItemId!;

    [TestMethod]
    public async Task C737_PlayNext_takes_the_next_media_row_on_the_layer_that_ended()
    {
        var rig = await NewRigAsync();
        var (a, b) = await AddTwoPlayNextRowsAsync(rig);
        Assert.IsTrue((await rig.ActivateAsync(RowOf(rig, a))).Success);
        var layer = new LayerId("custom-lobby-media");
        var request = new MediaPlayNextRequestedEventArgs(layer, 7, new OutputLayerMedia { MediaId = a, ResolvedSourcePath = a, PlayNext = true });

        rig.PlayNext.Raise(request);

        Assert.IsTrue(request.Handled, "a next media row exists");
        await WaitUntilAsync(() => rig.Dispatcher.DispatchMediaCueCount == 2);
        Assert.AreEqual(layer, rig.Dispatcher.LastMediaCueTarget, "the next row takes on the layer that ended (I9: through the dispatcher)");
        Assert.AreEqual(b, rig.Dispatcher.LastMediaCue!.Media.ResolvedSourcePath);
    }

    [TestMethod]
    public async Task C737_PlayNext_on_the_last_media_row_is_not_handled_so_the_cue_takes_its_Stop_mapping()
    {
        var rig = await NewRigAsync();
        var (_, b) = await AddTwoPlayNextRowsAsync(rig);
        Assert.IsTrue((await rig.ActivateAsync(RowOf(rig, b))).Success);
        var request = new MediaPlayNextRequestedEventArgs(new LayerId("media"), 3, new OutputLayerMedia { MediaId = b, ResolvedSourcePath = b, PlayNext = true });

        rig.PlayNext.Raise(request);

        Assert.IsFalse(request.Handled);
        Assert.AreEqual(1, rig.Dispatcher.DispatchMediaCueCount);
    }

    [TestMethod]
    public async Task C737_PlayNext_for_media_that_no_row_of_this_service_took_is_not_handled()
    {
        var rig = await NewRigAsync();
        await AddTwoPlayNextRowsAsync(rig);
        var request = new MediaPlayNextRequestedEventArgs(new LayerId("media"), 3, new OutputLayerMedia { ResolvedSourcePath = @"C:\other.mp4", PlayNext = true });

        rig.PlayNext.Raise(request);

        Assert.IsFalse(request.Handled);
        Assert.AreEqual(0, rig.Dispatcher.DispatchMediaCueCount);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < end)
            await Task.Delay(10);

        Assert.IsTrue(condition(), "the condition was not met in time");
    }

    // A media row whose file is a Media Bin item with the given stored destination. Returns the row id and the bin item id.
    private static async Task<(string Row, string BinId)> AddBinMediaRowAsync(Rig rig, string? destination)
    {
        var file = Path.Combine(rig.H.Root, "bin.mp4");
        await File.WriteAllTextAsync(file, "x");
        var row = SidebarHarness.Id(await rig.H.Commands.AddMediaAsync(rig.Playlist, file, "Bin", null, default));
        var bin = new MediaLibraryItem { Id = "bin-1", Name = "Bin", Path = file, Type = "video", DestinationLayerId = destination };
        rig.H.Media.GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([bin]);
        rig.Preparation.PrepareMediaCueHandler = _ => new PreparedMediaCue { Media = new OutputLayerMedia { MediaId = file, MediaType = "video", ResolvedSourcePath = file } };
        return (row, bin.Id);
    }

    [TestMethod]
    public async Task AC_017_a_media_row_whose_file_is_missing_reports_SourceMissing_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var file = Path.Combine(rig.H.Root, "gone.mp4");
        await File.WriteAllTextAsync(file, "x");
        var media = SidebarHarness.Id(await rig.H.Commands.AddMediaAsync(rig.Playlist, file, null, null, default));
        rig.Preparation.PrepareMediaCueHandler = _ => (PreparedMediaCue?)null;

        var result = await rig.ActivateAsync(media);

        Assert.AreEqual(SidebarCommandError.SourceMissing, result.Error);
        Assert.AreEqual(0, rig.Dispatched);
    }

    [TestMethod]
    public async Task LIB_009b_a_video_stream_goes_to_the_media_layer_with_the_url_as_its_source()
    {
        var rig = await NewRigAsync();
        var stream = SidebarHarness.Id(await rig.H.Commands.AddVideoStreamAsync(rig.Playlist, "Cam", "rtsp://cam.local/stream", null, default));

        var result = await rig.ActivateAsync(stream);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(1, rig.Dispatcher.DispatchMediaCueCount);
        Assert.AreEqual(new LayerId(BuiltInLayerIds.Media), rig.Dispatcher.LastMediaCueTarget);
        Assert.IsTrue(
            rig.Dispatcher.LastMediaCue!.Media is OutputLayerMedia m
            && m.ResolvedSourcePath == "rtsp://cam.local/stream" && m.MediaType == "video" && m.DisplayName == "Cam");
        Assert.IsEmpty(rig.Preparation.PrepareMediaCueCalls);
    }

    [TestMethod]
    public async Task LIB_009b_an_audio_stream_goes_to_the_audio_lane()
    {
        var rig = await NewRigAsync();
        var stream = SidebarHarness.Id(await rig.H.Commands.AddAudioStreamAsync(rig.Playlist, "Radio", "https://radio.example/live", null, default));

        Assert.IsTrue((await rig.ActivateAsync(stream)).Success);

        Assert.AreEqual(new LayerId(BuiltInLayerIds.Audio), rig.Dispatcher.LastMediaCueTarget);
        Assert.IsTrue(rig.Dispatcher.LastMediaCue!.Media is OutputLayerMedia m && (m.MediaType == "audio" && m.ResolvedSourcePath == "https://radio.example/live"));
    }

    [TestMethod]
    public async Task A_stream_with_a_stored_url_that_is_not_allowed_reports_InvalidUrl_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var stream = SidebarHarness.Id(await rig.H.Commands.AddVideoStreamAsync(rig.Playlist, "Cam", "https://cam.example/s", null, default));
        rig.H.Playlist(rig.Playlist).Items[0].Url = "ftp://cam.example/s";

        Assert.AreEqual(SidebarCommandError.InvalidUrl, (await rig.ActivateAsync(stream)).Error);

        Assert.AreEqual(0, rig.Dispatched);
    }

    [TestMethod]
    public async Task A_refused_dispatch_reports_DispatchFailed()
    {
        var refusing = new LooseFakeCueDispatcher();
        var dispatchMediaCueAsyncResult = new DispatchReceipt { Succeeded = false, Error = "no slot" };
        refusing.DispatchMediaCueAsyncHandler = (_, _, _, _) => Task.FromResult<DispatchReceipt>(dispatchMediaCueAsyncResult);
        var rig = await NewRigAsync(refusing);
        var stream = SidebarHarness.Id(await rig.H.Commands.AddVideoStreamAsync(rig.Playlist, "Cam", "https://cam.example/s", null, default));

        var result = await rig.ActivateAsync(stream);

        Assert.AreEqual(SidebarCommandError.DispatchFailed, result.Error);
        Assert.IsEmpty(refusing.ReleaseClearedLayersAsyncCalls);
    }

    [TestMethod]
    public void I1_only_the_activation_service_holds_the_cue_dispatcher_among_the_sidebar_services()
    {
        var sidebarTypes = typeof(PlaylistItemActivationService).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(PlaylistItemActivationService).Namespace && !t.IsNested)
            .ToList();

        var holders = sidebarTypes.Where(HoldsDispatcher).Select(t => t.Name).ToList();

        Assert.AreSequenceEqual(new string[] { nameof(PlaylistItemActivationService) }, holders);

        static bool HoldsDispatcher(Type type)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            return type.GetFields(all).Any(f => f.FieldType == typeof(ICueDispatcher))
                || type.GetConstructors(all).Any(c => c.GetParameters().Any(p => p.ParameterType == typeof(ICueDispatcher)));
        }
    }

    [TestMethod]
    public async Task I1_catalog_commands_and_selection_never_reach_the_dispatcher_even_when_a_row_is_added_or_moved()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "1", Type = "clearAll" }, default);
        await rig.H.Commands.MoveItemsAsync(rig.Playlist, new[] { cue }, 0, default);
        await rig.H.Commands.RenameItemAsync(rig.Playlist, cue, "Renamed", default);
        _ = SidebarProjection.BuildItems(rig.H.Catalog.Catalog, new ChurchPresenter.Models.Show.Sidebar.SidebarSourceRef(ChurchPresenter.Models.Show.Sidebar.SidebarSourceKind.Playlist, rig.Playlist), null, _ => true);

        Assert.AreEqual(0, rig.Dispatched);
    }
}
