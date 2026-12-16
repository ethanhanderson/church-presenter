using ChurchPresenter.Rendering.Benchmarks.Harness;

namespace ChurchPresenter.Rendering.Benchmarks;

/// <summary>Every scenario in this project, in run order.</summary>
public static class BenchmarkCatalog
{
    /// <summary>
    /// Lists all scenarios.
    /// Ensures: full names are unique; each scenario carries the budget that a record (C216, C671) cites.
    /// </summary>
    public static IReadOnlyList<BenchmarkScenario> All() =>
    [
        .. LastMileRasterBenchmarks.CreateScenarios(),
        .. InteractivePaintPreviewBenchmarks.CreateScenarios(),
        .. PipelineLatencyBenchmarks.CreateScenarios(),
        .. ScreenFanOutBenchmarks.CreateScenarios(),
    ];
}
