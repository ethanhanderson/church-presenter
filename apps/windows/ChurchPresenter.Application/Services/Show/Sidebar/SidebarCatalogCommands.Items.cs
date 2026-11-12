using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.Services.Show.Sidebar;

public sealed partial class SidebarCatalogCommands
{
    /// <inheritdoc />
    public Task<SidebarCommandResult> AddHeaderAsync(string playlistId, string label, int? insertIndex, CancellationToken cancellationToken) =>
        AddRowAsync(playlistId, insertIndex, PlaylistItemKind.Header, label, "Header", static (row, _) => row, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> AddPlaceholderAsync(string playlistId, string label, int? insertIndex, CancellationToken cancellationToken) =>
        AddRowAsync(playlistId, insertIndex, PlaylistItemKind.Placeholder, label, "Placeholder", static (row, _) => row, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> AddCueAsync(string playlistId, string label, int? insertIndex, CancellationToken cancellationToken) =>
        AddRowAsync(playlistId, insertIndex, PlaylistItemKind.Cue, label, "Cue", static (row, _) =>
        {
            row.Actions = new List<SlideActionDefinition>();
            return row;
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> AddVideoStreamAsync(string playlistId, string label, string url, int? insertIndex, CancellationToken cancellationToken) =>
        AddStreamAsync(playlistId, PlaylistItemKind.VideoStream, label, url, "Video Stream", insertIndex, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> AddAudioStreamAsync(string playlistId, string label, string url, int? insertIndex, CancellationToken cancellationToken) =>
        AddStreamAsync(playlistId, PlaylistItemKind.AudioStream, label, url, "Audio Stream", insertIndex, cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// The row stores the Media Bin item's stored path, or the file path as given when the file is not in the bin,
    /// and the known length in <c>DurationMs</c>. Activation resolves the path again, so a moved file shows as missing.
    /// </remarks>
    public Task<SidebarCommandResult> AddMediaAsync(
        string playlistId,
        string mediaCueIdOrPath,
        string? label,
        int? insertIndex,
        CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            var playlist = FindPlaylist(playlistId);
            if (playlist == null)
                return Fail(SidebarCommandError.NotFound);
            if (string.IsNullOrWhiteSpace(mediaCueIdOrPath))
                return Fail(SidebarCommandError.InvalidTarget);

            var media = await ResolveMediaAsync(mediaCueIdOrPath.Trim(), cancellationToken).ConfigureAwait(false);
            if (media == null)
                return Fail(SidebarCommandError.NotFound);

            var row = CreateRow(playlist, PlaylistItemKind.MediaReference, label ?? media.Name, "Media");
            row.Path = media.Path;
            row.DurationMs = media.DurationMs;
            InsertRow(playlist, row, insertIndex);
            return SidebarCommandResult.Ok(row.ItemId!);
        }, cancellationToken);

    private Task<SidebarCommandResult> AddStreamAsync(
        string playlistId,
        PlaylistItemKind kind,
        string label,
        string url,
        string defaultLabel,
        int? insertIndex,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            if (playlist == null)
                return Fail(SidebarCommandError.NotFound);
            if (!StreamUrlRules.TryValidate(url, out var normalized))
                return Fail(SidebarCommandError.InvalidUrl);

            var row = CreateRow(playlist, kind, label, defaultLabel);
            row.Url = normalized;
            InsertRow(playlist, row, insertIndex);
            return SidebarCommandResult.Ok(row.ItemId!);
        }, cancellationToken);

    private Task<SidebarCommandResult> AddRowAsync(
        string playlistId,
        int? insertIndex,
        PlaylistItemKind kind,
        string? label,
        string defaultLabel,
        Func<PresentationRefDto, PlaylistDto, PresentationRefDto> customize,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            if (playlist == null)
                return Fail(SidebarCommandError.NotFound);

            var row = customize(CreateRow(playlist, kind, label, defaultLabel), playlist);
            InsertRow(playlist, row, insertIndex);
            return SidebarCommandResult.Ok(row.ItemId!);
        }, cancellationToken);

    /// <summary>Builds a catalog-only row with a new item id that is unique in the playlist (I6).</summary>
    private static PresentationRefDto CreateRow(PlaylistDto playlist, PlaylistItemKind kind, string? label, string defaultLabel)
    {
        var text = string.IsNullOrWhiteSpace(label) ? defaultLabel : label.Trim();
        return new PresentationRefDto
        {
            ItemId = NewItemId(playlist),
            Kind = PlaylistItemKindLiterals.ToLiteral(kind),
            Label = text,
            Title = text,
            UpdatedAt = Now(),
        };
    }

    private static string NewItemId(PlaylistDto playlist)
    {
        var used = new HashSet<string>(playlist.Items.Select(static i => i.ItemId ?? string.Empty), StringComparer.OrdinalIgnoreCase);
        var id = Guid.NewGuid().ToString("N");
        while (used.Contains(id))
            id = Guid.NewGuid().ToString("N");

        return id;
    }

    /// <summary>Inserts at the index, or appends when null. An out-of-range index is clamped (LIB-063).</summary>
    private static void InsertRow(PlaylistDto playlist, PresentationRefDto row, int? insertIndex)
    {
        var index = insertIndex is { } requested ? Math.Clamp(requested, 0, playlist.Items.Count) : playlist.Items.Count;
        playlist.Items.Insert(index, row);
        playlist.UpdatedAt = Now();
    }

    private sealed record ResolvedMedia(string Path, string Name, long? DurationMs);

    private async Task<ResolvedMedia?> ResolveMediaAsync(string idOrPath, CancellationToken cancellationToken)
    {
        var items = await _mediaLibrary.GetRootItemsAsync(cancellationToken).ConfigureAwait(false);
        var match = items.FirstOrDefault(i => SameId(i.Id, idOrPath) || SamePath(i.Path, idOrPath));
        if (match != null)
        {
            var name = string.IsNullOrWhiteSpace(match.Name) ? System.IO.Path.GetFileNameWithoutExtension(match.Path) : match.Name;
            return new ResolvedMedia(match.Path, name, match.Duration is > 0 ? (long)Math.Round(match.Duration.Value * 1000) : null);
        }

        return File.Exists(idOrPath)
            ? new ResolvedMedia(idOrPath, System.IO.Path.GetFileNameWithoutExtension(idOrPath), null)
            : null;
    }
}
