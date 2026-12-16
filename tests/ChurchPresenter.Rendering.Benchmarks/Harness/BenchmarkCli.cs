using System.Diagnostics;

namespace ChurchPresenter.Rendering.Benchmarks.Harness;

/// <summary>The command-line entry: parse options, list or run the selected scenarios, print the report.</summary>
public static class BenchmarkCli
{
    /// <summary>
    /// Runs the command line.
    /// Requires: <paramref name="args"/>, <paramref name="scenarios"/>, and <paramref name="output"/> are not null.
    /// Ensures: returns 0 after a list, help, or a run (budgets over or not); returns 1 for a bad argument or when a scenario throws.
    /// </summary>
    public static int Run(string[] args, IReadOnlyList<BenchmarkScenario> scenarios, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(scenarios);
        ArgumentNullException.ThrowIfNull(output);

        RunOptions options;
        try
        {
            options = RunOptions.Parse(args);
        }
        catch (ArgumentException exception)
        {
            output.WriteLine(exception.Message);
            output.WriteLine(RunOptions.Usage);
            return 1;
        }

        if (options.ShowHelp)
        {
            output.WriteLine(RunOptions.Usage);
            return 0;
        }

        List<BenchmarkScenario> selected = [.. scenarios.Where(options.Matches)];
        if (options.ListOnly)
        {
            WriteList(output, selected);
            return 0;
        }

        return RunSelected(output, options, selected);
    }

    private static void WriteList(TextWriter output, IReadOnlyList<BenchmarkScenario> selected)
    {
        foreach (BenchmarkScenario scenario in selected)
        {
            output.WriteLine(
                $"{scenario.FullName}  budget < {Report.FormatTime(scenario.BudgetMicroseconds)} ({scenario.BudgetSource})");
        }

        output.WriteLine($"{selected.Count} scenario(s).");
    }

    private static int RunSelected(TextWriter output, RunOptions options, IReadOnlyList<BenchmarkScenario> selected)
    {
        RunEnvironment environment = RunEnvironment.Capture();
        foreach (string warning in environment.Warnings())
            output.WriteLine(warning);

        output.WriteLine(
            $"{environment.Runtime}, {environment.Architecture}, {environment.ProcessorCount} logical CPUs, "
            + $"Stopwatch {environment.StopwatchFrequency:N0} Hz. {selected.Count} scenario(s), "
            + $"{options.Warmup} warm-up + {options.Iterations} measured samples of ~{options.SampleMilliseconds} ms. Times are per operation.");

        Stopwatch total = Stopwatch.StartNew();
        List<ScenarioResult> results = [];
        Report.WriteHeader(output);
        foreach (BenchmarkScenario scenario in selected)
        {
            ScenarioResult? result = TryRun(output, scenario, options);
            if (result is null)
                return 1;

            results.Add(result);
            Report.WriteRow(output, result);
        }

        Report.WriteBudgetSummary(output, results);
        foreach (string warning in environment.Warnings())
            output.WriteLine(warning);

        if (options.JsonPath is not null)
        {
            Report.WriteJson(options.JsonPath, environment, options, results);
            output.WriteLine($"JSON written to {Path.GetFullPath(options.JsonPath)}.");
        }

        output.WriteLine($"Total {total.Elapsed.TotalSeconds:0.0} s.");
        return 0;
    }

    private static ScenarioResult? TryRun(TextWriter output, BenchmarkScenario scenario, RunOptions options)
    {
        try
        {
            return BenchmarkRunner.Run(scenario, options);
        }
        catch (Exception exception)
        {
            // A throwing scenario is a real failure, unlike a budget overrun, so the run stops with exit code 1.
            output.WriteLine($"FAILED {scenario.FullName}: {exception}");
            return null;
        }
    }
}
