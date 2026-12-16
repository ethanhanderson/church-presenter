using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Media;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Media;

[TestClass]
public sealed class MediaLibraryServiceGraphTests
{
    [TestMethod]
    public async Task GetAssetsAsync_projects_library_items_as_stable_media_assets()
    {
        string root = CreateTestRoot();
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        string source = WriteMediaFile(root, "walk-in.mp4");
        MediaLibraryService service = CreateService(paths);

        MediaLibraryItem item = await service.AddRootItemAsync(source);

        IReadOnlyList<MediaAsset> assets = await service.GetAssetsAsync();

        MediaAsset asset = Assert.ContainsSingle(assets);
        Assert.AreEqual(item.Id, asset.AssetId);
        Assert.AreEqual("walk-in", asset.DisplayName);
        Assert.AreEqual(MediaAssetKind.Video, asset.Kind);
        Assert.AreEqual(MediaStoragePolicy.Managed, asset.StoragePolicy);
        Assert.AreEqual(MediaAvailabilityStatus.Available, asset.Availability.Status);
        Assert.AreEqual(MediaPlaybackMode.Loop, asset.DefaultCue.PlaybackMode);
        Assert.IsTrue(asset.DefaultCue.Muted);
        Assert.IsFalse(string.IsNullOrWhiteSpace(asset.ResolvedPath));
    }

    [TestMethod]
    public async Task ResolvePlaybackRequestAsync_resolves_slide_cue_by_asset_identity_and_applies_overrides()
    {
        string root = CreateTestRoot();
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        string source = WriteMediaFile(root, "sermon-background.mp4");
        MediaLibraryService service = CreateService(paths);
        MediaLibraryItem item = await service.AddRootItemAsync(source);

        SlideMediaCue cue = new()
        {
            Id = "cue-1",
            MediaId = item.Id,
            DisplayName = "Sermon Background",
            Target = MediaPlaybackLayerTargetNames.MediaOverlay,
            Fit = "contain",
            Loop = false,
            Muted = false,
            Autoplay = true,
            Transition = new SlideTransition { Type = "fade", Duration = 400 },
        };

        MediaPlaybackRequest? request = await service.ResolvePlaybackRequestAsync(cue, "slide:welcome");

        Assert.IsNotNull(request);
        Assert.AreEqual(item.Id, request!.AssetId);
        Assert.AreEqual("cue-1", request.CueId);
        Assert.AreEqual(MediaPlaybackLayerTarget.MediaOverlay, request.LayerTarget);
        Assert.AreEqual("Sermon Background", request.DisplayName);
        Assert.IsTrue(request.IsPlayable);
        Assert.AreEqual(MediaCueRole.Foreground, request.EffectiveCue.Role);
        Assert.AreEqual(MediaScalingMode.ScaleToFit, request.EffectiveCue.Scaling);
        Assert.AreEqual(MediaPlaybackMode.Stop, request.EffectiveCue.PlaybackMode);
        Assert.IsFalse(request.EffectiveCue.Muted);
        Assert.AreEqual("fade", request.EffectiveCue.Transition?.TransitionId);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromMilliseconds(400), request.EffectiveCue.Transition?.Duration);
    }

    [TestMethod]
    public async Task BuildCleanupReferenceGraphAsync_includes_playlists_and_presentation_media_references()
    {
        string root = CreateTestRoot();
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        string source = WriteMediaFile(root, "walk-in.png");
        MediaLibraryService service = CreateService(paths);
        MediaLibraryItem item = await service.AddRootItemAsync(source);
        MediaPlaylistManifest playlist = await service.CreatePlaylistAsync("Walk In");
        await service.AddItemAsync(playlist.Id, source);

        PresentationProject presentation = new()
        {
            Manifest = new PresentationManifest
            {
                PresentationId = "presentation-1",
                Title = "Sunday Service",
            },
            Slides =
            [
                new PresentationSlide
                {
                    Id = "slide-1",
                    MediaCues =
                    [
                        new SlideMediaCue
                        {
                            Id = "cue-1",
                            MediaId = item.Path,
                            Target = MediaPlaybackLayerTargetNames.MediaUnderlay,
                        },
                    ],
                },
            ],
        };

        MediaCleanupReferenceGraph graph = await service.BuildCleanupReferenceGraphAsync([presentation]);

        Assert.Contains(node =>
            node.Surface == MediaReferenceSurface.MediaPlaylist
            && node.DisplayName == "Walk In", graph.Nodes);
        Assert.Contains(node =>
            node.Surface == MediaReferenceSurface.Presentation
            && node.DisplayName == "Sunday Service"
            && node.AssetIds.Contains(item.Id), graph.Nodes);
    }

    private static MediaLibraryService CreateService(FakeContentDirectoryService paths) =>
        new(paths, NullLogger<MediaLibraryService>.Instance);

    private static string CreateTestRoot() =>
        Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));

    private static string WriteMediaFile(string root, string fileName)
    {
        string source = Path.Combine(root, "source", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "media");
        return source;
    }
}
