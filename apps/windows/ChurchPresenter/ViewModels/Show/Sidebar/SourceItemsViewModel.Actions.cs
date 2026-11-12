using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;
using ChurchPresenter.Services.Show.Sidebar;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

// Cue and header actions, header color, stream URL, placeholder link, and relink (LIB-009a, LIB-047, LIB-065, LIB-070).
public sealed partial class SourceItemsViewModel
{
    /// <summary>Fixed color palette for Change Color (LIB-065).</summary>
    public static IReadOnlyList<(string Name, string Hex)> HeaderPalette { get; } = new[]
    {
        ("Blue", "#2F6FDE"), ("Teal", "#00A19B"), ("Green", "#2E9E4F"), ("Olive", "#7A8A2D"),
        ("Orange", "#D9731A"), ("Red", "#D13438"), ("Rose", "#CE4A82"), ("Purple", "#8764B8"),
        ("Indigo", "#4B4FB5"), ("Gray", "#6B7280"),
    };

    [RelayCommand]
    private async Task ChangeHeaderColorAsync(string? colorHex)
    {
        if (CurrentPlaylistId is not { } playlistId || _selectedRows.Count == 0)
            return;

        var color = colorHex;
        if (colorHex == "custom")
        {
            color = await _dialogs.PickColorAsync(_selectedRows[0].HeaderColor, default).ConfigureAwait(true);
            if (color == null)
                return;
        }

        var rows = _selectedRows.Where(r => r.Kind == PlaylistItemKind.Header).ToList();
        var newColor = colorHex == "clear" ? null : color;
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var row in rows)
                await _runner.RunAsync(() => _commands.SetHeaderColorAsync(playlistId, row.RowId, newColor, default), "Could not change the color").ConfigureAwait(true);
        }, "Could not change the color").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task AddActionAsync(SidebarActionChoice? choice)
    {
        if (choice == null || CurrentPlaylistId is not { } playlistId || SingleRow is not { } row)
            return;

        await _runner.RunAsync(() => _commands.AddItemActionAsync(playlistId, row.RowId, choice.Create(), default), "Could not add the action").ConfigureAwait(true);
        RefreshSelectedRowActions();
    }

    [RelayCommand]
    private async Task RemoveActionAsync(SidebarTarget? action)
    {
        if (action == null || CurrentPlaylistId is not { } playlistId || SingleRow is not { } row)
            return;

        await _runner.RunAsync(() => _commands.RemoveItemActionAsync(playlistId, row.RowId, action.Id, default), "Could not remove the action").ConfigureAwait(true);
        RefreshSelectedRowActions();
    }

    [RelayCommand]
    private async Task EditStreamUrlAsync()
    {
        if (CurrentPlaylistId is not { } playlistId || SingleRow is not { } row)
            return;

        var url = await _dialogs.PromptUrlAsync("Edit stream address", FindRef(row)?.Url, default).ConfigureAwait(true);
        if (url == null)
            return;

        await _runner.RunAsync(() => _commands.SetStreamUrlAsync(playlistId, row.RowId, url, default), "Could not change the stream address").ConfigureAwait(true);
    }

    /// <summary>Links a placeholder to a library presentation through a picker (LIB-047).</summary>
    [RelayCommand]
    private async Task LinkPresentationAsync()
    {
        if (CurrentPlaylistId is not { } playlistId || SingleRow is not { } row)
            return;

        var choices = _catalog.Catalog.Libraries
            .SelectMany(l => l.Presentations.Select(p => new SidebarTarget(p.Path, $"{p.Title}  —  {l.Name}")))
            .ToList();
        var path = await _dialogs.PickFromListAsync("Link Presentation", "Link", choices, default).ConfigureAwait(true);
        if (path == null)
            return;

        await LinkPlaceholderAsync(playlistId, row.RowId, path).ConfigureAwait(true);
    }

    /// <summary>Links a placeholder row to a presentation path. Used by the menu and by a drop onto the row (LIB-047).</summary>
    public async Task LinkPlaceholderAsync(string playlistId, string itemId, string presentationPath) =>
        await _runner.RunAsync(() => _commands.LinkPlaceholderAsync(playlistId, itemId, presentationPath, default), "Could not link the presentation").ConfigureAwait(true);

    /// <summary>True for a single media row, or a single presentation occurrence in a playlist (LIB-070).</summary>
    public bool CanRelink => CurrentPlaylistId != null && SingleRow is { Kind: PlaylistItemKind.MediaReference or PlaylistItemKind.PresentationReference };

    /// <summary>Points a media row at a new file, or a presentation occurrence at a new presentation folder (LIB-070).</summary>
    [RelayCommand]
    private async Task RelinkAsync()
    {
        if (CurrentPlaylistId is not { } playlistId || SingleRow is not { } row || !CanRelink)
            return;

        string? picked;
        if (row.Kind == PlaylistItemKind.MediaReference)
            picked = (await _dialogs.PickFilesAsync(SidebarMediaExtensions.All, false, default).ConfigureAwait(true)).FirstOrDefault();
        else
            picked = await _dialogs.PickFolderAsync(default).ConfigureAwait(true);

        if (string.IsNullOrWhiteSpace(picked))
            return;

        var what = row.Kind == PlaylistItemKind.MediaReference ? "media file" : "presentation";
        await _runner.RunAsync(() => _commands.RelinkItemAsync(playlistId, row.RowId, picked, default), $"Could not relink the {what}").ConfigureAwait(true);
    }
    private void RefreshSelectedRowActions()
    {
        SelectedRowActions.Clear();
        if (SingleRow is not { Kind: PlaylistItemKind.Cue or PlaylistItemKind.Header } row)
            return;

        foreach (var action in FindRef(row)?.Actions ?? new List<SlideActionDefinition>())
            SelectedRowActions.Add(new SidebarTarget(action.Id, SidebarActionCatalog.Describe(action)));
    }
}
