using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Pipeline;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[TestClass]
public sealed class CueDispatcherTests
{
    [TestMethod]
    public async Task ClearLayersAsync_clears_layer_in_snapshot()
    {
        FakeCuePreparationCoordinator preparation = new();
        var prepareSlideAsyncResult = CreateSlidePreparedCue("slide-1");
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(prepareSlideAsyncResult);

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);
        CueDispatcher dispatcher = new(runtime);

        PreparedSlideCue cue = new()
        {
            PresentationPath = @"C:\shows\service.cpres",
            SlideId = "slide-1",
            InstanceKey = "slide-1",
        };
        DispatchReceipt applied = await dispatcher.DispatchSlideCueAsync(cue);
        Assert.IsTrue(applied.Succeeded);
        Assert.IsNotNull(runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].Payload);

        DispatchReceipt cleared = await dispatcher.ClearLayersAsync([BuiltInLayerIds.For(BackendOutputLayerKind.Slide)]);
        Assert.IsTrue(cleared.Succeeded);
        Assert.IsTrue(runtime.Snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].ClearOverride);
        Assert.IsTrue(runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Slide)].IsCleared);
    }

    [TestMethod]
    public async Task EndLiveAsync_clears_multiple_layers()
    {
        CuePipelineRuntime runtime = PipelineTestRuntime.Create();
        CueDispatcher dispatcher = new(runtime);

        await dispatcher.SetOverlayAsync(new OverlayContentState
        {
            Id = "msg",
            Name = "Welcome",
            Kind = OverlayContentKind.Message,
            IsVisible = true,
            Text = "Welcome!",
        });

        DispatchReceipt receipt = await dispatcher.EndLiveAsync();
        Assert.IsTrue(receipt.Succeeded);

        BackendOutputLayerKind[] clearedLayers =
        [
            BackendOutputLayerKind.Slide,
            BackendOutputLayerKind.Media,
            BackendOutputLayerKind.Audio,
            BackendOutputLayerKind.Announcements,
            BackendOutputLayerKind.Messages,
            BackendOutputLayerKind.Props,
            BackendOutputLayerKind.LiveVideo,
        ];

        foreach (BackendOutputLayerKind layer in clearedLayers)
            Assert.IsTrue(runtime.Snapshot.LayerSlots[BuiltInLayerIds.For(layer)].ClearOverride);
    }

    [TestMethod]
    public async Task DispatchSlideCueAsync_returns_failure_when_preparation_fails()
    {
        FakeCuePreparationCoordinator preparation = new();
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>((PreparedCueRecord?)null);

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);
        CueDispatcher dispatcher = new(runtime);

        DispatchReceipt receipt = await dispatcher.DispatchSlideCueAsync(new PreparedSlideCue
        {
            PresentationPath = @"C:\shows\service.cpres",
            SlideId = "slide-1",
        });

        Assert.IsFalse(receipt.Succeeded);
        Assert.Contains("preparation failed", receipt.Error!);
    }

    [TestMethod]
    public async Task DispatchMediaCueAsync_audio_target_routes_to_audio_layer()
    {
        FakeCuePreparationCoordinator preparation = new();
        preparation.PrepareMediaAsyncHandler = (cue, _) => Task.FromResult<PreparedCueRecord?>(new PreparedCueRecord
                {
                    Target = BuiltInLayerIds.For(cue.LayerKind), Role = cue.LayerKind,
                    ContentRef = new ContentRef { Kind = ContentRefKind.AudioCue, Id = cue.Media.MediaId },
                    Payload = new RenderPayloadDescriptor
                    {
                        Id = cue.Media.MediaId,
                        Kind = RenderPayloadKind.Audio,
                        DisplayName = cue.Media.DisplayName ?? string.Empty,
                        Detail = new MediaRenderPayload
                        {
                            Media = cue.Media,
                            Target = cue.Target,
                        },
                    },
                });

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(preparation: preparation);
        CueDispatcher dispatcher = new(runtime);

        DispatchReceipt receipt = await dispatcher.DispatchMediaCueAsync(
            new PreparedMediaCue
            {
                Media = new OutputLayerMedia
                {
                    MediaId = "walk-in-track",
                    DisplayName = "Walk In Track",
                    MediaType = "audio",
                },
            },
            BuiltInLayerIds.For(OutputLayerKind.Audio));

        Assert.IsTrue(receipt.Succeeded);
        Assert.IsNotNull(runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Audio)].Payload);
        Assert.IsNull(runtime.Snapshot.SessionState.Layers[BuiltInLayerIds.For(BackendOutputLayerKind.Media)].Payload);
        Assert.AreEqual("Walk In Track", runtime.Snapshot.LayerSlots[BuiltInLayerIds.For(BackendOutputLayerKind.Audio)].PreparedCue!.Payload.DisplayName);
    }

    private static PreparedCueRecord CreateSlidePreparedCue(string slideId) =>
        new()
        {
            Target = BuiltInLayerIds.For(BackendOutputLayerKind.Slide), Role = BackendOutputLayerKind.Slide,
            ContentRef = new ContentRef { Kind = ContentRefKind.Slide, Id = slideId },
            Payload = new RenderPayloadDescriptor
            {
                Id = slideId,
                Kind = RenderPayloadKind.Presentation,
                DisplayName = "Slide 1",
                Detail = new PresentationRenderPayload
                {
                    PresentationPath = @"C:\shows\service.cpres",
                    SlideId = slideId,
                },
            },
        };
}
