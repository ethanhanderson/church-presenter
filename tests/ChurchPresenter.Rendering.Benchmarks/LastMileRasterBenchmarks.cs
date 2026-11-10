using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;

using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Rendering.Benchmarks;

/// <summary>
/// Last-mile raster contracts: compile + fit a lyric slide, and the 4K vs 8K working-set math
/// that forbids full-frame SSAA on audience output (REQ-VER-034, REQ-RND-016).
/// </summary>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 1, iterationCount: 5, launchCount: 1)]
public class LastMileRasterBenchmarks
{
    private readonly SlideSceneCompiler _compiler = new();
    private PresentationProject _lyricProject = new();
    private SlideScene _lyricScene = new();
    private RenderProfile _audience = null!;
    private RenderProfile _prohibitedSupersample = null!;

    [GlobalSetup]
    public void Setup()
    {
        _lyricProject = RenderingBenchmarkFixtures.CreateProject(layerCount: 12);
        _lyricScene = _compiler.Compile(new SceneCompileRequest
        {
            Project = _lyricProject,
            Slide = _lyricProject.Slides[0],
            Intent = RenderIntent.AudienceOutput,
        }).Scene;
        _audience = RenderProfileResolver.ForLiveOutput(LastMileRasterBudget.FourK, PixelSize.FullHd);
        _prohibitedSupersample = RenderProfileResolver.ForBenchmark(
            LastMileRasterBudget.FourK,
            PixelSize.FullHd,
            vectorSupersampleFactor: 2);
    }

    [Benchmark]
    public SlideScene CompileLyricScene()
    {
        return _compiler.Compile(new SceneCompileRequest
        {
            Project = _lyricProject,
            Slide = _lyricProject.Slides[0],
            Intent = RenderIntent.AudienceOutput,
        }).Scene;
    }

    [Benchmark]
    public (double Scale, double OffsetX, double OffsetY) FitHdOntoFourK() =>
        SlideSceneFitter.ResolvePresentationFitTransform(_lyricScene.RenderSize, LastMileRasterBudget.FourK);

    [Benchmark]
    public (SlideScene Scene, UniformFitMetrics Metrics) UniformFitHdOntoFourK() =>
        SlideSceneFitter.Uniform(_lyricScene, LastMileRasterBudget.FourK);

    [Benchmark]
    public long DestinationFourKBgraBytes() => LastMileRasterBudget.BgraBytes(_audience.ContentPixelSize);

    [Benchmark]
    public long ProhibitedEightKBgraBytes() =>
        LastMileRasterBudget.BgraBytes(_prohibitedSupersample.HybridVectorRasterSize);

    [Benchmark]
    public IReadOnlyList<SlidePaintRun> PlanLyricPaintRuns() => SlidePaintRunPlanner.Plan(_lyricScene);

    [Benchmark]
    public string AudienceCacheKey() => _audience.ToCacheKey();
}
