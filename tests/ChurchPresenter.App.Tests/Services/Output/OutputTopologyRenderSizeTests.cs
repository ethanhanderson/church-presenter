using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.App.Tests.Services.Output;

/// <summary>
/// Render-size resolution for configured output screens (I150).
/// </summary>
[TestClass]
public sealed class OutputTopologyRenderSizeTests
{
    [TestMethod]
    public void Main_screen_defaults_to_full_hd_when_no_monitor_is_assigned()
    {
        TopologyFixture fixture = new([FakeLocalDisplayCatalogService.Monitor(0, "Built-in", 3840, 2160)]);

        OutputTopologySnapshot snapshot = fixture.Topology.GetSnapshot();

        Assert.AreEqual(PixelSize.FullHd, snapshot.Screens[OutputScreenIds.Main].RenderSize);
    }

    [TestMethod]
    public void Main_screen_uses_the_assigned_monitor_resolution()
    {
        TopologyFixture fixture = new(
            [
                FakeLocalDisplayCatalogService.Monitor(0, "Built-in", 3840, 2160),
                FakeLocalDisplayCatalogService.Monitor(1, "Projector", 1280, 720),
            ],
            ["1"]);

        OutputTopologySnapshot snapshot = fixture.Topology.GetSnapshot();

        Assert.AreEqual(new PixelSize(1280, 720), snapshot.Screens[OutputScreenIds.Main].RenderSize);
    }
}
