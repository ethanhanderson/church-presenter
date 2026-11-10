using ChurchPresenter.Core.Cpres;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;

using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace ChurchPresenter.App.Tests.Services.Content;

public sealed class ContentRootWatcherTests
{
    [Fact]
    public async Task External_slide_edit_publishes_presentation_updated()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var presentationsRoot = Path.Combine(root, "Presentations", "Welcome");
        Directory.CreateDirectory(presentationsRoot);

        var paths = new Mock<IContentDirectoryService>();
        paths.Setup(service => service.GetDocumentsDataDirectory()).Returns(root);
        paths.Setup(service => service.GetPresentationsRootDirectory()).Returns(Path.Combine(root, "Presentations"));
        paths.Setup(service => service.ToContentRelativePath(It.IsAny<string>()))
            .Returns((string path) => Path.GetRelativePath(root, path).Replace('\\', '/'));

        var published = new List<ContentChangeEvent>();
        var bus = new Mock<IContentChangeBus>();
        bus.Setup(changeBus => changeBus.Publish(It.IsAny<ContentChangeEvent>()))
            .Callback<ContentChangeEvent>(published.Add);

        var watcher = new ContentRootWatcher(
            paths.Object,
            bus.Object,
            new ContentWriteSuppressor(),
            new ContentStore(NullLogger<ContentStore>.Instance),
            NullLogger<ContentRootWatcher>.Instance);

        watcher.Start();
        File.WriteAllText(CpresStoragePaths.GetManifestPath(presentationsRoot), """{"formatVersion":"1.0.0","presentationId":"pid","title":"Welcome","createdAt":"2025-01-01T00:00:00.000Z","updatedAt":"2025-01-01T00:00:00.000Z","media":[],"fonts":[]}""");
        File.WriteAllText(CpresStoragePaths.GetSlidesPath(presentationsRoot), """[{"id":"slide-1","title":"A"}]""");
        File.WriteAllText(CpresStoragePaths.GetArrangementPath(presentationsRoot), """{"order":["slide-1"],"sections":[]}""");

        await Task.Delay(800);

        published.Should().Contain(change =>
            change.Kind == ContentChangeKind.PresentationUpdated
            && change.Source == nameof(ContentRootWatcher));

        watcher.Dispose();
    }

    [Fact]
    public void Suppressor_blocks_watcher_queue_for_in_app_write()
    {
        var suppressor = new ContentWriteSuppressor();
        var path = Path.Combine(Path.GetTempPath(), "Welcome");
        suppressor.Suppress(path, TimeSpan.FromSeconds(5));
        suppressor.IsSuppressed(path).Should().BeTrue();
    }
}
