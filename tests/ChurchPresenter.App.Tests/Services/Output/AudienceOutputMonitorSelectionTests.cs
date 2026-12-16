
namespace ChurchPresenter.App.Tests.Services.Output;

[TestClass]
public sealed class AudienceOutputMonitorSelectionTests
{
    [TestMethod]
    public void ResolveValidMonitorIndices_filters_invalid_indices_and_sorts_distinct_results()
    {
        IReadOnlyList<MonitorInfoDto> monitors =
        [
            CreateMonitor(0),
            CreateMonitor(2),
            CreateMonitor(4),
        ];

        IReadOnlyList<int> resolved = AudienceOutputMonitorSelection.ResolveValidMonitorIndices(
            [4, 2, 99, 2, -1, 0],
            monitors);

        Assert.AreSequenceEqual(new int[] { 0, 2, 4 }, resolved);
    }

    [TestMethod]
    public void ResolveValidMonitorIndices_returns_empty_when_no_requested_targets_exist()
    {
        IReadOnlyList<MonitorInfoDto> monitors =
        [
            CreateMonitor(1),
            CreateMonitor(3),
        ];

        IReadOnlyList<int> resolved = AudienceOutputMonitorSelection.ResolveValidMonitorIndices(
            [0, 2, 4],
            monitors);

        Assert.IsEmpty(resolved);
    }

    [TestMethod]
    public void ResolveValidMonitorIndices_returns_empty_when_request_is_empty()
    {
        IReadOnlyList<int> resolved = AudienceOutputMonitorSelection.ResolveValidMonitorIndices(
            [],
            [CreateMonitor(0)]);

        Assert.IsEmpty(resolved);
    }

    [TestMethod]
    public void ResolvePreferredMonitorIndex_returns_first_valid_requested_monitor()
    {
        int? resolved = AudienceOutputMonitorSelection.ResolvePreferredMonitorIndex(
            [4, 2, 99],
            [CreateMonitor(2), CreateMonitor(4), CreateMonitor(6)]);

        Assert.AreEqual<int?>(2, resolved);
    }

    [TestMethod]
    public void ResolvePreferredMonitorIndex_falls_back_to_first_available_monitor_when_request_is_missing()
    {
        int? resolved = AudienceOutputMonitorSelection.ResolvePreferredMonitorIndex(
            [],
            [CreateMonitor(3), CreateMonitor(5)]);

        Assert.AreEqual<int?>(3, resolved);
    }

    // ── Multi-monitor selection ───────────────────────────────────────────────

    // ── Exclusive role assignment (enforced by SettingsViewModel) ─────────────

    private static MonitorInfoDto CreateMonitor(int index)
    {
        return new MonitorInfoDto(
            index,
            $"Display {index + 1}",
            Width: 1920,
            Height: 1080,
            X: index * 1920,
            Y: 0,
            IsPrimary: index == 0,
            RefreshRate: 60);
    }
}