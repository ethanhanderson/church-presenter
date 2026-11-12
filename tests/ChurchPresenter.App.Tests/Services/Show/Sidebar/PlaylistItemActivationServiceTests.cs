using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;

using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Activation per row kind (LIB-009a, LIB-009b, LIB-010, LIB-023, LIB-066, LIB-067) and invariant I1.</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
public sealed class PlaylistItemActivationServiceTests
{
    private sealed class Rig
    {
        public required SidebarHarness H { get; init; }
        public required string Playlist { get; init; }
        public required FakeCueDispatcher Dispatcher { get; init; }
        public required Mock<IShowTimerService> Timers { get; init; }
        public required Mock<ICuePreparationService> Preparation { get; init; }
        public required PlaylistItemActivationService Service { get; init; }

        public Task<SidebarCommandResult> ActivateAsync(string itemId) => Service.ActivateAsync(Playlist, itemId, default);

        public int Dispatched => Dispatcher.CommandBatches.Count + Dispatcher.DispatchMediaCueCount + Dispatcher.DispatchSlideCueCount;
    }

    private static async Task<Rig> NewRigAsync(ICueDispatcher? dispatcher = null)
    {
        var h = await SidebarHarness.CreateAsync();
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        var fake = new FakeCueDispatcher();
        var timers = new Mock<IShowTimerService>();
        var preparation = new Mock<ICuePreparationService>();
        var actions = new SlideActionExecutionService(dispatcher ?? fake, timers.Object, NullLogger<SlideActionExecutionService>.Instance);
        return new Rig
        {
            H = h,
            Playlist = playlist,
            Dispatcher = fake,
            Timers = timers,
            Preparation = preparation,
            Service = new PlaylistItemActivationService(h.Catalog, dispatcher ?? fake, actions, h.Media.Object, preparation.Object),
        };
    }

    [Fact]
    public async Task Unknown_playlist_or_item_returns_NotFound_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));

        (await rig.ActivateAsync("ghost")).Error.Should().Be(SidebarCommandError.NotFound);
        (await rig.Service.ActivateAsync("ghost", cue, default)).Error.Should().Be(SidebarCommandError.NotFound);
        (await rig.Service.ActivateAsync(rig.Playlist, " ", default)).Error.Should().Be(SidebarCommandError.NotFound);

        rig.Dispatched.Should().Be(0);
    }

    [Fact]
    public async Task LIB_009a_a_cue_dispatches_its_actions_in_order()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "1", Type = "clearAll" }, default);
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "2", Type = "message", Value = "Welcome" }, default);

        var result = await rig.ActivateAsync(cue);

        result.Success.Should().BeTrue();
        result.AffectedIds.Should().Equal(cue);
        rig.Dispatcher.CommandBatches.Should().HaveCount(2);
        rig.Dispatcher.CommandBatches[0].Single().Clear!.ClearGroupId.Should().Be("clear-all");
        rig.Dispatcher.CommandBatches[1].Single().Overlay!.Text.Should().Be("Welcome");
        rig.Dispatcher.DispatchMediaCueCount.Should().Be(0, "a cue holds no layer slot");
        rig.Dispatcher.DispatchSlideCueCount.Should().Be(0);
    }

    [Fact]
    public async Task LIB_009a_a_cue_with_zero_actions_is_a_valid_no_op()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));

        var result = await rig.ActivateAsync(cue);

        result.Success.Should().BeTrue();
        rig.Dispatched.Should().Be(0);
    }

    [Fact]
    public async Task LIB_023_a_header_dispatches_its_actions_only_and_a_timer_action_starts_the_timer()
    {
        var rig = await NewRigAsync();
        var header = SidebarHarness.Id(await rig.H.Commands.AddHeaderAsync(rig.Playlist, "Worship", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, header, new SlideActionDefinition { Id = "t", Type = "startTimer", Value = "countdown" }, default);

        var result = await rig.ActivateAsync(header);

        result.Success.Should().BeTrue();
        rig.Timers.Verify(t => t.ActivateTimer("countdown"), Times.Once);
        rig.Dispatcher.DispatchMediaCueCount.Should().Be(0);
        rig.Dispatcher.DispatchSlideCueCount.Should().Be(0);
    }

    [Fact]
    public async Task LIB_023_a_header_with_no_actions_changes_no_layer()
    {
        var rig = await NewRigAsync();
        var header = SidebarHarness.Id(await rig.H.Commands.AddHeaderAsync(rig.Playlist, "Worship", null, default));

        (await rig.ActivateAsync(header)).Success.Should().BeTrue();

        rig.Dispatched.Should().Be(0);
        rig.Timers.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LIB_010_a_placeholder_is_not_executable()
    {
        var rig = await NewRigAsync();
        var placeholder = SidebarHarness.Id(await rig.H.Commands.AddPlaceholderAsync(rig.Playlist, "Message", null, default));

        var result = await rig.ActivateAsync(placeholder);

        result.Error.Should().Be(SidebarCommandError.InvalidTarget);
        rig.Dispatched.Should().Be(0);
    }

    [Fact]
    public async Task A_presentation_row_succeeds_with_no_affected_ids_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var path = rig.H.WritePresentation("Song");
        await rig.H.AddLibraryAsync("Songs", path);
        rig.H.Playlist(rig.Playlist).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Song", DateTime.UtcNow.ToString("O")));
        var row = rig.H.Playlist(rig.Playlist).Items[0].ItemId!;

        var result = await rig.ActivateAsync(row);

        result.Success.Should().BeTrue();
        result.AffectedIds.Should().BeEmpty();
        rig.Dispatched.Should().Be(0);
    }

    [Fact]
    public async Task LIB_066_a_hidden_row_can_still_be_activated_explicitly()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "1", Type = "clearAll" }, default);
        await rig.H.Commands.SetItemsHiddenAsync(rig.Playlist, new[] { cue }, true, default);

        (await rig.ActivateAsync(cue)).Success.Should().BeTrue();

        rig.Dispatcher.CommandBatches.Should().HaveCount(1);
    }

    [Fact]
    public async Task LIB_010_a_media_row_is_prepared_and_dispatched_like_the_media_drawer_does()
    {
        var rig = await NewRigAsync();
        var file = Path.Combine(rig.H.Root, "loop.mp4");
        await File.WriteAllTextAsync(file, "x");
        var media = SidebarHarness.Id(await rig.H.Commands.AddMediaAsync(rig.Playlist, file, "Loop", null, default));
        MediaLibraryItem? prepared = null;
        rig.Preparation.Setup(p => p.PrepareMediaCue(It.IsAny<MediaLibraryItem>()))
            .Callback<MediaLibraryItem>(item => prepared = item)
            .Returns(new PreparedMediaCue { Media = new OutputLayerMedia { MediaId = file, MediaType = "video", ResolvedSourcePath = file } });

        var result = await rig.ActivateAsync(media);

        result.AffectedIds.Should().Equal(media);
        prepared!.Path.Should().Be(file);
        rig.Dispatcher.DispatchMediaCueCount.Should().Be(1);
        rig.Dispatcher.LastMediaCueTarget.Should().Be("mediaUnderlay");
    }

    [Fact]
    public async Task AC_017_a_media_row_whose_file_is_missing_reports_SourceMissing_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var file = Path.Combine(rig.H.Root, "gone.mp4");
        await File.WriteAllTextAsync(file, "x");
        var media = SidebarHarness.Id(await rig.H.Commands.AddMediaAsync(rig.Playlist, file, null, null, default));
        rig.Preparation.Setup(p => p.PrepareMediaCue(It.IsAny<MediaLibraryItem>())).Returns((PreparedMediaCue?)null);

        var result = await rig.ActivateAsync(media);

        result.Error.Should().Be(SidebarCommandError.SourceMissing);
        rig.Dispatched.Should().Be(0);
    }

    [Fact]
    public async Task LIB_009b_a_video_stream_goes_to_the_media_layer_with_the_url_as_its_source()
    {
        var rig = await NewRigAsync();
        var stream = SidebarHarness.Id(await rig.H.Commands.AddVideoStreamAsync(rig.Playlist, "Cam", "rtsp://cam.local/stream", null, default));

        var result = await rig.ActivateAsync(stream);

        result.Success.Should().BeTrue();
        rig.Dispatcher.DispatchMediaCueCount.Should().Be(1);
        rig.Dispatcher.LastMediaCueTarget.Should().Be("mediaUnderlay");
        rig.Dispatcher.LastMediaCue!.Media.Should().Match<OutputLayerMedia>(m =>
            m.ResolvedSourcePath == "rtsp://cam.local/stream" && m.MediaType == "video" && m.DisplayName == "Cam");
        rig.Preparation.Verify(p => p.PrepareMediaCue(It.IsAny<MediaLibraryItem>()), Times.Never);
    }

    [Fact]
    public async Task LIB_009b_an_audio_stream_goes_to_the_audio_lane()
    {
        var rig = await NewRigAsync();
        var stream = SidebarHarness.Id(await rig.H.Commands.AddAudioStreamAsync(rig.Playlist, "Radio", "https://radio.example/live", null, default));

        (await rig.ActivateAsync(stream)).Success.Should().BeTrue();

        rig.Dispatcher.LastMediaCueTarget.Should().Be("audio");
        rig.Dispatcher.LastMediaCue!.Media.Should().Match<OutputLayerMedia>(m => m.MediaType == "audio" && m.ResolvedSourcePath == "https://radio.example/live");
    }

    [Fact]
    public async Task A_stream_with_a_stored_url_that_is_not_allowed_reports_InvalidUrl_and_dispatches_nothing()
    {
        var rig = await NewRigAsync();
        var stream = SidebarHarness.Id(await rig.H.Commands.AddVideoStreamAsync(rig.Playlist, "Cam", "https://cam.example/s", null, default));
        rig.H.Playlist(rig.Playlist).Items[0].Url = "ftp://cam.example/s";

        (await rig.ActivateAsync(stream)).Error.Should().Be(SidebarCommandError.InvalidUrl);

        rig.Dispatched.Should().Be(0);
    }

    [Fact]
    public async Task A_refused_dispatch_reports_DispatchFailed()
    {
        var refusing = new Mock<ICueDispatcher>();
        refusing.Setup(d => d.DispatchMediaCueAsync(It.IsAny<PreparedMediaCue>(), It.IsAny<string?>(), It.IsAny<LiveCommandSource?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DispatchReceipt { Succeeded = false, Error = "no slot" });
        var rig = await NewRigAsync(refusing.Object);
        var stream = SidebarHarness.Id(await rig.H.Commands.AddVideoStreamAsync(rig.Playlist, "Cam", "https://cam.example/s", null, default));

        var result = await rig.ActivateAsync(stream);

        result.Error.Should().Be(SidebarCommandError.DispatchFailed);
        refusing.Verify(d => d.ReleaseClearedLayersAsync(It.IsAny<IEnumerable<OutputLayerKind>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void I1_only_the_activation_service_holds_the_cue_dispatcher_among_the_sidebar_services()
    {
        var sidebarTypes = typeof(PlaylistItemActivationService).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(PlaylistItemActivationService).Namespace && !t.IsNested)
            .ToList();

        var holders = sidebarTypes.Where(HoldsDispatcher).Select(t => t.Name).ToList();

        holders.Should().Equal(nameof(PlaylistItemActivationService));

        static bool HoldsDispatcher(Type type)
        {
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            return type.GetFields(all).Any(f => f.FieldType == typeof(ICueDispatcher))
                || type.GetConstructors(all).Any(c => c.GetParameters().Any(p => p.ParameterType == typeof(ICueDispatcher)));
        }
    }

    [Fact]
    public async Task I1_catalog_commands_and_selection_never_reach_the_dispatcher_even_when_a_row_is_added_or_moved()
    {
        var rig = await NewRigAsync();
        var cue = SidebarHarness.Id(await rig.H.Commands.AddCueAsync(rig.Playlist, "C", null, default));
        await rig.H.Commands.AddItemActionAsync(rig.Playlist, cue, new SlideActionDefinition { Id = "1", Type = "clearAll" }, default);
        await rig.H.Commands.MoveItemsAsync(rig.Playlist, new[] { cue }, 0, default);
        await rig.H.Commands.RenameItemAsync(rig.Playlist, cue, "Renamed", default);
        _ = SidebarProjection.BuildItems(rig.H.Catalog.Catalog, new Models.Show.Sidebar.SidebarSourceRef(Models.Show.Sidebar.SidebarSourceKind.Playlist, rig.Playlist), null, _ => true);

        rig.Dispatched.Should().Be(0);
    }
}
