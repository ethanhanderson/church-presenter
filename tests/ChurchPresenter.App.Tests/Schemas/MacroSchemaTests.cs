using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Schemas;

/// <summary>
/// Proves <c>schemas/configurations.macros.schema.json</c> (the macro library in <c>Show.json</c>) accepts the target
/// samples, the legacy shape (C801), a version 2 shape without <c>schemaVersion</c>, the Action Palette defaults (empty
/// reference placeholders), and unknown action kinds that have an id (I164), and rejects known-bad samples.
/// Samples are files under <c>Samples/Macros/</c>: <c>good.*</c> must pass and <c>bad.*</c> must fail.
/// </summary>
[TestClass]
public sealed class MacroSchemaTests
{
    private const string Schema = "configurations.macros.schema.json";

    public static IEnumerable<string> GoodSamples => SampleNames("good.");

    public static IEnumerable<string> BadSamples => SampleNames("bad.");

    [TestMethod]
    public void The_sample_set_has_the_required_cases()
    {
        var all = GoodSamples.Concat(BadSamples).ToList();
        foreach (var required in new[]
                 {
                     "good.every-kind.json", "good.legacy.json", "good.unknown-kind-with-id.json",
                     "bad.midi-channel-17.json", "bad.clear-layers-empty.json", "bad.macro-without-id.json",
                     "bad.unknown-kind-without-id.json", "good.v2-without-schema-version.json", "good.palette-defaults.json",
                     "bad.action-id-white-space.json", "bad.reference-id-white-space.json", "bad.midi-note-on-without-data2.json",
                     "bad.actions-and-legacy-commands.json", "bad.schema-version-3.json", "good.audio-input-unsupported.json", "bad.midi-device-empty.json",
                     "bad.timer-count-to-time-without-target.json", "bad.timer-target-time-on-countdown.json", "bad.timer-target-time-without-kind.json",
                     "bad.timer-target-time-format.json", "bad.timer-target-time-24-00.json", "bad.timer-target-time-99-99.json", "bad.timer-count-to-time-null-target.json",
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

    [TestMethod]
    public void The_every_kind_sample_covers_every_action_kind_condition_kind_and_trigger_kind()
    {
        var text = ReadSample("good.every-kind.json");
        foreach (var kind in new[]
                 {
                     "clearLayers", "clearGroup", "clearAll", "setLook", "setStageLayout", "stageMessage", "timer", "message", "prop",
                     "audioCue", "mediaItem", "runMacro", "takeSlide", "takePlaylistItem", "nextBuild", "releaseClear", "wait",
                     "waitUntil", "if", "setVariable", "stopMacro", "midiOut", "setSlideDestination", "capture", "videoInput",
                     "layerOccupied", "layerShows", "lookActive", "timerIs", "variableCompare", "timeOfDay", "all", "any", "not",
                     "timerEnded", "layerBecameEmpty", "layerBecameOccupied", "presentationWentLive", "lookActivated", "variableChanged", "atTime",
                     "byPath", "live", "byId", "byPosition", "byGroup", "relative",
                 })
        {
            StringAssert.Contains(text, $"\"kind\": \"{kind}\"", kind);
        }
    }

    private static IEnumerable<string> SampleNames(string prefix) =>
        Directory.GetFiles(SamplesDirectory, prefix + "*.json").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!;

    private static string ReadSample(string name) => File.ReadAllText(Path.Combine(SamplesDirectory, name));

    private static string SamplesDirectory =>
        Path.Combine(RepoLocator.Root, "tests", "ChurchPresenter.App.Tests", "Schemas", "Samples", "Macros");
}
