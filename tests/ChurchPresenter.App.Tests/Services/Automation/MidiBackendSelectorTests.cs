using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The MIDI backend choice the host adapter makes at start (C819).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MidiBackendSelectorTests
{
    private const int Build25H2 = MidiBackendSelector.MinimumMidiServicesBuild;

    [TestMethod]
    public void Midi_Services_is_chosen_only_when_every_fact_allows_it() =>
        Assert.AreEqual(MidiBackendKind.MidiServices, MidiBackendSelector.Select(new MidiPlatformFacts(Build25H2, true, true, false, true)));

    [TestMethod]
    [DataRow(Build25H2 - 1, true, true, false, true, DisplayName = "build before 25H2")]
    [DataRow(Build25H2, false, true, false, true, DisplayName = "backend not built (C819)")]
    [DataRow(Build25H2, true, false, false, true, DisplayName = "types do not resolve")]
    [DataRow(Build25H2, true, true, true, true, DisplayName = "Legacy API mode")]
    [DataRow(Build25H2, true, true, false, false, DisplayName = "service not available")]
    public void Any_missing_fact_falls_back_to_WinRT_MIDI_1(int build, bool present, bool types, bool legacy, bool service) =>
        Assert.AreEqual(MidiBackendKind.WinRtMidi1, MidiBackendSelector.Select(new MidiPlatformFacts(build, present, types, legacy, service)));

    [TestMethod]
    public void The_slow_service_check_runs_only_when_it_can_change_the_choice()
    {
        Assert.IsTrue(MidiBackendSelector.ShouldProbeService(Build25H2 + 100, true));
        Assert.IsFalse(MidiBackendSelector.ShouldProbeService(Build25H2 - 1, true), "an older build never pays for the service check");
        Assert.IsFalse(MidiBackendSelector.ShouldProbeService(Build25H2 + 100, false), "no backend to use");
    }

    [TestMethod]
    [DataRow(MidiServicesApiMode.Full, false)]
    [DataRow(MidiServicesApiMode.HybridLegacy, false)]
    [DataRow(MidiServicesApiMode.Legacy, true)]
    public void Only_Legacy_API_mode_counts_as_legacy(MidiServicesApiMode mode, bool legacy) =>
        Assert.AreEqual(legacy, MidiBackendSelector.IsLegacyMode(mode));

    [TestMethod]
    public void Legacy_mode_from_the_probe_falls_back_even_when_the_service_answers() =>
        Assert.AreEqual(
            MidiBackendKind.WinRtMidi1,
            MidiBackendSelector.Select(new MidiPlatformFacts(Build25H2, true, true, MidiBackendSelector.IsLegacyMode(MidiServicesApiMode.Legacy), true)));
    [TestMethod]
    public void Null_facts_fall_back_to_WinRT_MIDI_1() =>
        Assert.AreEqual(MidiBackendKind.WinRtMidi1, MidiBackendSelector.Select(null!));
}
