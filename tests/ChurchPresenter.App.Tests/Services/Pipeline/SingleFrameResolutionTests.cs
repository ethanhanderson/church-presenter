using ChurchPresenter.Backend.Layers;
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Pipeline;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

[TestClass]
public sealed class SingleFrameResolutionTests
{
    [TestMethod]
    public async Task Take_live_resolves_composed_frames_exactly_once()
    {
        CountingRenderFrameResolver counting = new(new BackendRenderFrameResolver());

        FakeCuePreparationCoordinator preparation = new();
        var prepareSlideAsyncResult = CreateSlidePreparedCue("slide-1");
        preparation.PrepareSlideAsyncHandler = (_, _) => Task.FromResult<PreparedCueRecord?>(prepareSlideAsyncResult);

        CuePipelineRuntime runtime = PipelineTestRuntime.Create(
            preparation: preparation,
            frameResolver: counting);

        await runtime.DispatchSlideCueAsync(new PreparedSlideCue { SlideId = "slide-1" });

        Assert.AreEqual(1, counting.ResolveCount);
    }

    private static PreparedCueRecord CreateSlidePreparedCue(string slideId) =>
        new()
        {
            Target = BuiltInLayerIds.For(BackendOutputLayerKind.Slide), Role = BackendOutputLayerKind.Slide,
            ContentRef = new ContentRef
            {
                Kind = ContentRefKind.Slide,
                Id = slideId,
            },
            Payload = new RenderPayloadDescriptor
            {
                Id = slideId,
                Kind = RenderPayloadKind.Presentation,
                DisplayName = slideId,
                Detail = new PresentationRenderPayload
                {
                    SlideId = slideId,
                },
            },
        };

    private sealed class CountingRenderFrameResolver : IRenderFrameResolver
    {
        private readonly IRenderFrameResolver _inner;

        public CountingRenderFrameResolver(IRenderFrameResolver inner)
        {
            _inner = inner;
        }

        public int ResolveCount { get; private set; }

        public RenderFrameSet Resolve(LiveRenderSessionState state)
        {
            ResolveCount++;
            return _inner.Resolve(state);
        }
    }
}