using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Rendering;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Rendering.Benchmarks.Harness;
using ChurchPresenter.Services.Output;

namespace ChurchPresenter.Rendering.Benchmarks;

/// <summary>
/// Cue pipeline hot path: warm take-live through the command executor and one compose.
/// Budget: warm take-live ~50 ms (C216). A report, not a CI gate.
/// </summary>
public class PipelineLatencyBenchmarks
{
    private const double WarmTakeLiveBudgetMicroseconds = 50_000;

    private readonly FrameComposer _composer = new(new BackendRenderFrameResolver());
    private readonly LiveCommandExecutor _executor = new(new BackendRenderEngine());
    private LiveSessionSnapshot _snapshot = LiveSessionSnapshot.CreateEmpty();
    private RenderPayloadDescriptor _replacementPayload = new();

    /// <summary>
    /// Makes the warm take-live scenario.
    /// Ensures: <see cref="WarmTakeLiveSingleResolution"/> carries the ~50 ms warm take-live budget.
    /// </summary>
    public static IEnumerable<BenchmarkScenario> CreateScenarios()
    {
        PipelineLatencyBenchmarks bench = new();
        yield return BenchmarkScenario.Create(
            nameof(PipelineLatencyBenchmarks),
            nameof(WarmTakeLiveSingleResolution),
            WarmTakeLiveBudgetMicroseconds,
            "C216 REQ-RT-025",
            bench.WarmTakeLiveSingleResolution) with { Setup = bench.Setup };
    }

    /// <summary>Builds the live snapshot with one audience screen and the replacement slide payload (the old <c>[GlobalSetup]</c>).</summary>
    public void Setup()
    {
        _snapshot = LiveSessionSnapshot.CreateEmpty() with
        {
            SessionState = LiveSessionSnapshot.CreateEmpty().SessionState with
            {
                Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
                {
                    ["main"] = new OutputScreen
                    {
                        Id = "main",
                        Name = "Main",
                        Kind = OutputScreenKind.Audience,
                    },
                },
                ActiveLook = new LookPreset
                {
                    Id = "benchmark-look",
                    Name = "Benchmark Look",
                    ScreenRoutes =
                    [
                        new ScreenLayerRouting
                        {
                            ScreenId = "main",
                            Layers =
                            [
                                new LayerRoute { Layer = BuiltInLayerIds.For(OutputLayerKind.Slide), IsEnabled = true },
                            ],
                        },
                    ],
                },
                Layers = new Dictionary<LayerId, LayerState>(LiveRenderSessionState.CreateEmptyLayers())
                {
                    [BuiltInLayerIds.For(OutputLayerKind.Slide)] = new LayerState
                    {
                        Layer = BuiltInLayerIds.For(OutputLayerKind.Slide),
                        Role = OutputLayerKind.Slide,
                        IsVisible = true,
                        Payload = new RenderPayloadDescriptor
                        {
                            Id = "benchmark-slide",
                            Kind = RenderPayloadKind.Presentation,
                            DisplayName = "Benchmark Slide",
                            Detail = new PresentationRenderPayload
                            {
                                SlideId = "benchmark-slide",
                            },
                        },
                    },
                },
            },
        };

        _replacementPayload = new RenderPayloadDescriptor
        {
            Id = "replacement-slide",
            Kind = RenderPayloadKind.Presentation,
        };
    }

    /// <summary>Measured: warm take-live via the executor: one command, exactly one canonical compose (REQ-RT-025). Budget ~50 ms (C216).</summary>
    public RenderFrameSet WarmTakeLiveSingleResolution()
    {
        ActionResult result = _executor.Execute(
            _snapshot.SessionState,
            LiveCommandExecutor.SetLayerPayload(BuiltInLayerIds.For(OutputLayerKind.Slide), OutputLayerKind.Slide, _replacementPayload));
        return _composer.Compose(_snapshot with
        {
            SessionState = result.State,
        });
    }
}
