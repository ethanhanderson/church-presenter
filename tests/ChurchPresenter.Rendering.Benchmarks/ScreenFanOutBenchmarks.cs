using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Rendering;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Rendering.Benchmarks.Harness;

namespace ChurchPresenter.Rendering.Benchmarks;

/// <summary>
/// C738 evidence: the CPU cost of planning and composing frames for 3 audience screens with a full layer stack
/// (7 built-in visual layers + 16 custom layers + the Audio lane = 24 layers), and the cost of one take through
/// <see cref="LayerRouter"/>. Host work (Win2D raster, composition surfaces, present) cannot be measured here
/// because this project references only ChurchPresenter.Application. Budget: one 60 Hz frame (a report value, C738).
/// </summary>
public sealed class ScreenFanOutBenchmarks
{
    private const double FrameBudgetMicroseconds = 16_667;
    private const string BudgetSource = "C738";
    private const int CustomLayerCount = LayerStackDefinition.MaxCustomLayers;

    private static readonly string[] ScreenIds = ["main", "overflow", "lobby"];

    private LayerStackDefinition _stack = LayerStackDefaults.CreateDefault();
    private LiveSessionSnapshot _threeScreens = LiveSessionSnapshot.CreateEmpty();
    private LiveSessionSnapshot _oneScreen = LiveSessionSnapshot.CreateEmpty();
    private LiveSessionSnapshot _threeScreensRoutes = LiveSessionSnapshot.CreateEmpty();
    private HashSet<LayerId> _liveLayers = [];
    private OutputLookFeedRouting _plainRouting = new() { FeedId = "main" };
    private OutputLookFeedRouting _explicitRouting = new() { FeedId = "main" };
    private FrameComposer _composer = new(new BackendRenderFrameResolver());
    private LayerRouter _router = null!;
    private PreparedCueRecord _cue = new();
    private LayerId _takeTarget;

    /// <summary>Makes the scenarios. Ensures: every scenario shares one lazily built fixture.</summary>
    public static IEnumerable<BenchmarkScenario> CreateScenarios()
    {
        ScreenFanOutBenchmarks bench = new();
        yield return Make(nameof(PlanOneScreenNoRoutes), bench.PlanOneScreenNoRoutes, bench);
        yield return Make(nameof(PlanOneScreenExplicitRoutes), bench.PlanOneScreenExplicitRoutes, bench);
        yield return Make(nameof(ComposeOneScreen24Layers), bench.ComposeOneScreen24Layers, bench);
        yield return Make(nameof(ComposeThreeScreens24Layers), bench.ComposeThreeScreens24Layers, bench);
        yield return Make(nameof(ComposeThreeScreensExplicitRoutes), bench.ComposeThreeScreensExplicitRoutes, bench);
        yield return Make(nameof(TakeRouterOnlyThreeFeeds), bench.TakeRouterOnlyThreeFeeds, bench);
        yield return Make(nameof(TakeRouterAndComposeThreeScreens), bench.TakeRouterAndComposeThreeScreens, bench);
    }

    private static BenchmarkScenario Make<T>(string name, Func<T> measure, ScreenFanOutBenchmarks bench) =>
        BenchmarkScenario.Create(nameof(ScreenFanOutBenchmarks), name, FrameBudgetMicroseconds, BudgetSource, measure)
        with { Setup = bench.EnsureSetup };

    private bool _ready;

    /// <summary>Builds the stack, the 3-screen snapshots, the routings, and the router. Throws when a frame has not 24 layers.</summary>
    public void EnsureSetup()
    {
        if (_ready)
            return;

        _stack = BuildStack();
        _liveLayers = [.. _stack.VisualBottomToTop.Select(static layer => layer.Id)];
        _plainRouting = new OutputLookFeedRouting { FeedId = "main" };
        _explicitRouting = BuildExplicitRouting("main", _stack);

        _threeScreens = BuildSnapshot(ScreenIds, _stack, explicitRoutes: false);
        _oneScreen = BuildSnapshot(ScreenIds[..1], _stack, explicitRoutes: false);
        _threeScreensRoutes = BuildSnapshot(ScreenIds, _stack, explicitRoutes: true);

        foreach (LiveSessionSnapshot snapshot in new[] { _threeScreens, _oneScreen, _threeScreensRoutes })
        {
            RenderFrameSet frames = _composer.Compose(snapshot);
            foreach (AudienceRenderFrame frame in frames.AudienceFrames.Values)
            {
                if (frame.Layers.Count != 24)
                    throw new InvalidOperationException($"Fixture error: frame has {frame.Layers.Count} layers, expected 24.");
            }
        }

        OutputLookDefinition look = new() { Id = "bench", Name = "Bench" };
        foreach (string id in ScreenIds)
            look.Routes.Add(BuildExplicitRouting(id, _stack));

        BenchRoutingService routing = new(look, [.. ScreenIds.Select(static id => new OutputFeedDefinition { Id = id, DisplayName = id })]);
        _router = new LayerRouter(
            new BackendRenderEngine(),
            new ChurchPresenter.Backend.Commands.LiveCommandExecutor(new BackendRenderEngine()),
            routing,
            new ChurchPresenter.Services.Show.Transitions.ShowTransitionDefaults(),
            new BenchLayerStackService(_stack));

        _takeTarget = new LayerId(BuiltInLayerIds.Slide);
        _cue = new PreparedCueRecord
        {
            Target = _takeTarget,
            Role = OutputLayerKind.Slide,
            Payload = Payload("take-slide"),
        };
        _ready = true;
    }

    /// <summary>Measured: <see cref="ScreenLayerPlanner.Plan"/> for one screen, no explicit routes.</summary>
    public int PlanOneScreenNoRoutes() => ScreenLayerPlanner.Plan(_stack, _plainRouting, _liveLayers).Count;

    /// <summary>Measured: <see cref="ScreenLayerPlanner.Plan"/> for one screen with an explicit route per layer.</summary>
    public int PlanOneScreenExplicitRoutes() => ScreenLayerPlanner.Plan(_stack, _explicitRouting, _liveLayers).Count;

    /// <summary>Measured: <see cref="FrameComposer.Compose"/> for 1 audience screen, 24 live layers.</summary>
    public RenderFrameSet ComposeOneScreen24Layers() => _composer.Compose(_oneScreen);

    /// <summary>Measured: <see cref="FrameComposer.Compose"/> for 3 audience screens, 24 live layers each.</summary>
    public RenderFrameSet ComposeThreeScreens24Layers() => _composer.Compose(_threeScreens);

    /// <summary>Measured: as above, with 23 explicit routes per feed (worst case for route lookup).</summary>
    public RenderFrameSet ComposeThreeScreensExplicitRoutes() => _composer.Compose(_threeScreensRoutes);

    /// <summary>Measured: one take through <see cref="LayerRouter.ApplyPreparedCue"/> (freeze into the snapshot, rebuild the Look for 3 feeds x 23 layers).</summary>
    public LiveSessionSnapshot TakeRouterOnlyThreeFeeds() => _router.ApplyPreparedCue(_threeScreensRoutes, _cue);

    /// <summary>Measured: one take (router) plus the canonical compose of 3 screens. This is the CPU part of a warm take-live for this stack.</summary>
    public RenderFrameSet TakeRouterAndComposeThreeScreens() =>
        _composer.Compose(_router.ApplyPreparedCue(_threeScreensRoutes, _cue));

    private static LayerStackDefinition BuildStack()
    {
        LayerStackDefinition defaults = LayerStackDefaults.CreateDefault();
        List<LayerDefinition> visual = [.. defaults.VisualBottomToTop];
        int maskIndex = visual.Count - 1;
        for (int index = 0; index < CustomLayerCount; index++)
        {
            visual.Insert(maskIndex + index, new LayerDefinition
            {
                Id = new LayerId($"custom-bench-{index:00}"),
                Name = $"Custom {index:00}",
                Accepts = LayerContentKinds.Slide,
                Occupancy = LayerOccupancy.Single,
            });
        }

        LayerStackResult result = LayerStackDefinition.TryCreate(1, visual, defaults.Audio);
        return result.Stack ?? throw new InvalidOperationException("Fixture stack invalid: " + result.Error);
    }

    private static OutputLookFeedRouting BuildExplicitRouting(string feedId, LayerStackDefinition stack)
    {
        OutputLookFeedRouting routing = new() { FeedId = feedId };
        foreach (LayerDefinition layer in stack.VisualBottomToTop)
            routing.Layers.Add(new OutputLayerRouteDefinition { Layer = layer.Id.Value, Enabled = true });
        return routing;
    }

    private static RenderPayloadDescriptor Payload(string id) => new()
    {
        Id = id,
        Kind = RenderPayloadKind.Presentation,
        DisplayName = id,
        Detail = new PresentationRenderPayload { SlideId = id },
    };

    private static LiveSessionSnapshot BuildSnapshot(IReadOnlyList<string> screenIds, LayerStackDefinition stack, bool explicitRoutes)
    {
        LiveSessionSnapshot empty = LiveSessionSnapshot.CreateEmpty();
        Dictionary<string, OutputScreen> screens = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, OutputLookFeedRouting> feeds = new(StringComparer.OrdinalIgnoreCase);
        foreach (string id in screenIds)
        {
            screens[id] = new OutputScreen { Id = id, Name = id, Kind = OutputScreenKind.Audience };
            feeds[id] = explicitRoutes ? BuildExplicitRouting(id, stack) : new OutputLookFeedRouting { FeedId = id };
        }

        Dictionary<LayerId, LayerState> layers = new(empty.SessionState.Layers);
        foreach (LayerDefinition layer in stack.VisualBottomToTop.Append(stack.Audio))
        {
            layers[layer.Id] = new LayerState
            {
                Layer = layer.Id,
                Role = layer.BuiltInKind ?? OutputLayerKind.Slide,
                IsVisible = true,
                Payload = Payload("payload-" + layer.Id.Value),
            };
        }

        return empty with
        {
            SessionState = empty.SessionState with { Screens = screens, Layers = layers },
            LayerStack = stack,
            FeedRoutings = feeds,
        };
    }

    private sealed class BenchLayerStackService(LayerStackDefinition stack) : ILayerStackService
    {
        public LayerStackDefinition Current { get; } = stack;

        public LayerStackDiagnostic? Diagnostic => null;

        public event EventHandler? DiagnosticChanged { add { } remove { } }

        public event EventHandler<LayerStackChangedEventArgs>? Changed { add { } remove { } }

        public Task<LayerStackResult> ApplyEditAsync(Func<LayerStackDefinition, LayerStackResult> edit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<LayerStackResult> ResetToDefaultAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task ReloadAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class BenchRoutingService(OutputLookDefinition look, IReadOnlyList<OutputFeedDefinition> feeds)
        : ChurchPresenter.Services.Output.IOutputRoutingService
    {
        public event EventHandler? Changed { add { } remove { } }

        public IReadOnlyList<OutputFeedDefinition> Feeds { get; } = feeds;

        public IReadOnlyList<OutputLookDefinition> Looks { get; } = [look];

        public string ActiveLookId => ActiveLook.Id;

        public OutputLookDefinition ActiveLook { get; } = look;

        public bool RoutesLayer(string feedId, OutputLayerKind layerKind) => true;

        public Task SetActiveLookAsync(string lookId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SetLayerRoutingAsync(string feedId, OutputLayerKind layerKind, bool enabled, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SetRoutesAsync(IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SetClearGroupsAsync(IEnumerable<OutputLookClearGroupDefinition> clearGroups, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<OutputLookDefinition> CreateLookAsync(string? name, string? copyFromLookId = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task RenameLookAsync(string lookId, string name, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task DeleteLookAsync(string lookId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task SetLookRoutesAsync(string lookId, IEnumerable<OutputLookFeedRouting> routes, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
