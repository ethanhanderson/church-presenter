
namespace ChurchPresenter.App.Tests.TestSupport;

/// <summary>
/// Builds a fake <see cref="IContentDirectoryService"/> whose path layout matches
/// <see cref="ContentDirectoryService"/> (TitleCase registries + legacy lowercase migration folders)
/// under a temporary root. Keeps tests aligned with production path resolution.
/// </summary>
internal static class TestContentPaths
{
    public static FakeContentDirectoryService Create(string root, string? appDataRoot = null)
    {
        Directory.CreateDirectory(root);
        appDataRoot ??= Path.Combine(root, ".appdata");
        Directory.CreateDirectory(appDataRoot);

        var librariesRoot = Path.Combine(root, "Libraries");
        var playlistsRoot = Path.Combine(root, "Playlists");
        var presentationsRoot = Path.Combine(root, "Presentations");
        var configurationsDir = Path.Combine(root, "Configurations");
        var themesRoot = Path.Combine(root, "Themes");
        var mediaRoot = Path.Combine(root, "Media");
        var auditsDir = Path.Combine(root, "Audits");
        var machineStateDir = Path.Combine(appDataRoot, "MachineState");

        var legacyLibrariesRoot = Path.Combine(root, "libraries");
        var legacyPlaylistsRoot = Path.Combine(root, "playlists");
        var legacyThemesDir = Path.Combine(root, "themes");

        var mock = new FakeContentDirectoryService();
        mock.GetDefaultDocumentsDataDirectoryHandler = () => root;
        mock.GetDocumentsDataDirectoryHandler = () => root;
        mock.GetAppDataDirectoryHandler = () => appDataRoot;
        mock.GetMachineStateDirectoryHandler = () => machineStateDir;
        mock.GetMachineStatePathHandler = name => Path.Combine(machineStateDir, $"{name}.json");
        mock.GetMigrationLastRunPathHandler = () => Path.Combine(appDataRoot, "Migration", "LastRun.json");
        mock.GetConfigurationsDirectoryHandler = () => configurationsDir;
        mock.GetSharedConfigPathHandler = name => Path.Combine(configurationsDir, $"{name}.json");
        mock.GetConfigurationsManifestPathHandler = () => Path.Combine(configurationsDir, "Manifest.json");
        mock.GetContentRootManifestPathHandler = () => Path.Combine(root, "ChurchPresenter.Content.json");
        mock.GetAuditsDirectoryHandler = () => auditsDir;
        mock.GetContentAuditPathHandler = () => Path.Combine(auditsDir, "ContentAudit.json");
        mock.GetMigrationHistoryPathHandler = () => Path.Combine(auditsDir, "MigrationHistory.json");
        mock.SetDocumentsDataDirectoryOverrideAsyncHandler = (_, _) => Task.CompletedTask;

        // TitleCase registry layout (canonical)
        mock.GetLibrariesRootDirectoryHandler = () => librariesRoot;
        mock.GetLibraryRootDirectoryHandler = id => Path.Combine(librariesRoot, id);
        mock.GetLibrariesIndexPathHandler = () => Path.Combine(librariesRoot, "Index.json");
        mock.GetLibraryManifestPathHandler = id => Path.Combine(librariesRoot, id, "Library.json");

        mock.GetPlaylistsRootDirectoryHandler = () => playlistsRoot;
        mock.GetPlaylistRootDirectoryHandler = id => Path.Combine(playlistsRoot, id);
        mock.GetPlaylistsIndexPathHandler = () => Path.Combine(playlistsRoot, "Index.json");
        mock.GetPlaylistManifestPathHandler = id => Path.Combine(playlistsRoot, id, "Playlist.json");

        mock.GetPresentationsRootDirectoryHandler = () => presentationsRoot;
        mock.GetPresentationRootDirectoryHandler = id => Path.Combine(presentationsRoot, id);
        mock.GetPresentationsIndexPathHandler = () => Path.Combine(presentationsRoot, "Index.json");
        mock.GetPresentationManifestPathHandler = id => Path.Combine(presentationsRoot, id, "manifest.json");

        mock.GetThemesRootDirectoryHandler = () => themesRoot;
        mock.GetThemesIndexPathHandler = () => Path.Combine(themesRoot, "Index.json");
        mock.GetThemeFilePathHandler = id => Path.Combine(themesRoot, $"{id}.json");

        mock.GetMediaRootDirectoryHandler = () => mediaRoot;
        mock.GetManagedMediaFilesDirectoryHandler = () => Path.Combine(mediaRoot, "Files");
        mock.GetMediaIndexPathHandler = () => Path.Combine(mediaRoot, "Index.json");
        mock.GetMediaPlaylistsRootDirectoryHandler = () => Path.Combine(mediaRoot, "Playlists");
        mock.GetMediaPlaylistDirectoryHandler = id => Path.Combine(mediaRoot, "Playlists", id);
        mock.GetMediaPlaylistManifestPathHandler = id => Path.Combine(mediaRoot, "Playlists", id, "Playlist.json");

        // Legacy lowercase paths (migration reads)
        mock.GetLibrariesDirectoryHandler = () => legacyLibrariesRoot;
        mock.GetPlaylistsDirectoryHandler = () => legacyPlaylistsRoot;
        // Match production discovery: bundles live under Presentations/. Tests used to write only to
        // legacy "presentations/"; unify so discovery (GetPresentationsRootDirectory) sees them.
        mock.GetPresentationsDirectoryHandler = () => presentationsRoot;
        mock.GetLibraryDirectoryHandler = id => Path.Combine(legacyLibrariesRoot, id);
        mock.GetLibraryMetadataPathHandler = id => Path.Combine(legacyLibrariesRoot, id, "library.json");
        mock.GetPlaylistMetadataPathHandler = id => Path.Combine(legacyPlaylistsRoot, $"{id}.json");
        mock.GetLibrariesJsonPathHandler = () => Path.Combine(legacyLibrariesRoot, "libraries.json");
        mock.GetPlaylistsJsonPathHandler = () => Path.Combine(legacyPlaylistsRoot, "playlists.json");
        mock.GetThemesJsonPathHandler = () => Path.Combine(legacyThemesDir, "themes.json");

        mock.GetSongPresentationPathHandler = title => Path.Combine(presentationsRoot, "songs", ContentNaming.SanitizeFileName(title));
        mock.GeneratePresentationPathHandler = title => Path.Combine(presentationsRoot, ContentNaming.SanitizeFileName(title));
        mock.ResolvePresentationPathHandler = path => Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(root, path));
        mock.ToContentRelativePathHandler = path =>
        {
            var full = Path.GetFullPath(path);
            var relative = Path.GetRelativePath(root, full);
            return relative.StartsWith("..", StringComparison.Ordinal)
                ? full
                : relative.Replace('\\', '/');
        };

        mock.EnsureDocumentsLayoutAsyncHandler = () =>
        {
            foreach (var sub in new[]
                     {
                         librariesRoot, playlistsRoot, presentationsRoot,
                         Path.Combine(presentationsRoot, "songs"),
                         configurationsDir, themesRoot, mediaRoot,
                         Path.Combine(mediaRoot, "Files"),
                         Path.Combine(mediaRoot, "Playlists"),
                         auditsDir,
                     })
            {
                Directory.CreateDirectory(sub);
            }

            foreach (var sub in new[]
                     {
                         legacyLibrariesRoot, legacyPlaylistsRoot,
                         Path.Combine(root, "presentations"),
                         Path.Combine(root, "presentations", "songs"),
                         Path.Combine(root, "media-library"),
                         legacyThemesDir,
                     })
            {
                Directory.CreateDirectory(sub);
            }

            return Task.CompletedTask;
        };

        return mock;
    }
}
