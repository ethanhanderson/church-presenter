
namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// E1 erosion verifier (I132): no member in <c>apps/windows/**/*.cs</c> has cyclomatic complexity above 10,
/// except members in <c>complexity-baseline.txt</c>, and a baselined member never grows.
/// Regenerate the baseline only on purpose: set <c>CP_WRITE_COMPLEXITY_BASELINE=1</c> and run
/// <c>E1_regenerates_the_baseline_only_when_CP_WRITE_COMPLEXITY_BASELINE_is_1</c>.
/// </summary>
[TestClass]
public sealed class ComplexityErosionTests
{
    public const int Threshold = 10;
    private const string WriteVariable = "CP_WRITE_COMPLEXITY_BASELINE";

    private static string BaselinePath =>
        Path.Combine(RepoLocator.Root, "tests", "ChurchPresenter.App.Tests", "Structure", "complexity-baseline.txt");

    [TestMethod]
    public void E1_no_member_above_threshold_unless_baselined_and_no_baselined_member_grows()
    {
        Assert.IsTrue(File.Exists(BaselinePath), "the complexity baseline must exist; regenerate it with " + WriteVariable + "=1");
        var measured = MeasureApp();
        Assert.IsNotEmpty(measured);

        Assert.IsEmpty(string.Join(Environment.NewLine, Compare(measured, ReadBaseline(File.ReadAllLines(BaselinePath)))), $"members must stay at cyclomatic complexity ≤ {Threshold}; split a member instead of raising the baseline (I132)");
    }

    [TestMethod]
    public void E1_detector_reports_a_new_complex_member_and_a_grown_baselined_member()
    {
        const string source = """
            class Router
            {
                int Pick(int a, int b, string? s, object o)
                {
                    if (a > 0 && b > 0) return 1;          // if, &&
                    else if (a < 0 || b < 0) return 2;     // if, ||
                    for (var i = 0; i < a; i++) { }        // for
                    foreach (var c in s ?? "") { }         // foreach, ??
                    while (a-- > 0) { }                    // while
                    var r = o switch { int x when x > 1 => 1, string => 2, _ => 3 }; // 2 arms, when
                    return r > 0 ? r : 0;                  // ?:
                }

                int Simple(int a) => a > 0 ? 1 : 0;
            }
            """;
        var measured = CyclomaticComplexity.Measure("Fake.cs", source);
        Assert.Contains(new MemberComplexity("Fake.cs|Router.Pick(4)", 13), measured);
        Assert.Contains(new MemberComplexity("Fake.cs|Router.Simple(1)", 2), measured);

        Assert.Contains("Router.Pick(4)", Assert.ContainsSingle(Compare(measured, new Dictionary<string, int>())));
        Assert.Contains("new", Assert.ContainsSingle(Compare(measured, new Dictionary<string, int>())));
        Assert.Contains("grew", Assert.ContainsSingle(Compare(measured, new Dictionary<string, int> { ["Fake.cs|Router.Pick(4)"] = 12 })));
        Assert.IsEmpty(Compare(measured, new Dictionary<string, int> { ["Fake.cs|Router.Pick(4)"] = 13 }));
    }

    [TestMethod]
    public void E1_counts_each_construct_once_and_measures_local_functions_and_accessors_separately()
    {
        const string source = """
            class Shapes
            {
                int Value
                {
                    get { switch (k) { case 1: return 1; case 2: return 2; default: return 0; } }   // 2 case labels
                    set { try { k = value; } catch (IOException) when (value > 0) { } catch { } } // 2 catch, 1 filter
                }

                bool Outer(object o)
                {
                    x ??= 1;                                   // ??=
                    return o is 1 or 2 && Inner(o);            // or, &&
                    bool Inner(object p) { do { } while (p is not null and not 3); return true; } // do, and
                }
            }
            """;
        var measured = CyclomaticComplexity.Measure("Fake.cs", source).ToDictionary(m => m.Key, m => m.Value);
        Assert.AreEqual(3, measured["Fake.cs|Shapes.Value.get(0)"]);
        Assert.AreEqual(4, measured["Fake.cs|Shapes.Value.set(0)"]);
        Assert.AreEqual(4, measured["Fake.cs|Shapes.Outer(1)"]);
        Assert.AreEqual(3, measured["Fake.cs|Shapes.Outer(1).Inner(1)"]);
    }

    [TestMethod]
    public void E1_regenerates_the_baseline_only_when_CP_WRITE_COMPLEXITY_BASELINE_is_1()
    {
        // A normal run must never rewrite the baseline, so this test passes without effect unless the variable is set.
        if (Environment.GetEnvironmentVariable(WriteVariable) != "1")
            return;

        var lines = MeasureApp()
            .Where(member => member.Value > Threshold)
            .Select(member => $"{member.Key}|{member.Value}")
            .OrderBy(line => line, StringComparer.Ordinal);
        File.WriteAllLines(BaselinePath, lines);
    }

    private static List<MemberComplexity> MeasureApp() =>
        StructureSources.EnumerateAppSources(".cs")
            .SelectMany(file => CyclomaticComplexity.Measure(StructureSources.Relative(file), File.ReadAllText(file)))
            .ToList();

    private static Dictionary<string, int> ReadBaseline(IEnumerable<string> lines) =>
        lines.Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => (Key: line[..line.LastIndexOf('|')], Value: int.Parse(line[(line.LastIndexOf('|') + 1)..])))
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);

    private static List<string> Compare(IEnumerable<MemberComplexity> measured, IReadOnlyDictionary<string, int> baseline) =>
        measured
            .Where(member => member.Value > Threshold)
            .Select(member => baseline.TryGetValue(member.Key, out var allowed)
                ? member.Value > allowed ? $"{member.Key}: grew from {allowed} to {member.Value}" : null
                : $"{member.Key}: new member at {member.Value} (threshold {Threshold})")
            .OfType<string>()
            .ToList();
}
