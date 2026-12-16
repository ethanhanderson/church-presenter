using ChurchPresenter.Core.Cpres;
using ChurchPresenter.Models.Content;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Content;

/// <inheritdoc />
public sealed class ContentRootWatcher : IContentRootWatcher
{
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(400);
    private readonly IContentDirectoryService _paths;
    private readonly IContentChangeBus _contentChanges;
    private readonly IContentWriteSuppressor _writeSuppressor;
    private readonly IContentStore _contentStore;
    private readonly ILogger<ContentRootWatcher> _logger;
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _pending = new(StringComparer.OrdinalIgnoreCase);

    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;
    private string? _watchedRoot;
    private bool _disposed;

    public ContentRootWatcher(
        IContentDirectoryService paths,
        IContentChangeBus contentChanges,
        IContentWriteSuppressor writeSuppressor,
        IContentStore contentStore,
        ILogger<ContentRootWatcher> logger)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _contentChanges = contentChanges ?? throw new ArgumentNullException(nameof(contentChanges));
        _writeSuppressor = writeSuppressor ?? throw new ArgumentNullException(nameof(writeSuppressor));
        _contentStore = contentStore ?? throw new ArgumentNullException(nameof(contentStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            var root = _paths.GetDocumentsDataDirectory();
            if (string.Equals(_watchedRoot, root, StringComparison.OrdinalIgnoreCase) && _watcher != null)
                return;

            StopInternal();
            _watchedRoot = root;
            if (!Directory.Exists(root))
                return;

            _watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
            };

            _watcher.Created += OnChanged;
            _watcher.Changed += OnChanged;
            _watcher.Deleted += OnChanged;
            _watcher.Renamed += OnRenamed;
            _watcher.Error += (_, args) => _logger.LogWarning(args.GetException(), "Content root watcher error.");
            _watcher.EnableRaisingEvents = true;
            _debounceTimer = new Timer(ProcessPending, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _logger.LogInformation("Watching content root at {ContentRoot}.", root);
        }
    }

    /// <inheritdoc />
    public void Stop()
    {
        lock (_gate)
            StopInternal();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            StopInternal();
        }
    }

    private void StopInternal()
    {
        if (_watcher != null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }

        _debounceTimer?.Dispose();
        _debounceTimer = null;
        _pending.Clear();
        _watchedRoot = null;
    }

    private void OnChanged(object sender, FileSystemEventArgs args) =>
        QueuePath(args.FullPath);

    private void OnRenamed(object sender, RenamedEventArgs args)
    {
        QueuePath(args.OldFullPath);
        QueuePath(args.FullPath);
    }

    private void QueuePath(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || CpresStoragePaths.IsTransientPath(fullPath))
            return;

        if (_writeSuppressor.IsSuppressed(fullPath))
            return;

        lock (_gate)
        {
            if (_debounceTimer == null)
                return;

            _pending[fullPath] = DateTimeOffset.UtcNow;
            _debounceTimer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void ProcessPending(object? state)
    {
        List<string> paths;
        lock (_gate)
        {
            paths = _pending.Keys.ToList();
            _pending.Clear();
        }

        foreach (var path in paths)
            PublishChangeForPath(path);
    }

    private void PublishChangeForPath(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || _writeSuppressor.IsSuppressed(fullPath))
            return;

        var root = _paths.GetDocumentsDataDirectory();
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return;

        var relative = _paths.ToContentRelativePath(fullPath);
        var change = ClassifyChange(fullPath, relative);
        if (change == null)
            return;

        var stampPath = change.Kind is ContentChangeKind.PresentationUpdated or ContentChangeKind.PresentationDeleted
            ? ResolvePresentationStoragePath(fullPath, _paths.ToContentRelativePath(fullPath)) ?? fullPath
            : fullPath;
        var stampResult = _contentStore.GetStamp(stampPath);
        var stamped = change with
        {
            Stamp = stampResult.Succeeded ? stampResult.Value : null,
        };

        _logger.LogDebug(
            "External content change detected: {Kind} {SubjectId}.",
            stamped.Kind,
            stamped.SubjectId);
        _contentChanges.Publish(stamped);
    }

    private ContentChangeEvent? ClassifyChange(string fullPath, string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        if (normalized.Equals("ChurchPresenter.Content.json", StringComparison.OrdinalIgnoreCase))
        {
            return CreateEvent(ContentChangeKind.ContentRootChanged, normalized, fullPath);
        }

        if (normalized.StartsWith("Libraries/", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("Playlists/", StringComparison.OrdinalIgnoreCase))
        {
            return CreateEvent(ContentChangeKind.CatalogRefreshed, _paths.GetDocumentsDataDirectory(), fullPath);
        }

        if (normalized.StartsWith("Themes/", StringComparison.OrdinalIgnoreCase))
        {
            var themeId = Path.GetFileNameWithoutExtension(fullPath);
            return CreateEvent(ContentChangeKind.ThemeChanged, themeId, fullPath);
        }

        if (normalized.Equals("Media/Index.json", StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith("Media/Playlists/", StringComparison.OrdinalIgnoreCase))
        {
            return CreateEvent(ContentChangeKind.MediaAssetUpdated, normalized, fullPath);
        }

        if (normalized.StartsWith("Configurations/", StringComparison.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileName(fullPath);
            if (string.Equals(fileName, "Output.json", StringComparison.OrdinalIgnoreCase))
                return CreateEvent(ContentChangeKind.LookOrScreenConfigChanged, "output", fullPath);

            if (string.Equals(fileName, "Show.json", StringComparison.OrdinalIgnoreCase))
                return CreateEvent(ContentChangeKind.SupportRecordChanged, "show", fullPath);

            return CreateEvent(ContentChangeKind.SharedConfigChanged, normalized, fullPath);
        }

        if (!normalized.StartsWith("Presentations/", StringComparison.OrdinalIgnoreCase))
            return null;

        var presentationPath = ResolvePresentationStoragePath(fullPath, normalized);
        if (presentationPath == null)
            return null;

        var kind = PresentationStorageUtilities.Exists(presentationPath)
            ? ContentChangeKind.PresentationUpdated
            : ContentChangeKind.PresentationDeleted;

        return CreateEvent(kind, _paths.ToContentRelativePath(presentationPath), presentationPath);
    }

    private static ContentChangeEvent CreateEvent(ContentChangeKind kind, string subjectId, string stampPath) =>
        new()
        {
            Kind = kind,
            SubjectId = subjectId,
            Source = nameof(ContentRootWatcher),
            Stamp = null,
            OccurredAt = DateTimeOffset.UtcNow,
        };

    private string? ResolvePresentationStoragePath(string fullPath, string relativePath)
    {
        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
            return null;

        if (CpresStoragePaths.IsArchivePath(fullPath) && File.Exists(fullPath))
            return fullPath;

        var presentationsRoot = _paths.GetPresentationsRootDirectory();
        var current = presentationsRoot;
        for (var index = 1; index < segments.Length; index++)
        {
            current = Path.Combine(current, segments[index]);
            if (CpresStoragePaths.IsFolderDocument(current))
                return current;

            if (CpresStoragePaths.IsArchivePath(current) && File.Exists(current))
                return current;
        }

        var parent = Path.GetDirectoryName(fullPath);
        while (!string.IsNullOrWhiteSpace(parent) && parent.StartsWith(presentationsRoot, StringComparison.OrdinalIgnoreCase))
        {
            if (CpresStoragePaths.IsFolderDocument(parent))
                return parent;

            if (CpresStoragePaths.IsArchivePath(parent) && File.Exists(parent))
                return parent;

            parent = Path.GetDirectoryName(parent);
        }

        return FirstMissingPath(presentationsRoot, segments);
    }

    // A folder removed outside the app has no manifest left to find, so report the first path segment that no longer exists:
    // without it a deleted presentation raised no event, and the Show page kept it open. Hidden names (the save swap's
    // ".{name}.{guid}.saving" folder) are not presentations.
    private static string? FirstMissingPath(string presentationsRoot, string[] segments)
    {
        var current = presentationsRoot;
        for (var index = 1; index < segments.Length; index++)
        {
            if (segments[index].StartsWith('.'))
                return null;

            current = Path.Combine(current, segments[index]);
            if (!Directory.Exists(current) && !File.Exists(current))
                return current;
        }

        return null;
    }
}
