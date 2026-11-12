namespace ChurchPresenter.Services.Show.Sidebar;

public sealed partial class SidebarCatalogCommands
{
    private const string DefaultLibraryName = "New Library";

    /// <inheritdoc />
    public Task<SidebarCommandResult> CreateLibraryAsync(string? name, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var resolved = SidebarNaming.Resolve(name, DefaultLibraryName, Catalog.Libraries.Select(l => l.Name), allowDefault: true)!;
            var now = Now();
            var library = new LibraryDto
            {
                Id = NewId(Catalog.Libraries.Select(l => l.Id)),
                Name = resolved,
                CreatedAt = now,
                UpdatedAt = now,
                Presentations = new List<PresentationRefDto>(),
            };
            Catalog.Libraries.Add(library);
            return SidebarCommandResult.Ok(library.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> RenameLibraryAsync(string libraryId, string newName, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var library = FindLibrary(libraryId);
            if (library == null)
                return Fail(SidebarCommandError.NotFound);

            var others = Catalog.Libraries.Where(l => !ReferenceEquals(l, library)).Select(l => l.Name);
            var resolved = SidebarNaming.Resolve(newName, string.Empty, others, allowDefault: false);
            if (resolved == null)
                return Fail(SidebarCommandError.NameEmpty);

            library.Name = resolved;
            library.UpdatedAt = Now();
            return SidebarCommandResult.Ok(library.Id);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// Follows LIB-005 and LIB-019: the owned presentations are deleted through
    /// <see cref="IPresentationItemActionService.DeletePresentationAsync"/> (graph-safe), then the library record goes.
    /// The host must confirm with the operator first. The interface summary says presentations stay; that text is stale.
    /// </remarks>
    public Task<SidebarCommandResult> DeleteLibraryAsync(string libraryId, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            var library = FindLibrary(libraryId);
            if (library == null)
                return Fail(SidebarCommandError.NotFound);

            var id = library.Id;
            var ownedPaths = library.Presentations
                .Select(static p => p.Path)
                .Where(static p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var path in ownedPaths)
                await _presentationActions.DeletePresentationAsync(path, cancellationToken).ConfigureAwait(false);

            // The presentation delete reloads the catalog, so read the library list again.
            Catalog.Libraries.RemoveAll(l => SameId(l.Id, id));
            return SidebarCommandResult.Ok(id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> ReorderLibraryAsync(string libraryId, int newIndex, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var library = FindLibrary(libraryId);
            if (library == null)
                return Fail(SidebarCommandError.NotFound);

            SidebarListMove.PlaceInGroup(Catalog.Libraries, library, Catalog.Libraries.ToList(), newIndex);
            return SidebarCommandResult.Ok(library.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> ReorderLibraryPresentationAsync(
        string libraryId,
        string presentationPath,
        int newIndex,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var library = FindLibrary(libraryId);
            var item = library?.Presentations.FirstOrDefault(p => SamePath(p.Path, presentationPath));
            if (library == null || item == null)
                return Fail(SidebarCommandError.NotFound);

            SidebarListMove.PlaceInGroup(library.Presentations, item, library.Presentations.ToList(), newIndex);
            library.UpdatedAt = Now();
            return SidebarCommandResult.Ok(item.Path);
        }, cancellationToken);
}
