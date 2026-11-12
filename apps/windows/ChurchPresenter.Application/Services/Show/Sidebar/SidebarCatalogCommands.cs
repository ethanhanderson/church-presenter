using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <inheritdoc />
/// <remarks>
/// Every command validates first and mutates second. A failed command returns <see cref="SidebarCommandResult.Fail"/>
/// and leaves the catalog and the disk as they were. Commands run one at a time behind a single gate so two saves
/// cannot interleave. A success with no affected ids means "nothing changed" and skips the save.
/// </remarks>
public sealed partial class SidebarCatalogCommands : ISidebarCatalogCommands
{
    /// <summary>
    /// Source name on <see cref="ContentChangeEvent.Source"/> for every change this service publishes.
    /// The host filters this source, because it refreshes the sidebar from the command result itself.
    /// </summary>
    public const string ChangeSource = nameof(SidebarCatalogCommands);

    private readonly ICatalogService _catalog;
    private readonly IContentChangeBus _contentChanges;
    private readonly IPresentationItemActionService _presentationActions;
    private readonly IMediaLibraryService _mediaLibrary;
    private readonly ILogger<SidebarCatalogCommands>? _logger;
    private readonly IContentDirectoryService? _content;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SidebarCatalogCommands(
        ICatalogService catalog,
        IContentChangeBus contentChanges,
        IPresentationItemActionService presentationActions,
        IMediaLibraryService mediaLibrary,
        ILogger<SidebarCatalogCommands>? logger = null,
        IContentDirectoryService? content = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _contentChanges = contentChanges ?? throw new ArgumentNullException(nameof(contentChanges));
        _presentationActions = presentationActions ?? throw new ArgumentNullException(nameof(presentationActions));
        _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
        _logger = logger;
        _content = content;
    }

    private CatalogDto Catalog => _catalog.Catalog;

    /// <summary>Runs a synchronous validate-then-mutate step behind the gate, then saves and publishes on success.</summary>
    private Task<SidebarCommandResult> RunAsync(Func<SidebarCommandResult> step, CancellationToken cancellationToken) =>
        RunAsync(() => Task.FromResult(step()), cancellationToken);

    private async Task<SidebarCommandResult> RunAsync(Func<Task<SidebarCommandResult>> step, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await step().ConfigureAwait(false);
            if (result.Success && result.AffectedIds.Count > 0)
                await CommitAsync(result).ConfigureAwait(false);

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task CommitAsync(SidebarCommandResult result)
    {
        try
        {
            await _catalog.SaveAsync().ConfigureAwait(false);
        }
        catch
        {
            await ResyncAfterFailedSaveAsync().ConfigureAwait(false);
            throw;
        }

        _contentChanges.Publish(new ContentChangeEvent
        {
            Kind = ContentChangeKind.CatalogRefreshed,
            SubjectId = result.AffectedIds[0],
            Source = ChangeSource,
        });
    }

    /// <summary>The save failed, so the in-memory catalog may be ahead of the disk. Reload it from the disk.</summary>
    private async Task ResyncAfterFailedSaveAsync()
    {
        try
        {
            await _catalog.LoadAsync(ContentMaintenanceTrigger.ExternalSync).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not reload the catalog after a failed sidebar save.");
        }
    }

    // Lookups. Ids compare ignoring case, like the rest of the catalog code.

    private LibraryDto? FindLibrary(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : Catalog.Libraries.FirstOrDefault(l => SameId(l.Id, id));

    private PlaylistDto? FindPlaylist(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : Catalog.Playlists.FirstOrDefault(p => SameId(p.Id, id));

    private PlaylistFolderDto? FindFolder(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : Catalog.Folders.FirstOrDefault(f => SameId(f.Id, id));

    private static PresentationRefDto? FindItem(PlaylistDto playlist, string? itemId) =>
        string.IsNullOrWhiteSpace(itemId) ? null : playlist.Items.FirstOrDefault(i => SameId(i.ItemId, itemId));

    private static bool SameId(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string? left, string? right) =>
        string.Equals(
            (left ?? string.Empty).Trim().Replace('\\', '/'),
            (right ?? string.Empty).Trim().Replace('\\', '/'),
            StringComparison.OrdinalIgnoreCase);

    private static string Now() => DateTime.UtcNow.ToString("O");

    private static string NewId(IEnumerable<string?> existing)
    {
        var used = new HashSet<string>(existing.Where(static e => e != null)!, StringComparer.OrdinalIgnoreCase);
        var next = Guid.NewGuid().ToString();
        while (used.Contains(next))
            next = Guid.NewGuid().ToString();

        return next;
    }

    private static SidebarCommandResult Fail(SidebarCommandError error) => SidebarCommandResult.Fail(error);
}
