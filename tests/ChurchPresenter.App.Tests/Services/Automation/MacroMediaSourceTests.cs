using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The macro media port (C802): resolves stored audio cue, media item, and live input ids at step time.</summary>
[TestClass]
public sealed class MacroMediaSourceTests
{
    [TestMethod]
    public async Task Unknown_or_blank_ids_resolve_to_null_and_never_throw()
    {
        IMacroMediaSource source = new MacroMediaSource(new FakeMediaLibraryService(), new FakeCuePreparationService(), new FakeCuePreparationCoordinator());

        Assert.IsNull(await source.ResolveAudioCueAsync("missing", fadeIn: true, CancellationToken.None));
        Assert.IsNull(await source.ResolveMediaItemAsync(" ", CancellationToken.None));
        Assert.IsNull(await source.ResolveLiveInputAsync("", CancellationToken.None));
    }

    [TestMethod]
    public async Task A_media_item_resolves_with_its_stored_destination()
    {
        var media = new FakeMediaLibraryService
        {
            GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([new MediaLibraryItem { Id = "clip", DestinationLayerId = "custom-lower" }]),
        };
        var preparation = new FakeCuePreparationService { PrepareMediaCueHandler = _ => new PreparedMediaCue() };
        IMacroMediaSource source = new MacroMediaSource(media, preparation, new FakeCuePreparationCoordinator());

        MacroMediaItemCue? cue = await source.ResolveMediaItemAsync("CLIP", CancellationToken.None);

        Assert.IsNotNull(cue);
        Assert.AreEqual("custom-lower", cue.DestinationLayerId);
    }

    [TestMethod]
    public async Task An_audio_cue_is_shaped_for_the_audio_lane_with_a_fade_or_a_cut()
    {
        var stored = new MediaLibraryItem { Id = "song", Type = "video" };
        var media = new FakeMediaLibraryService
        {
            GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([stored]),
        };
        var preparation = new FakeCuePreparationService { PrepareMediaCueHandler = _ => new PreparedMediaCue() };
        IMacroMediaSource source = new MacroMediaSource(media, preparation, new FakeCuePreparationCoordinator());

        Assert.IsNotNull(await source.ResolveAudioCueAsync("SONG", fadeIn: true, CancellationToken.None));
        Assert.IsNotNull(await source.ResolveAudioCueAsync("song", fadeIn: false, CancellationToken.None));

        MediaLibraryItem fade = preparation.PrepareMediaCueCalls[0];
        MediaLibraryItem cut = preparation.PrepareMediaCueCalls[1];
        Assert.AreEqual("audio", fade.Type);
        Assert.AreEqual(MediaPlaybackLayerTargetNames.Audio, fade.CueDefaults.Target);
        Assert.AreEqual("video", stored.Type, "The stored library item is cloned, not changed.");
        Assert.AreEqual("mediaUnderlay", stored.CueDefaults.Target);
        Assert.IsFalse(fade.CueDefaults.Muted);
        Assert.IsTrue(fade.CueDefaults.Autoplay);
        Assert.AreEqual(500, fade.CueDefaults.Transition?.Duration);
        Assert.AreEqual(0, cut.CueDefaults.Transition?.Duration);
    }

    [TestMethod]
    public async Task A_live_input_resolves_through_the_live_video_cue_request()
    {
        var coordinator = new FakeCuePreparationCoordinator
        {
            PrepareAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(new PreparedCueRecord
            {
                Payload = new RenderPayloadDescriptor { Id = "camera:default", Kind = RenderPayloadKind.LiveVideo },
            }),
        };
        IMacroMediaSource source = new MacroMediaSource(new FakeMediaLibraryService(), new FakeCuePreparationService(), coordinator);

        RenderPayloadDescriptor? payload = await source.ResolveLiveInputAsync("camera:default", CancellationToken.None);

        Assert.IsNotNull(payload);
        Assert.AreEqual(CueKind.LiveVideo, coordinator.PrepareAsyncCalls[0].Request.CueKind);
        Assert.AreEqual(OutputLayerKind.LiveVideo, coordinator.PrepareAsyncCalls[0].Request.Layer);
        Assert.AreEqual("camera:default", coordinator.PrepareAsyncCalls[0].Request.ContentRef.Id);
        Assert.AreEqual(ContentRefKind.MediaAsset, coordinator.PrepareAsyncCalls[0].Request.ContentRef.Kind);
    }

    [TestMethod]
    public async Task An_item_inside_a_media_playlist_resolves_when_the_root_does_not_hold_it()
    {
        var media = new FakeMediaLibraryService
        {
            GetPlaylistsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaPlaylistManifest>>(
                [new MediaPlaylistManifest { Id = "p", Items = [new MediaLibraryItem { Id = "in-playlist", DestinationLayerId = "custom-x" }] }]),
        };
        var preparation = new FakeCuePreparationService { PrepareMediaCueHandler = _ => new PreparedMediaCue() };
        IMacroMediaSource source = new MacroMediaSource(media, preparation, new FakeCuePreparationCoordinator());

        MacroMediaItemCue? cue = await source.ResolveMediaItemAsync("IN-PLAYLIST", CancellationToken.None);

        Assert.IsNotNull(cue);
        Assert.AreEqual("custom-x", cue.DestinationLayerId);
    }

    [TestMethod]
    public async Task A_media_item_that_cannot_be_prepared_resolves_to_null()
    {
        var media = new FakeMediaLibraryService
        {
            GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>([new MediaLibraryItem { Id = "clip" }]),
        };
        IMacroMediaSource source = new MacroMediaSource(media, new FakeCuePreparationService { PrepareMediaCueHandler = _ => null }, new FakeCuePreparationCoordinator());

        Assert.IsNull(await source.ResolveMediaItemAsync("clip", CancellationToken.None));
        Assert.IsNull(await source.ResolveAudioCueAsync("clip", fadeIn: false, CancellationToken.None));
    }
}
