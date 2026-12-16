using System.Globalization;

namespace ChurchPresenter.Rendering.Benchmarks.Harness;

/// <summary>Command-line options for the benchmark runner.</summary>
public sealed record RunOptions
{
    /// <summary>The usage text that <c>--help</c> and a bad argument print.</summary>
    public const string Usage =
        """
        Usage: ChurchPresenter.Rendering.Benchmarks [options]
          --filter <text>    Run only scenarios whose Suite.Case name contains <text> (case-insensitive). Repeatable.
          --iterations <N>   Measured samples per scenario (default 50).
          --warmup <N>       Minimum warm-up samples per scenario (default 15). Warm-up also runs for at least 2 s.
          --sample-ms <N>    Target wall time of one sample in milliseconds (default 20).
          --json <path>      Also write the results as JSON to <path>.
          --list             List the scenarios and their budgets, then stop.
          --help             Show this text.
        Budgets are reports only. The exit code is 0 unless a scenario throws.
        """;

    private static readonly HashSet<string> ValueFlags = ["--filter", "--iterations", "--warmup", "--sample-ms", "--json"];

    /// <summary>Substrings that select scenarios. Empty selects all.</summary>
    public IReadOnlyList<string> Filters { get; init; } = [];

    /// <summary>Measured samples per scenario.</summary>
    public int Iterations { get; init; } = 50;

    /// <summary>Minimum warm-up samples per scenario. The runner also warms up for at least 2 s.</summary>
    public int Warmup { get; init; } = 15;

    /// <summary>Target wall time of one sample, in milliseconds. Calibration sizes the batch to this time.</summary>
    public double SampleMilliseconds { get; init; } = 20;

    /// <summary>The JSON output path, or null for no JSON.</summary>
    public string? JsonPath { get; init; }

    /// <summary>True when the run only lists scenarios.</summary>
    public bool ListOnly { get; init; }

    /// <summary>True when the run only prints usage.</summary>
    public bool ShowHelp { get; init; }

    /// <summary>
    /// Parses the command line.
    /// Requires: <paramref name="args"/> is not null.
    /// Ensures: returns the options, or throws <see cref="ArgumentException"/> with a message for an unknown flag, a missing value, or a count below 1.
    /// </summary>
    public static RunOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        RunOptions options = new();
        List<string> filters = [];
        for (int index = 0; index < args.Count; index++)
        {
            string flag = args[index];
            options = flag switch
            {
                "--list" => options with { ListOnly = true },
                "--help" or "-h" or "-?" => options with { ShowHelp = true },
                _ when ValueFlags.Contains(flag) => ApplyValueFlag(options, flag, ValueAfter(args, ref index), filters),
                _ => throw new ArgumentException($"Unknown option '{flag}'."),
            };
        }

        return options with { Filters = filters };
    }

    /// <summary>
    /// Returns true when the scenario matches the filters.
    /// Requires: <paramref name="scenario"/> is not null.
    /// Ensures: with no filters, every scenario matches.
    /// </summary>
    public bool Matches(BenchmarkScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        return Filters.Count == 0
            || Filters.Any(filter => scenario.FullName.Contains(filter, StringComparison.OrdinalIgnoreCase));
    }

    private static RunOptions ApplyValueFlag(RunOptions options, string flag, string value, List<string> filters)
    {
        switch (flag)
        {
            case "--filter":
                filters.Add(value);
                return options;
            case "--iterations":
                return options with { Iterations = ParsePositiveInt(flag, value) };
            case "--warmup":
                return options with { Warmup = ParseNonNegativeInt(flag, value) };
            case "--sample-ms":
                return options with { SampleMilliseconds = ParsePositiveInt(flag, value) };
            case "--json":
                return options with { JsonPath = value };
            default:
                throw new ArgumentException($"Unknown option '{flag}'.");
        }
    }

    private static string ValueAfter(IReadOnlyList<string> args, ref int index)
    {
        string flag = args[index];
        if (index + 1 >= args.Count)
            throw new ArgumentException($"Option '{flag}' needs a value.");

        index++;
        return args[index];
    }

    private static int ParsePositiveInt(string flag, string value)
    {
        int parsed = ParseNonNegativeInt(flag, value);
        return parsed >= 1 ? parsed : throw new ArgumentException($"Option '{flag}' needs a value of 1 or more.");
    }

    private static int ParseNonNegativeInt(string flag, string value)
    {
        bool ok = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed);
        return ok && parsed >= 0 ? parsed : throw new ArgumentException($"Option '{flag}' needs a whole number, not '{value}'.");
    }
}
