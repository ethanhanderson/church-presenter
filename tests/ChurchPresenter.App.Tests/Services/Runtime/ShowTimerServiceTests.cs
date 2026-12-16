using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Overlays;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Runtime;

[TestClass]
public sealed class ShowTimerServiceTests
{
    [TestMethod]
    public async Task SaveTimerAsync_persists_timer_and_activate_timer_tracks_runtime_state()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var settings = new SettingsService(paths, new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance), new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        var service = new ShowTimerService(settings, NullLogger<ShowTimerService>.Instance, new FakeCueDispatcher());

        var timer = await service.SaveTimerAsync(new ShowTimerDefinition
        {
            Name = "Offering",
            DurationSeconds = 90,
        });
        var loaded = await service.GetTimersAsync();

        service.ActivateTimer(timer.Id);

        Assert.ContainsSingle(item => item.Id == timer.Id && item.Name == "Offering" && item.DurationSeconds == 90, loaded);
        Assert.AreEqual(timer.Id, service.CurrentTimerId);
        Assert.IsNotNull(service.CurrentTimer);
        Assert.AreEqual("Offering", service.CurrentTimer!.Name);
        Assert.IsNotNull(service.CurrentTimerStartedAt);
    }

    [TestMethod]
    public async Task ActivateTimer_publishes_generated_timer_snapshot_when_cue_dispatcher_is_available()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var settings = new SettingsService(paths, new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance), new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        FakeCueDispatcher cueDispatcher = new();
        var service = new ShowTimerService(settings, NullLogger<ShowTimerService>.Instance, cueDispatcher);
        var timer = await service.SaveTimerAsync(new ShowTimerDefinition
        {
            Name = "Welcome Countdown",
            DurationSeconds = 90,
        });

        service.ActivateTimer(timer.Id);

        Assert.IsNotNull(cueDispatcher.LastTimer);
        Assert.AreEqual(timer.Id, cueDispatcher.LastTimer!.Id);
        Assert.AreEqual("Welcome Countdown", cueDispatcher.LastTimer.Name);
        Assert.AreEqual(GeneratedTimerStatus.Running, cueDispatcher.LastTimer.Status);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(90), cueDispatcher.LastTimer.Remaining);
        Assert.AreEqual("01:30", cueDispatcher.LastTimer.DisplayValue);
    }

    [TestMethod]
    public async Task ActivateTimer_null_publishes_stopped_timer_snapshot_for_previous_timer()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var settings = new SettingsService(paths, new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance), new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        FakeCueDispatcher cueDispatcher = new();
        var service = new ShowTimerService(settings, NullLogger<ShowTimerService>.Instance, cueDispatcher);
        var timer = await service.SaveTimerAsync(new ShowTimerDefinition
        {
            Name = "Welcome Countdown",
            DurationSeconds = 90,
        });

        service.ActivateTimer(timer.Id);
        service.ActivateTimer(null);

        Assert.IsNotNull(cueDispatcher.LastTimer);
        Assert.AreEqual(timer.Id, cueDispatcher.LastTimer!.Id);
        Assert.AreEqual(GeneratedTimerStatus.Stopped, cueDispatcher.LastTimer.Status);
        Assert.AreEqual<TimeSpan?>(TimeSpan.Zero, cueDispatcher.LastTimer.Remaining);
        Assert.AreEqual("00:00", cueDispatcher.LastTimer.DisplayValue);
    }
}
