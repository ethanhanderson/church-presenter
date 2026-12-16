namespace ChurchPresenter.Rendering.Benchmarks.Harness;

/// <summary>
/// One measured case: a suite (the benchmark class), a case name, the budget a record cites, an optional setup, and the measured action.
/// The budget is a report value only. It never fails the run (C216, C671).
/// </summary>
public sealed record BenchmarkScenario
{
    private BenchmarkScenario(string suite, string caseName, double budgetMicroseconds, string budgetSource, Action<long> runBatch)
    {
        Suite = suite;
        CaseName = caseName;
        BudgetMicroseconds = budgetMicroseconds;
        BudgetSource = budgetSource;
        RunBatch = runBatch;
    }

    /// <summary>The suite name, for example <c>LastMileRasterBenchmarks</c>.</summary>
    public string Suite { get; }

    /// <summary>The case name, for example <c>CompileFitPlanLyric</c>.</summary>
    public string CaseName { get; }

    /// <summary>The name that <c>--filter</c> matches: <c>Suite.CaseName</c>.</summary>
    public string FullName => $"{Suite}.{CaseName}";

    /// <summary>The report budget for one operation, in microseconds.</summary>
    public double BudgetMicroseconds { get; }

    /// <summary>The record that owns the budget, for example <c>C671 REQ-VER-037</c>.</summary>
    public string BudgetSource { get; }

    /// <summary>Runs once before calibration and warm-up (the old <c>[GlobalSetup]</c>).</summary>
    public Action? Setup { get; init; }

    /// <summary>The number of logical operations in one invocation (the old <c>OperationsPerInvoke</c>).</summary>
    public int OperationsPerInvoke { get; init; } = 1;

    /// <summary>Runs the measured action the given number of times.</summary>
    internal Action<long> RunBatch { get; }

    /// <summary>
    /// Makes a scenario from an action that returns a value.
    /// Requires: <paramref name="suite"/>, <paramref name="caseName"/>, and <paramref name="budgetSource"/> are not empty;
    /// <paramref name="budgetMicroseconds"/> is above 0.
    /// Ensures: each invocation stores the result in a generic static sink, so the JIT cannot remove the call and value results do not box.
    /// </summary>
    public static BenchmarkScenario Create<T>(
        string suite,
        string caseName,
        double budgetMicroseconds,
        string budgetSource,
        Func<T> measure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(suite);
        ArgumentException.ThrowIfNullOrWhiteSpace(caseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(budgetSource);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budgetMicroseconds);
        ArgumentNullException.ThrowIfNull(measure);
        return new BenchmarkScenario(suite, caseName, budgetMicroseconds, budgetSource, count =>
        {
            for (long index = 0; index < count; index++)
                Sink<T>.Value = measure();
        });
    }

    private static class Sink<T>
    {
        // A static store keeps the result observable, so the JIT keeps the measured call.
        public static T? Value;
    }
}
