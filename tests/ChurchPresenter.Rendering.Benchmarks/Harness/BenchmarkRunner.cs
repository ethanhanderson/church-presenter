using System.Diagnostics;

namespace ChurchPresenter.Rendering.Benchmarks.Harness;

/// <summary>
/// Runs one scenario with <see cref="Stopwatch"/>: setup, batch calibration, warm-up samples, then measured samples.
/// Each sample runs a batch of invocations, so sub-microsecond work is not lost in timer resolution.
/// </summary>
public static class BenchmarkRunner
{
    private const long MaxBatch = 1L << 32;

    // Tiered JIT needs about 2 s of steady calls before the compile path runs optimized code.
    // With 0.3-1 s, CompileFitPlanLyric measured 2-4x slower, with two modes.
    private static readonly TimeSpan MinimumWarmUp = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Runs warm-up samples.
    /// Ensures: runs at least <paramref name="samples"/> samples and continues until <see cref="MinimumWarmUp"/> has passed.
    /// </summary>
    private static void WarmUp(BenchmarkScenario scenario, long batch, int samples)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        for (int sample = 0; sample < samples || elapsed.Elapsed < MinimumWarmUp; sample++)
            scenario.RunBatch(batch);
    }

    /// <summary>
    /// Measures one scenario.
    /// Requires: <paramref name="scenario"/> and <paramref name="options"/> are not null; <c>options.Iterations</c> is 1 or more.
    /// Ensures: the result has one per-operation time for each measured sample; allocation counts only the timed regions;
    /// GC counts cover the measured phase. An exception from the scenario goes to the caller.
    /// </summary>
    public static ScenarioResult Run(BenchmarkScenario scenario, RunOptions options)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(options);

        scenario.Setup?.Invoke();
        long ticksPerSample = (long)(options.SampleMilliseconds * Stopwatch.Frequency / 1000.0);
        long batch = Calibrate(scenario, ticksPerSample);
        WarmUp(scenario, batch, options.Warmup);

        // Calibration ran on unoptimized tier-0 code, so size the batch again on warm code.
        batch = ScaleBatch(batch, TimeBatch(scenario, batch), ticksPerSample);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        int[] gcBefore = CollectionCounts();
        SampleSet measured = RunSamples(scenario, batch, options.Iterations);
        int[] gcAfter = CollectionCounts();

        long operations = batch * scenario.OperationsPerInvoke * options.Iterations;
        return new ScenarioResult
        {
            Suite = scenario.Suite,
            CaseName = scenario.CaseName,
            OperationsPerSample = batch * scenario.OperationsPerInvoke,
            Samples = options.Iterations,
            Statistics = SampleStatistics.FromMicroseconds(measured.PerOperationMicroseconds),
            AllocatedBytesPerOperation = (double)measured.AllocatedBytes / operations,
            Gen0Collections = gcAfter[0] - gcBefore[0],
            Gen1Collections = gcAfter[1] - gcBefore[1],
            Gen2Collections = gcAfter[2] - gcBefore[2],
            BudgetMicroseconds = scenario.BudgetMicroseconds,
            BudgetSource = scenario.BudgetSource,
        };
    }

    /// <summary>
    /// Finds the batch size that fills one sample.
    /// Requires: <paramref name="ticksPerSample"/> is above 0.
    /// Ensures: returns 1 when one invocation already fills the sample; otherwise a batch near the target.
    /// </summary>
    private static long Calibrate(BenchmarkScenario scenario, long ticksPerSample)
    {
        // The pilot call takes the JIT cost, so it must not size the batch.
        _ = TimeBatch(scenario, 1);
        long batch = 1;
        long elapsed = TimeBatch(scenario, batch);
        while (elapsed < ticksPerSample / 8 && batch < MaxBatch)
        {
            batch *= 4;
            elapsed = TimeBatch(scenario, batch);
        }

        // One refinement pass: tier-up during the growth loop can make the first estimate too small.
        batch = ScaleBatch(batch, elapsed, ticksPerSample);
        return ScaleBatch(batch, TimeBatch(scenario, batch), ticksPerSample);
    }

    private static long ScaleBatch(long batch, long elapsed, long ticksPerSample)
    {
        double scaled = elapsed <= 0 ? batch : batch * (double)ticksPerSample / elapsed;
        return Math.Clamp((long)scaled, 1, MaxBatch);
    }

    private static long TimeBatch(BenchmarkScenario scenario, long batch)
    {
        long start = Stopwatch.GetTimestamp();
        scenario.RunBatch(batch);
        return Stopwatch.GetTimestamp() - start;
    }

    private static SampleSet RunSamples(BenchmarkScenario scenario, long batch, int count)
    {
        double[] perOperation = new double[count];
        long allocated = 0;
        double operations = batch * (double)scenario.OperationsPerInvoke;
        for (int sample = 0; sample < count; sample++)
        {
                long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            scenario.RunBatch(batch);
            long elapsed = Stopwatch.GetTimestamp() - start;
            allocated += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            perOperation[sample] = elapsed * 1_000_000.0 / Stopwatch.Frequency / operations;
        }

        return new SampleSet(perOperation, allocated);
    }

    private static int[] CollectionCounts() => [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];

    private readonly record struct SampleSet(double[] PerOperationMicroseconds, long AllocatedBytes);
}
