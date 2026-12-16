using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>
/// Output topology and capacity rules (REQ-OUT-001, REQ-OUT-004, REQ-OUT-017, REQ-OUT-020; INVARIANTS I20, I21).
/// </summary>
[TestClass]
public sealed class OutputTopologyInvariantTests
{
    [TestMethod]
    public void I20_screen_ids_do_not_depend_on_which_displays_are_connected()
    {
        string[] withNoDisplays = Snapshot([], ["0"]).Screens.Keys.ToArray();
        string[] withThreeDisplays = Snapshot([Monitor(0), Monitor(1), Monitor(2)], ["2"]).Screens.Keys.ToArray();

        Assert.AreSequenceEqual(withNoDisplays, withThreeDisplays);
        Assert.DoesNotContain(id => id.Contains("DISPLAY", StringComparison.OrdinalIgnoreCase) || id.StartsWith("local-display", StringComparison.Ordinal), withNoDisplays);
    }

    [TestMethod]
    public void I20_an_unplugged_display_keeps_its_screen_and_reports_Missing()
    {
        TopologyFixture fixture = new([Monitor(0), Monitor(1)], ["1"]);
        OutputTopologySnapshot plugged = fixture.Topology.GetSnapshot();
        fixture.Displays.Displays = [Monitor(0)];
        OutputTopologySnapshot unplugged = fixture.Topology.GetSnapshot();

        Assert.AreSequenceEqual(plugged.Screens.Keys, unplugged.Screens.Keys);
        Assert.AreSequenceEqual(plugged.ResolveMapping(OutputScreenIds.Main).EndpointIds, unplugged.ResolveMapping(OutputScreenIds.Main).EndpointIds);
        Assert.AreEqual(EndpointHealth.Missing, unplugged.Endpoints["local-display:device-1"].Health);
    }

    [TestMethod]
    public void REQ_OUT_017_eight_logical_screens_compose_at_their_render_size_without_monitors()
    {
        OutputScreen[] screens = Enumerable.Range(1, 8)
            .Select(i => new OutputScreen { Id = $"screen-{i}", Name = $"Screen {i}", Kind = OutputScreenKind.Audience, RenderSize = new PixelSize(1280 + i, 720) })
            .ToArray();
        LiveRenderSessionState state = new()
        {
            Screens = screens.ToDictionary(screen => screen.Id, StringComparer.OrdinalIgnoreCase),
            Layers = LiveRenderSessionState.CreateEmptyLayers(),
            ActiveLook = new LookPreset { Id = "default", Name = "Default" },
        };

        RenderFrameSet frames = new BackendRenderFrameResolver().Resolve(state);

        Assert.HasCount(8, frames.AudienceFrames);
        foreach (OutputScreen screen in screens)
            Assert.AreEqual(screen.RenderSize, frames.AudienceFrames[screen.Id].RenderSize);
    }

    [TestMethod]
    public void REQ_OUT_020_a_screen_with_zero_endpoints_still_composes()
    {
        LiveRenderSessionState state = new()
        {
            Screens = new Dictionary<string, OutputScreen>(StringComparer.OrdinalIgnoreCase)
            {
                ["preview-only"] = new() { Id = "preview-only", Name = "Preview", Kind = OutputScreenKind.Audience },
            },
            Layers = LiveRenderSessionState.CreateEmptyLayers(),
            ActiveLook = new LookPreset { Id = "default", Name = "Default" },
        };

        RenderFrameSet frames = new BackendRenderFrameResolver().Resolve(state);

        Assert.IsTrue(frames.AudienceFrames.ContainsKey("preview-only"));
        Assert.IsEmpty(frames.AudienceFrames["preview-only"].Diagnostics.EndpointIds);
    }

    [TestMethod]
    public void REQ_OUT_004_capacity_limit_is_eight_unique_outputs()
    {
        Assert.AreEqual(8, OutputCapacity.MaxUniqueOutputs);
    }

    [TestMethod]
    [Ignore("Gap C123: no unique-output capacity check; OutputCapacity.CountUniqueOutputs is a stub.")]
    public void I21_idle_placeholders_do_not_count_toward_capacity()
    {
        Assert.AreEqual(0, OutputCapacity.CountUniqueOutputs(Snapshot([], [])));
    }

    private static OutputTopologySnapshot Snapshot(IReadOnlyList<MonitorInfoDto> displays, List<string> audienceMonitorIds) =>
        new TopologyFixture(displays, audienceMonitorIds).Topology.GetSnapshot();

    private static MonitorInfoDto Monitor(int index) => FakeLocalDisplayCatalogService.Monitor(index);
}
