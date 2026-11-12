using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

// Presentation and media row commands from the context menu (LIB-050, LIB-051, LIB-070, LIB-071).
public sealed partial class SourceItemsViewModel
{
    private SourceItemRowViewModel? SingleRow => _selectedRows.Count == 1 ? _selectedRows[0] : null;

    /// <summary>Position of a playlist row in the stored list. It differs from the row index while a filter hides rows.</summary>
    public int PlaylistIndexOf(SourceItemRowViewModel row)
    {
        var playlist = CurrentPlaylistId is { } id
            ? _catalog.Catalog.Playlists.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
            : null;
        var index = playlist?.Items.FindIndex(i => string.Equals(i.ItemId, row.RowId, StringComparison.OrdinalIgnoreCase)) ?? -1;
        return index >= 0 ? index : row.Index;
    }

    // Add to and Move to

    [RelayCommand]
    private async Task AddToPlaylistAsync(SidebarTarget? playlist)
    {
        if (playlist == null)
            return;

        var rows = _selectedRows.ToList();
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var row in rows)
            {
                if (row.Kind == PlaylistItemKind.PresentationReference && row.PresentationPath is { } path)
                    await _presentationActions.AddPresentationToPlaylistAsync(playlist.Id, path).ConfigureAwait(true);
                else if (row.Kind == PlaylistItemKind.MediaReference && FindRef(row) is { } media)
                    await _runner.RunAsync(() => _commands.AddMediaAsync(playlist.Id, media.Path, row.Label, null, default), "Could not add the media").ConfigureAwait(true);
            }

            _runner.Notifier.Show($"Added {rows.Count} item(s) to \"{playlist.Name}\".", SidebarNoticeSeverity.Success);
        }, "Could not add to the playlist").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task MoveToLibraryAsync(SidebarTarget? library)
    {
        if (library == null || CurrentLibraryId is not { } sourceId)
            return;

        var paths = _selectedRows.Select(r => r.PresentationPath).Where(p => p != null).Cast<string>().ToList();
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var path in paths)
                await _presentationActions.MovePresentationToLibraryAsync(sourceId, library.Id, path).ConfigureAwait(true);

            _runner.Notifier.Show($"Moved {paths.Count} presentation(s) to \"{library.Name}\".", SidebarNoticeSeverity.Success);
        }, "Could not move to the library").ConfigureAwait(true);
    }

    // Arrangement and destination (LIB-070)

    /// <summary>The arrangements of the selected presentation, with the current one checked.</summary>
    public IReadOnlyList<SidebarChoice> GetArrangementChoices()
    {
        // A missing source has no arrangements. Opening it would throw while the menu builds (LIB-062a).
        if (SingleRow is not { PresentationPath: { } path, IsMissing: false } row)
            return Array.Empty<SidebarChoice>();

        try
        {
            var project = _projects.Open(path);
            var current = FindRef(row)?.ArrangementId ?? project.Arrangement?.ActiveArrangementId;
            return (project.Arrangement?.Arrangements ?? new())
                .Select(a => new SidebarChoice(a.Id, a.Name, string.Equals(a.Id, current, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Text.Json.JsonException or ChurchPresenter.Core.Cpres.CpresException)
        {
            return Array.Empty<SidebarChoice>();
        }
    }

    /// <summary>Slide, Announcements, and Stage only, with the current one checked.</summary>
    public IReadOnlyList<SidebarChoice> GetDestinationChoices()
    {
        var current = PresentationDestinationResolver.Resolve(SingleRow is { } row ? FindRef(row)?.DestinationLayerId : null);
        return new[]
        {
            new SidebarChoice(nameof(PresentationDestination.Slide), "Presentation", current == PresentationDestination.Slide),
            new SidebarChoice(nameof(PresentationDestination.Announcements), "Announcements", current == PresentationDestination.Announcements),
            new SidebarChoice(nameof(PresentationDestination.StageOnly), "Stage only", current == PresentationDestination.StageOnly),
        };
    }

    [RelayCommand]
    private async Task SetArrangementAsync(SidebarChoice? choice)
    {
        if (choice == null)
            return;

        await ForEachPresentationAsync(
            (row, path) => _presentationActions.SetPresentationReferenceArrangementAsync(CurrentLibraryId, CurrentPlaylistId, path, choice.Id, CurrentPlaylistId != null ? PlaylistIndexOf(row) : null),
            "Could not change the arrangement").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task SetDestinationAsync(SidebarChoice? choice)
    {
        if (choice == null || !Enum.TryParse<PresentationDestination>(choice.Id, out var destination))
            return;

        var layerId = PresentationDestinationResolver.ToLayerId(destination);
        await ForEachPresentationAsync(
            (row, path) => _presentationActions.SetPresentationReferenceDestinationAsync(CurrentLibraryId, CurrentPlaylistId, path, layerId, CurrentPlaylistId != null ? PlaylistIndexOf(row) : null),
            "Could not change the destination").ConfigureAwait(true);
    }

    private async Task ForEachPresentationAsync(Func<SourceItemRowViewModel, string, Task> action, string failure)
    {
        var rows = _selectedRows.Where(r => r.PresentationPath != null).ToList();
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var row in rows)
                await action(row, row.PresentationPath!).ConfigureAwait(true);
        }, failure).ConfigureAwait(true);
    }

    // Resize (LIB-070)

    /// <summary>Configured screen sizes and common sizes, then Custom.</summary>
    public IReadOnlyList<SidebarChoice> GetResizeChoices() => _host.GetSizeChoices()
        .Select(c => new SidebarChoice($"{c.Width}x{c.Height}", $"{c.Label} ({c.Width} x {c.Height})", false))
        .Append(new SidebarChoice("custom", "Custom…", false))
        .ToList();

    [RelayCommand]
    private async Task ResizePresentationAsync(SidebarChoice? choice)
    {
        if (choice == null)
            return;

        var paths = _selectedRows.Select(r => r.PresentationPath).Where(p => p != null).Cast<string>().ToList();
        if (paths.Count == 0)
            return;

        await _runner.GuardAndRefreshAsync(async () =>
        {
            var size = choice.Id == "custom"
                ? await _host.PromptCustomSizeAsync(paths[0], default).ConfigureAwait(true)
                : ParseSize(choice.Id);
            if (size == null)
                return;

            foreach (var path in paths)
                await _presentationActions.ResizePresentationAsync(path, new SlideSizeDto { Width = size.Width, Height = size.Height }).ConfigureAwait(true);

            _runner.Notifier.Show($"Resized {paths.Count} presentation(s) to {size.Width} x {size.Height}.", SidebarNoticeSeverity.Success);
        }, "Could not resize").ConfigureAwait(true);
    }

    private static Features.Show.Sidebar.SidebarSizeChoice? ParseSize(string id)
    {
        var parts = id.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h)
            ? new Features.Show.Sidebar.SidebarSizeChoice(id, w, h)
            : null;
    }

    // Edit, reflow, info, locate, export, show in library

    [RelayCommand]
    private Task EditPresentationAsync() => OpenInPageAsync(_host.OpenInEditor);

    [RelayCommand]
    private Task ReflowPresentationAsync() => OpenInPageAsync(_host.OpenInReflow);

    private Task OpenInPageAsync(Action navigate)
    {
        if (SingleRow is { Kind: PlaylistItemKind.PresentationReference } row)
        {
            PresentationRowSelected?.Invoke(row);
            navigate();
        }

        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ShowPresentationInfoAsync()
    {
        if (SingleRow is not { PresentationPath: { } path } row)
            return;

        await _runner.GuardAndRefreshAsync(async () =>
        {
            if (await _host.ShowPresentationInfoAsync(path, default).ConfigureAwait(true))
                _runner.Notifier.Show($"Updated the info of \"{row.Label}\".", SidebarNoticeSeverity.Success);
        }, "Could not update the presentation info").ConfigureAwait(true);
    }

    [RelayCommand]
    private void OpenFileLocation()
    {
        if (SingleRow is not { } row)
            return;

        var path = row.PresentationPath ?? FindRef(row)?.Path;
        if (string.IsNullOrWhiteSpace(path))
            return;

        _ = _runner.Notifier.GuardAsync(() =>
        {
            _host.OpenFileLocation(path);
            return Task.CompletedTask;
        }, "Could not open the file location");
    }

    [RelayCommand]
    private async Task ExportBundleAsync()
    {
        if (SingleRow is not { PresentationPath: { } path } row)
            return;

        await _runner.GuardAndRefreshAsync(async () =>
        {
            var dest = await _dialogs.PickSaveFileAsync(row.Label, ".cpres", "Church Presenter Presentation", default).ConfigureAwait(true);
            if (dest == null)
                return;

            await _presentationActions.ExportPresentationBundleAsync(path, dest).ConfigureAwait(true);
            _runner.Notifier.Show($"Exported \"{row.Label}\" as a bundle.", SidebarNoticeSeverity.Success);
        }, "Could not export the bundle").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ExportImagesAsync()
    {
        if (SingleRow is not { PresentationPath: { } path } row)
            return;

        await _runner.GuardAndRefreshAsync(async () =>
        {
            var result = await _host.ExportImagesAsync(path, row.Label, default).ConfigureAwait(true);
            if (result != null)
                _runner.Notifier.Show(result.Message, SidebarNoticeSeverity.Success);
        }, "Could not export the images").ConfigureAwait(true);
    }

    /// <summary>Selects the owning library and the row (LIB-071).</summary>
    [RelayCommand]
    private void ShowInLibrary()
    {
        if (SingleRow is { OwningLibraryId: { } libraryId, PresentationPath: { } path })
            ShowInLibraryRequested?.Invoke(libraryId, path);
    }
}
