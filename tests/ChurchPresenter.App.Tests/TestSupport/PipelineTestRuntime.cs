using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Diagnostics;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Pipeline.Rendering;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Output;
using ChurchPresenter.Services.Pipeline;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.TestSupport;

internal static class PipelineTestRuntime
{
    internal static CuePipelineRuntime Create(
        FakeOutputRoutingService? routing = null,
        FakeCuePreparationCoordinator? preparation = null,
        FakeOutputTopologyService? topology = null,
        IEnumerable<IAudienceHostAdapter>? audienceAdapters = null,
        IRenderFrameResolver? frameResolver = null,
        FakeLayerStackService? layerStack = null)
    {
        layerStack ??= new FakeLayerStackService();
        BackendRenderEngine renderEngine = new();
        LiveCommandExecutor commandExecutor = new(renderEngine);
        routing ??= CreateDefaultRouting();
        topology ??= CreateDefaultTopology();

        FakeStageLayoutRegistryService stageLayouts = new();
        var getLayoutsResult = new Dictionary<string, StageLayout>();
        stageLayouts.GetLayoutsHandler = () => getLayoutsResult;
        var getDefaultLayoutIdsByScreenIdResult = new Dictionary<string, string>();
        stageLayouts.GetDefaultLayoutIdsByScreenIdHandler = () => getDefaultLayoutIdsByScreenIdResult;

        LayerRouter layerRouter = new(renderEngine, commandExecutor, routing, new ShowTransitionDefaults(), layerStack);
        FrameComposer frameComposer = new(frameResolver ?? new BackendRenderFrameResolver());
        preparation ??= new FakeCuePreparationCoordinator();

        return new CuePipelineRuntime(
            commandExecutor,
            layerRouter,
            frameComposer,
            preparation,
            routing,
            topology,
            stageLayouts,
            new PipelineDiagnostics(),
            NullLogger<CuePipelineRuntime>.Instance,
            layerStack,
            audienceAdapters: audienceAdapters);
    }

    internal static FakeOutputRoutingService CreateDefaultRouting()
    {
        FakeOutputRoutingService routing = new();
        routing.ActiveLookId = "default";
        routing.ActiveLook = new OutputLookDefinition
        {
            Id = "default",
            Name = "Default",
        };
        routing.Looks = [
            new OutputLookDefinition { Id = "default", Name = "Default" },
        ];
        routing.Feeds = Array.Empty<OutputFeedDefinition>();
        return routing;
    }

    internal static FakeOutputTopologyService CreateDefaultTopology()
    {
        FakeOutputTopologyService topology = new();
        var getSnapshotResult = new OutputTopologySnapshot();
        topology.GetSnapshotHandler = () => getSnapshotResult;
        return topology;
    }
}
