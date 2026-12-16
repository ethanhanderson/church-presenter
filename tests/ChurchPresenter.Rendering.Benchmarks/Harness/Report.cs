using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ChurchPresenter.Rendering.Benchmarks.Harness;

/// <summary>Summary statistics of per-operation times, in microseconds.</summary>
public sealed record SampleStatistics(double Mean, double Median, double P95, double Min, double Max)
{
    /// <summary>
    /// Computes the statistics.
    /// Requires: <paramref name="values"/> has at least one value.
    /// Ensures: the median and p95 use linear interpolation between sorted samples.
    /// </summary>
    public static SampleStatistics FromMicroseconds(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfZero(values.Count);
        double[] sorted = [.. values.Order()];
        return new SampleStatistics(sorted.Average(), Percentile(sorted, 0.50), Percentile(sorted, 0.95), sorted[0], sorted[^1]);
    }

    private static double Percentile(double[] sorted, double fraction)
    {
        double position = (sorted.Length - 1) * fraction;
        int lower = (int)Math.Floor(position);
        int upper = Math.Min(lower + 1, sorted.Length - 1);
        return sorted[lower] + ((sorted[upper] - sorted[lower]) * (position - lower));
    }
}

/// <summary>The measured result of one scenario.</summary>
public sealed record ScenarioResult
{
    /// <summary>The suite name.</summary>
    public required string Suite { get; init; }

    /// <summary>The case name with parameter values.</summary>
    public required string CaseName { get; init; }

    /// <summary>Logical operations in one sample (batch size times operations per invoke).</summary>
    public required long OperationsPerSample { get; init; }

    /// <summary>Measured samples.</summary>
    public required int Samples { get; init; }

    /// <summary>Per-operation time statistics, in microseconds.</summary>
    public required SampleStatistics Statistics { get; init; }

    /// <summary>Bytes allocated on the measuring thread per operation, timed regions only.</summary>
    public required double AllocatedBytesPerOperation { get; init; }

    /// <summary>Gen0 collections during the measured phase.</summary>
    public required int Gen0Collections { get; init; }

    /// <summary>Gen1 collections during the measured phase.</summary>
    public required int Gen1Collections { get; init; }

    /// <summary>Gen2 collections during the measured phase.</summary>
    public required int Gen2Collections { get; init; }

    /// <summary>The report budget per operation, in microseconds.</summary>
    public required double BudgetMicroseconds { get; init; }

    /// <summary>The record that owns the budget.</summary>
    public required string BudgetSource { get; init; }

    /// <summary>"PASS" when the mean is within the budget, else "OVER". A report value only.</summary>
    public string BudgetStatus => Statistics.Mean <= BudgetMicroseconds ? "PASS" : "OVER";
}

/// <summary>Facts about the process that change how far a reader can trust the numbers.</summary>
public sealed record RunEnvironment(
    bool IsOptimized,
    bool DebuggerAttached,
    string Runtime,
    string OperatingSystem,
    string Architecture,
    int ProcessorCount,
    long StopwatchFrequency)
{
    /// <summary>
    /// Reads the current process.
    /// Ensures: <see cref="IsOptimized"/> is false when this assembly or the Application assembly has the JIT optimizer turned off (a Debug build).
    /// </summary>
    public static RunEnvironment Capture()
    {
        bool optimized = IsAssemblyOptimized(typeof(RunEnvironment).Assembly)
            && IsAssemblyOptimized(typeof(ChurchPresenter.Backend.Rendering.SlideSceneCompiler).Assembly);
        return new RunEnvironment(
            optimized,
            Debugger.IsAttached,
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            Environment.ProcessorCount,
            Stopwatch.Frequency);
    }

    /// <summary>Warnings to print before the results. Empty when the run is a Release build without a debugger.</summary>
    public IEnumerable<string> Warnings()
    {
        if (!IsOptimized)
            yield return "WARNING: the build is not optimized (Debug). Use -c Release for numbers you compare.";
        if (DebuggerAttached)
            yield return "WARNING: a debugger is attached. Timings are not representative.";
    }

    private static bool IsAssemblyOptimized(Assembly assembly)
    {
        DebuggableAttribute? attribute = assembly.GetCustomAttribute<DebuggableAttribute>();
        return attribute is null || !attribute.IsJITOptimizerDisabled;
    }
}

/// <summary>Prints results as a text table and writes them as JSON.</summary>
public static class Report
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>
    /// Formats a time given in microseconds with a unit that keeps 3 or 4 significant digits.
    /// Ensures: the unit is one of <c>ns</c>, <c>us</c>, <c>ms</c>, <c>s</c>.
    /// </summary>
    public static string FormatTime(double microseconds) => microseconds switch
    {
        < 1 => Format(microseconds * 1000, "ns"),
        < 1000 => Format(microseconds, "us"),
        < 1_000_000 => Format(microseconds / 1000, "ms"),
        _ => Format(microseconds / 1_000_000, "s"),
    };

    /// <summary>
    /// Formats a byte count per operation.
    /// Ensures: whole bytes below 1 KB, else KB or MB with one decimal; 0 prints as "0 B".
    /// </summary>
    public static string FormatBytes(double bytes) => bytes switch
    {
        < 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes:0} B"),
        < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024:0.0} KB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024 * 1024):0.0} MB"),
    };

    /// <summary>
    /// Writes the table header.
    /// Requires: <paramref name="writer"/> is not null.
    /// </summary>
    public static void WriteHeader(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteLine();
        writer.WriteLine(Row("Scenario", "Ops/sample", "Mean", "Median", "P95", "Min", "Max", "Alloc/op", "GC 0/1/2", "Budget", "Status"));
    }
    /// <summary>
    /// Writes one result row.
    /// Requires: <paramref name="writer"/> and <paramref name="result"/> are not null.
    /// </summary>
    public static void WriteRow(TextWriter writer, ScenarioResult result)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(result);
        SampleStatistics stats = result.Statistics;
        writer.WriteLine(Row(
            $"{result.Suite}.{result.CaseName}",
            result.OperationsPerSample.ToString(CultureInfo.InvariantCulture),
            FormatTime(stats.Mean),
            FormatTime(stats.Median),
            FormatTime(stats.P95),
            FormatTime(stats.Min),
            FormatTime(stats.Max),
            FormatBytes(result.AllocatedBytesPerOperation),
            $"{result.Gen0Collections}/{result.Gen1Collections}/{result.Gen2Collections}",
            "< " + FormatTime(result.BudgetMicroseconds),
            result.BudgetStatus));
    }

    /// <summary>
    /// Writes the budget summary after the table.
    /// Requires: <paramref name="writer"/> and <paramref name="results"/> are not null.
    /// Ensures: lists each case with its budget source; states that budgets do not change the exit code.
    /// </summary>
    public static void WriteBudgetSummary(TextWriter writer, IReadOnlyList<ScenarioResult> results)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(results);
        writer.WriteLine();
        writer.WriteLine("Budgets (mean per operation; reports only, not CI gates; C216, C671):");
        foreach (ScenarioResult result in results)
        {
            writer.WriteLine(
                $"  {result.BudgetStatus,-4}  {result.Suite}.{result.CaseName}: mean {FormatTime(result.Statistics.Mean)}, "
                + $"p95 {FormatTime(result.Statistics.P95)}, budget < {FormatTime(result.BudgetMicroseconds)} ({result.BudgetSource})");
        }
    }

    /// <summary>
    /// Writes the run as JSON.
    /// Requires: <paramref name="path"/> is a writable file path.
    /// Ensures: the file holds the environment, the options, and every result; times are in microseconds.
    /// </summary>
    public static void WriteJson(string path, RunEnvironment environment, RunOptions options, IReadOnlyList<ScenarioResult> results)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var document = new
        {
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            TimeUnit = "microseconds",
            Environment = environment,
            Options = new { options.Iterations, options.Warmup, options.SampleMilliseconds, options.Filters },
            Results = results,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(document, JsonOptions), Encoding.UTF8);
    }

    private static string Format(double value, string unit) => value switch
    {
        >= 100 => string.Create(CultureInfo.InvariantCulture, $"{value:0.0} {unit}"),
        >= 10 => string.Create(CultureInfo.InvariantCulture, $"{value:0.00} {unit}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{value:0.000} {unit}"),
    };

    private static string Row(params string[] cells)
    {
        // The scenario name is wide; the numeric columns are right-aligned so units line up.
        StringBuilder line = new(cells[0].PadRight(62));
        int[] widths = [11, 11, 11, 11, 11, 11, 10, 10, 11, 7];
        for (int index = 1; index < cells.Length; index++)
            line.Append(' ').Append(cells[index].PadLeft(widths[index - 1]));

        return line.ToString();
    }
}
