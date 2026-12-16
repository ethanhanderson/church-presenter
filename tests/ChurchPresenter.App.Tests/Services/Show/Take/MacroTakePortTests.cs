using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Show.Sidebar;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.App.Tests.Services.Show.Take;

/// <summary>The Phase 2 macro take ports: the slide-destination override store (C812, I169) and the playlist row take (C816).</summary>
[TestClass]
public sealed class MacroTakePortTests
{
    private static readonly LiveCommandSource Source = new() { Kind = LiveCommandSourceKind.Macro, Id = "m" };

    [TestMethod]
    public void I169_the_override_raises_Changed_only_when_the_value_changes_and_Clear_empties_it()
    {
        ISlideDestinationOverride store = new SlideDestinationOverride();
        int changes = 0;
        store.Changed += (_, _) => changes++;
        var layer = new LayerId("announcements");

        store.Set(layer);
        store.Set(layer);
        Assert.AreEqual(layer, store.Current);
        store.Clear();
        store.Clear();

        Assert.IsNull(store.Current);
        Assert.AreEqual(2, changes, "a call that leaves the value as it was raises nothing");
    }

    [TestMethod]
    public async Task A_Next_step_with_no_live_row_returns_NoLiveRow_and_activates_nothing()
    {
        var catalog = new FakeCatalogService
        {
            Catalog = new CatalogDto { Playlists = [new PlaylistDto { Id = "p", Items = [new PresentationRefDto { ItemId = "r1" }, new PresentationRefDto { ItemId = "r2" }] }] },
        };
        var activation = new RecordingActivation();
        IPlaylistItemTakeService service = new PlaylistItemTakeService(catalog, activation);

        PlaylistItemTakeResult next = await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Next, Source, "corr"));
        PlaylistItemTakeResult first = await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.First, Source, "corr"));
        PlaylistItemTakeResult both = await service.TakeAsync(new PlaylistItemTakeRequest("p", "r1", SlideStep.First, Source, "corr"));

        Assert.AreEqual(PlaylistItemTakeError.NoLiveRow, next.Error);
        Assert.AreEqual("r1", first.ItemId, "First needs no live row");
        Assert.AreEqual(PlaylistItemTakeError.InvalidRequest, both.Error);
        CollectionAssert.AreEqual(new[] { "r1" }, activation.Activated);
    }

    [TestMethod]
    public void I169_the_override_raises_Changed_when_Set_replaces_one_layer_with_another()
    {
        ISlideDestinationOverride store = new SlideDestinationOverride();
        int changes = 0;
        store.Changed += (_, _) => changes++;

        store.Set(new LayerId("announcements"));
        store.Set(new LayerId("slide"));

        Assert.AreEqual(new LayerId("slide"), store.Current);
        Assert.AreEqual(2, changes);
    }

    [TestMethod]
    public void I169_the_override_is_empty_at_startup()
    {
        Assert.IsNull(new SlideDestinationOverride().Current);
    }

    [TestMethod]
    public async Task A_row_taken_by_id_is_activated_and_becomes_the_live_row_for_Next_and_Previous()
    {
        var (service, activation) = CreatePlaylist("r1", "r2", "r3");

        PlaylistItemTakeResult byId = await service.TakeAsync(new PlaylistItemTakeRequest("P", "R2", null, Source, "corr"));
        PlaylistItemTakeResult next = await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Next, Source, "corr"));
        PlaylistItemTakeResult previous = await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Previous, Source, "corr"));

        Assert.AreEqual("r2", byId.ItemId, "ids compare case-insensitively");
        Assert.AreEqual("r3", next.ItemId);
        Assert.AreEqual("r2", previous.ItemId);
        CollectionAssert.AreEqual(new[] { "r2", "r3", "r2" }, activation.Activated);
    }

    [TestMethod]
    public async Task Steps_do_not_wrap_and_an_end_returns_ItemNotFound()
    {
        var (service, activation) = CreatePlaylist("r1", "r2");

        await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Last, Source));
        PlaylistItemTakeResult next = await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Next, Source));

        Assert.AreEqual(PlaylistItemTakeError.ItemNotFound, next.Error);
        CollectionAssert.AreEqual(new[] { "r2" }, activation.Activated);
    }

    [TestMethod]
    public async Task An_unknown_playlist_or_row_dispatches_nothing()
    {
        var (service, activation) = CreatePlaylist("r1");

        PlaylistItemTakeResult playlist = await service.TakeAsync(new PlaylistItemTakeRequest("nope", "r1", null, Source));
        PlaylistItemTakeResult row = await service.TakeAsync(new PlaylistItemTakeRequest("p", "nope", null, Source));

        Assert.AreEqual(PlaylistItemTakeError.PlaylistNotFound, playlist.Error);
        Assert.AreEqual(PlaylistItemTakeError.ItemNotFound, row.Error);
        Assert.IsEmpty(activation.Activated);
    }

    [TestMethod]
    public async Task A_failed_activation_returns_ActivationFailed_and_does_not_move_the_live_row()
    {
        var (service, activation) = CreatePlaylist("r1", "r2", "r3");
        await service.TakeAsync(new PlaylistItemTakeRequest("p", "r1", null, Source));
        activation.Fail = true;

        PlaylistItemTakeResult failed = await service.TakeAsync(new PlaylistItemTakeRequest("p", "r3", null, Source));

        Assert.AreEqual(PlaylistItemTakeError.ActivationFailed, failed.Error);
        Assert.AreEqual("r1", ((IPlaylistLiveRowCursor)service).GetLiveRow("p"));
    }

    [TestMethod]
    public async Task An_operator_activation_recorded_on_the_cursor_is_the_start_of_a_Next_step()
    {
        var (service, activation) = CreatePlaylist("r1", "r2", "r3");
        ((IPlaylistLiveRowCursor)service).RecordLiveRow("p", "r2");

        PlaylistItemTakeResult next = await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Next, Source));

        Assert.AreEqual("r3", next.ItemId);
        CollectionAssert.AreEqual(new[] { "r3" }, activation.Activated);
    }

    [TestMethod]
    public async Task A_live_row_removed_from_the_playlist_counts_as_no_live_row()
    {
        var (service, _) = CreatePlaylist("r1", "r2");
        ((IPlaylistLiveRowCursor)service).RecordLiveRow("p", "deleted");

        PlaylistItemTakeResult next = await service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Next, Source));

        Assert.AreEqual(PlaylistItemTakeError.NoLiveRow, next.Error);
    }

    [TestMethod]
    public void RecordLiveRow_with_a_blank_id_is_a_no_op()
    {
        var (service, _) = CreatePlaylist("r1", "r2");
        var cursor = (IPlaylistLiveRowCursor)service;
        cursor.RecordLiveRow("p", "r1");

        cursor.RecordLiveRow("p", " ");
        cursor.RecordLiveRow(" ", "r2");

        Assert.AreEqual("r1", cursor.GetLiveRow("p"));
    }

    [TestMethod]
    public async Task Two_concurrent_Next_steps_take_two_different_rows()
    {
        var (service, activation) = CreatePlaylist("r1", "r2", "r3");
        ((IPlaylistLiveRowCursor)service).RecordLiveRow("p", "r1");
        activation.Delay = TimeSpan.FromMilliseconds(50);

        PlaylistItemTakeResult[] results = await Task.WhenAll(
            Task.Run(() => service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Next, Source))),
            Task.Run(() => service.TakeAsync(new PlaylistItemTakeRequest("p", null, SlideStep.Next, Source))));

        CollectionAssert.AreEquivalent(new[] { "r2", "r3" }, results.Select(result => result.ItemId).ToArray());
        Assert.AreEqual("r3", ((IPlaylistLiveRowCursor)service).GetLiveRow("p"));
    }

    private static (PlaylistItemTakeService Service, RecordingActivation Activation) CreatePlaylist(params string[] rowIds)
    {
        var catalog = new FakeCatalogService
        {
            Catalog = new CatalogDto { Playlists = [new PlaylistDto { Id = "p", Items = [.. rowIds.Select(id => new PresentationRefDto { ItemId = id })] }] },
        };
        var activation = new RecordingActivation();
        return (new PlaylistItemTakeService(catalog, activation), activation);
    }

    private sealed class RecordingActivation : IPlaylistItemActivationService
    {
        public List<string> Activated { get; } = [];

        public bool Fail { get; set; }

        public TimeSpan Delay { get; set; }

        public async Task<SidebarCommandResult> ActivateAsync(string playlistId, string itemId, CancellationToken cancellationToken)
        {
            if (Fail)
                return SidebarCommandResult.Fail(SidebarCommandError.DispatchFailed, "failed");

            if (Delay > TimeSpan.Zero)
                await Task.Delay(Delay, cancellationToken);

            lock (Activated)
                Activated.Add(itemId);
            return SidebarCommandResult.Ok();
        }

        public Task<SidebarCommandResult> ActivateOnLayerAsync(string playlistId, string itemId, string? destinationLayerId, CancellationToken cancellationToken) =>
            ActivateAsync(playlistId, itemId, cancellationToken);
    }
}
