using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Schemas;

/// <summary>
/// Proves <c>schemas/machinestate.control.schema.json</c> (<c>MachineState/Control.json</c>, C822) accepts the defaults and a LAN API with MIDI
/// bindings (Program Change and device names included), and rejects out-of-range ports and MIDI values, an unknown binding kind, a blank device name, an unknown bind mode, a short token, a newer schema version, and portable content.
/// Samples are files under <c>Samples/Control/</c>: <c>good.*</c> must pass and <c>bad.*</c> must fail.
/// </summary>
[TestClass]
public sealed class ControlSettingsSchemaTests
{
    private const string Schema = "machinestate.control.schema.json";

    public static IEnumerable<string> GoodSamples => SampleNames("good.");

    public static IEnumerable<string> BadSamples => SampleNames("bad.");

    [TestMethod]
    public void The_sample_set_has_the_required_cases()
    {
        var all = GoodSamples.Concat(BadSamples).ToList();
        foreach (var required in new[]
                 {
                     "good.defaults.json", "good.lan-with-midi.json", "good.device-names-program-change.json", "bad.port-0.json", "bad.note-128.json", "bad.channel-17.json",
                     "bad.bind-mode-unknown.json", "bad.token-short.json", "bad.schema-version-2.json", "bad.portable-content.json", "bad.kind-unknown.json", "bad.device-name-blank.json", "bad.midi-out-default-blank.json",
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
        Path.Combine(RepoLocator.Root, "tests", "ChurchPresenter.App.Tests", "Schemas", "Samples", "Control");
}
