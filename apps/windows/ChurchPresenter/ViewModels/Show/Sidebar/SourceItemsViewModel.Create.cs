using ChurchPresenter.Models.Show.Sidebar;
using ChurchPresenter.Services.Show.Sidebar;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

// Create menu of the items pane (LIB-063). New rows go after the last selected row, else at the end.
public sealed partial class SourceItemsViewModel
{
    [RelayCommand]
    private async Task NewPresentationAsync()
    {
        if (CurrentLibraryId is not { } libraryId)
            return;

        await _runner.GuardAndRefreshAsync(async () =>
        {
            var result = await _host.CreatePresentationAsync(libraryId, null, default).ConfigureAwait(true);
            if (result != null)
                HostResultApplied?.Invoke(result);
        }, "Could not create the presentation").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ImportPresentationAsync()
    {
        if (CurrentLibraryId is not { } libraryId)
            return;

        await _runner.GuardAndRefreshAsync(async () =>
        {
            var files = await _dialogs.PickFilesAsync(new[] { ".cpres" }, true, default).ConfigureAwait(true);
            var result = await _host.ImportPresentationsAsync(files, libraryId, null, default).ConfigureAwait(true);
            if (result != null)
                HostResultApplied?.Invoke(result);
        }, "Could not import the presentation").ConfigureAwait(true);
    }

    [RelayCommand]
    private Task NewHeaderAsync() => AddAndRenameAsync((id, at) => _commands.AddHeaderAsync(id, string.Empty, at, default), "header");

    [RelayCommand]
    private Task NewPlaceholderAsync() => AddAndRenameAsync((id, at) => _commands.AddPlaceholderAsync(id, string.Empty, at, default), "placeholder");

    [RelayCommand]
    private Task NewCueAsync() => AddAndRenameAsync((id, at) => _commands.AddCueAsync(id, string.Empty, at, default), "cue");

    [RelayCommand]
    private async Task NewMediaAsync()
    {
        if (CurrentPlaylistId is not { } playlistId)
            return;

        var bin = await LoadMediaBinAsync().ConfigureAwait(true);
        var picked = await _dialogs.PickMediaAsync(bin, SidebarMediaExtensions.All, default).ConfigureAwait(true);
        await AddMediaFilesAsync(playlistId, picked, InsertAfterSelection()).ConfigureAwait(true);
    }

    [RelayCommand]
    private Task NewVideoStreamAsync() => AddStreamAsync(video: true);

    [RelayCommand]
    private Task NewAudioStreamAsync() => AddStreamAsync(video: false);

    // The Media Bin cues the picker lists (LIB-063). A failed read shows an empty bin; the Browse button still works.
    private async Task<IReadOnlyList<SidebarTarget>> LoadMediaBinAsync()
    {
        try
        {
            var items = await _mediaLibrary.GetRootItemsAsync(default).ConfigureAwait(true);
            return items
                .Where(i => !string.IsNullOrWhiteSpace(i.Id))
                .Select(i => new SidebarTarget(i.Id, string.IsNullOrWhiteSpace(i.Name) ? Path.GetFileNameWithoutExtension(i.Path) : i.Name))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            _runner.Notifier.Error($"Could not read the Media Bin. {ex.Message}");
            return Array.Empty<SidebarTarget>();
        }
    }
    /// <summary>Adds media rows for files (picker or drop). Each file is one row, in order (LIB-063, LIB-069).</summary>
    public async Task AddMediaFilesAsync(string playlistId, IReadOnlyList<string> files, int? insertAt)
    {
        var added = new List<string>();
        var at = insertAt;
        foreach (var file in files)
        {
            var result = await _runner.RunAsync(() => _commands.AddMediaAsync(playlistId, file, null, at, default), $"Could not add \"{Path.GetFileName(file)}\"").ConfigureAwait(true);
            if (result == null)
                continue;

            added.AddRange(result.AffectedIds);
            at = at + 1;
        }

        if (added.Count > 0)
            RequestSelect(added);
    }

    private async Task AddAndRenameAsync(Func<string, int?, Task<SidebarCommandResult>> add, string what)
    {
        if (CurrentPlaylistId is not { } playlistId)
            return;

        var at = InsertAfterSelection();
        var result = await _runner.RunAsync(() => add(playlistId, at), $"Could not add the {what}").ConfigureAwait(true);
        if (result is not { AffectedIds.Count: > 0 })
            return;

        var id = result.AffectedIds[0];
        RequestSelect(new[] { id });
        StartRename(Rows.FirstOrDefault(r => r.RowId == id));
    }

    private async Task AddStreamAsync(bool video)
    {
        if (CurrentPlaylistId is not { } playlistId)
            return;

        var title = video ? "New Video Stream" : "New Audio Stream";
        var url = await _dialogs.PromptUrlAsync(title, null, default).ConfigureAwait(true);
        if (url == null)
            return;

        var label = Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : string.Empty;
        var at = InsertAfterSelection();
        var result = await _runner.RunAsync(
            () => video ? _commands.AddVideoStreamAsync(playlistId, label, url, at, default) : _commands.AddAudioStreamAsync(playlistId, label, url, at, default),
            "Could not add the stream").ConfigureAwait(true);
        if (result is { AffectedIds.Count: > 0 })
            RequestSelect(new[] { result.AffectedIds[0] });
    }
}
