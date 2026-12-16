using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Rendering.Benchmarks.Harness;

namespace ChurchPresenter.Rendering.Benchmarks;

/// <summary>
/// Last-mile raster contract: compile + fit a lyric slide onto 4K, then plan its paint runs (REQ-VER-034).
/// Budget: 12-layer lyric compile + fit + plan &lt; 1 ms (C216; C671 REQ-VER-035). A report, not a CI gate.
/// </summary>
public class LastMileRasterBenchmarks
{
    private const double LyricBudgetMicroseconds = 1000;

    private readonly SlideSceneCompiler _compiler = new();
    private PresentationProject _lyricProject = new();

    /// <summary>
    /// Makes the last-mile scenario.
    /// Ensures: <see cref="CompileFitPlanLyric"/> carries the 12-layer lyric budget of 1 ms.
    /// </summary>
    public static IEnumerable<BenchmarkScenario> CreateScenarios()
    {
        LastMileRasterBenchmarks bench = new();
        yield return BenchmarkScenario.Create(
            nameof(LastMileRasterBenchmarks),
            nameof(CompileFitPlanLyric),
            LyricBudgetMicroseconds,
            "C216; C671 REQ-VER-035",
            bench.CompileFitPlanLyric) with { Setup = bench.Setup };
    }

    /// <summary>Builds the 12-layer lyric project (the old <c>[GlobalSetup]</c>).</summary>
    public void Setup()
    {
        _lyricProject = RenderingBenchmarkFixtures.CreateProject(layerCount: 12);
    }

    /// <summary>
    /// Measured: the budgeted last-mile path for a 12-layer lyric: audience compile, uniform fit onto 4K, and paint-run plan.
    /// Budget: &lt; 1 ms (C216; C671 REQ-VER-035).
    /// </summary>
    public int CompileFitPlanLyric()
    {
        SlideScene scene = _compiler.Compile(new SceneCompileRequest
        {
            Project = _lyricProject,
            Slide = _lyricProject.Slides[0],
            Intent = RenderIntent.AudienceOutput,
        }).Scene;
        (SlideScene fitted, UniformFitMetrics _) = SlideSceneFitter.Uniform(scene, LastMileRasterBudget.FourK);
        return SlidePaintRunPlanner.Plan(fitted).Count;
    }
}
