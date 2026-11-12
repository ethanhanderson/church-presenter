using System.Text.RegularExpressions;

using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.Services.Show.Sidebar;

public sealed partial class SidebarCatalogCommands
{
    private static readonly Regex ColorPattern = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    /// <inheritdoc />
    public Task<SidebarCommandResult> RenameItemAsync(string playlistId, string itemId, string newLabel, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            var item = playlist == null ? null : FindItem(playlist, itemId);
            if (playlist == null || item == null)
                return Fail(SidebarCommandError.NotFound);
            if (item.ItemKind == PlaylistItemKind.PresentationReference)
                return Fail(SidebarCommandError.InvalidTarget);

            var label = newLabel?.Trim();
            if (string.IsNullOrEmpty(label))
                return Fail(SidebarCommandError.NameEmpty);

            item.Label = label;
            item.Title = label;
            Touch(playlist);
            return SidebarCommandResult.Ok(item.ItemId!);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> SetItemsHiddenAsync(
        string playlistId,
        IReadOnlyList<string> itemIds,
        bool hidden,
        CancellationToken cancellationToken) =>
        RunWithItemsAsync(playlistId, itemIds, (playlist, rows) =>
        {
            foreach (var row in rows)
                row.Hidden = hidden;

            Touch(playlist);
            return SidebarCommandResult.Ok(rows.Select(static r => r.ItemId!).ToArray());
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>An invalid color text fails with <see cref="SidebarCommandError.InvalidColor"/>.</remarks>
    public Task<SidebarCommandResult> SetHeaderColorAsync(string playlistId, string itemId, string? colorHex, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            var item = playlist == null ? null : FindItem(playlist, itemId);
            if (playlist == null || item == null)
                return Fail(SidebarCommandError.NotFound);
            if (item.ItemKind != PlaylistItemKind.Header)
                return Fail(SidebarCommandError.InvalidTarget);
            if (colorHex != null && !ColorPattern.IsMatch(colorHex))
                return Fail(SidebarCommandError.InvalidColor);

            item.Color = colorHex?.ToUpperInvariant();
            Touch(playlist);
            return SidebarCommandResult.Ok(item.ItemId!);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> RemoveItemsAsync(string playlistId, IReadOnlyList<string> itemIds, CancellationToken cancellationToken) =>
        RunWithItemsAsync(playlistId, itemIds, (playlist, rows) =>
        {
            var doomed = new HashSet<PresentationRefDto>(rows, ReferenceEqualityComparer.Instance);
            playlist.Items.RemoveAll(doomed.Contains);
            Touch(playlist);
            return SidebarCommandResult.Ok(rows.Select(static r => r.ItemId!).ToArray());
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// <paramref name="insertIndex"/> is an insertion position in the ORIGINAL list. The moved rows keep their current
    /// relative order. A move to a position inside or right after the moved block leaves the order unchanged.
    /// </remarks>
    public Task<SidebarCommandResult> MoveItemsAsync(
        string playlistId,
        IReadOnlyList<string> itemIds,
        int insertIndex,
        CancellationToken cancellationToken) =>
        RunWithItemsAsync(playlistId, itemIds, (playlist, rows) =>
        {
            SidebarListMove.MoveMany(playlist.Items, rows, insertIndex);
            Touch(playlist);
            return SidebarCommandResult.Ok(rows.Select(static r => r.ItemId!).ToArray());
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> DuplicateItemsAsync(string playlistId, IReadOnlyList<string> itemIds, CancellationToken cancellationToken) =>
        RunWithItemsAsync(playlistId, itemIds, (playlist, rows) =>
        {
            var lastIndex = rows.Max(r => playlist.Items.IndexOf(r));
            var copies = rows.Select(static r => r.Clone(newItemId: true)).ToList();
            playlist.Items.InsertRange(lastIndex + 1, copies);
            Touch(playlist);
            return SidebarCommandResult.Ok(copies.Select(static c => c.ItemId!).ToArray());
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> AddItemActionAsync(
        string playlistId,
        string itemId,
        SlideActionDefinition action,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            var item = playlist == null ? null : FindItem(playlist, itemId);
            if (playlist == null || item == null)
                return Fail(SidebarCommandError.NotFound);
            if (!HoldsActions(item) || action == null)
                return Fail(SidebarCommandError.InvalidTarget);

            var actions = item.Actions ??= new List<SlideActionDefinition>();
            var stored = CopyAction(action);
            if (string.IsNullOrWhiteSpace(stored.Id) || actions.Any(a => SameId(a.Id, stored.Id)))
                stored.Id = Guid.NewGuid().ToString("N");

            actions.Add(stored);
            Touch(playlist);
            return SidebarCommandResult.Ok(item.ItemId!);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> RemoveItemActionAsync(
        string playlistId,
        string itemId,
        string actionId,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            var item = playlist == null ? null : FindItem(playlist, itemId);
            if (playlist == null || item == null)
                return Fail(SidebarCommandError.NotFound);
            if (!HoldsActions(item))
                return Fail(SidebarCommandError.InvalidTarget);
            if (item.Actions == null || item.Actions.RemoveAll(a => SameId(a.Id, actionId)) == 0)
                return Fail(SidebarCommandError.NotFound);

            Touch(playlist);
            return SidebarCommandResult.Ok(item.ItemId!);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> SetStreamUrlAsync(string playlistId, string itemId, string url, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            var item = playlist == null ? null : FindItem(playlist, itemId);
            if (playlist == null || item == null)
                return Fail(SidebarCommandError.NotFound);
            if (item.ItemKind is not (PlaylistItemKind.VideoStream or PlaylistItemKind.AudioStream))
                return Fail(SidebarCommandError.InvalidTarget);
            if (!StreamUrlRules.TryValidate(url, out var normalized))
                return Fail(SidebarCommandError.InvalidUrl);

            item.Url = normalized;
            Touch(playlist);
            return SidebarCommandResult.Ok(item.ItemId!);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>The new row copies the library reference (title, arrangement) and gets a new item id (LIB-047).</remarks>
    public Task<SidebarCommandResult> LinkPlaceholderAsync(
        string playlistId,
        string itemId,
        string presentationPath,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            var item = playlist == null ? null : FindItem(playlist, itemId);
            if (playlist == null || item == null)
                return Fail(SidebarCommandError.NotFound);
            if (item.ItemKind != PlaylistItemKind.Placeholder)
                return Fail(SidebarCommandError.InvalidTarget);

            var source = Catalog.Libraries
                .SelectMany(static l => l.Presentations)
                .FirstOrDefault(p => SamePath(p.Path, presentationPath));
            if (source == null)
                return Fail(SidebarCommandError.NotFound);

            var occurrence = source.Clone(newItemId: true);
            occurrence.ItemId = NewItemId(playlist);
            occurrence.Kind = PlaylistCatalogItemKinds.Presentation;
            occurrence.Hidden = false;
            playlist.Items[playlist.Items.IndexOf(item)] = occurrence;
            Touch(playlist);
            return SidebarCommandResult.Ok(occurrence.ItemId);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A media row keeps its label and gets the new file or Media Bin path. A presentation row gets the new presentation folder or package.</remarks>
    public Task<SidebarCommandResult> RelinkItemAsync(string playlistId, string itemId, string newSourcePath, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            var playlist = FindPlaylist(playlistId);
            var item = playlist == null ? null : FindItem(playlist, itemId);
            if (playlist == null || item == null)
                return Fail(SidebarCommandError.NotFound);
            if (item.ItemKind is not (PlaylistItemKind.MediaReference or PlaylistItemKind.PresentationReference))
                return Fail(SidebarCommandError.InvalidTarget);
            if (string.IsNullOrWhiteSpace(newSourcePath))
                return Fail(SidebarCommandError.SourceMissing);

            var failure = item.ItemKind == PlaylistItemKind.MediaReference
                ? await RelinkMediaAsync(item, newSourcePath.Trim(), cancellationToken).ConfigureAwait(false)
                : RelinkPresentation(item, newSourcePath.Trim());
            if (failure != SidebarCommandError.None)
                return Fail(failure);

            Touch(playlist);
            return SidebarCommandResult.Ok(item.ItemId!);
        }, cancellationToken);

    private async Task<SidebarCommandError> RelinkMediaAsync(PresentationRefDto item, string newSourcePath, CancellationToken cancellationToken)
    {
        var media = await ResolveMediaAsync(newSourcePath, cancellationToken).ConfigureAwait(false);
        if (media == null)
            return SidebarCommandError.SourceMissing;

        item.Path = media.Path;
        item.DurationMs = media.DurationMs;
        return SidebarCommandError.None;
    }

    private SidebarCommandError RelinkPresentation(PresentationRefDto item, string newSourcePath)
    {
        var absolute = _content?.ResolvePresentationPath(newSourcePath) ?? newSourcePath;
        if (!PresentationStorageUtilities.Exists(absolute))
            return SidebarCommandError.SourceMissing;

        item.Path = _content?.ToContentRelativePath(absolute) ?? newSourcePath;
        return SidebarCommandError.None;
    }
    /// <summary>Finds the rows for the ids. A missing playlist or id fails the whole command. An empty list changes nothing.</summary>
    private Task<SidebarCommandResult> RunWithItemsAsync(
        string playlistId,
        IReadOnlyList<string>? itemIds,
        Func<PlaylistDto, List<PresentationRefDto>, SidebarCommandResult> apply,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var playlist = FindPlaylist(playlistId);
            if (playlist == null)
                return Fail(SidebarCommandError.NotFound);
            if (itemIds == null || itemIds.Count == 0)
                return SidebarCommandResult.Ok();

            var wanted = new HashSet<string>(itemIds.Where(static i => !string.IsNullOrWhiteSpace(i)), StringComparer.OrdinalIgnoreCase);
            var rows = playlist.Items.Where(i => i.ItemId != null && wanted.Contains(i.ItemId)).ToList();
            return rows.Count != wanted.Count || wanted.Count == 0
                ? Fail(SidebarCommandError.NotFound)
                : apply(playlist, rows);
        }, cancellationToken);

    private static bool HoldsActions(PresentationRefDto item) =>
        item.ItemKind is PlaylistItemKind.Header or PlaylistItemKind.Cue;

    private static void Touch(PlaylistDto playlist) => playlist.UpdatedAt = Now();

    private static SlideActionDefinition CopyAction(SlideActionDefinition source) =>
        new()
        {
            Id = source.Id,
            Type = source.Type,
            Label = source.Label,
            Value = source.Value,
            ExtensionData = source.ExtensionData == null
                ? null
                : new Dictionary<string, System.Text.Json.JsonElement>(source.ExtensionData, StringComparer.OrdinalIgnoreCase),
        };
}
