using System.Text.Json;

using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Media;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class MediaLibraryServiceResilienceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    [TestMethod]
    public async Task GetAssetsAsync_classifies_missing_media_with_failure_kind()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        Directory.CreateDirectory(paths.GetMediaRootDirectory());
        await File.WriteAllTextAsync(
            paths.GetMediaIndexPath(),
            JsonSerializer.Serialize(
                new MediaLibraryIndex
                {
                    Items =
                    [
                        new MediaLibraryItem
                        {
                            Id = "missing-asset",
                            Name = "Missing Asset",
                            Path = "Media/Files/missing.mp4",
                            Type = "video",
                        },
                    ],
                },
                JsonOptions));

        var service = new MediaLibraryService(paths, NullLogger<MediaLibraryService>.Instance);

        var asset = Assert.ContainsSingle((await service.GetAssetsAsync()));

        Assert.AreEqual(MediaAvailabilityStatus.Missing, asset.Availability.Status);
        Assert.AreEqual<ContentAccessFailureKind?>(ContentAccessFailureKind.Missing, asset.Availability.FailureKind);
        Assert.IsNull(asset.ResolvedPath);
    }

    [TestMethod]
    public async Task AddRootItemAsync_publishes_media_added_event()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var source = Path.Combine(root, "source.mp4");
        await File.WriteAllTextAsync(source, "media");

        var bus = new ContentChangeBus(NullLogger<ContentChangeBus>.Instance);
        var changes = new List<ContentChangeEvent>();
        bus.Changed += (_, change) => changes.Add(change);
        var service = new MediaLibraryService(paths, NullLogger<MediaLibraryService>.Instance, sharedConfig: null, contentChanges: bus);

        var item = await service.AddRootItemAsync(source);

        Assert.ContainsSingle(change =>
            change.Kind == ContentChangeKind.MediaAssetAdded &&
            change.SubjectId == item.Id, changes);
    }
}
