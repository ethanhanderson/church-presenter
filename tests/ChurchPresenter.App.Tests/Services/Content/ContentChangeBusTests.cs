using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[ReferenceArea(ReferenceAreas.CacheAndRecovery)]
[TestClass]
public sealed class ContentChangeBusTests
{
    [TestMethod]
    public void Publish_notifies_subscribers_with_typed_event()
    {
        var bus = new ContentChangeBus(NullLogger<ContentChangeBus>.Instance);
        ContentChangeEvent? observed = null;
        bus.Changed += (_, change) => observed = change;
        var change = new ContentChangeEvent
        {
            Kind = ContentChangeKind.PresentationDeleted,
            SubjectId = "Presentations/song.cpres",
            Source = "test",
        };

        bus.Publish(change);

        Assert.AreSame(change, observed);
    }

    [TestMethod]
    public async Task SharedConfigService_SaveAsync_publishes_shared_config_change()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var bus = new ContentChangeBus(NullLogger<ContentChangeBus>.Instance);
        var changes = new List<ContentChangeEvent>();
        bus.Changed += (_, change) => changes.Add(change);

        var service = new SharedConfigService(
            paths,
            new ContentStore(NullLogger<ContentStore>.Instance),
            NullLogger<SharedConfigService>.Instance,
            bus);

        await service.SaveAsync();

        Assert.ContainsSingle(change =>
            change.Kind == ContentChangeKind.SharedConfigChanged &&
            string.Equals(change.SubjectId, paths.GetConfigurationsDirectory(), StringComparison.OrdinalIgnoreCase), changes);
    }
}
