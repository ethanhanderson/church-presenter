using System.Text.Json;

using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class ContentDiagnosticsQueryServiceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    [TestMethod]
    public async Task GetSnapshotAsync_projects_pruned_presentation_cache_entries()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var catalog = new FakeCatalogService();
        catalog.Catalog = new CatalogDto
        {
            Libraries = [new LibraryDto { Id = "library", Name = "Library" }],
        };
        var sessionCache = new FakeShowSessionCache();
        sessionCache.PruneMissingFilesHandler = () => ["missing.cpres"];

        var service = new ContentDiagnosticsQueryService(
            paths,
            new ContentStore(NullLogger<ContentStore>.Instance),
            catalog,
            new MediaLibraryService(paths, NullLogger<MediaLibraryService>.Instance),
            sessionCache);

        var snapshot = await service.GetSnapshotAsync();

        Assert.ContainsSingle(item =>
            item.Id == "presentation-cache-pruned:missing.cpres" &&
            item.FailureKind == ContentAccessFailureKind.Outdated, snapshot.Diagnostics);
        Assert.ContainsSingle(action =>
            action.Id == "clear-affected-caches" &&
            action.ActionType == "clear-affected-caches", snapshot.RecoveryActions);
    }

    [TestMethod]
    public async Task GetSnapshotAsync_projects_missing_media_and_relink_action()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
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

        var catalog = new FakeCatalogService();
        catalog.Catalog = new CatalogDto
        {
            Libraries = [new LibraryDto { Id = "library", Name = "Library" }],
        };
        var sessionCache = new FakeShowSessionCache();
        var pruneMissingFilesResult = Array.Empty<string>();
        sessionCache.PruneMissingFilesHandler = () => pruneMissingFilesResult;

        var service = new ContentDiagnosticsQueryService(
            paths,
            new ContentStore(NullLogger<ContentStore>.Instance),
            catalog,
            new MediaLibraryService(paths, NullLogger<MediaLibraryService>.Instance),
            sessionCache);

        var snapshot = await service.GetSnapshotAsync();

        Assert.ContainsSingle(item =>
            item.Id == "media-missing:missing-asset" &&
            item.FailureKind == ContentAccessFailureKind.Missing, snapshot.Diagnostics);
        Assert.ContainsSingle(action =>
            action.Id == "relink-media:missing-asset" &&
            action.ActionType == "relink-media", snapshot.RecoveryActions);
    }
}
