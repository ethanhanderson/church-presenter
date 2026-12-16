using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.App.Tests.Reference;

/// <summary>
/// Media cue and asset semantics from the media area of <c>REPO_MAP.md</c>
/// and the content area of <c>REPO_MAP.md</c> invalidation examples.
/// </summary>
[ReferenceArea(ReferenceAreas.MediaCues)]
[TestClass]
public sealed class MediaCueReferenceTests
{
    [TestMethod]
    public void Missing_asset_can_be_relinked_without_changing_stable_identity()
    {
        MediaAsset asset = new()
        {
            AssetId = "walk-in-loop",
            DisplayName = "Walk-In Loop",
            Kind = MediaAssetKind.Video,
            StoragePolicy = MediaStoragePolicy.Referenced,
            OriginalSourcePath = @"D:\Media\WalkIn\Announcements\loop.mp4",
            ResolvedPath = @"D:\Media\WalkIn\Announcements\loop.mp4",
            Availability = MediaAvailability.Available(@"D:\Media\WalkIn\Announcements\loop.mp4"),
        };

        MediaAsset missing = asset.MarkMissing("Original drive is offline.");
        MediaRelinkResult relink = MediaRelinker.TryRelink(
            missing,
            searchRoots:
            [
                new MediaSearchRoot
                {
                    RootId = "media-backup",
                    RootPath = @"E:\MediaBackup",
                    Priority = 1,
                },
                new MediaSearchRoot
                {
                    RootId = "loose-clips",
                    RootPath = @"F:\LooseClips",
                    Priority = 0,
                },
            ],
            discoveredPaths:
            [
                @"F:\LooseClips\loop.mp4",
                @"E:\MediaBackup\WalkIn\Announcements\loop.mp4",
            ]);

        MediaAsset relinked = missing.ApplyRelink(relink);

        Assert.AreEqual("walk-in-loop", relinked.AssetId);
        Assert.AreEqual(@"E:\MediaBackup\WalkIn\Announcements\loop.mp4", relinked.ResolvedPath);
        Assert.AreEqual(MediaAvailabilityStatus.Relinked, relinked.Availability.Status);
        Assert.AreEqual(@"D:\Media\WalkIn\Announcements\loop.mp4", relinked.Availability.RelinkedFromPath);
        Assert.AreEqual("media-backup", relinked.Availability.SearchRootId);
    }

    [TestMethod]
    public void Cue_overrides_resolve_without_mutating_asset_defaults()
    {
        MediaAsset asset = new()
        {
            AssetId = "announcement-bed",
            DisplayName = "Announcement Bed",
            Kind = MediaAssetKind.Video,
            DefaultCue = new MediaCueProfile
            {
                Role = MediaCueRole.Background,
                Scaling = MediaScalingMode.ScaleAndBlur,
                PlaybackMode = MediaPlaybackMode.Loop,
                Transition = new MediaTransition
                {
                    TransitionId = "dissolve",
                    Duration = TimeSpan.FromSeconds(1),
                },
                AudioRouting = new AudioRoutingMetadata
                {
                    InternalChannelCount = 4,
                    TargetInternalChannels = [1, 2],
                },
                Effects = new MediaEffectSettings
                {
                    Opacity = 0.75,
                    Contrast = 1.1,
                    Saturation = 0.9,
                },
                Volume = 0.8,
            },
        };

        MediaCue cue = new()
        {
            CueId = "slide-cue-17",
            AssetId = asset.AssetId,
            Overrides = new MediaCueOverride
            {
                Role = MediaCueRole.Foreground,
                Delay = TimeSpan.FromSeconds(2),
                Transition = new MediaTransition
                {
                    TransitionId = "cut",
                    Duration = TimeSpan.FromMilliseconds(250),
                },
                Crop = new MediaCropRegion
                {
                    Left = 0.1,
                    Top = 0.2,
                    Right = 0.3,
                    Bottom = 0.4,
                },
                Volume = 0.65,
            },
        };

        ResolvedMediaCue resolved = cue.Resolve(asset);

        Assert.AreEqual(MediaCueRole.Background, asset.DefaultCue.Role);
        Assert.IsNull(asset.DefaultCue.Delay);
        Assert.AreEqual("dissolve", asset.DefaultCue.Transition?.TransitionId);
        Assert.AreSequenceEqual(new int[] { 1, 2 }, asset.DefaultCue.AudioRouting.TargetInternalChannels);

        Assert.AreEqual(MediaCueRole.Foreground, resolved.EffectiveCue.Role);
        Assert.AreEqual(MediaScalingMode.ScaleAndBlur, resolved.EffectiveCue.Scaling);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(2), resolved.EffectiveCue.Delay);
        Assert.AreEqual("cut", resolved.EffectiveCue.Transition?.TransitionId);
        Assert.AreSequenceEqual(new int[] { 1, 2 }, resolved.EffectiveCue.AudioRouting.TargetInternalChannels);
        Assert.IsNotNull(resolved.EffectiveCue.Crop);
        Assert.AreEqual(0.1, resolved.EffectiveCue.Crop!.Left);
        Assert.AreEqual(0.75, resolved.EffectiveCue.Effects.Opacity);
        Assert.AreEqual(0.65, resolved.EffectiveCue.Volume);
        Assert.IsTrue(resolved.RetriggersOnTake);
    }

    [TestMethod]
    public void Asset_reference_resolves_identity_case_insensitively_and_checks_expected_kind()
    {
        MediaAsset asset = new()
        {
            AssetId = "Walk-In-Loop",
            DisplayName = "Walk-In Loop",
            Kind = MediaAssetKind.Video,
            StoragePolicy = MediaStoragePolicy.ImportedPackage,
        };

        AssetReference reference = new()
        {
            ReferenceId = "slide-media-cue",
            AssetId = "walk-in-loop",
            ExpectedKind = MediaAssetKind.Video,
            Surface = MediaReferenceSurface.Slide,
        };

        AssetReference wrongKind = reference with { ExpectedKind = MediaAssetKind.Audio };

        Assert.AreSame(asset, reference.Resolve([asset]));
        Assert.IsNull(wrongKind.Resolve([asset]));
        Assert.IsTrue(asset.OwnsManagedPayload);
    }

    [TestMethod]
    public void Audio_cue_resolves_volume_routing_and_audio_playback_request()
    {
        MediaAsset asset = new()
        {
            AssetId = "walk-in-bed",
            DisplayName = "Walk-In Bed",
            Kind = MediaAssetKind.Audio,
            ResolvedPath = @"D:\Audio\bed.mp3",
            DefaultCue = new MediaCueProfile
            {
                Role = MediaCueRole.Background,
                PlaybackMode = MediaPlaybackMode.Loop,
                Volume = 0.7,
                AudioRouting = new AudioRoutingMetadata
                {
                    InternalChannelCount = 4,
                    TargetInternalChannels = [3, 4],
                    PreferredOutputDeviceId = "house-left-right",
                },
            },
        };

        AudioCue cue = new()
        {
            CueId = "audio-cue-1",
            AssetId = "walk-in-bed",
            Overrides = new MediaCueOverride
            {
                Role = MediaCueRole.Foreground,
                Volume = 0.5,
            },
        };

        ResolvedAudioCue resolved = cue.Resolve(asset);
        MediaPlaybackRequest request = MediaPlaybackRequest.FromResolvedAudioCue(resolved);

        Assert.IsTrue(resolved.IsPlayable);
        Assert.AreEqual(0.5, resolved.EffectiveCue.Volume);
        Assert.AreSequenceEqual(new int[] { 3, 4 }, resolved.EffectiveCue.AudioRouting.TargetInternalChannels);
        Assert.AreEqual(MediaPlaybackLayerTarget.Audio, request.LayerTarget);
        Assert.AreEqual(MediaPlaybackLayerTargetNames.Audio, request.LayerName);
        Assert.IsTrue(request.IsPlayable);
    }

    [TestMethod]
    public void Missing_audio_cue_flows_into_unplayable_playback_request()
    {
        MediaAsset asset = new()
        {
            AssetId = "missing-bed",
            DisplayName = "Missing Bed",
            Kind = MediaAssetKind.Audio,
            OriginalSourcePath = @"D:\Audio\missing.mp3",
            Availability = MediaAvailability.Missing(@"D:\Audio\missing.mp3", "Audio file was not found."),
        };

        ResolvedAudioCue resolved = new AudioCue
        {
            CueId = "audio-cue-2",
            AssetId = "missing-bed",
        }.Resolve(asset);

        MediaPlaybackRequest request = MediaPlaybackRequest.FromResolvedAudioCue(resolved);

        Assert.IsFalse(resolved.IsPlayable);
        Assert.IsFalse(request.IsPlayable);
        Assert.AreEqual(MediaAvailabilityStatus.Missing, request.Availability.Status);
    }

    [TestMethod]
    public void Media_playlist_loops_when_configured()
    {
        MediaPlaylist playlist = new()
        {
            PlaylistId = "walk-in",
            Name = "Walk-In",
            AdvanceMode = PlaylistAdvanceMode.Loop,
            Entries =
            [
                new MediaPlaylistEntry { EntryId = "1", CueId = "cue-1", AssetId = "asset-1", DisplayName = "Loop 1" },
                new MediaPlaylistEntry { EntryId = "2", CueId = "cue-2", AssetId = "asset-2", DisplayName = "Loop 2" },
            ],
        };

        PlaylistPlaybackSelection<MediaPlaylistEntry> start = playlist.Start();
        PlaylistPlaybackSelection<MediaPlaylistEntry> next = playlist.Advance(start.Index!.Value);
        PlaylistPlaybackSelection<MediaPlaylistEntry> wrapped = playlist.Advance(next.Index!.Value);

        Assert.AreEqual("cue-1", start.Entry?.CueId);
        Assert.AreEqual("cue-2", next.Entry?.CueId);
        Assert.AreEqual("cue-1", wrapped.Entry?.CueId);
        Assert.IsTrue(wrapped.Wrapped);
    }

    [TestMethod]
    public void Audio_playlist_stops_at_end_when_not_looping()
    {
        AudioPlaylist playlist = new()
        {
            PlaylistId = "walk-in-audio",
            Name = "Walk-In Audio",
            Entries =
            [
                new AudioPlaylistEntry { EntryId = "1", CueId = "audio-1", AssetId = "asset-a", DisplayName = "Intro" },
                new AudioPlaylistEntry { EntryId = "2", CueId = "audio-2", AssetId = "asset-b", DisplayName = "Bed" },
            ],
        };

        PlaylistPlaybackSelection<AudioPlaylistEntry> last = playlist.Advance(1);

        Assert.IsFalse(last.HasSelection);
        Assert.IsTrue(last.ReachedEnd);
    }

    [TestMethod]
    public void Cleanup_graph_only_marks_unowned_or_unreferenced_assets_as_safe_candidates()
    {
        MediaAsset managedReferenced = new()
        {
            AssetId = "asset-live",
            DisplayName = "Referenced Managed Asset",
            StoragePolicy = MediaStoragePolicy.Managed,
        };

        MediaAsset managedOrphan = new()
        {
            AssetId = "asset-orphan",
            DisplayName = "Managed Orphan",
            StoragePolicy = MediaStoragePolicy.Managed,
        };

        MediaAsset externalReference = new()
        {
            AssetId = "asset-external",
            DisplayName = "External Reference",
            StoragePolicy = MediaStoragePolicy.Referenced,
        };

        MediaCleanupReferenceGraph graph = new()
        {
            Nodes =
            [
                new MediaReferenceNode
                {
                    NodeId = "slide-42",
                    DisplayName = "Welcome Slide",
                    Surface = MediaReferenceSurface.Slide,
                    AssetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { managedReferenced.AssetId },
                },
            ],
        };

        IReadOnlyList<MediaCleanupCandidate> analysis = graph.Analyze(
            [managedReferenced, managedOrphan, externalReference],
            pinnedAssetIds: ["asset-pinned"]);

        Assert.ContainsSingle(candidate =>
            candidate.AssetId == "asset-live"
            && !candidate.EligibleForCleanup
            && candidate.IsReferenced, analysis);

        Assert.ContainsSingle(candidate =>
            candidate.AssetId == "asset-orphan"
            && candidate.EligibleForCleanup
            && !candidate.IsReferenced, analysis);

        Assert.ContainsSingle(candidate =>
            candidate.AssetId == "asset-external"
            && !candidate.EligibleForCleanup
            && candidate.Reason.Contains("Externally referenced assets", StringComparison.Ordinal), analysis);
    }
}