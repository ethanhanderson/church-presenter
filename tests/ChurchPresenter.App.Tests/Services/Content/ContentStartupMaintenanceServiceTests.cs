
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class ContentStartupMaintenanceServiceTests
{
    [TestMethod]
    public async Task StartAsync_runs_startup_pipeline_and_prunes_stale_caches()
    {
        var settings = new FakeSettingsService();
        settings.Settings = new AppSettingsDto();
        var bootstrap = new FakeContentBootstrapService();
        var catalog = new FakeCatalogService();
        var diagnostics = new FakeContentDiagnosticsQueryService();
        var getSnapshotAsyncResult = new ContentDiagnosticsSnapshot
            {
                Diagnostics =
                [
                    new ContentDiagnosticItem
                    {
                        Id = "catalog-empty",
                        Title = "Catalog is empty",
                        Message = "No libraries or playlists are currently loaded.",
                        Severity = "info",
                    },
                ],
            };
        diagnostics.GetSnapshotAsyncHandler = _ => Task.FromResult<ContentDiagnosticsSnapshot>(getSnapshotAsyncResult);
        var sessionCache = new FakeShowSessionCache();
        sessionCache.PruneMissingFilesHandler = () => ["missing.cpres"];
        var cuePreparation = new FakeCuePreparationService();
        var contentChanges = new FakeContentChangeBus();

        var service = new ContentStartupMaintenanceService(
            settings,
            bootstrap,
            catalog,
            diagnostics,
            sessionCache,
            cuePreparation,
            contentChanges,
            new FakeContentRootWatcher(),
            new FakeMediaLibraryService(),
            new FakeMachineStateService(),
            NullLogger<ContentStartupMaintenanceService>.Instance);

        var snapshots = new List<ContentStartupMaintenanceSnapshot>();
        service.Changed += (_, args) => snapshots.Add(args.Snapshot);

        await service.StartAsync();

        Assert.AreEqual(1, settings.LoadAsyncCallCount);
        Assert.HasCount(1, bootstrap.InitializeAsyncCalls);
        Assert.ContainsSingle(call => Equals(call, ContentMaintenanceTrigger.Startup), catalog.LoadAsyncCalls);
        Assert.IsGreaterThan(0, sessionCache.PruneMissingFilesCallCount);
        Assert.ContainsSingle(call => Equals(call, "missing.cpres"), cuePreparation.InvalidatePresentationCuesCalls);
        Assert.ContainsSingle(call => (call.Kind == ContentChangeKind.RepairCompleted), contentChanges.PublishCalls);

        Assert.AreEqual(ContentStartupMaintenancePhase.Completed, service.Current.Phase);
        Assert.IsNotNull(service.Current.Diagnostics);
        Assert.AreEqual("missing.cpres", Assert.ContainsSingle(service.Current.PrunedCachePaths));
        Assert.Contains(snapshot => snapshot.Phase == ContentStartupMaintenancePhase.Completed, snapshots);
    }

    [TestMethod]
    public async Task StartAsync_records_failure_without_throwing()
    {
        var settings = new FakeSettingsService();
        settings.Settings = new AppSettingsDto();
        var bootstrap = new FakeContentBootstrapService();
        var catalog = new FakeCatalogService();
        catalog.LoadAsyncHandler = triggerArg => Equals(triggerArg, ContentMaintenanceTrigger.Startup) ? Task.FromException(new InvalidOperationException("catalog unavailable")) : Task.CompletedTask;

        var service = new ContentStartupMaintenanceService(
            settings,
            bootstrap,
            catalog,
            new FakeContentDiagnosticsQueryService(),
            new FakeShowSessionCache(),
            new FakeCuePreparationService(),
            new FakeContentChangeBus(),
            new FakeContentRootWatcher(),
            new FakeMediaLibraryService(),
            new FakeMachineStateService(),
            NullLogger<ContentStartupMaintenanceService>.Instance);

        await service.StartAsync();

        Assert.AreEqual(ContentStartupMaintenancePhase.Failed, service.Current.Phase);
        Assert.IsFalse(service.Current.IsRunning);
        Assert.AreEqual("catalog unavailable", service.Current.ErrorMessage);
    }
}
