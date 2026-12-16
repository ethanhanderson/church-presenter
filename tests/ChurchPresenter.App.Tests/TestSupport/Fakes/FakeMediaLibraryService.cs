using ChurchPresenter.Backend.Media;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Media;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IMediaLibraryService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeMediaLibraryService : IMediaLibraryService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<CancellationToken, Task<IReadOnlyList<MediaPlaylistManifest>>>? GetPlaylistsAsyncHandler { get; set; }

    public List<CancellationToken> GetPlaylistsAsyncCalls { get; } = [];

    public Task<IReadOnlyList<MediaPlaylistManifest>> GetPlaylistsAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistsAsync));
            GetPlaylistsAsyncCalls.Add(ct);
        }

        return GetPlaylistsAsyncHandler is { } handler ? handler(ct) : Task.FromResult<IReadOnlyList<MediaPlaylistManifest>>([]);
    }

    public Func<CancellationToken, Task<IReadOnlyList<MediaLibraryItem>>>? GetRootItemsAsyncHandler { get; set; }

    public List<CancellationToken> GetRootItemsAsyncCalls { get; } = [];

    public Task<IReadOnlyList<MediaLibraryItem>> GetRootItemsAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetRootItemsAsync));
            GetRootItemsAsyncCalls.Add(ct);
        }

        return GetRootItemsAsyncHandler is { } handler ? handler(ct) : Task.FromResult<IReadOnlyList<MediaLibraryItem>>([]);
    }

    public Func<CancellationToken, Task<IReadOnlyList<MediaAsset>>>? GetAssetsAsyncHandler { get; set; }

    public List<CancellationToken> GetAssetsAsyncCalls { get; } = [];

    public Task<IReadOnlyList<MediaAsset>> GetAssetsAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetAssetsAsync));
            GetAssetsAsyncCalls.Add(ct);
        }

        return GetAssetsAsyncHandler is { } handler ? handler(ct) : Task.FromResult<IReadOnlyList<MediaAsset>>([]);
    }

    public Func<string, CancellationToken, Task<MediaAsset?>>? ResolveAssetAsyncHandler { get; set; }

    public List<(string AssetIdOrPath, CancellationToken Ct)> ResolveAssetAsyncCalls { get; } = [];

    public Task<MediaAsset?> ResolveAssetAsync(string assetIdOrPath, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ResolveAssetAsync));
            ResolveAssetAsyncCalls.Add((assetIdOrPath, ct));
        }

        return ResolveAssetAsyncHandler is { } handler ? handler(assetIdOrPath, ct) : Task.FromResult<MediaAsset?>(null);
    }

    public Func<SlideMediaCue, string?, CancellationToken, Task<MediaPlaybackRequest?>>? ResolvePlaybackRequestAsyncHandler { get; set; }

    public List<(SlideMediaCue Cue, string? OwnerReferenceId, CancellationToken Ct)> ResolvePlaybackRequestAsyncCalls { get; } = [];

    public Task<MediaPlaybackRequest?> ResolvePlaybackRequestAsync(SlideMediaCue cue, string? ownerReferenceId = null, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ResolvePlaybackRequestAsync));
            ResolvePlaybackRequestAsyncCalls.Add((cue, ownerReferenceId, ct));
        }

        return ResolvePlaybackRequestAsyncHandler is { } handler ? handler(cue, ownerReferenceId, ct) : Task.FromResult<MediaPlaybackRequest?>(null);
    }

    public Func<IEnumerable<PresentationProject>, IEnumerable<MediaReferenceNode>?, CancellationToken, Task<MediaCleanupReferenceGraph>>? BuildCleanupReferenceGraphAsyncHandler { get; set; }

    public List<(IEnumerable<PresentationProject> Presentations, IEnumerable<MediaReferenceNode>? AdditionalNodes, CancellationToken Ct)> BuildCleanupReferenceGraphAsyncCalls { get; } = [];

    public Task<MediaCleanupReferenceGraph> BuildCleanupReferenceGraphAsync(IEnumerable<PresentationProject> presentations, IEnumerable<MediaReferenceNode>? additionalNodes = null, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(BuildCleanupReferenceGraphAsync));
            BuildCleanupReferenceGraphAsyncCalls.Add((presentations, additionalNodes, ct));
        }

        return BuildCleanupReferenceGraphAsyncHandler is { } handler ? handler(presentations, additionalNodes, ct) : Task.FromResult<MediaCleanupReferenceGraph>(default!);
    }

    public Func<string?, string>? ResolveStoredMediaPathHandler { get; set; }

    public List<string?> ResolveStoredMediaPathCalls { get; } = [];

    public string ResolveStoredMediaPath(string? storedPath)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ResolveStoredMediaPath));
            ResolveStoredMediaPathCalls.Add(storedPath);
        }

        return ResolveStoredMediaPathHandler is { } handler ? handler(storedPath) : default!;
    }

    public Func<CancellationToken, Task<MediaMigrationResult>>? MigrateExternalMediaToManagedStorageAsyncHandler { get; set; }

    public List<CancellationToken> MigrateExternalMediaToManagedStorageAsyncCalls { get; } = [];

    public Task<MediaMigrationResult> MigrateExternalMediaToManagedStorageAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(MigrateExternalMediaToManagedStorageAsync));
            MigrateExternalMediaToManagedStorageAsyncCalls.Add(ct);
        }

        return MigrateExternalMediaToManagedStorageAsyncHandler is { } handler ? handler(ct) : Task.FromResult<MediaMigrationResult>(default!);
    }

    public Func<string, string, bool, CancellationToken, Task<bool>>? RelinkItemPathAsyncHandler { get; set; }

    public List<(string ItemId, string NewAbsolutePath, bool CopyIntoManagedStorage, CancellationToken Ct)> RelinkItemPathAsyncCalls { get; } = [];

    public Task<bool> RelinkItemPathAsync(string itemId, string newAbsolutePath, bool copyIntoManagedStorage = false, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RelinkItemPathAsync));
            RelinkItemPathAsyncCalls.Add((itemId, newAbsolutePath, copyIntoManagedStorage, ct));
        }

        return RelinkItemPathAsyncHandler is { } handler ? handler(itemId, newAbsolutePath, copyIntoManagedStorage, ct) : Task.FromResult<bool>(default);
    }

    public Func<IReadOnlyList<string>, CancellationToken, Task<int>>? RelinkMissingFromSearchRootsAsyncHandler { get; set; }

    public List<(IReadOnlyList<string> SearchRoots, CancellationToken Ct)> RelinkMissingFromSearchRootsAsyncCalls { get; } = [];

    public Task<int> RelinkMissingFromSearchRootsAsync(IReadOnlyList<string> searchRoots, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RelinkMissingFromSearchRootsAsync));
            RelinkMissingFromSearchRootsAsyncCalls.Add((searchRoots, ct));
        }

        return RelinkMissingFromSearchRootsAsyncHandler is { } handler ? handler(searchRoots, ct) : Task.FromResult<int>(default);
    }

    public Func<CancellationToken, Task<MediaLinkStatistics>>? GetMediaLinkStatisticsAsyncHandler { get; set; }

    public List<CancellationToken> GetMediaLinkStatisticsAsyncCalls { get; } = [];

    public Task<MediaLinkStatistics> GetMediaLinkStatisticsAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMediaLinkStatisticsAsync));
            GetMediaLinkStatisticsAsyncCalls.Add(ct);
        }

        return GetMediaLinkStatisticsAsyncHandler is { } handler ? handler(ct) : Task.FromResult<MediaLinkStatistics>(default!);
    }

    public Func<string, CancellationToken, Task<MediaPlaylistManifest?>>? GetPlaylistAsyncHandler { get; set; }

    public List<(string PlaylistId, CancellationToken Ct)> GetPlaylistAsyncCalls { get; } = [];

    public Task<MediaPlaylistManifest?> GetPlaylistAsync(string playlistId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistAsync));
            GetPlaylistAsyncCalls.Add((playlistId, ct));
        }

        return GetPlaylistAsyncHandler is { } handler ? handler(playlistId, ct) : Task.FromResult<MediaPlaylistManifest?>(null);
    }

    public Func<string, CancellationToken, Task<MediaPlaylistManifest>>? CreatePlaylistAsyncHandler { get; set; }

    public List<(string Name, CancellationToken Ct)> CreatePlaylistAsyncCalls { get; } = [];

    public Task<MediaPlaylistManifest> CreatePlaylistAsync(string name, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(CreatePlaylistAsync));
            CreatePlaylistAsyncCalls.Add((name, ct));
        }

        return CreatePlaylistAsyncHandler is { } handler ? handler(name, ct) : Task.FromResult<MediaPlaylistManifest>(default!);
    }

    public Func<string, string, CancellationToken, Task<bool>>? RenamePlaylistAsyncHandler { get; set; }

    public List<(string PlaylistId, string NewName, CancellationToken Ct)> RenamePlaylistAsyncCalls { get; } = [];

    public Task<bool> RenamePlaylistAsync(string playlistId, string newName, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RenamePlaylistAsync));
            RenamePlaylistAsyncCalls.Add((playlistId, newName, ct));
        }

        return RenamePlaylistAsyncHandler is { } handler ? handler(playlistId, newName, ct) : Task.FromResult<bool>(default);
    }

    public Func<string, CancellationToken, Task<bool>>? DeletePlaylistAsyncHandler { get; set; }

    public List<(string PlaylistId, CancellationToken Ct)> DeletePlaylistAsyncCalls { get; } = [];

    public Task<bool> DeletePlaylistAsync(string playlistId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DeletePlaylistAsync));
            DeletePlaylistAsyncCalls.Add((playlistId, ct));
        }

        return DeletePlaylistAsyncHandler is { } handler ? handler(playlistId, ct) : Task.FromResult<bool>(default);
    }

    public Func<string, string, CancellationToken, Task<MediaLibraryItem>>? AddItemAsyncHandler { get; set; }

    public List<(string PlaylistId, string FilePath, CancellationToken Ct)> AddItemAsyncCalls { get; } = [];

    public Task<MediaLibraryItem> AddItemAsync(string playlistId, string filePath, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(AddItemAsync));
            AddItemAsyncCalls.Add((playlistId, filePath, ct));
        }

        return AddItemAsyncHandler is { } handler ? handler(playlistId, filePath, ct) : Task.FromResult<MediaLibraryItem>(default!);
    }

    public Func<string, CancellationToken, Task<MediaLibraryItem>>? AddRootItemAsyncHandler { get; set; }

    public List<(string FilePath, CancellationToken Ct)> AddRootItemAsyncCalls { get; } = [];

    public Task<MediaLibraryItem> AddRootItemAsync(string filePath, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(AddRootItemAsync));
            AddRootItemAsyncCalls.Add((filePath, ct));
        }

        return AddRootItemAsyncHandler is { } handler ? handler(filePath, ct) : Task.FromResult<MediaLibraryItem>(default!);
    }

    public Func<string, string, CancellationToken, Task<bool>>? RemoveItemAsyncHandler { get; set; }

    public List<(string PlaylistId, string ItemId, CancellationToken Ct)> RemoveItemAsyncCalls { get; } = [];

    public Task<bool> RemoveItemAsync(string playlistId, string itemId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RemoveItemAsync));
            RemoveItemAsyncCalls.Add((playlistId, itemId, ct));
        }

        return RemoveItemAsyncHandler is { } handler ? handler(playlistId, itemId, ct) : Task.FromResult<bool>(default);
    }

    public Func<string, CancellationToken, Task<bool>>? RemoveRootItemAsyncHandler { get; set; }

    public List<(string ItemId, CancellationToken Ct)> RemoveRootItemAsyncCalls { get; } = [];

    public Task<bool> RemoveRootItemAsync(string itemId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RemoveRootItemAsync));
            RemoveRootItemAsyncCalls.Add((itemId, ct));
        }

        return RemoveRootItemAsyncHandler is { } handler ? handler(itemId, ct) : Task.FromResult<bool>(default);
    }

    public Func<string?, string, string, CancellationToken, Task<bool>>? RenameItemAsyncHandler { get; set; }

    public List<(string? PlaylistId, string ItemId, string NewName, CancellationToken Ct)> RenameItemAsyncCalls { get; } = [];

    public Task<bool> RenameItemAsync(string? playlistId, string itemId, string newName, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(RenameItemAsync));
            RenameItemAsyncCalls.Add((playlistId, itemId, newName, ct));
        }

        return RenameItemAsyncHandler is { } handler ? handler(playlistId, itemId, newName, ct) : Task.FromResult<bool>(default);
    }

    public Func<string?, string, CancellationToken, Task<MediaLibraryItem?>>? DuplicateItemAsyncHandler { get; set; }

    public List<(string? PlaylistId, string ItemId, CancellationToken Ct)> DuplicateItemAsyncCalls { get; } = [];

    public Task<MediaLibraryItem?> DuplicateItemAsync(string? playlistId, string itemId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(DuplicateItemAsync));
            DuplicateItemAsyncCalls.Add((playlistId, itemId, ct));
        }

        return DuplicateItemAsyncHandler is { } handler ? handler(playlistId, itemId, ct) : Task.FromResult<MediaLibraryItem?>(null);
    }

    public Func<string?, string, MediaCueDefaults, CancellationToken, Task<bool>>? UpdateItemCueDefaultsAsyncHandler { get; set; }

    public List<(string? PlaylistId, string ItemId, MediaCueDefaults Defaults, CancellationToken Ct)> UpdateItemCueDefaultsAsyncCalls { get; } = [];

    public Task<bool> UpdateItemCueDefaultsAsync(string? playlistId, string itemId, MediaCueDefaults defaults, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateItemCueDefaultsAsync));
            UpdateItemCueDefaultsAsyncCalls.Add((playlistId, itemId, defaults, ct));
        }

        return UpdateItemCueDefaultsAsyncHandler is { } handler ? handler(playlistId, itemId, defaults, ct) : Task.FromResult<bool>(default);
    }

    public List<(string? PlaylistId, string ItemId, string? DestinationLayerId)> UpdateItemDestinationAsyncCalls { get; } = [];

    public Task<bool> UpdateItemDestinationAsync(string? playlistId, string itemId, string? destinationLayerId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateItemDestinationAsync));
            UpdateItemDestinationAsyncCalls.Add((playlistId, itemId, destinationLayerId));
        }

        return Task.FromResult(true);
    }

    public Func<string, double?, int?, int?, CancellationToken, Task<bool>>? UpdateMediaItemFileMetadataAsyncHandler { get; set; }

    public List<(string ItemId, double? DurationSeconds, int? Width, int? Height, CancellationToken Ct)> UpdateMediaItemFileMetadataAsyncCalls { get; } = [];

    public Task<bool> UpdateMediaItemFileMetadataAsync(string itemId, double? durationSeconds, int? width, int? height, CancellationToken ct = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(UpdateMediaItemFileMetadataAsync));
            UpdateMediaItemFileMetadataAsyncCalls.Add((itemId, durationSeconds, width, height, ct));
        }

        return UpdateMediaItemFileMetadataAsyncHandler is { } handler ? handler(itemId, durationSeconds, width, height, ct) : Task.FromResult<bool>(default);
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            GetPlaylistsAsyncCalls.Clear();
            GetRootItemsAsyncCalls.Clear();
            GetAssetsAsyncCalls.Clear();
            ResolveAssetAsyncCalls.Clear();
            ResolvePlaybackRequestAsyncCalls.Clear();
            BuildCleanupReferenceGraphAsyncCalls.Clear();
            ResolveStoredMediaPathCalls.Clear();
            MigrateExternalMediaToManagedStorageAsyncCalls.Clear();
            RelinkItemPathAsyncCalls.Clear();
            RelinkMissingFromSearchRootsAsyncCalls.Clear();
            GetMediaLinkStatisticsAsyncCalls.Clear();
            GetPlaylistAsyncCalls.Clear();
            CreatePlaylistAsyncCalls.Clear();
            RenamePlaylistAsyncCalls.Clear();
            DeletePlaylistAsyncCalls.Clear();
            AddItemAsyncCalls.Clear();
            AddRootItemAsyncCalls.Clear();
            RemoveItemAsyncCalls.Clear();
            RemoveRootItemAsyncCalls.Clear();
            RenameItemAsyncCalls.Clear();
            DuplicateItemAsyncCalls.Clear();
            UpdateItemCueDefaultsAsyncCalls.Clear();
            UpdateMediaItemFileMetadataAsyncCalls.Clear();
        }
    }
}
