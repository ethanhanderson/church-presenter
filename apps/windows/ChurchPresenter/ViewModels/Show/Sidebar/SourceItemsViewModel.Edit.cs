using ChurchPresenter.Backend.Content;
using ChurchPresenter.Features.Show.Sidebar;
using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

// Rename, delete, duplicate, hide, and copy and paste of rows (LIB-063, LIB-066, LIB-068).
public sealed partial class SourceItemsViewModel
{
    private IReadOnlyList<PresentationRefDto> _clip = Array.Empty<PresentationRefDto>();

    /// <summary>True when Paste has something to paste. A disabled Paste stays in the menu (LIB-070).</summary>
    public bool CanPaste => _clip.Count > 0 || _presentationClipboard.HasPresentation;

    // Rename

    [RelayCommand]
    private void BeginRename() => StartRename(_selectedRows.Count == 1 ? _selectedRows[0] : null);

    /// <summary>Starts inline rename on a row. A playlist presentation row cannot be renamed here.</summary>
    public void StartRename(SourceItemRowViewModel? row)
    {
        if (row == null || (IsPlaylistSource && row.Kind == PlaylistItemKind.PresentationReference))
            return;

        row.RenameText = row.Label;
        row.IsRenaming = true;
    }

    /// <summary>Enter or focus loss. A blank or unchanged name cancels and restores the label (LIB-068).</summary>
    public async Task CommitRenameAsync(SourceItemRowViewModel row)
    {
        if (!row.IsRenaming)
            return;

        var name = SidebarHeaderText.NormalizeRename(row.Label, row.RenameText);
        row.IsRenaming = false;
        if (name != null)
            await RenameCoreAsync(row, name).ConfigureAwait(true);

        RenameEnded?.Invoke(this, row);
    }

    /// <summary>Escape.</summary>
    public void CancelRename(SourceItemRowViewModel row)
    {
        if (!row.IsRenaming)
            return;

        row.IsRenaming = false;
        RenameEnded?.Invoke(this, row);
    }

    private async Task RenameCoreAsync(SourceItemRowViewModel row, string name)
    {
        var failure = $"Could not rename \"{row.Label}\"";
        if (row.Kind == PlaylistItemKind.PresentationReference && row.PresentationPath is { } path)
        {
            await _runner.GuardAndRefreshAsync(async () =>
            {
                var renamed = await _presentationActions.RenamePresentationAsync(path, name).ConfigureAwait(true);
                if (_presentationClipboard.HasPresentation && string.Equals(_presentationClipboard.PresentationPath, path, StringComparison.OrdinalIgnoreCase))
                    _presentationClipboard.SetPresentation(renamed.NewPresentationPath);

                _runner.Refresh?.Invoke();
                if (FindRowIdByPath(renamed.NewPresentationPath) is { } id)
                    RequestSelect(new[] { id });
            }, failure).ConfigureAwait(true);
            return;
        }

        if (CurrentPlaylistId is { } playlistId)
            await _runner.RunAsync(() => _commands.RenameItemAsync(playlistId, row.RowId, name, default), failure).ConfigureAwait(true);
    }

    // Delete (LIB-019, LIB-068)

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        var rows = _selectedRows.ToList();
        if (rows.Count == 0)
            return;

        if (CurrentLibraryId != null)
            await DeleteLibraryRowsAsync(rows).ConfigureAwait(true);
        else if (CurrentPlaylistId is { } playlistId)
            await RemoveOccurrencesAsync(playlistId, rows).ConfigureAwait(true);
    }

    private async Task DeleteLibraryRowsAsync(List<SourceItemRowViewModel> rows)
    {
        var paths = rows.Select(r => r.PresentationPath).Where(p => p != null).Cast<string>().ToList();
        var message = rows.Count == 1
            ? $"Delete \"{rows[0].Label}\" everywhere? The file is removed from disk and from every playlist. This cannot be undone."
            : $"Delete {rows.Count} presentations everywhere? The files are removed from disk and from every playlist. This cannot be undone.";
        if (!await _dialogs.ConfirmAsync("Delete Presentation", message, "Delete", default).ConfigureAwait(true))
            return;

        await _runner.GuardAndRefreshAsync(async () =>
        {
            var deleted = new List<string>();
            foreach (var path in paths)
            {
                var result = await _presentationActions.DeletePresentationAsync(path).ConfigureAwait(true);
                deleted.Add(result.PresentationPath);
                if (_presentationClipboard.HasPresentation && string.Equals(_presentationClipboard.PresentationPath, result.PresentationPath, StringComparison.OrdinalIgnoreCase))
                    _presentationClipboard.Clear();
            }

            PresentationsDeleted?.Invoke(deleted);
            _runner.Notifier.Show(paths.Count == 1 ? "Deleted the presentation." : $"Deleted {paths.Count} presentations.", SidebarNoticeSeverity.Success);
        }, "Could not delete the presentation").ConfigureAwait(true);
    }

    private async Task RemoveOccurrencesAsync(string playlistId, List<SourceItemRowViewModel> rows)
    {
        var ids = rows.Select(r => r.RowId).ToList();
        if (rows is [{ Kind: PlaylistItemKind.PresentationReference } single])
        {
            var copies = SameOccurrenceIds(playlistId, single);
            var choice = await _dialogs.ConfirmRemoveOccurrenceAsync(single.Label, copies.Count, default).ConfigureAwait(true);
            if (choice == SidebarRemoveChoice.Cancel)
                return;

            if (choice == SidebarRemoveChoice.AllOccurrences)
                ids = copies;
        }

        await _runner.RunAsync(() => _commands.RemoveItemsAsync(playlistId, ids, default), "Could not remove the item").ConfigureAwait(true);
    }

    private List<string> SameOccurrenceIds(string playlistId, SourceItemRowViewModel row)
    {
        var playlist = _catalog.Catalog.Playlists.FirstOrDefault(p => string.Equals(p.Id, playlistId, StringComparison.OrdinalIgnoreCase));
        var target = row.PresentationPath is { } p ? _content.ResolvePresentationPath(p) : null;
        var ids = playlist?.Items
            .Where(i => i.ItemKind == PlaylistItemKind.PresentationReference && i.ItemId != null
                && target != null && string.Equals(_content.ResolvePresentationPath(i.Path), target, StringComparison.OrdinalIgnoreCase))
            .Select(i => i.ItemId!)
            .ToList();
        return ids is { Count: > 0 } ? ids : new List<string> { row.RowId };
    }

    // Duplicate and hide

    [RelayCommand]
    private async Task DuplicateSelectedAsync()
    {
        var rows = _selectedRows.ToList();
        if (rows.Count == 0)
            return;

        if (CurrentPlaylistId is { } playlistId)
        {
            var result = await _runner.RunAsync(() => _commands.DuplicateItemsAsync(playlistId, rows.Select(r => r.RowId).ToList(), default), "Could not duplicate the item").ConfigureAwait(true);
            if (result != null)
                RequestSelect(result.AffectedIds);

            return;
        }

        if (CurrentLibraryId is { } libraryId)
            await DuplicateLibraryRowsAsync(libraryId, rows).ConfigureAwait(true);
    }

    private async Task DuplicateLibraryRowsAsync(string libraryId, List<SourceItemRowViewModel> rows)
    {
        string? last = null;
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var path in rows.Select(r => r.PresentationPath).Where(p => p != null).Cast<string>())
                last = (await _presentationActions.DuplicatePresentationAsync(path, libraryId, null).ConfigureAwait(true)).PresentationPath;
        }, "Could not duplicate the presentation").ConfigureAwait(true);

        if (last != null && FindRowIdByPath(last) is { } id)
            RequestSelect(new[] { id });
    }

    [RelayCommand]
    private async Task ToggleHiddenAsync()
    {
        if (CurrentPlaylistId is not { } playlistId || _selectedRows.Count == 0)
            return;

        var hide = !_selectedRows.All(r => r.IsHidden);
        var ids = _selectedRows.Select(r => r.RowId).ToList();
        await _runner.RunAsync(() => _commands.SetItemsHiddenAsync(playlistId, ids, hide, default), "Could not change the hidden state").ConfigureAwait(true);
    }

    // Copy and paste (LIB-068)

    [RelayCommand]
    private void CopySelected()
    {
        var refs = _selectedRows.Select(FindRef).Where(r => r != null).Cast<PresentationRefDto>().ToList();
        if (refs.Count == 0)
            return;

        _clip = refs;
        if (refs.Count == 1 && refs[0].ItemKind == PlaylistItemKind.PresentationReference)
            _presentationClipboard.SetPresentation(refs[0].Path);

        _runner.Notifier.Info(refs.Count == 1 ? $"Copied \"{_selectedRows[0].Label}\"." : $"Copied {refs.Count} items.");
    }

    [RelayCommand]
    private async Task PasteAfterSelectionAsync()
    {
        var clip = _clip.Count > 0 ? _clip : ClipboardPresentationOnly();
        if (clip.Count == 0)
        {
            _runner.Notifier.Info("Nothing to paste. Copy a row first.");
            return;
        }

        if (CurrentPlaylistId is { } playlistId)
            await PasteIntoPlaylistAsync(playlistId, clip).ConfigureAwait(true);
        else if (CurrentLibraryId is { } libraryId)
            await PasteIntoLibraryAsync(libraryId, clip).ConfigureAwait(true);
    }

    private IReadOnlyList<PresentationRefDto> ClipboardPresentationOnly() =>
        _presentationClipboard.HasPresentation
            ? new[] { PresentationRefDto.CreatePresentationOccurrence(_presentationClipboard.PresentationPath!, string.Empty, string.Empty) }
            : Array.Empty<PresentationRefDto>();

    private async Task PasteIntoLibraryAsync(string libraryId, IReadOnlyList<PresentationRefDto> clip)
    {
        string? last = null;
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var item in clip.Where(c => c.ItemKind == PlaylistItemKind.PresentationReference))
                last = (await _presentationActions.DuplicatePresentationAsync(item.Path, libraryId, null).ConfigureAwait(true)).PresentationPath;
        }, "Could not paste the presentation").ConfigureAwait(true);

        if (last != null && FindRowIdByPath(last) is { } id)
            RequestSelect(new[] { id });
    }

    private async Task PasteIntoPlaylistAsync(string playlistId, IReadOnlyList<PresentationRefDto> clip)
    {
        var at = InsertAfterSelection();
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var item in clip)
            {
                var result = await PasteOneAsync(playlistId, item, at).ConfigureAwait(true);
                if (result == null)
                    continue;

                at = at.HasValue ? at + 1 : null;
                await CopyRowDetailsAsync(playlistId, item, result).ConfigureAwait(true);
            }
        }, "Could not paste").ConfigureAwait(true);
    }

    private async Task<SidebarCommandResult?> PasteOneAsync(string playlistId, PresentationRefDto item, int? at)
    {
        var label = item.Label ?? item.Title ?? string.Empty;
        switch (item.ItemKind)
        {
            case PlaylistItemKind.PresentationReference:
                await _presentationActions.AddPresentationToPlaylistAsync(playlistId, item.Path, at).ConfigureAwait(true);
                return SidebarCommandResult.Ok();
            case PlaylistItemKind.Header:
                return await _commands.AddHeaderAsync(playlistId, label, at, default).ConfigureAwait(true);
            case PlaylistItemKind.Cue:
                return await _commands.AddCueAsync(playlistId, label, at, default).ConfigureAwait(true);
            case PlaylistItemKind.Placeholder:
                return await _commands.AddPlaceholderAsync(playlistId, label, at, default).ConfigureAwait(true);
            case PlaylistItemKind.MediaReference:
                return await _commands.AddMediaAsync(playlistId, item.Path, label, at, default).ConfigureAwait(true);
            case PlaylistItemKind.VideoStream:
                return await _commands.AddVideoStreamAsync(playlistId, label, item.Url ?? string.Empty, at, default).ConfigureAwait(true);
            case PlaylistItemKind.AudioStream:
                return await _commands.AddAudioStreamAsync(playlistId, label, item.Url ?? string.Empty, at, default).ConfigureAwait(true);
            default:
                return null;
        }
    }

    // A pasted header keeps its color and a pasted cue or header keeps its actions.
    private async Task CopyRowDetailsAsync(string playlistId, PresentationRefDto item, SidebarCommandResult added)
    {
        if (added.AffectedIds.Count == 0)
            return;

        var id = added.AffectedIds[0];
        if (item.ItemKind == PlaylistItemKind.Header && item.Color != null)
            await _commands.SetHeaderColorAsync(playlistId, id, item.Color, default).ConfigureAwait(true);

        foreach (var action in item.Actions ?? new List<SlideActionDefinition>())
            await _commands.AddItemActionAsync(playlistId, id, action, default).ConfigureAwait(true);
    }

    /// <summary>The stored catalog entry behind a row, or null when it vanished.</summary>
    private PresentationRefDto? FindRef(SourceItemRowViewModel row)
    {
        if (CurrentPlaylistId is { } playlistId)
        {
            return _catalog.Catalog.Playlists
                .FirstOrDefault(p => string.Equals(p.Id, playlistId, StringComparison.OrdinalIgnoreCase))?.Items
                .FirstOrDefault(i => string.Equals(i.ItemId, row.RowId, StringComparison.OrdinalIgnoreCase));
        }

        var path = row.PresentationPath;
        return CurrentLibraryId is { } libraryId && path != null
            ? _catalog.Catalog.Libraries.FirstOrDefault(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase))?
                .Presentations.FirstOrDefault(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase))
            : null;
    }
}
