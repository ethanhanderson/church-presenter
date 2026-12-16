using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Schemas;

/// <summary>
/// Proves <c>schemas/machinestate.macropanel.schema.json</c> (<c>MachineState/MacroPanel.json</c>, C825) accepts the defaults, All Macros as the empty id,
/// and a stored collection in the grid, and rejects an unknown view mode, a missing or newer schema version, a number for the collection, and portable content.
/// Samples are files under <c>Samples/MacroPanel/</c>: <c>good.*</c> must pass and <c>bad.*</c> must fail. The store's own file is checked in <c>MacroPanelStateStoreTests</c>.
/// </summary>
[TestClass]
public sealed class MacroPanelStateSchemaTests
{
    private const string Schema = "machinestate.macropanel.schema.json";

    public static IEnumerable<string> GoodSamples => SampleNames("good.");

    public static IEnumerable<string> BadSamples => SampleNames("bad.");

    [TestMethod]
    public void The_sample_set_has_the_required_cases()
    {
        var all = GoodSamples.Concat(BadSamples).ToList();
        foreach (var required in new[]
                 {
                     "good.defaults.json", "good.all-macros-list.json", "good.collection-grid.json",
                     "bad.view-mode-unknown.json", "bad.schema-version-2.json", "bad.schema-version-missing.json", "bad.portable-content.json", "bad.collection-id-number.json",
                 })
        {
            CollectionAssert.Contains(all, required);
        }
    }

    [TestMethod]
    [DynamicData(nameof(GoodSamples))]
    public void A_good_sample_is_valid(string name) =>
        Assert.IsEmpty(SchemaSet.Validate(Schema, ReadSample(name)), name);

    [TestMethod]
    [DynamicData(nameof(BadSamples))]
    public void A_bad_sample_is_rejected(string name) =>
        Assert.IsNotEmpty(SchemaSet.Validate(Schema, ReadSample(name)), name);

    private static IEnumerable<string> SampleNames(string prefix) =>
        Directory.GetFiles(SamplesDirectory, prefix + "*.json").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!;

    private static string ReadSample(string name) => File.ReadAllText(Path.Combine(SamplesDirectory, name));

    private static string SamplesDirectory =>
        Path.Combine(RepoLocator.Root, "tests", "ChurchPresenter.App.Tests", "Schemas", "Samples", "MacroPanel");
}
