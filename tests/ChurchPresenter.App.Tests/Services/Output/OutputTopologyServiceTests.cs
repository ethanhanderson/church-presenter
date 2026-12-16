using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Output.Displays;
using ChurchPresenter.Services.Output.Screens;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>
/// Covers the output-topology bridge from configured screens to endpoints, mappings, and feeds (I18, I20, I147, I148, I150).
/// </summary>
[TestClass]
public sealed class OutputTopologyServiceTests
{
    [TestMethod]
    public void GetSnapshot_builds_only_the_configured_screens_with_display_key_endpoints()
    {
        TopologyFixture fixture = new([Monitor(1, "Projector"), Monitor(2, "Confidence")], ["1"], ["2"]);

        OutputTopologySnapshot snapshot = fixture.Topology.GetSnapshot();

        Assert.AreSequenceEqual(new string[] { OutputScreenIds.Main, OutputScreenIds.Stage }, snapshot.Screens.Keys);
        Assert.AreSequenceEqual(new string[] { "local-display:device-1" }, snapshot.ResolveMapping(OutputScreenIds.Main).EndpointIds);
        Assert.AreSequenceEqual(new string[] { "local-display:device-2" }, snapshot.ResolveMapping(OutputScreenIds.Stage).EndpointIds);
        Assert.AreEqual("1", snapshot.Endpoints["local-display:device-1"].NativeId);
        Assert.DoesNotContain(id => id.StartsWith("placeholder:", StringComparison.Ordinal), snapshot.Endpoints.Keys);
    }

    [TestMethod]
    public async Task GetSnapshot_preserves_missing_local_endpoints_for_reconnect_diagnostics()
    {
        TopologyFixture fixture = new([Monitor(0, "Main Display"), Monitor(3, "Wall")]);
        await fixture.Screens.SetArrangementAsync("audience", new ScreenArrangement(ScreenArrangementType.Grouped, 1, 2));
        await fixture.Screens.AssignDisplayAsync("audience", 0, "device-0");
        await fixture.Screens.AssignDisplayAsync("audience", 1, "device-3");
        fixture.Displays.Displays = [Monitor(0, "Main Display")];

        OutputTopologySnapshot snapshot = fixture.Topology.GetSnapshot();

        Assert.AreSequenceEqual(new string[] { "local-display:device-0", "local-display:device-3" }, snapshot.ResolveMapping(OutputScreenIds.Main).EndpointIds);
        Assert.AreEqual(EndpointHealth.Connected, snapshot.Endpoints["local-display:device-0"].Health);
        Assert.AreEqual(EndpointHealth.Missing, snapshot.Endpoints["local-display:device-3"].Health);
        Assert.AreEqual("Wall (Missing)", snapshot.Endpoints["local-display:device-3"].Name);

        IReadOnlyList<LocalDisplayOutputTarget> targets = snapshot.GetLocalDisplayTargets(OutputScreenIds.Main);
        Assert.HasCount(2, targets);
        Assert.ContainsSingle(target => target.EndpointId == "local-display:device-0" && target.IsConnected && target.MonitorIndex == 0, targets);
        Assert.ContainsSingle(target => target.EndpointId == "local-display:device-3" && !target.IsConnected, targets);

        OutputScreenDiagnostics diagnostics = snapshot.ResolveDiagnostics(OutputScreenIds.Main);
        Assert.AreEqual(EndpointHealth.Missing, diagnostics.Health);
        Assert.IsTrue(diagnostics.CanReconnect);
        Assert.Contains("reconnect automatically", diagnostics.Message);
    }

    [TestMethod]
    public async Task GetSnapshot_orders_mirror_endpoints_by_slot()
    {
        TopologyFixture fixture = new([Monitor(0), Monitor(1), Monitor(2)]);
        await fixture.Screens.SetArrangementAsync("audience", new ScreenArrangement(ScreenArrangementType.Mirror));
        await fixture.Screens.AssignDisplayAsync("audience", 0, "device-2");
        await fixture.Screens.AssignDisplayAsync("audience", 1, "device-0");

        OutputTopologySnapshot snapshot = fixture.Topology.GetSnapshot();

        Assert.AreSequenceEqual(new string[] { "local-display:device-2", "local-display:device-0" }, snapshot.GetLocalDisplayTargets(OutputScreenIds.Main).Select(target => target.EndpointId));
        Assert.AreEqual(OutputScreenType.Mirror, snapshot.Screens[OutputScreenIds.Main].ScreenType);
        Assert.IsEmpty(snapshot.GetLocalDisplayTargets(OutputScreenIds.Stage));
    }

    [TestMethod]
    public async Task I150_screen_type_grid_edge_blend_and_render_size_follow_the_arrangement()
    {
        TopologyFixture fixture = new([Monitor(0), Monitor(1)]);
        ConfiguredScreen wall = await fixture.Screens.CreateScreenAsync(OutputScreenKind.Audience, "Wall");
        ConfiguredScreen wide = await fixture.Screens.CreateScreenAsync(OutputScreenKind.Audience, "Wide");
        await fixture.Screens.SetArrangementAsync(wall.Id, new ScreenArrangement(ScreenArrangementType.Grouped, 2, 2));
        await fixture.Screens.SetArrangementAsync(wide.Id, new ScreenArrangement(ScreenArrangementType.EdgeBlend, 1, 2, 200));
        await fixture.Screens.AssignDisplayAsync(wall.Id, 3, "device-1");

        OutputTopologySnapshot snapshot = fixture.Topology.GetSnapshot();

        OutputScreen main = snapshot.Screens[OutputScreenIds.Main];
        Assert.AreEqual(OutputScreenType.Single, main.ScreenType);
        Assert.IsNull(main.Grid);
        Assert.IsNull(main.EdgeBlend);

        OutputScreen grouped = snapshot.Screens[wall.Id];
        Assert.AreEqual(OutputScreenType.Grouped, grouped.ScreenType);
        Assert.AreEqual(new PixelSize(3840, 2160), grouped.RenderSize);
        Assert.AreEqual(2, grouped.Grid!.Rows);
        Assert.AreEqual(2, grouped.Grid.Columns);
        Assert.AreEqual(new ScreenGridCell("local-display:device-1", 1, 1), grouped.Grid.Cells.Single());
        Assert.IsNull(grouped.EdgeBlend);

        OutputScreen blended = snapshot.Screens[wide.Id];
        Assert.AreEqual(OutputScreenType.EdgeBlend, blended.ScreenType);
        Assert.AreEqual(new PixelSize(3640, 1080), blended.RenderSize);
        Assert.AreEqual(200, blended.EdgeBlend!.OverlapPx);
        Assert.IsNull(blended.Grid);
    }

    [TestMethod]
    public async Task AudienceScreens_lists_one_feed_per_configured_audience_screen()
    {
        TopologyFixture fixture = new([]);
        ConfiguredScreen lobby = await fixture.Screens.CreateScreenAsync(OutputScreenKind.Audience, "Lobby");

        IReadOnlyList<OutputFeedDefinition> feeds = fixture.Topology.AudienceScreens;

        Assert.AreSequenceEqual(new string[] { OutputScreenIds.Main, lobby.Id }, feeds.Select(feed => feed.Id));
        Assert.AreSequenceEqual(new string[] { "Main", "Lobby" }, feeds.Select(feed => feed.DisplayName));
        Assert.IsTrue(feeds.All(feed => feed.ScreenKind == "Audience" && feed.SupportsMirroring && feed.SupportsGrouping && feed.SupportsEdgeBlend));

        await fixture.Screens.DeleteScreenAsync(lobby.Id);

        Assert.AreSequenceEqual(new string[] { OutputScreenIds.Main }, fixture.Topology.AudienceScreens.Select(feed => feed.Id));
    }

    [TestMethod]
    public async Task Changed_is_raised_for_a_screen_change_and_for_a_display_hot_plug()
    {
        TopologyFixture fixture = new([Monitor(0)]);
        FakeWatcher watcher = new();
        OutputTopologyService service = new(fixture.Screens, fixture.Displays, watcher);
        int raised = 0;
        service.Changed += (_, _) => raised++;

        await fixture.Screens.RenameScreenAsync("audience", "Sanctuary");
        watcher.Raise();

        Assert.AreEqual(2, raised);
    }

    private static MonitorInfoDto Monitor(int index, string? name = null) =>
        ChurchPresenter.App.Tests.TestSupport.Fakes.FakeLocalDisplayCatalogService.Monitor(index, name);

    private sealed class FakeWatcher : IDisplayTopologyWatcher
    {
        public event EventHandler<DisplayTopologyChange>? Changed;

        public void Raise() => Changed?.Invoke(this, new DisplayTopologyChange([], [], []));

        public void Start()
        {
        }

        public void Stop()
        {
        }
    }
}
