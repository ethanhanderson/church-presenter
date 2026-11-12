namespace ChurchPresenter.Services.Show.Sidebar;

public sealed partial class SidebarCatalogCommands
{
    private const string DefaultPlaylistName = "New Playlist";

    /// <inheritdoc />
    public Task<SidebarCommandResult> CreatePlaylistAsync(string? folderId, string? name, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var folder = ResolveParentFolder(folderId, out var folderFound);
            if (!folderFound)
                return Fail(SidebarCommandError.NotFound);

            var resolved = SidebarNaming.Resolve(name, DefaultPlaylistName, PlaylistNames(isTemplate: false, exclude: null), allowDefault: true)!;
            var now = Now();
            var playlist = new PlaylistDto
            {
                Id = NewId(Catalog.Playlists.Select(p => p.Id)),
                Name = resolved,
                CreatedAt = now,
                UpdatedAt = now,
                Items = new List<PresentationRefDto>(),
                FolderId = folder?.Id,
            };
            Catalog.Playlists.Add(playlist);
            return SidebarCommandResult.Ok(playlist.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> RenamePlaylistAsync(string playlistId, string newName, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            if (playlist == null)
                return Fail(SidebarCommandError.NotFound);

            var resolved = SidebarNaming.Resolve(newName, string.Empty, PlaylistNames(playlist.IsTemplate, playlist), allowDefault: false);
            if (resolved == null)
                return Fail(SidebarCommandError.NameEmpty);

            playlist.Name = resolved;
            playlist.UpdatedAt = Now();
            return SidebarCommandResult.Ok(playlist.Id);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Deletes only the playlist record. Library presentations stay (LIB-CON-003).</remarks>
    public Task<SidebarCommandResult> DeletePlaylistAsync(string playlistId, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            if (playlist == null)
                return Fail(SidebarCommandError.NotFound);

            Catalog.Playlists.Remove(playlist);
            return SidebarCommandResult.Ok(playlist.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> DuplicatePlaylistAsync(string playlistId, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var source = FindPlaylist(playlistId);
            if (source == null)
                return Fail(SidebarCommandError.NotFound);

            var name = SidebarNaming.Copy(source.Name, PlaylistNames(source.IsTemplate, null), "Playlist");
            var copy = CopyPlaylist(source, NewId(Catalog.Playlists.Select(p => p.Id)), name, source.FolderId, source.IsTemplate);
            Catalog.Playlists.Insert(Catalog.Playlists.IndexOf(source) + 1, copy);
            return SidebarCommandResult.Ok(copy.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> MovePlaylistAsync(string playlistId, string? folderId, int index, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            var folder = ResolveParentFolder(folderId, out var folderFound);
            if (playlist == null || !folderFound)
                return Fail(SidebarCommandError.NotFound);

            var tree = SidebarFolderTree.Resolve(Catalog);
            var group = Catalog.Playlists
                .Where(p => !p.IsTemplate && string.Equals(tree.EffectiveFolderOf(p) ?? string.Empty, folder?.Id ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                .ToList();
            playlist.FolderId = folder?.Id;
            SidebarListMove.PlaceInGroup(Catalog.Playlists, playlist, group, index);
            return SidebarCommandResult.Ok(playlist.Id);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A blank template name fails with <see cref="SidebarCommandError.NameEmpty"/>. The source playlist stays unchanged (LIB-014).</remarks>
    public Task<SidebarCommandResult> SavePlaylistAsTemplateAsync(string playlistId, string templateName, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var source = FindPlaylist(playlistId);
            if (source == null)
                return Fail(SidebarCommandError.NotFound);

            var name = SidebarNaming.Resolve(templateName, string.Empty, PlaylistNames(isTemplate: true, exclude: null), allowDefault: false);
            if (name == null)
                return Fail(SidebarCommandError.NameEmpty);

            var template = CopyPlaylist(source, NewId(Catalog.Playlists.Select(p => p.Id)), name, folderId: null, isTemplate: true);
            Catalog.Playlists.Add(template);
            return SidebarCommandResult.Ok(template.Id);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>The template is not changed. A playlist that is not a template fails with <see cref="SidebarCommandError.InvalidTarget"/>.</remarks>
    public Task<SidebarCommandResult> CreatePlaylistFromTemplateAsync(
        string templateId,
        string? folderId,
        string? name,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var template = FindPlaylist(templateId);
            var folder = ResolveParentFolder(folderId, out var folderFound);
            if (template == null || !folderFound)
                return Fail(SidebarCommandError.NotFound);
            if (!template.IsTemplate)
                return Fail(SidebarCommandError.InvalidTarget);

            var resolved = SidebarNaming.Resolve(name, DefaultPlaylistName, PlaylistNames(isTemplate: false, exclude: null), allowDefault: true)!;
            var playlist = CopyPlaylist(template, NewId(Catalog.Playlists.Select(p => p.Id)), resolved, folder?.Id, isTemplate: false);
            Catalog.Playlists.Add(playlist);
            return SidebarCommandResult.Ok(playlist.Id);
        }, cancellationToken);

    /// <summary>Names that count as taken: weekly playlists and templates are separate name spaces (LIB-053).</summary>
    private IEnumerable<string> PlaylistNames(bool isTemplate, PlaylistDto? exclude) =>
        Catalog.Playlists
            .Where(p => p.IsTemplate == isTemplate && !ReferenceEquals(p, exclude))
            .Select(static p => p.Name);

    /// <summary>Copies a playlist with new item ids, the same refs, and the same overrides (LIB-038, LIB-013).</summary>
    private static PlaylistDto CopyPlaylist(PlaylistDto source, string newId, string name, string? folderId, bool isTemplate)
    {
        var now = Now();
        return new PlaylistDto
        {
            Id = newId,
            Name = name,
            Description = source.Description,
            CreatedAt = now,
            UpdatedAt = now,
            Items = source.Items.Select(static item => item.Clone(newItemId: true)).ToList(),
            IsTemplate = isTemplate,
            FolderId = folderId,
        };
    }
}
