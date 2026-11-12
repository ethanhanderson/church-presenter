using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

// Node commands (LIB-058, LIB-059, LIB-061) and inline rename.
public sealed partial class SourceOutlineViewModel
{
    [RelayCommand]
    private Task SelectNodeAsync(OutlineNodeViewModel? node)
    {
        if (node?.ToSourceRef() is { } source)
            SourceRequested?.Invoke(source);

        return Task.CompletedTask;
    }

    // Rename

    [RelayCommand]
    public void BeginRename(OutlineNodeViewModel? node)
    {
        if (node is not { IsSelectable: true })
            return;

        node.RenameText = node.Name;
        node.IsRenaming = true; 
    }

    /// <summary>Enter or focus loss. A blank or unchanged name cancels and restores the old name.</summary>
    public async Task CommitRenameAsync(OutlineNodeViewModel node)
    { 
        if (!node.IsRenaming)
            return;

        var name = SidebarHeaderText.NormalizeRename(node.Name, node.RenameText); 
        node.IsRenaming = false;
        if (name != null)
        {
            await _runner.RunAsync(() => RenameCoreAsync(node, name), $"Could not rename \"{node.Name}\"").ConfigureAwait(true);
        }

        RenameEnded?.Invoke(this, node);
    }

    /// <summary>Escape.</summary>
    public void CancelRename(OutlineNodeViewModel node)
    {
        if (!node.IsRenaming)
            return;

        node.IsRenaming = false;
        RenameEnded?.Invoke(this, node);
    }

    private Task<SidebarCommandResult> RenameCoreAsync(OutlineNodeViewModel node, string name) => node.Kind switch
    {
        OutlineNodeKind.Library => _commands.RenameLibraryAsync(node.Id, name, default),
        OutlineNodeKind.Folder => _commands.RenameFolderAsync(node.Id, name, default),
        _ => _commands.RenamePlaylistAsync(node.Id, name, default),
    };

    // Delete (LIB-005, LIB-061), duplicate, export, import, template

    [RelayCommand]
    private async Task DeleteNodeAsync(OutlineNodeViewModel? node)
    {
        if (node is not { IsSelectable: true })
            return;

        var message = DeleteMessage(node);
        if (!await _dialogs.ConfirmAsync($"Delete {node.Kind}", message, "Delete", default).ConfigureAwait(true))
            return;

        await _runner.RunAsync(() => DeleteCoreAsync(node), $"Could not delete \"{node.Name}\"").ConfigureAwait(true);
    }

    private string DeleteMessage(OutlineNodeViewModel node) => node.Kind switch
    {
        OutlineNodeKind.Library =>
            SidebarDeleteImpact.ForLibrary(_catalog.Catalog, node.Id, _content.ResolvePresentationPath).ToMessage(node.Name),
        OutlineNodeKind.Folder =>
            $"Delete folder \"{node.Name}\" and the {SidebarOutlineQueries.CountPlaylistsInside(_snapshot, node.Id)} playlist(s) inside it? Library presentations stay.",
        _ => $"Delete playlist \"{node.Name}\"? Library presentations stay.",
    };

    private Task<SidebarCommandResult> DeleteCoreAsync(OutlineNodeViewModel node) => node.Kind switch
    {
        OutlineNodeKind.Library => _commands.DeleteLibraryAsync(node.Id, default),
        OutlineNodeKind.Folder => _commands.DeleteFolderAsync(node.Id, default),
        _ => _commands.DeletePlaylistAsync(node.Id, default),
    };

    [RelayCommand]
    private async Task DuplicateNodeAsync(OutlineNodeViewModel? node)
    {
        if (node is not { Kind: OutlineNodeKind.Folder or OutlineNodeKind.Playlist })
            return;

        var result = await _runner.RunAsync(
            () => node.Kind == OutlineNodeKind.Folder ? _commands.DuplicateFolderAsync(node.Id, default) : _commands.DuplicatePlaylistAsync(node.Id, default),
            $"Could not duplicate \"{node.Name}\"").ConfigureAwait(true);
        if (result != null && node.Kind == OutlineNodeKind.Playlist)
            SourceRequested?.Invoke(new SidebarSourceRef(SidebarSourceKind.Playlist, result.AffectedIds[0]));
    }

    [RelayCommand]
    private Task ExportNodeAsync(OutlineNodeViewModel? node)
    {
        if (node is not { Kind: OutlineNodeKind.Library or OutlineNodeKind.Playlist })
            return Task.CompletedTask;

        return RunHostFlowAsync(
            () => node.Kind == OutlineNodeKind.Library
                ? _host.ExportLibraryAsync(node.Id, node.Name, default)
                : _host.ExportPlaylistAsync(node.Id, node.Name, default),
            $"Could not export \"{node.Name}\"");
    }

    [RelayCommand]
    private Task ImportPresentationAsync(OutlineNodeViewModel? library)
    {
        if (library is not { Kind: OutlineNodeKind.Library })
            return Task.CompletedTask;

        return RunHostFlowAsync(async () =>
        {
            var files = await _dialogs.PickFilesAsync(new[] { ".cpres" }, true, default).ConfigureAwait(true);
            return await _host.ImportPresentationsAsync(files, library.Id, null, default).ConfigureAwait(true);
        }, "Could not import the presentation");
    }

    [RelayCommand]
    private async Task SaveAsTemplateAsync(OutlineNodeViewModel? playlist)
    {
        if (playlist is not { Kind: OutlineNodeKind.Playlist })
            return;

        var name = await _dialogs.PromptNameAsync("Save Playlist Template", $"{playlist.Name} Template", "Save", default).ConfigureAwait(true);
        if (name == null)
            return;

        var result = await _runner.RunAsync(() => _commands.SavePlaylistAsTemplateAsync(playlist.Id, name, default), "Could not save the template").ConfigureAwait(true);
        if (result != null)
            _runner.Notifier.Show($"Saved template \"{name}\".", SidebarNoticeSeverity.Success);
    }
}
