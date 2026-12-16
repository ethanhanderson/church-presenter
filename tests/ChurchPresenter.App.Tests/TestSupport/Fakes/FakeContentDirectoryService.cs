using ChurchPresenter.Services.Content;

namespace ChurchPresenter.App.Tests.TestSupport.Fakes;

/// <summary>
/// Hand-written test double for <see cref="IContentDirectoryService"/>. A member without a handler behaves like a loose mock:
/// it returns a default value, an empty collection, or a completed task, and records the call.
/// </summary>
internal sealed class FakeContentDirectoryService : IContentDirectoryService
{
    private readonly Lock _gate = new();

    /// <summary>Names of the members that were called, in call order.</summary>
    public List<string> Invocations { get; } = [];

    public Func<string>? GetAppDataDirectoryHandler { get; set; }

    public int GetAppDataDirectoryCallCount { get; private set; }

    public string GetAppDataDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetAppDataDirectory));
            GetAppDataDirectoryCallCount++;
        }

        return GetAppDataDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetDefaultDocumentsDataDirectoryHandler { get; set; }

    public int GetDefaultDocumentsDataDirectoryCallCount { get; private set; }

    public string GetDefaultDocumentsDataDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetDefaultDocumentsDataDirectory));
            GetDefaultDocumentsDataDirectoryCallCount++;
        }

        return GetDefaultDocumentsDataDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetDocumentsDataDirectoryHandler { get; set; }

    public int GetDocumentsDataDirectoryCallCount { get; private set; }

    public string GetDocumentsDataDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetDocumentsDataDirectory));
            GetDocumentsDataDirectoryCallCount++;
        }

        return GetDocumentsDataDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string?, CancellationToken, Task>? SetDocumentsDataDirectoryOverrideAsyncHandler { get; set; }

    public List<(string? Path, CancellationToken CancellationToken)> SetDocumentsDataDirectoryOverrideAsyncCalls { get; } = [];

    public Task SetDocumentsDataDirectoryOverrideAsync(string? path, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(SetDocumentsDataDirectoryOverrideAsync));
            SetDocumentsDataDirectoryOverrideAsyncCalls.Add((path, cancellationToken));
        }

        return SetDocumentsDataDirectoryOverrideAsyncHandler is { } handler ? handler(path, cancellationToken) : Task.CompletedTask;
    }

    public Func<string, string>? ResolvePresentationPathHandler { get; set; }

    public List<string> ResolvePresentationPathCalls { get; } = [];

    public string ResolvePresentationPath(string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ResolvePresentationPath));
            ResolvePresentationPathCalls.Add(path);
        }

        return ResolvePresentationPathHandler is { } handler ? handler(path) : default!;
    }

    public Func<string, string>? ToContentRelativePathHandler { get; set; }

    public List<string> ToContentRelativePathCalls { get; } = [];

    public string ToContentRelativePath(string path)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(ToContentRelativePath));
            ToContentRelativePathCalls.Add(path);
        }

        return ToContentRelativePathHandler is { } handler ? handler(path) : default!;
    }

    public Func<string, string>? GeneratePresentationPathHandler { get; set; }

    public List<string> GeneratePresentationPathCalls { get; } = [];

    public string GeneratePresentationPath(string title)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GeneratePresentationPath));
            GeneratePresentationPathCalls.Add(title);
        }

        return GeneratePresentationPathHandler is { } handler ? handler(title) : default!;
    }

    public Func<string, string>? GetSongPresentationPathHandler { get; set; }

    public List<string> GetSongPresentationPathCalls { get; } = [];

    public string GetSongPresentationPath(string title)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetSongPresentationPath));
            GetSongPresentationPathCalls.Add(title);
        }

        return GetSongPresentationPathHandler is { } handler ? handler(title) : default!;
    }

    public Func<string>? GetContentRootManifestPathHandler { get; set; }

    public int GetContentRootManifestPathCallCount { get; private set; }

    public string GetContentRootManifestPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetContentRootManifestPath));
            GetContentRootManifestPathCallCount++;
        }

        return GetContentRootManifestPathHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetLibrariesRootDirectoryHandler { get; set; }

    public int GetLibrariesRootDirectoryCallCount { get; private set; }

    public string GetLibrariesRootDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibrariesRootDirectory));
            GetLibrariesRootDirectoryCallCount++;
        }

        return GetLibrariesRootDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetLibraryRootDirectoryHandler { get; set; }

    public List<string> GetLibraryRootDirectoryCalls { get; } = [];

    public string GetLibraryRootDirectory(string folderName)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibraryRootDirectory));
            GetLibraryRootDirectoryCalls.Add(folderName);
        }

        return GetLibraryRootDirectoryHandler is { } handler ? handler(folderName) : default!;
    }

    public Func<string>? GetLibrariesIndexPathHandler { get; set; }

    public int GetLibrariesIndexPathCallCount { get; private set; }

    public string GetLibrariesIndexPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibrariesIndexPath));
            GetLibrariesIndexPathCallCount++;
        }

        return GetLibrariesIndexPathHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetLibraryManifestPathHandler { get; set; }

    public List<string> GetLibraryManifestPathCalls { get; } = [];

    public string GetLibraryManifestPath(string folderName)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibraryManifestPath));
            GetLibraryManifestPathCalls.Add(folderName);
        }

        return GetLibraryManifestPathHandler is { } handler ? handler(folderName) : default!;
    }

    public Func<string>? GetPlaylistsRootDirectoryHandler { get; set; }

    public int GetPlaylistsRootDirectoryCallCount { get; private set; }

    public string GetPlaylistsRootDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistsRootDirectory));
            GetPlaylistsRootDirectoryCallCount++;
        }

        return GetPlaylistsRootDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetPlaylistRootDirectoryHandler { get; set; }

    public List<string> GetPlaylistRootDirectoryCalls { get; } = [];

    public string GetPlaylistRootDirectory(string folderName)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistRootDirectory));
            GetPlaylistRootDirectoryCalls.Add(folderName);
        }

        return GetPlaylistRootDirectoryHandler is { } handler ? handler(folderName) : default!;
    }

    public Func<string>? GetPlaylistsIndexPathHandler { get; set; }

    public int GetPlaylistsIndexPathCallCount { get; private set; }

    public string GetPlaylistsIndexPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistsIndexPath));
            GetPlaylistsIndexPathCallCount++;
        }

        return GetPlaylistsIndexPathHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetPlaylistManifestPathHandler { get; set; }

    public List<string> GetPlaylistManifestPathCalls { get; } = [];

    public string GetPlaylistManifestPath(string folderName)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistManifestPath));
            GetPlaylistManifestPathCalls.Add(folderName);
        }

        return GetPlaylistManifestPathHandler is { } handler ? handler(folderName) : default!;
    }

    public Func<string>? GetPresentationsRootDirectoryHandler { get; set; }

    public int GetPresentationsRootDirectoryCallCount { get; private set; }

    public string GetPresentationsRootDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPresentationsRootDirectory));
            GetPresentationsRootDirectoryCallCount++;
        }

        return GetPresentationsRootDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetPresentationRootDirectoryHandler { get; set; }

    public List<string> GetPresentationRootDirectoryCalls { get; } = [];

    public string GetPresentationRootDirectory(string presentationId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPresentationRootDirectory));
            GetPresentationRootDirectoryCalls.Add(presentationId);
        }

        return GetPresentationRootDirectoryHandler is { } handler ? handler(presentationId) : default!;
    }

    public Func<string>? GetPresentationsIndexPathHandler { get; set; }

    public int GetPresentationsIndexPathCallCount { get; private set; }

    public string GetPresentationsIndexPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPresentationsIndexPath));
            GetPresentationsIndexPathCallCount++;
        }

        return GetPresentationsIndexPathHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetPresentationManifestPathHandler { get; set; }

    public List<string> GetPresentationManifestPathCalls { get; } = [];

    public string GetPresentationManifestPath(string presentationId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPresentationManifestPath));
            GetPresentationManifestPathCalls.Add(presentationId);
        }

        return GetPresentationManifestPathHandler is { } handler ? handler(presentationId) : default!;
    }

    public Func<string>? GetConfigurationsDirectoryHandler { get; set; }

    public int GetConfigurationsDirectoryCallCount { get; private set; }

    public string GetConfigurationsDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetConfigurationsDirectory));
            GetConfigurationsDirectoryCallCount++;
        }

        return GetConfigurationsDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetConfigurationsManifestPathHandler { get; set; }

    public int GetConfigurationsManifestPathCallCount { get; private set; }

    public string GetConfigurationsManifestPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetConfigurationsManifestPath));
            GetConfigurationsManifestPathCallCount++;
        }

        return GetConfigurationsManifestPathHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetSharedConfigPathHandler { get; set; }

    public List<string> GetSharedConfigPathCalls { get; } = [];

    public string GetSharedConfigPath(string name)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetSharedConfigPath));
            GetSharedConfigPathCalls.Add(name);
        }

        return GetSharedConfigPathHandler is { } handler ? handler(name) : default!;
    }

    public Func<string>? GetThemesRootDirectoryHandler { get; set; }

    public int GetThemesRootDirectoryCallCount { get; private set; }

    public string GetThemesRootDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetThemesRootDirectory));
            GetThemesRootDirectoryCallCount++;
        }

        return GetThemesRootDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetThemesIndexPathHandler { get; set; }

    public int GetThemesIndexPathCallCount { get; private set; }

    public string GetThemesIndexPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetThemesIndexPath));
            GetThemesIndexPathCallCount++;
        }

        return GetThemesIndexPathHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetThemeFilePathHandler { get; set; }

    public List<string> GetThemeFilePathCalls { get; } = [];

    public string GetThemeFilePath(string themeId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetThemeFilePath));
            GetThemeFilePathCalls.Add(themeId);
        }

        return GetThemeFilePathHandler is { } handler ? handler(themeId) : default!;
    }

    public Func<string>? GetMediaRootDirectoryHandler { get; set; }

    public int GetMediaRootDirectoryCallCount { get; private set; }

    public string GetMediaRootDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMediaRootDirectory));
            GetMediaRootDirectoryCallCount++;
        }

        return GetMediaRootDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetMediaIndexPathHandler { get; set; }

    public int GetMediaIndexPathCallCount { get; private set; }

    public string GetMediaIndexPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMediaIndexPath));
            GetMediaIndexPathCallCount++;
        }

        return GetMediaIndexPathHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetManagedMediaFilesDirectoryHandler { get; set; }

    public int GetManagedMediaFilesDirectoryCallCount { get; private set; }

    public string GetManagedMediaFilesDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetManagedMediaFilesDirectory));
            GetManagedMediaFilesDirectoryCallCount++;
        }

        return GetManagedMediaFilesDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetMediaPlaylistsRootDirectoryHandler { get; set; }

    public int GetMediaPlaylistsRootDirectoryCallCount { get; private set; }

    public string GetMediaPlaylistsRootDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMediaPlaylistsRootDirectory));
            GetMediaPlaylistsRootDirectoryCallCount++;
        }

        return GetMediaPlaylistsRootDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetMediaPlaylistDirectoryHandler { get; set; }

    public List<string> GetMediaPlaylistDirectoryCalls { get; } = [];

    public string GetMediaPlaylistDirectory(string playlistId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMediaPlaylistDirectory));
            GetMediaPlaylistDirectoryCalls.Add(playlistId);
        }

        return GetMediaPlaylistDirectoryHandler is { } handler ? handler(playlistId) : default!;
    }

    public Func<string, string>? GetMediaPlaylistManifestPathHandler { get; set; }

    public List<string> GetMediaPlaylistManifestPathCalls { get; } = [];

    public string GetMediaPlaylistManifestPath(string playlistId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMediaPlaylistManifestPath));
            GetMediaPlaylistManifestPathCalls.Add(playlistId);
        }

        return GetMediaPlaylistManifestPathHandler is { } handler ? handler(playlistId) : default!;
    }

    public Func<string>? GetAuditsDirectoryHandler { get; set; }

    public int GetAuditsDirectoryCallCount { get; private set; }

    public string GetAuditsDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetAuditsDirectory));
            GetAuditsDirectoryCallCount++;
        }

        return GetAuditsDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetContentAuditPathHandler { get; set; }

    public int GetContentAuditPathCallCount { get; private set; }

    public string GetContentAuditPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetContentAuditPath));
            GetContentAuditPathCallCount++;
        }

        return GetContentAuditPathHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetMigrationHistoryPathHandler { get; set; }

    public int GetMigrationHistoryPathCallCount { get; private set; }

    public string GetMigrationHistoryPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMigrationHistoryPath));
            GetMigrationHistoryPathCallCount++;
        }

        return GetMigrationHistoryPathHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetMachineStateDirectoryHandler { get; set; }

    public int GetMachineStateDirectoryCallCount { get; private set; }

    public string GetMachineStateDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMachineStateDirectory));
            GetMachineStateDirectoryCallCount++;
        }

        return GetMachineStateDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetMachineStatePathHandler { get; set; }

    public List<string> GetMachineStatePathCalls { get; } = [];

    public string GetMachineStatePath(string name)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMachineStatePath));
            GetMachineStatePathCalls.Add(name);
        }

        return GetMachineStatePathHandler is { } handler ? handler(name) : default!;
    }

    public Func<string>? GetMigrationLastRunPathHandler { get; set; }

    public int GetMigrationLastRunPathCallCount { get; private set; }

    public string GetMigrationLastRunPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetMigrationLastRunPath));
            GetMigrationLastRunPathCallCount++;
        }

        return GetMigrationLastRunPathHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetLibrariesDirectoryHandler { get; set; }

    public int GetLibrariesDirectoryCallCount { get; private set; }

    public string GetLibrariesDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibrariesDirectory));
            GetLibrariesDirectoryCallCount++;
        }

        return GetLibrariesDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetPlaylistsDirectoryHandler { get; set; }

    public int GetPlaylistsDirectoryCallCount { get; private set; }

    public string GetPlaylistsDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistsDirectory));
            GetPlaylistsDirectoryCallCount++;
        }

        return GetPlaylistsDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetPresentationsDirectoryHandler { get; set; }

    public int GetPresentationsDirectoryCallCount { get; private set; }

    public string GetPresentationsDirectory()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPresentationsDirectory));
            GetPresentationsDirectoryCallCount++;
        }

        return GetPresentationsDirectoryHandler is { } handler ? handler() : default!;
    }

    public Func<string, string>? GetLibraryDirectoryHandler { get; set; }

    public List<string> GetLibraryDirectoryCalls { get; } = [];

    public string GetLibraryDirectory(string libraryId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibraryDirectory));
            GetLibraryDirectoryCalls.Add(libraryId);
        }

        return GetLibraryDirectoryHandler is { } handler ? handler(libraryId) : default!;
    }

    public Func<string, string>? GetLibraryMetadataPathHandler { get; set; }

    public List<string> GetLibraryMetadataPathCalls { get; } = [];

    public string GetLibraryMetadataPath(string libraryId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibraryMetadataPath));
            GetLibraryMetadataPathCalls.Add(libraryId);
        }

        return GetLibraryMetadataPathHandler is { } handler ? handler(libraryId) : default!;
    }

    public Func<string, string>? GetPlaylistMetadataPathHandler { get; set; }

    public List<string> GetPlaylistMetadataPathCalls { get; } = [];

    public string GetPlaylistMetadataPath(string playlistId)
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistMetadataPath));
            GetPlaylistMetadataPathCalls.Add(playlistId);
        }

        return GetPlaylistMetadataPathHandler is { } handler ? handler(playlistId) : default!;
    }

    public Func<string>? GetLibrariesJsonPathHandler { get; set; }

    public int GetLibrariesJsonPathCallCount { get; private set; }

    public string GetLibrariesJsonPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetLibrariesJsonPath));
            GetLibrariesJsonPathCallCount++;
        }

        return GetLibrariesJsonPathHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetPlaylistsJsonPathHandler { get; set; }

    public int GetPlaylistsJsonPathCallCount { get; private set; }

    public string GetPlaylistsJsonPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetPlaylistsJsonPath));
            GetPlaylistsJsonPathCallCount++;
        }

        return GetPlaylistsJsonPathHandler is { } handler ? handler() : default!;
    }

    public Func<string>? GetThemesJsonPathHandler { get; set; }

    public int GetThemesJsonPathCallCount { get; private set; }

    public string GetThemesJsonPath()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(GetThemesJsonPath));
            GetThemesJsonPathCallCount++;
        }

        return GetThemesJsonPathHandler is { } handler ? handler() : default!;
    }

    public Func<Task>? EnsureDocumentsLayoutAsyncHandler { get; set; }

    public int EnsureDocumentsLayoutAsyncCallCount { get; private set; }

    public Task EnsureDocumentsLayoutAsync()
    {
        lock (_gate)
        {
            Invocations.Add(nameof(EnsureDocumentsLayoutAsync));
            EnsureDocumentsLayoutAsyncCallCount++;
        }

        return EnsureDocumentsLayoutAsyncHandler is { } handler ? handler() : Task.CompletedTask;
    }

    /// <summary>Forgets every recorded call, like <c>Mock.Invocations.Clear()</c>.</summary>
    public void ClearInvocations()
    {
        lock (_gate)
        {
            Invocations.Clear();
            GetAppDataDirectoryCallCount = 0;
            GetDefaultDocumentsDataDirectoryCallCount = 0;
            GetDocumentsDataDirectoryCallCount = 0;
            SetDocumentsDataDirectoryOverrideAsyncCalls.Clear();
            ResolvePresentationPathCalls.Clear();
            ToContentRelativePathCalls.Clear();
            GeneratePresentationPathCalls.Clear();
            GetSongPresentationPathCalls.Clear();
            GetContentRootManifestPathCallCount = 0;
            GetLibrariesRootDirectoryCallCount = 0;
            GetLibraryRootDirectoryCalls.Clear();
            GetLibrariesIndexPathCallCount = 0;
            GetLibraryManifestPathCalls.Clear();
            GetPlaylistsRootDirectoryCallCount = 0;
            GetPlaylistRootDirectoryCalls.Clear();
            GetPlaylistsIndexPathCallCount = 0;
            GetPlaylistManifestPathCalls.Clear();
            GetPresentationsRootDirectoryCallCount = 0;
            GetPresentationRootDirectoryCalls.Clear();
            GetPresentationsIndexPathCallCount = 0;
            GetPresentationManifestPathCalls.Clear();
            GetConfigurationsDirectoryCallCount = 0;
            GetConfigurationsManifestPathCallCount = 0;
            GetSharedConfigPathCalls.Clear();
            GetThemesRootDirectoryCallCount = 0;
            GetThemesIndexPathCallCount = 0;
            GetThemeFilePathCalls.Clear();
            GetMediaRootDirectoryCallCount = 0;
            GetMediaIndexPathCallCount = 0;
            GetManagedMediaFilesDirectoryCallCount = 0;
            GetMediaPlaylistsRootDirectoryCallCount = 0;
            GetMediaPlaylistDirectoryCalls.Clear();
            GetMediaPlaylistManifestPathCalls.Clear();
            GetAuditsDirectoryCallCount = 0;
            GetContentAuditPathCallCount = 0;
            GetMigrationHistoryPathCallCount = 0;
            GetMachineStateDirectoryCallCount = 0;
            GetMachineStatePathCalls.Clear();
            GetMigrationLastRunPathCallCount = 0;
            GetLibrariesDirectoryCallCount = 0;
            GetPlaylistsDirectoryCallCount = 0;
            GetPresentationsDirectoryCallCount = 0;
            GetLibraryDirectoryCalls.Clear();
            GetLibraryMetadataPathCalls.Clear();
            GetPlaylistMetadataPathCalls.Clear();
            GetLibrariesJsonPathCallCount = 0;
            GetPlaylistsJsonPathCallCount = 0;
            GetThemesJsonPathCallCount = 0;
            EnsureDocumentsLayoutAsyncCallCount = 0;
        }
    }
}
